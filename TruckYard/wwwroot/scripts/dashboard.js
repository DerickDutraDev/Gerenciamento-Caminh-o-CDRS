import { renderLoads } from './deliveries.js';

const { role } = await sessionReady;
const readOnly = role === 'Gestor';
const $id = id => document.getElementById(id);
let fleet = [];
const params = new URLSearchParams(location.search);
let selectedId = Number(params.get('truck'));
let requestedTrip = params.get('trip');
let selectionVersion = 0;
let revision = 0;

function renderOverview() {
    const counts = {};
    for (const truck of fleet) counts[truck.status] = (counts[truck.status] || 0) + 1;
    renderMetrics($id('stats'), [
        ['grid', 'Frota total', fleet.length],
        ['truck', 'Total no pátio', fleet.filter(t => t.isInYard).length],
        ['route', 'Em trânsito', counts.InTransit || 0],
        ['wrench', 'Manutenção', counts.Maintenance || 0]
    ]);

    const late = fleet.filter(t => overdue(t.trip))
        .sort((a, b) => asDate(a.trip.expectedReturnAt) - asDate(b.trip.expectedReturnAt));
    $id('delays').hidden = !late.length;
    $id('alerts').replaceChildren(...late.map(truck => {
        const item = document.createElement('button');
        item.className = 'plain';
        item.textContent = truck.plate + ' · ' + truck.trip.destination + ' · ' + elapsed(truck.trip.expectedReturnAt)
            + ' de atraso · ' + forecastLabel(truck.trip);
        item.onclick = () => {
            $id('scope').value = 'all';
            $id('search').value = truck.plate;
            renderFleet();
            selectTruck(truck);
            $id('history').scrollIntoView();
        };
        return item;
    }));

    const warnings = $id('fleet-alerts');
    warnings.replaceChildren();
    for (const truck of fleet) {
        const messages = fleetWarnings(truck);
        if (!messages.length) continue;
        const link = document.createElement('a');
        link.href = truck.serviceState === 'Due' || truck.serviceState === 'Soon'
            ? '/manutencao.html?id=' + truck.id
            : '/motoristas.html' + (truck.driverId ? '?id=' + truck.driverId : '');
        link.textContent = truck.plate + ' · ' + messages.join(' · ');
        warnings.append(link);
    }
    $id('notices').hidden = !warnings.childElementCount;

    const distribution = $id('distribution');
    distribution.replaceChildren();
    for (const [status, label] of Object.entries(statusLabels)) {
        const count = counts[status] || 0;
        const bar = document.createElement('div');
        bar.className = 'bar';
        bar.innerHTML = '<span></span><div class="track"><i></i></div><b></b>';
        bar.firstChild.textContent = status === 'InYard' ? 'No pátio · livre' : label;
        bar.lastChild.textContent = count;
        const fill = bar.querySelector('i');
        fill.className = status;
        fill.style.width = count / (fleet.length || 1) * 100 + '%';
        distribution.append(bar);
    }
}

function renderFleet() {
    const query = $id('search').value.trim().toUpperCase();
    const scope = $id('scope').value;
    const visible = fleet.filter(truck => {
        if (scope === 'yard' && !truck.isInYard) return false;
        if (scope === 'transit' && truck.status !== 'InTransit') return false;
        return matchesPlate(truck.plate, query);
    });
    const list = $id('truckList');
    list.replaceChildren();
    if (!visible.length) list.textContent = 'Nenhum caminhão encontrado neste filtro.';
    if (!visible.some(truck => truck.id === selectedId)) {
        selectedId = null;
        selectionVersion++;
        $id('truckDetails').textContent = 'Selecione uma placa para consultar as viagens.';
    }
    for (const truck of visible) {
        const button = document.createElement('button');
        button.className = 'truck-item';
        button.dataset.id = truck.id;
        button.setAttribute('aria-pressed', truck.id === selectedId);
        button.innerHTML = '<div><span class="plate"></span><small></small></div>';
        button.querySelector('.plate').textContent = truck.plate;
        button.querySelector('small').textContent = truck.driverName;
        button.append(statusBadge(truck.status));
        button.onclick = () => selectTruck(truck);
        list.append(button);
    }
}

function renderMovements(movements) {
    const container = $id('movements');
    container.replaceChildren();
    if (!movements.length) container.textContent = 'Nenhuma movimentação registrada.';
    for (const movement of movements) {
        const row = document.createElement('div');
        row.className = 'movement';
        row.innerHTML = '<i></i><span></span><strong></strong><small></small>';
        const entry = movement.type === 'Entry';
        row.firstChild.className = entry ? 'icon enter InYard' : 'icon exit InTransit';
        row.querySelector('span').textContent = entry ? 'Entrada' : 'Saída';
        row.querySelector('strong').textContent = movement.plate;
        row.lastChild.textContent = localTime(movement.timestamp);
        container.append(row);
    }
}

