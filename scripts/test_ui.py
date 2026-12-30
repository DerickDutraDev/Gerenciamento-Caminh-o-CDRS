"""Testa o fluxo de viagem em uma instância descartável do TruckYard."""

import csv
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
def test_server(backup=None):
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
        if backup:
            volume, name = backup
            compose("run", "--build", "--rm", "-T", "--no-deps", "-v", f"{volume}:/source:ro",
                    "web", "restore", f"/source/{name}")
        compose("up", "--build", "-d")
        url = "http://" + compose("port", "web", "8080")
        deadline = time.monotonic() + 60
        while True:
            try:
                with urlopen(url + "/health", timeout=3):
                    break
            except (URLError, ConnectionError, TimeoutError):
                if time.monotonic() >= deadline:
                    raise
                time.sleep(0.5)
        yield url, project, compose
    finally:
        compose("down", "-v", "--rmi", "local")


def submit(page):
    page.locator("#content button[type=submit]").click()
    expect(page.locator("dialog")).to_be_hidden()


def check_navigation(page):
    theme = page.locator("#account .theme-toggle")
    theme.click()
    expect(page.locator("html")).to_have_attribute("data-theme", "dark")
    page.reload()
    expect(theme).to_have_attribute("aria-pressed", "true")
    expect(page.locator("#yard-list")).to_be_visible()
    page.evaluate("document.fonts.ready")
    navigation = page.locator("#navigation")
    for width, height in [(1024, 600), (1366, 670), (1280, 720), (1920, 1080), (3840, 2160)]:
        page.set_viewport_size({"width": width, "height": height})
        expect(navigation).to_be_visible()
        assert page.evaluate("""() => {
            const sidebar = document.querySelector('#account');
            const links = document.querySelector('#navigation');
            const content = document.querySelector('main.workspace').getBoundingClientRect();
            return [sidebar, links].every(el =>
                el.scrollHeight <= el.clientHeight && el.scrollWidth <= el.clientWidth)
                && content.left === sidebar.getBoundingClientRect().right
                && content.right === document.documentElement.clientWidth
                && document.documentElement.scrollWidth <= innerWidth;
        }"""), f"Conteúdo ou menu fora da janela em {width}x{height}"
        expect(page.locator("#logout")).to_be_in_viewport(ratio=1)
        expect(navigation.locator("a").last).to_be_in_viewport(ratio=1)

    for width, height in [(1280, 540), (390, 844), (320, 640)]:
        page.set_viewport_size({"width": width, "height": height})
        menu = page.get_by_role("button", name="Abrir menu")
        menu.click()
        expect(navigation).to_be_visible()
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
        page.keyboard.press("Escape")
        expect(menu).to_be_focused()
        expect(navigation).to_be_hidden()
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    page.set_viewport_size({"width": 1280, "height": 800})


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
    page.locator("[name=capacityKg]").fill("100")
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
    page.get_by_role("button", name="Adicionar carga").click()
    page.locator("[name=description]").fill("Caixas")
    page.locator("[name=destination]").fill("Guarujá")
    page.locator("[name=weightKg]").fill("20")
    submit(page)
    vehicle.locator(".vehicle-name").click()
    page.get_by_role("link", name="Cargas e documentos").click()
    expect(page.locator("#trip option:checked")).to_contain_text("Santos")
    expect(page.locator("#cargos")).to_contain_text("Guarujá")
    page.locator("[name=cargoId]").select_option(index=1)
    xml = """<NFe xmlns="http://www.portalfiscal.inf.br/nfe">
    <infNFe Id="NFe35261212345678000123550010000001231123456780">
    <ide><mod>55</mod><serie>1</serie><nNF>123</nNF><cDV>0</cDV></ide>
    <dest><xNome>Loja de teste</xNome></dest></infNFe></NFe>"""
    page.locator("[name=file]").set_input_files({
        "name": "nota.xml", "mimeType": "application/xml", "buffer": xml.encode()
    })
    page.get_by_role("button", name="Enviar NF-e").click()
    expect(page.locator("#nfeArea")).to_contain_text("Loja de teste")
    expect(page.locator("#nfeArea")).to_contain_text("Carga #")
    for number in (1, 2):
        page.locator("[name=file]").set_input_files({
            "name": f"nota-{number}.pdf",
            "mimeType": "application/pdf",
            "buffer": f"Anexo de teste {number}".encode(),
        })
        page.get_by_role("button", name="Enviar NF-e").click()
        expect(page.locator("#nfeArea a")).to_have_count(number + 1)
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
    page.locator("#entry").click()
    page.locator('dialog input[type=search]').fill("abc-1d23")
    page.locator('dialog select[name=truck]').select_option(index=1)
    expect(page.locator('dialog select[name=truck] option:checked')).to_contain_text("ABC1D23")
    page.locator("#close").click()
    vehicle.get_by_role("button", name="Retorno", exact=True).click()
    submit(page)
    expect(vehicle).to_have_count(0)
    page.locator('a[href="/patio.html"]').click()
    expect(vehicle).to_contain_text("No pátio")
    expect(vehicle.get_by_role("button", name="Planejar viagem")).to_be_visible()

    page.locator('a[href="/dashboard.html"]').click()
    page.locator("#distribution .InYard").click()
    expect(page.locator("#scope")).to_have_value("InYard")
    page.locator(".truck-item").filter(has_text="ABC1D23").click()
    expect(page.locator("#trip option:checked")).to_contain_text("Concluída")
    expect(page.locator("#nfeArea a")).to_have_count(3)
    page.get_by_role("button", name="Registrar entrega").click()
    page.locator("#delivery #close").click()
    page.locator('nav a[href="/operacao.html"]').click()
    page.locator(".op-filter.delivery").click()
    expect(page.locator(".op-item.delivery")).to_contain_text("Guarujá")
    page.get_by_role("link", name="Registrar entrega").click()
    expect(page.locator("#delivery-summary")).to_contain_text("Caixas")
    page.locator("[name=outcome]").select_option("Partial")
    page.locator("[name=deliveredKg]").fill("15")
    page.locator("#delivery [name=reason]").fill("Cliente recebeu parte do pedido")
    expect(page.locator("#balance")).to_contain_text("5 kg")
    page.get_by_role("button", name="Confirmar entrega").click()
    expect(page.locator("#cargos")).to_contain_text("Parcial")
    expect(page.locator("#cargos")).to_contain_text("5 kg de retorno")
    expect(page.locator(".upload-row")).to_be_hidden()
    for text in ("Ana Lima", "Saída em", "Retorno em"):
        expect(page.locator("#dates")).to_contain_text(text)


