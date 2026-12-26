"""Testa o fluxo de viagem em uma instância descartável do TruckYard."""

import os
import secrets
import subprocess
import time
from contextlib import contextmanager
from datetime import date, timedelta
from pathlib import Path
from urllib.error import URLError
from urllib.request import urlopen
from uuid import uuid4

from playwright.sync_api import expect, sync_playwright


@contextmanager
def test_server():
    project = f"truckyard-ui-{uuid4().hex}"

    def compose(*args):
        return subprocess.check_output(
            ["docker", "compose", "-p", project, *args],
            cwd=Path(__file__).resolve().parents[1],
            env={**os.environ, "TRUCKYARD_PORT": "0"},
            text=True,
            encoding="utf-8",
        ).strip()

    try:
        compose("up", "--build", "-d")
        url = "http://" + compose("port", "web", "8080")
        deadline = time.monotonic() + 60
        while True:
            try:
                with urlopen(url + "/api/session", timeout=3):
                    break
            except (URLError, ConnectionError, TimeoutError):
                if time.monotonic() >= deadline:
                    raise
                time.sleep(0.5)
        yield url, compose("exec", "-T", "web", "cat", "/app/data/first-access.txt")
    finally:
        compose("down", "-v", "--rmi", "local")


def submit(page):
    page.locator("#content button[type=submit]").click()
    expect(page.locator("dialog")).to_be_hidden()


def register_fleet(page):
    page.locator('a[href="/motoristas.html"]').click()
    page.locator("#create").click()
    page.locator("[name=name]").fill("Ana Lima")
    page.locator("[name=licenseExpiresOn]").fill((date.today() + timedelta(days=365)).isoformat())
    submit(page)
    expect(page.locator("#list")).to_contain_text("Ana Lima")

    page.locator('a[href="/patio.html#frota"]').click()
    page.locator("#createTruck").click()
    page.locator("[name=plate]").fill("abc1d23")
    page.locator("[name=model]").fill("Volvo FH")
    page.locator("[name=driverId]").select_option(index=1)
    page.locator("[name=status]").select_option("Loading")
    submit(page)
    vehicle = page.locator(".vehicle").filter(has_text="ABC1D23")
    expect(vehicle).to_contain_text("Ana Lima")

    page.locator("#createTruck").click()
    page.locator("[name=plate]").fill("abc-1d23")
    page.locator("[name=model]").fill("Outro modelo")
    page.locator("#content button[type=submit]").click()
    expect(page.locator("#error")).to_have_text("Placa já cadastrada.")
    page.locator("#close").click()
    page.locator("#search").fill("abc-1d23")
    expect(vehicle).to_have_count(1)
    return vehicle


def check_documents(page, vehicle):
    vehicle.locator(".vehicle-name").click()
    page.get_by_role("button", name="Editar cadastro").click()
    expect(page.locator("[name=plate]")).to_be_disabled()
    page.locator("#close").click()
    vehicle.locator(".vehicle-name").click()
    page.get_by_role("link", name="Cargas e documentos").click()
    expect(page.locator("#trip option:checked")).to_contain_text("Santos")
    for number in (1, 2):
        page.locator("[name=file]").set_input_files({
            "name": f"nota-{number}.pdf",
            "mimeType": "application/pdf",
            "buffer": f"Anexo de teste {number}".encode(),
        })
        page.get_by_role("button", name="Enviar NF-e").click()
        expect(page.locator("#nfeArea a")).to_have_count(number)
    page.locator('a[href="/patio.html"]').click()


def round_trip(page, vehicle):
    page.locator('a[href="/patio.html"]').click()
    expect(vehicle).to_contain_text("Carregando")
    vehicle.get_by_role("button", name="Planejar viagem").click()
    page.locator("[name=origin]").fill("Campinas")
    page.locator("[name=destination]").fill("Santos")
    submit(page)
    expect(vehicle).to_contain_text("Santos")
    check_documents(page, vehicle)
    vehicle.get_by_role("button", name="Iniciar viagem").click()
    submit(page)
    expect(vehicle).to_have_count(0)

    page.locator('a[href="/patio.html#transito"]').click()
    expect(vehicle).to_contain_text("Em trânsito")
    expect(vehicle).not_to_contain_text("Carregando")
    page.reload()
    expect(vehicle).to_contain_text("Santos")
    vehicle.get_by_role("button", name="Retorno", exact=True).click()
    submit(page)
    expect(vehicle).to_have_count(0)
    page.locator('a[href="/patio.html"]').click()
    expect(vehicle).to_contain_text("No pátio")
    expect(vehicle.get_by_role("button", name="Planejar viagem")).to_be_visible()

    page.locator('a[href="/dashboard.html"]').click()
    page.locator(".truck-item").filter(has_text="ABC1D23").click()
    expect(page.locator("#trip option:checked")).to_contain_text("Concluída")
    expect(page.locator("#nfeArea a")).to_have_count(2)
    expect(page.locator(".upload-row")).to_be_hidden()
    for text in ("Ana Lima", "Saída em", "Retorno em"):
        expect(page.locator("#dates")).to_contain_text(text)


def main():
    with sync_playwright() as playwright, test_server() as (url, code):
        browser = playwright.chromium.launch(channel=os.getenv("PLAYWRIGHT_CHANNEL"))
        page = browser.new_page(locale="pt-BR", timezone_id="America/Sao_Paulo")
        page.set_default_timeout(10000)
        errors = []
        page.on("pageerror", lambda error: errors.append(error.message))
        page.goto(url)
        page.locator("[name=code]").fill(code)
        page.locator("[name=username]").fill("admin")
        page.locator("[name=password]").fill("Ty1" + secrets.token_hex(16))
        page.locator("#login button").click()
        expect(page.locator("#logout")).to_be_visible()
        vehicle = register_fleet(page)
        round_trip(page, vehicle)
        browser.close()
        if errors:
            raise AssertionError(errors)
        print("Cadastro, conflito de placa, documentos, viagem, retorno e histórico validados.")


if __name__ == "__main__":
    main()
