"""Mede consultas da frota ou sugestões de caminhões em um contêiner descartável."""
import argparse
import http.cookiejar
import json
import math
import os
import secrets
import sqlite3
import statistics
import subprocess
import time
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing, contextmanager
from pathlib import Path
from tempfile import TemporaryDirectory
from urllib.error import URLError
from urllib.request import HTTPCookieProcessor, Request, build_opener, urlopen
from uuid import uuid4


def docker(*args):
    return subprocess.check_output(["docker", *args], text=True, encoding="utf-8").strip()


def wait_for_app(port):
    url = "http://" + port + "/api/"
    deadline = time.monotonic() + 60
    while True:
        try:
            with urlopen(url + "session", timeout=3):
                return url
        except (URLError, ConnectionError, TimeoutError):
            if time.monotonic() >= deadline:
                raise
            time.sleep(0.5)


def seed(path, count):
    with closing(sqlite3.connect(path)) as db, db:
        db.execute("PRAGMA foreign_keys = ON")
        db.executemany(
            "INSERT INTO Drivers (Id, Name, LicenseExpiresOn) VALUES (?, ?, date('now', '+1 year'))",
            ((i, f"Motorista {i}") for i in range(1, count + 1)),
        )
        db.executemany(
            """INSERT INTO Trucks (Id, Plate, Model, DriverId, DriverName, Status, IsInYard, LastUpdate)
               VALUES (?, ?, 'Volvo FH', ?, ?, ?, ?, datetime('now', ?))""",
            ((i, f"TY{i:06}", i, f"Motorista {i}", i % 5, i % 5 in (1, 2, 3), f"-{i} minutes")
             for i in range(1, count + 1)),
        )
        db.execute("UPDATE Drivers SET LicenseExpiresOn = date('now', '-7 days') WHERE Id % 5 = 1")
        db.execute("""INSERT INTO Intervals (TruckId, Kind, StartedAt)
                      SELECT Id, 0, LastUpdate FROM Trucks WHERE IsInYard""")
        db.execute("""INSERT INTO Intervals (TruckId, Kind, StartedAt)
                      SELECT Id, 1, LastUpdate FROM Trucks WHERE Status = 2""")
        db.execute("""INSERT INTO Trips (TruckId, Origin, Destination, DriverAtDeparture,
                                          DepartedAt, EstimatedFromHistory)
                      SELECT Id, 'Campinas', 'Santos', DriverName, LastUpdate, 0
                      FROM Trucks WHERE Status = 4""")


def seed_routes(path, count):
    with closing(sqlite3.connect(path)) as db, db:
        db.execute("PRAGMA foreign_keys = ON")
        for truck in range(1, count + 1):
            plate = f"TY{truck:06}"
            driver = f"Motorista {truck}"
            db.execute("INSERT INTO Drivers (Id, Name, LicenseExpiresOn) VALUES (?, ?, date('now', '+90 days'))",
                       (truck, driver))
            db.execute("""INSERT INTO Trucks (Id, Plate, Model, DriverId, DriverName, CapacityKg, Status,
                          IsInYard, OdometerKm, NextServiceKm, LastUpdate)
                          VALUES (?, ?, 'Volvo', ?, ?, 12000, 1, 1, 10000, 15000, datetime('now'))""",
                       (truck, plate, truck, driver))
            for week in range(10):
                trip = (truck - 1) * 10 + week + 1
                day = f"-{100 - 7 * week} days"
                db.execute("""INSERT INTO Trips (Id, TruckId, Origin, Destination, DriverAtDeparture, DepartedAt,
                              CompletedAt, EstimatedFromHistory, StartKm, EndKm)
                              VALUES (?, ?, 'Campinas', ?, ?, datetime('now', ?), datetime('now', ?, '+10 hours'),
                                      0, 0, 300)""", (trip, truck, f"Santos {truck % 20}", driver, day, day))
                db.execute("""INSERT INTO Movements (TruckId, TripId, DriverName, DriverId, Plate, Timestamp, Type)
                              VALUES (?, ?, ?, ?, ?, datetime('now', ?), 1)""", (truck, trip, driver, truck, plate, day))
                db.execute("""INSERT INTO TripExpenses (TripId, OperationId, Category, Receipt, Amount, Liters, RecordedAt)
                              VALUES (?, ?, 'Fuel', ?, ?, ?, datetime('now', ?))""",
                           (trip, str(uuid4()), f"POSTO {trip}", 1500 if week == 9 else 1000,
                            140 if week == 9 else 100, day))
                db.execute("""INSERT INTO Freights (TripId, Customer, Amount, DueDate, RecordedAt)
                              VALUES (?, 'Central', 1300, date('now', ?, '+15 days'), datetime('now', ?))""",
                           (trip, day, day))