def check_quick_search(page):
    page.locator("#search").focus()
    page.keyboard.press("Control+k")
    dialog = page.locator("#quick-search")
    field = dialog.get_by_role("searchbox")
    expect(field).to_be_focused()
    field.fill("ana lima")
    expect(dialog.get_by_role("link")).to_contain_text("Ana Lima")
    page.keyboard.press("Escape")
    expect(page.locator("#search")).to_be_focused()
    pending = []
    page.route("**/api/drivers", lambda route: pending.append(route), times=1)
    create = page.locator("#createTruck")
    create.click()
    plate = page.locator("#dialog [name=plate]")
    expect(plate).to_be_focused()
    plate.press_sequentially("XYZ")
    expect(page.locator("#dialog [type=submit]")).to_be_disabled()
    page.keyboard.press("Control+k")
    expect(dialog).to_have_count(0)
    pending.pop().continue_()
    expect(page.locator("#dialog [name=driverId]")).to_be_visible()
    expect(plate).to_have_value("XYZ")
    expect(plate).to_be_focused()
    page.keyboard.press("Escape")
    expect(page.locator("#dialog")).to_have_count(0)
    expect(create).to_be_focused()

    for width in (320, 390, 768):
        page.set_viewport_size({"width": width, "height": 844})
        page.get_by_role("button", name="Abrir busca global").click()
        field.fill("Santos")
        expect(dialog.get_by_role("link")).to_contain_text("Santos")
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
        assert dialog.evaluate("d => d.scrollWidth <= d.clientWidth")
        field.press("Enter")
        expect(page.locator(".op-item.trip")).to_contain_text("Santos")
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
        page.locator(".op-history").click()
        expect(page.locator(".op-timeline .document")).to_have_count(3)
        assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    page.set_viewport_size({"width": 1280, "height": 800})