function renderDocuments(allCargos, trips, files) {
    const selected = Number($id('trip').value) || null;
    const trip = trips.find(item => item.id === selected);
    const dates = [];
    if (trip?.driverAtDeparture) dates.push('Motorista na saída · ' + trip.driverAtDeparture);
    if (trip?.departedAt) dates.push('Saída em ' + localTime(trip.departedAt));
    if (trip?.expectedReturnAt) dates.push(forecastLabel(trip));
    if (trip?.cancelledAt) dates.push('Cancelamento em ' + localTime(trip.cancelledAt));
    if (trip?.completedAt) dates.push('Retorno em ' + localTime(trip.completedAt));
    $id('dates').textContent = dates.join(' · ');
    const cargos = allCargos.filter(cargo => cargo.tripId === selected);
    renderLoads(cargos, trip, readOnly, async () => {
        const truck = fleet.find(t => t.id === selectedId);
        if (truck) await selectTruck(truck, String(selected));
    });
    const documents = files.filter(file => file.tripId === selected);
    $id('nfeArea').replaceChildren();
    if (!documents.length) $id('nfeArea').textContent = 'Nenhum documento enviado.';
    for (const file of documents) {
        const link = document.createElement('a');
        link.href = file.downloadUrl;
        link.textContent = file.fileName;
        $id('nfeArea').append(link);
        const info = [file.cargoId && 'Carga #' + file.cargoId, file.recipient,
            file.accessKey && 'Chave ' + file.accessKey].filter(Boolean);
        if (info.length) {
            const details = document.createElement('small');
            details.textContent = info.join(' · ');
            $id('nfeArea').append(details);
        }
    }
    const form = $id('truckDetails').querySelector('form');
    form.hidden = readOnly || selected !== (trips.find(item => !item.completedAt && !item.cancelledAt)?.id ?? null);
    form.reset();
    delete form.dataset.operation;
}

async function selectTruck(truck, preferredTrip, silent = false) {
    selectedId = truck.id;
    for (const item of $id('truckList').children) {
        item.setAttribute('aria-pressed', item.dataset.id === String(selectedId));
    }
    const version = ++selectionVersion;
    const panel = $id('truckDetails');
    if (!silent) panel.textContent = 'Carregando viagens…';
    try {
        const [cargos, trips, files] = await Promise.all([
            readJson('/api/cargo/truck/' + selectedId),
            readJson('/api/trucks/' + selectedId + '/trips'),
            readJson('/api/nfe/truck/' + selectedId)
        ]);
        if (version !== selectionVersion || (silent && editing(panel))) return;
        panel.replaceChildren($id('tripDetails').content.cloneNode(true));
        panel.querySelector('.plate').textContent = truck.plate;
        panel.querySelector('.meta').textContent = [truck.driverName, truck.model, statusLabels[truck.status]].join(' · ');
        if (timing(truck)) panel.querySelector('.meta').textContent += ' · ' + timing(truck);
        const picker = $id('trip');
        for (const trip of trips) {
            const state = trip.cancelledAt ? 'Cancelada' : trip.completedAt ? 'Concluída' : trip.departedAt ? 'Em trânsito' : 'Planejada';
            const route = trip.origin + ' → ' + trip.destination;
            picker.add(new Option(route + ' · ' + state + ' #' + trip.id, trip.id));
        }
        picker.add(new Option('Sem viagem vinculada', ''));
        if (preferredTrip !== undefined && [...picker.options].some(option => option.value === preferredTrip))
            picker.value = preferredTrip;
        picker.onchange = () => renderDocuments(cargos, trips, files);
        renderDocuments(cargos, trips, files);
        const upload = panel.querySelector('form');
        upload.onchange = () => {
            upload.dataset.operation = crypto.randomUUID();
        };
        upload.onsubmit = async event => {
            event.preventDefault();
            const form = event.currentTarget;
            const button = form.querySelector('button');
            if (button.disabled) return;
            const data = new FormData(form);
            if (!data.get('cargoId')) data.delete('cargoId');
            form.dataset.operation ||= crypto.randomUUID();
            const url = '/api/nfe/upload/' + truck.id + '?expectedTripId=' + (picker.value || '0') + '&operationId=' + form.dataset.operation;
            button.disabled = true;
            button.textContent = 'Enviando…';
            try {
                await yardRequest(url, {method: 'POST', body: data});
                showToast('NF-e enviada com sucesso');
                if (version === selectionVersion) await selectTruck(truck, picker.value);
            } catch (error) {
                showToast(error.message, 'error');
            } finally {
                button.disabled = false;
                button.textContent = 'Enviar NF-e';
            }
        };
    } catch (error) {
        if (version !== selectionVersion) return;
        if (silent) showToast(error.message, 'error');
        else panel.textContent = error.message;
    }
}

function editing(panel) {
    const form = panel.querySelector('.upload-row');
    return form?.elements.file.files.length || form?.elements.accessKey.value || form?.elements.cargoId.value ||
        panel.contains(document.activeElement) || $id('delivery').open;
}

async function refresh() {
    const request = ++revision;
    try {
        const [trucks, movements] = await Promise.all([
            readJson('/api/trucks/overview'), readJson('/api/movements?limit=10')
        ]);
        if (request !== revision) return;
        fleet = trucks;
        renderOverview();
        renderFleet();
        renderMovements(movements);
        markUpdated($id('refreshBtn'));
        const selected = fleet.find(truck => truck.id === selectedId);
        const panel = $id('truckDetails');
        if (selected && !editing(panel)) {
            await selectTruck(selected, $id('trip')?.value ?? requestedTrip ?? undefined, true);
            requestedTrip = null;
        }
    } catch (error) {
        showToast(error.message, 'error');
    }
}

$id('scope').onchange = renderFleet;
$id('search').oninput = renderFleet;
$id('refreshBtn').onclick = refresh;
observeYard(refresh);
await refresh();
if (selectedId) $id('history').scrollIntoView();
