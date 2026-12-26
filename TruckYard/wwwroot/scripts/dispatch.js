import { downloadCsv } from './csv.js';

const get = id => document.getElementById(id);
const number = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 2 });
const percent = value => value == null ? '—' : number.format(value) + '%';
const pageSize = 10;

function showSummary({ measuredExits, occupancyPercent, loadedKg, capacityKg, departures, deliveries }) {
    get('utilization').textContent = percent(occupancyPercent);
    get('occupancy').querySelector('.bar span').style.width = (occupancyPercent ?? 0) + '%';
    get('weights').textContent = measuredExits
        ? number.format(loadedKg) + ' kg de ' + number.format(capacityKg) + ' kg disponíveis'
        : 'Sem medição de capacidade';
    get('coverage').textContent = 'Saídas com medição · ' + measuredExits + ' de ' + departures.length;
    get('totalCargo').textContent = deliveries.total
        ? 'Cargas das viagens iniciadas no período · ' + deliveries.total
        : 'Nenhuma carga vinculada a saídas no período.';
    const bar = get('distribution');
    const legend = get('outcomes');
    bar.replaceChildren();
    legend.replaceChildren();
    for (const [key, label] of Object.entries({
        delivered: 'Completas', partial: 'Parciais', refused: 'Recusas', returned: 'Devoluções', pending: 'Pendentes'
    })) {
        const count = deliveries[key];
        const segment = document.createElement('span');
        segment.className = key;
        segment.style.flexGrow = count;
        bar.append(segment);
        const item = document.createElement('div');
        item.className = key;
        const title = document.createElement('small');
        title.textContent = label;
        const value = document.createElement('b');
        value.textContent = percent(deliveries[key + 'Percent']);
        item.append(title, value, document.createTextNode(' · ' + count));
        legend.append(item);
    }
}

function fillFilter(select, rows, property, all, label) {
    const options = new Map();
    for (const row of rows) {
        const key = row[property] ?? 'unknown';
        if (!options.has(key)) options.set(key, label(row));
    }
    select.replaceChildren(new Option(all, ''));
    const sorted = [...options].sort((a, b) => a[1].localeCompare(b[1], 'pt-BR'));
    for (const [key, text] of sorted) select.add(new Option(text, key));
    select.disabled = !options.size;
}

function cell(row, text, detail) {
    const td = row.insertCell();
    td.textContent = text;
    if (detail) {
        const small = document.createElement('small');
        small.textContent = detail;
        td.append(small);
    }
    return td;
}

function showRow(body, item) {
    const row = body.insertRow();
    const { tripId, deliveries, completedAt, expectedReturnAt } = item;
    cell(row, item.plate, item.driverName || 'Motorista não registrado');
    cell(row, localTime(item.departedAt));
    if (tripId) {
        const link = document.createElement('a');
        link.href = '/dashboard.html?truck=' + item.truckId + '&trip=' + tripId;
        link.textContent = item.origin + ' → ' + item.destination + ' #' + tripId;
        row.insertCell().append(link);
    } else cell(row, 'Sem viagem vinculada');
    cell(row, percent(item.occupancyPercent), item.occupancyPercent == null ? null :
        number.format(item.loadedKg) + ' / ' + number.format(item.capacityKg) + ' kg');
    const exceptions = [
        ['Pendentes', deliveries.pending], ['Parciais', deliveries.partial],
        ['Recusas', deliveries.refused], ['Devoluções', deliveries.returned]
    ].filter(([, count]) => count).map(([label, count]) => label + ' ' + count);
    cell(row, deliveries.total ? deliveries.delivered + ' de ' + deliveries.total : '—', exceptions.join(' · '));
    if (!tripId) cell(row, '—');
    else {
        const late = completedAt ? expectedReturnAt && asDate(completedAt) > asDate(expectedReturnAt) : overdue(item);
        const state = completedAt ? localTime(completedAt) : late ? 'Em atraso' : 'Em trânsito';
        const detail = completedAt ? (late ? 'Com atraso' : null)
            : expectedReturnAt ? 'Previsto · ' + localTime(expectedReturnAt) : 'Sem previsão';
        const result = cell(row, state, detail);
        if (late) result.className = 'danger';
    }
    const headers = body.closest('table').tHead.rows[0].cells;
    for (const td of row.cells) td.dataset.label = headers[td.cellIndex].textContent;
}

function exportHistory(rows, first, last) {
    const header = ['Veículo', 'Placa', 'Código do motorista', 'Motorista', 'Saída', 'Viagem', 'Origem',
        'Destino', 'Previsão', 'Retorno', 'Carga (kg)', 'Capacidade (kg)', 'Ocupação (%)',
        'Completas', 'Parciais', 'Recusas', 'Devoluções', 'Pendentes'];
    const data = rows.map(d => [
        d.truckId, d.plate, d.driverId, d.driverName, localTime(d.departedAt), d.tripId, d.origin,
        d.destination, d.expectedReturnAt && localTime(d.expectedReturnAt), d.completedAt && localTime(d.completedAt),
        d.loadedKg, d.capacityKg, d.occupancyPercent, d.deliveries.delivered, d.deliveries.partial,
        d.deliveries.refused, d.deliveries.returned, d.deliveries.pending
    ]);
    downloadCsv('saidas-' + first + '-a-' + last, header, data);
}

export function renderDispatch(dispatch, first, last) {
    showSummary(dispatch);
    const { departures } = dispatch;
    const vehicle = get('vehicle');
    const driver = get('driver');
    fillFilter(vehicle, departures, 'truckId', 'Todos os veículos', d => d.plate + ' #' + d.truckId);
    fillFilter(driver, departures, 'driverId', 'Todos os motoristas',
        d => d.driverId ? d.driverName + ' #' + d.driverId : 'Sem identificação');
    let rows, page;
    function renderPage(index) {
        page = index;
        const body = get('dispatchHistory').querySelector('tbody');
        body.replaceChildren();
        for (const item of rows.slice(page * pageSize, (page + 1) * pageSize)) showRow(body, item);
        get('pagination').hidden = rows.length <= pageSize;
        get('previous').disabled = !page;
        get('next').disabled = (page + 1) * pageSize >= rows.length;
        get('page').textContent = page + 1 + ' de ' + Math.ceil(rows.length / pageSize);
    }
    function filter() {
        rows = departures.filter(d =>
            (!vehicle.value || vehicle.value === String(d.truckId)) &&
            (!driver.value || driver.value === String(d.driverId ?? 'unknown')));
        get('historyCount').textContent = 'Saídas no histórico · ' + rows.length + ' de ' + departures.length;
        get('dispatchHistory').querySelector('.empty').hidden = !!rows.length;
        get('exportHistory').disabled = !rows.length;
        renderPage(0);
    }
    vehicle.onchange = driver.onchange = filter;
    get('previous').onclick = () => renderPage(page - 1);
    get('next').onclick = () => renderPage(page + 1);
    get('exportHistory').onclick = () => exportHistory(rows, first, last);
    filter();
}