def check_operations(page):
    page.locator('nav a[href="/operacao.html"]').click()
    expect(page.locator(".op-filter.delivery strong")).to_have_text("0")
    search = page.get_by_role("searchbox", name="Busca global")
    search.fill("Loja de teste")
    search.press("Enter")
    page.get_by_role("link", name="Ver documento").click()
    expect(page.locator("#nfeArea [data-target]")).to_have_text("nota.xml")
    page.get_by_role("link", name="Histórico do caminhão").click()
    expect(page.locator(".op-timeline .op-item").first).to_contain_text("Parcial")
    expect(page.locator(".op-timeline .document")).to_have_count(3)
    expect(page.locator(".op-timeline .exit")).to_contain_text("Santos")
    expect(page.locator(".op-timeline .entry")).to_contain_text("Ana Lima")
    search.fill("abc-1d23")
    search.press("Enter")
    page.get_by_role("link", name="Ver na frota").click()
    expect(page.locator("#search")).to_have_value("ABC1D23")
    expect(page.locator("#yard-list .vehicle")).to_have_count(1)


def check_report(page):
    page.locator('.report-link').click()
    expect(page.locator("#utilization")).to_have_text("20%")
    expect(page.locator("#outcomes .partial")).to_contain_text("100%")
    expect(page.locator("#outcomes .pending")).to_contain_text("0%")
    partial = page.locator("#outcomes .partial")
    partial.focus()
    page.keyboard.press("Enter")
    expect(partial).to_have_attribute("aria-pressed", "true")
    expect(page.locator("#historyCount")).to_contain_text("Parciais")
    expect(page.locator("#outcomes .pending")).to_be_disabled()
    page.locator("#vehicle").select_option(index=1)
    page.locator("#driver").select_option(index=1)
    row = page.locator("#dispatchHistory tbody tr")
    expect(row).to_have_count(1)
    expect(row).to_contain_text("Ana Lima")
    expect(row).to_contain_text("20 / 100 kg")
    with page.expect_download() as download:
        page.locator("#exportHistory").click()
    with download.value.path().open(encoding="utf-8-sig", newline="") as file:
        data = list(csv.DictReader(file, delimiter=";"))
    assert len(data) == 1 and data[0]["Placa"] == "ABC1D23"
    assert data[0]["Ocupação (%)"] == "20" and data[0]["Parciais"] == "1"
    page.get_by_role("button", name="Limpar filtros").click()
    expect(partial).to_have_attribute("aria-pressed", "false")
    expect(page.locator("#vehicle")).to_have_value("")
    expect(page.locator("#driver")).to_have_value("")
    row.get_by_role("link").click()
    expect(page.locator("#trip option:checked")).to_contain_text("Santos")
    expect(page.locator("#cargos")).to_contain_text("Parcial")
    page.locator('.report-link').click()
    page.locator("[name=start]").fill("2000-01-01")
    page.locator("[name=end]").fill("2000-01-01")
    page.get_by_role("button", name="Consultar").click()
    expect(page.locator("#dispatchHistory .empty")).to_be_visible()
    expect(page.locator("#utilization")).to_have_text("—")
    expect(page.locator("#exportHistory")).to_be_disabled()
    page.locator("[data-days='30']").click()
    expect(page.locator("#utilization")).to_have_text("20%")