@contextmanager
def server(count, populate=seed):
    name = "truckyard-load-" + uuid4().hex
    with TemporaryDirectory() as tmp:
        docker("build", "-q", "-t", name, str(Path(__file__).resolve().parents[1]))
        try:
            user = ["--user", f"{os.getuid()}:{os.getgid()}"] if os.name == "posix" else []
            docker("run", "-d", "--name", name, *user, "-p", "127.0.0.1::8080",
                   "-e", "ConnectionStrings__DefaultConnection=Data Source=/app/data/load.db",
                   "--mount", f"type=bind,source={tmp},target=/app/data", name)
            wait_for_app(docker("port", name, "8080/tcp"))
            docker("stop", name)
            populate(Path(tmp) / "load.db", count)
            docker("start", name)
            url = wait_for_app(docker("port", name, "8080/tcp"))
            cookies = http.cookiejar.CookieJar()
            browser = build_opener(HTTPCookieProcessor(cookies))
            with browser.open(url + "session", timeout=10) as response:
                token = json.load(response)["token"]
            body = dict(username="admin", password="Ty1" + secrets.token_hex(16),
                        code=(Path(tmp) / "first-access.txt").read_text().strip())
            setup = Request(url + "session/setup", json.dumps(body).encode(),
                            {"X-CSRF-TOKEN": token, "Content-Type": "application/json"})
            with browser.open(setup, timeout=15):
                pass
            headers = {"Cookie": "; ".join(f"{c.name}={c.value}" for c in cookies)}
            yield url, headers
        finally:
            docker("rm", "-f", name)
            docker("image", "rm", name)


def validate_suggestions(data):
    matches = data["matches"]
    if [m["truckId"] for m in matches] != [1, 21, 41] or data["distance"]["median"] != 300 or any(
        m["routeTrips"] != 10 or m["costs"]["median"] != 1000 for m in matches
    ):
        raise AssertionError("Ordem, histórico ou medianas das sugestões divergentes")
    return matches


def validate_page(data):
    if isinstance(data, list):
        return data
    if data["total"] < len(data["items"]):
        raise AssertionError("Total inferior à quantidade de itens da página")
    return data["items"]


def measure(url, headers, path, requests, workers, expected, validate=validate_page):
    def fetch(_):
        start = time.perf_counter()
        with urlopen(Request(url + path, headers=headers), timeout=60) as response:
            payload = response.read()
        elapsed = (time.perf_counter() - start) * 1000
        data = json.loads(payload)
        items = validate(data)
        if len(items) != expected:
            raise AssertionError(f"{path} retornou {len(items)} registros")
        return elapsed, len(payload)

    fetch(0)
    with ThreadPoolExecutor(max_workers=workers) as pool:
        results = list(pool.map(fetch, range(requests)))
    times, sizes = zip(*results)
    p95 = sorted(times)[math.ceil(0.95 * requests) - 1]
    print(f"{path} | {expected} itens | {statistics.mean(sizes):.0f} bytes | "
          f"mediana {statistics.median(times):.1f} ms | p95 {p95:.1f} ms")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--suggestions", action="store_true", help="Simula dez viagens por veículo em vinte rotas")
    parser.add_argument("--trucks", type=int)
    parser.add_argument("--requests", type=int, default=30)
    parser.add_argument("--workers", type=int, default=4)
    args = parser.parse_args()
    if args.trucks is None:
        args.trucks = 200 if args.suggestions else 5000
    if not (100 <= args.trucks <= 100000 and 1 <= args.requests <= 1000 and 1 <= args.workers <= 32):
        parser.error("Use 100–100000 veículos, 1–1000 consultas e 1–32 clientes.")
    with server(args.trucks, seed_routes if args.suggestions else seed) as (url, headers):
        print(f"{args.trucks} veículos, {args.requests} consultas por cenário, {args.workers} clientes")
        if args.suggestions:
            measure(url, headers, "insights/suggestions?weightKg=12000&tripId=1",
                    args.requests, args.workers, 3, validate_suggestions)
            raise SystemExit(0)
        for path, expected in [("trucks/overview", args.trucks), ("trucks/page", 25),
                               ("trucks/page?scope=yard", 25), ("trucks/page?q=TY-000023", 1),
                               ("operations/pending", 20), ("operations/search?q=Santos", 20),
                               ("operations/search?q=TY-000023", 1), ("operations/history/2", 1)]:
            measure(url, headers, path, args.requests, args.workers, expected)