def check_costs(page):
    page.get_by_role("link", name="Custos de viagem").click()
    page.locator(".cost-row a").click()
    page.get_by_role("button", name="Informar quilometragem").click()
    page.locator("[name=startKm]").fill("12000")
    page.locator("[name=endKm]").fill("12200")
    expect(page.locator("dialog [role=status]")).to_contain_text("200 km")
    submit(page)
    for kind, receipt, amount in (("Fuel", "Posto 001", "180.15"), ("Toll", "Via 002", "10.25"),
                                  ("Maintenance", "Oficina 003", "9.60")):
        page.get_by_role("button", name="Nova despesa").click()
        page.locator("[name=category]").select_option(kind)
        page.locator("[name=receipt]").fill(receipt)
        page.locator("[name=amount]").fill(amount)
        if kind == "Fuel":
            page.locator("[name=liters]").fill("40")
        else:
            expect(page.locator("[name=liters]")).to_have_count(0)
        submit(page)
        expect(page.locator(".cost-list")).to_contain_text(receipt.upper())
    expect(page.locator(".cost-metrics strong")).to_have_text(["R$ 200,00", "R$ 1,00", "5 km/L", "R$ 200,00"])
    page.get_by_role("button", name="Nova despesa").click()
    page.locator("[name=category]").select_option("Toll")
    page.locator("[name=receipt]").fill("via  002")
    page.locator("[name=amount]").fill("10.25")
    page.locator("dialog [type=submit]").click()
    expect(page.locator("#error")).to_contain_text("Comprovante já lançado")
    page.locator("#close").click()
    page.get_by_role("link", name="Custos por período").click()
    for group in ("Veículos", "Rotas"):
        page.get_by_role("button", name=group, exact=True).click()
        expect(page.locator(".cost-row").last).to_contain_text("5 km/L")
    with page.expect_download() as download:
        page.get_by_role("button", name="Exportar período em CSV").click()
    with download.value.path().open(encoding="utf-8-sig", newline="") as file:
        rows = list(csv.DictReader(file, delimiter=";"))
    assert len(rows) == 1 and rows[0]["Destino"] == "Santos" and rows[0]["Total (R$)"] == "200"
    page.set_viewport_size({"width": 360, "height": 820})
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    page.set_viewport_size({"width": 1280, "height": 800})


def check_finance(page):
    page.locator('nav a[href="/financeiro.html"]').click()
    expect(page.locator(".finance-table .finance-row:not(.finance-head)")).to_have_count(12)
    page.get_by_role("button", name="Sem frete", exact=True).click()
    page.locator(".trip-line a").click()
    page.get_by_role("button", name="Registrar frete").click()
    page.locator("[name=customer]").fill("Mercado Central")
    page.locator("[name=dueDate]").fill(str(date.today() + timedelta(days=3)))
    page.locator("[name=amount]").fill("150")
    submit(page)
    expect(page.locator(".billing")).to_contain_text("Prejuízo")
    for reference, amount in (("PIX 01", "50"), ("PIX 02", "100")):
        page.get_by_role("button", name="Registrar recebimento").click()
        page.locator("[name=reference]").fill(reference)
        page.locator("[name=amount]").fill(amount)
        submit(page)
        expect(page.locator(".billing")).to_contain_text(reference)
        if reference == "PIX 01":
            page.locator('nav a[href="/financeiro.html"]').click()
            page.get_by_role("link", name="1 viagem com prejuízo").click()
            expect(page.locator(".trip-line")).to_contain_text("-R$ 50,00")
            page.get_by_role("link", name="Contas a receber").click()
            expect(page.locator(".receivables .trip-line")).to_contain_text("R$ 100,00")
            with page.expect_download() as download:
                page.get_by_role("button", name="Exportar em CSV").click()
            with download.value.path().open(encoding="utf-8-sig", newline="") as file:
                rows = list(csv.DictReader(file, delimiter=";"))
            assert len(rows) == 1 and rows[0]["Cliente"] == "Mercado Central" and rows[0]["Em aberto (R$)"] == "100"
            page.set_viewport_size({"width": 360, "height": 820})
            assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
            page.locator(".trip-line a").click()
            expect(page.locator(".billing")).to_contain_text("Parcial")
            assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
            page.set_viewport_size({"width": 1280, "height": 800})
    expect(page.locator(".billing")).to_contain_text("Quitado")
    expect(page.get_by_role("button", name="Registrar recebimento")).to_have_count(0)
    page.get_by_role("button", name="Estornar OFICINA 003").click()
    page.locator("[name=reason]").fill("Lançamento incorreto")
    submit(page)
    expect(page.locator(".reversed")).to_contain_text("Lançamento incorreto")
    expect(page.locator(".billing")).to_contain_text("-R$ 40,40")
    page.get_by_role("link", name="← Financeiro").click()
    expect(page.locator(".receivables")).to_contain_text("Nenhuma conta em aberto")
    page.get_by_role("link", name="← Financeiro").click()
    for group in ("Veículos", "Rotas"):
        page.get_by_role("button", name=group, exact=True).click()
        expect(page.locator(".finance-table")).to_contain_text("-R$ 40,40")


def check_maintenance(page):
    page.locator('a[href="/manutencao.html"]').click()
    truck = page.locator("#list .line").filter(has_text="ABC1D23")
    truck.get_by_role("button", name="Iniciar").click()
    page.locator("[name=description]").fill("Revisão dos freios")
    page.locator("[name=odometerKm]").fill("13000")
    submit(page)
    expect(truck).to_contain_text("Em manutenção")
    truck.get_by_role("button", name="Concluir").click()
    page.locator("[name=nextServiceKm]").fill("20000")
    submit(page)
    expect(truck).to_contain_text("Em dia")
    truck.get_by_role("button", name="Histórico").click()
    expect(page.locator(".work")).to_contain_text("Revisão dos freios")
    expect(page.locator(".work")).to_contain_text("Concluída")
    page.locator("#close").click()


def check_insights(page):
    page.locator('nav a[href="/analises.html"]').click()
    expect(page.locator(".analysis-row")).to_contain_text("Santos")
    expect(page.locator(".analysis-row")).to_contain_text("Histórico insuficiente")
    page.locator(".analysis-cards button").filter(has_text="Caminhões").click()
    expect(page.locator(".analysis-row")).to_contain_text("-R$ 40,40")
    page.locator(".analysis-cards button").filter(has_text="Motoristas").click()
    expect(page.locator(".analysis-row")).to_contain_text("Ana Lima")
    expect(page.locator(".analysis-row")).to_contain_text("200 km")
    page.locator(".analysis-cards button").filter(has_text="Desvios").click()
    expect(page.locator(".analysis-list")).to_contain_text("Nenhum desvio")
    page.locator("[name=routeTrip]").select_option(index=1)
    page.locator("[name=weightKg]").fill("100.01")
    page.get_by_role("button", name="Buscar caminhões").click()
    expect(page.locator(".candidates")).to_contain_text("Nenhum caminhão atende")
    page.locator("[name=weightKg]").fill("100")
    expect(page.locator(".candidates")).to_have_count(0)
    page.get_by_role("button", name="Buscar caminhões").click()
    expect(page.locator(".candidate")).to_contain_text("ABC1D23")
    expect(page.locator(".candidate")).to_contain_text("1 viagem na rota")
    with page.expect_response(lambda response: "/api/insights/suggestions?" in response.url):
        page.get_by_role("button", name="Buscar caminhões").click()
    expect(page.locator(".candidate")).to_contain_text("ABC1D23")
    page.set_viewport_size({"width": 360, "height": 820})
    assert page.evaluate("document.documentElement.scrollWidth <= innerWidth")
    page.get_by_role("link", name="Conferir no pátio").click()
    expect(page.locator("#yard-list")).to_contain_text("ABC1D23")
    page.set_viewport_size({"width": 1280, "height": 800})


def redeem(page, username, code, password):
    page.get_by_role("button", name="Esqueci minha senha").click()
    page.locator("dialog [name=username]").fill(username)
    page.locator("dialog [name=code]").fill(code)
    page.locator("dialog [name=newPassword]").fill(password)
    page.locator("dialog [name=confirm]").fill(password)
    submit(page)
    expect(page.locator(".recovery-message")).to_contain_text("Senha atualizada")


def check_devices(page, browser, url, password):
    other = browser.new_page(locale="pt-BR")
    other.goto(url)
    other.locator("[name=username]").fill("admin")
    other.locator("[name=password]").fill(password)
    other.locator("#login button").click()
    expect(other.locator("#logout")).to_be_visible()
    page.locator("#changePassword").click()
    expect(page.locator(".device-row")).to_have_count(2)
    page.get_by_role("button", name="Encerrar sessão").click()
    expect(page.locator(".device-row")).to_have_count(1)
    assert other.request.get(url + "/api/dashboard").status == 401
    other.close()
    page.locator("#close").click()


def check_roles(page, admin_password):
    page.locator('a[href="/admin.html"]').click()
    expect(page.locator("#performance")).to_contain_text("Tempo médio")
    expect(page.locator(".system-health")).to_contain_text("Disponível")
    page.locator("#settings [name=name]").fill("CD Campinas")
    page.locator("#settings button").click()
    expect(page.locator(".site")).to_contain_text("CD Campinas")
    password = "Tx1" + secrets.token_hex(16)
    page.locator("#create [name=username]").fill("consulta")
    page.locator("#create [name=password]").fill(password)
    page.locator("#create [name=role]").select_option("Gestor")
    page.locator("#create button").click()
    expect(page.locator("#users")).to_contain_text("consulta")
    page.get_by_role("button", name="Recuperar acesso").click()
    page.locator("dialog [name=currentPassword]").fill(admin_password)
    page.get_by_role("button", name="Gerar código").click()
    code = page.locator("[name=issuedCode]").input_value()
    page.get_by_role("button", name="Concluir", exact=True).click()
    password = "Tx1" + secrets.token_hex(16)

    page.locator('nav a[href="/auditoria.html"]').click()
    page.locator("[name=plate]").fill("abc-1d23")
    with page.expect_response(lambda response: "audit?plate=abc-1d23" in response.url):
        page.locator("#filters button").click()
    entry = page.locator("#events details").filter(has_text="Viagem concluída").first
    entry.locator("summary").click()
    expect(entry.locator(".changes")).to_contain_text("Retorno")
    page.locator("#logout").click()
    redeem(page, "consulta", code, password)
    page.locator("[name=username]").fill("consulta")
    page.locator("[name=password]").fill(password)
    page.locator("#login button").click()
    expect(page.locator("h1")).to_have_text("Painel da operação")
    expect(page.locator('nav a[href="/admin.html"], nav a[href="/patio.html"]')).to_have_count(0)
    page.locator("#distribution .InYard").click()
    expect(page.locator("#scope")).to_have_value("InYard")
    page.locator(".truck-item").filter(has_text="ABC1D23").click()
    expect(page.locator("#cargos")).to_contain_text("Parcial")
    expect(page.locator(".upload-row")).to_have_count(0)
    page.locator('a[href="/motoristas.html"]').click()
    expect(page.locator("#list")).to_contain_text("Ana Lima")
    expect(page.locator("#create, #list button")).to_have_count(0)
    page.keyboard.press("Control+k")
    page.locator("#quick-search input").fill("Ana Lima")
    result = page.locator("#quick-search a")
    expect(result).to_contain_text("Consultar motorista")
    result.click()
    expect(page.locator("#list")).to_contain_text("Ana Lima")
    expect(page.locator("dialog, #create, #list button")).to_have_count(0)
    page.locator('nav a[href="/custos.html"]').click()
    page.locator(".cost-row a").click()
    expect(page.locator(".cost-entry")).to_have_count(3)
    expect(page.locator(".expense-value button, .billing button")).to_have_count(0)
    expect(page.get_by_role("button", name="Nova despesa")).to_have_count(0)
    expect(page.locator(".payment-line")).to_have_count(2)
    page.locator('nav a[href="/analises.html"]').click()
    page.locator("[name=weightKg]").fill("50")
    page.get_by_role("button", name="Buscar caminhões").click()
    expect(page.locator(".candidate")).to_contain_text("ABC1D23")
    expect(page.locator(".candidate a")).to_have_count(0)


def check_invoice_import(page, url, truck_id):
    page.goto(url + "/patio.html")
    page.get_by_role("button", name="Importar NF-e").click()
    xml = b"""<NFe xmlns="http://www.portalfiscal.inf.br/nfe">
      <infNFe Id="NFe35261212345678000123550010000001241123456788">
        <ide><mod>55</mod><serie>1</serie><nNF>124</nNF><cDV>8</cDV></ide>
        <emit><enderEmit><xMun>Campinas</xMun><UF>SP</UF></enderEmit></emit>
        <entrega><xMun>Itu</xMun><UF>SP</UF></entrega>
        <det><prod><xProd>Bobinas</xProd></prod></det>
        <transp><veicTransp><placa>ABC1D23</placa></veicTransp><vol><pesoL>9</pesoL></vol></transp>
      </infNFe></NFe>"""
    page.locator("dialog input[type=file]").set_input_files(
        {"name": "carga.xml", "mimeType": "application/xml", "buffer": xml})
    review = page.locator("#invoice-review")
    expect(review.locator("[name=origin]")).to_have_value("Campinas/SP")
    expect(review.locator("[name=destination]")).to_have_value("Itu/SP")
    expect(review.locator("[name=description0]")).to_have_value("Bobinas")
    expect(review.locator("select")).to_have_value(str(truck_id))
    weight = review.locator("input[type=number]")
    expect(weight).to_be_empty()
    expect(review.locator("button[type=submit]")).to_be_disabled()
    page.set_viewport_size({"width": 360, "height": 720})
    assert review.evaluate("el => el.scrollWidth <= el.clientWidth")
    weight.fill("101")
    expect(review.locator("button[type=submit]")).to_be_disabled()
    weight.fill("10")
    review.locator("summary").click()
    review.get_by_label("Percurso (km)").fill("100")
    review.get_by_label("Custo (R$/km)").fill("2,50")
    review.get_by_label("Frete total (R$)").fill("500")
    review.get_by_role("button", name="Simular rota", exact=True).click()
    expect(review.locator(".dispatch-result")).to_contain_text("10% ocupado")
    expect(review.locator(".dispatch-result")).to_contain_text("50%")
    expect(review.locator(".dispatch-stops")).to_contain_text("Itu/SP")
    expect(review.locator(".dispatch-stops")).to_contain_text("NF-e 124")
    assert review.evaluate("el => el.scrollWidth <= el.clientWidth")
    weight.fill("12")
    expect(review.locator(".dispatch-result")).to_have_count(0)
    weight.fill("10")
    submit(page)
    notes = page.request.get(url + f"/api/nfe/truck/{truck_id}").json()
    imported = next(item for item in notes if item["fileName"] == "carga.xml")
    assert imported["tripId"] and imported["cargoId"] and imported["netKg"] == 9
    assert page.request.get(url + imported["downloadUrl"]).body() == xml
    page.reload()
    page.locator(".vehicle-name").filter(has_text="ABC1D23").click()
    page.get_by_role("button", name="Simular rota e custos").click()
    page.get_by_role("button", name="Simular rota", exact=True).click()
    expect(page.locator(".dispatch-result")).to_contain_text("10% ocupado")
    expect(page.locator(".dispatch-result")).to_contain_text("Histórico insuficiente")


def check_restore(browser, project, compose, password):
    archive = compose("exec", "-T", "web", "dotnet", "TruckYard.dll", "backup")
    name = archive.splitlines()[-1].split("/")[-1]
    assert name.startswith("manual-")
    result = compose("exec", "-T", "web", "dotnet", "TruckYard.dll", "verify", "/app/backups/" + name)
    assert "Backup verificado" in result
    with test_server((project + "_snapshots", name)) as (url, _, restored):
        page = browser.new_page(locale="pt-BR")
        page.goto(url)
        page.locator("[name=username]").fill("admin")
        page.locator("[name=password]").fill(password)
        page.locator("#login button").click()
        expect(page.locator("#yard-list")).to_contain_text("ABC1D23")
        page.locator("#logout").click()
        expect(page.locator("#login")).to_be_visible()
        code = restored("exec", "-T", "web", "dotnet", "TruckYard.dll", "recovery", "admin")
        password = "Ty1" + secrets.token_hex(16)
        redeem(page, "admin", code, password)
        page.locator("[name=username]").fill("admin")
        page.locator("[name=password]").fill(password)
        page.locator("#login button").click()
        expect(page.locator("#yard-list")).to_contain_text("ABC1D23")
        page.locator("#changePassword").click()
        page.get_by_role("button", name="Alterar senha").click()
        page.locator("dialog [name=currentPassword]").fill(password)
        new_password = "Ty1" + secrets.token_hex(16)
        page.locator("dialog [name=newPassword]").fill(new_password)
        page.locator("dialog [name=confirm]").fill(new_password)
        submit(page)
        logs = restored("logs", "--no-color", "--no-log-prefix", "web")
        assert code not in logs and password not in logs and new_password not in logs
        truck = page.request.get(url + "/api/trucks/page").json()["items"][0]
        documents = page.request.get(url + f"/api/nfe/truck/{truck['id']}").json()
        assert len(documents) == 3
        trip = page.request.get(url + f"/api/trucks/{truck['id']}/trips").json()[0]
        ledger = page.request.get(url + f"/api/costs/{trip['id']}").json()
        assert len(ledger["expenses"]) == 3 and ledger["totals"]["total"] == 190.40
        assert ledger["balance"]["profit"] == -40.40 and ledger["balance"]["outstanding"] == 0
        assert len(ledger["payments"]) == 2
        assert ledger["totals"]["distanceKm"] == 200
        note = next(item for item in documents if item["fileName"] == "nota-2.pdf")
        assert page.request.get(url + note["downloadUrl"]).body() == b"Anexo de teste 2"
        assert "daily-" in restored("exec", "-T", "web", "ls", "/app/backups")
        check_invoice_import(page, url, truck["id"])
        restored("exec", "-T", "web", "dotnet", "TruckYard.dll", "healthcheck")
        page.close()


def main():
    with sync_playwright() as playwright, test_server() as (url, project, compose):
        code = compose("exec", "-T", "web", "cat", "/app/data/first-access.txt")
        password = "Ty1" + secrets.token_hex(16)
        browser = playwright.chromium.launch(channel=os.getenv("PLAYWRIGHT_CHANNEL"))
        page = browser.new_page(locale="pt-BR", timezone_id="America/Sao_Paulo")
        page.set_default_timeout(10000)
        errors = []
        page.on("pageerror", lambda error: errors.append(error.message))
        page.emulate_media(color_scheme="light")
        page.goto(url)
        page.locator("[name=code]").fill(code)
        page.locator("[name=username]").fill("admin")
        page.locator("[name=password]").fill(password)
        page.locator("#login button").click()
        expect(page.locator("#logout")).to_be_visible()
        check_navigation(page)
        start = page.evaluate("performance.timeOrigin")
        observer = browser.new_page(locale="pt-BR")
        observer.context.add_cookies(page.context.cookies())
        with observer.expect_websocket() as live:
            observer.goto(url + "/patio.html")
        assert "/live" in live.value.url
        expect(observer.locator("#yard-list .empty")).to_be_visible()
        vehicle = register_fleet(page)
        expect(observer.locator("#yard-list")).to_contain_text("ABC1D23", timeout=8000)
        observer.close()
        assert page.evaluate("performance.timeOrigin") == start
        round_trip(page, vehicle)
        check_report(page)
        check_costs(page)
        check_finance(page)
        check_operations(page)
        check_quick_search(page)
        check_maintenance(page)
        check_insights(page)
        check_devices(page, browser, url, password)
        check_roles(page, password)
        check_restore(browser, project, compose, password)
        browser.close()
        if errors:
            raise AssertionError(errors)
        print("Frota, viagem, entregas, custos, fretes, recebimentos, estornos, análises, relatórios, manutenção, auditoria, sessões, recuperação, perfis e restauração validados.")


if __name__ == "__main__":
    main()
