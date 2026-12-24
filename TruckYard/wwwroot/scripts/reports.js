await sessionReady;
const byId = id => document.getElementById(id);
const form = byId('range');
const start = form.elements.start;
const end = form.elements.end;
let request = 0;

function dateField(date) {
    const parts = [date.getFullYear(), date.getMonth() + 1, date.getDate()];
    return parts.map(n => String(n).padStart(2, '0')).join('-');
}

function preset(days) {
    const date = new Date();
    end.value = dateField(date);
    date.setDate(date.getDate() - days + 1);
    start.value = dateField(date);
    form.requestSubmit();
}

function render({ total, vehicles }) {
    renderMetrics(byId('metrics'), [
        ['enter', 'Entradas', total.entries],
        ['exit', 'Saídas', total.exits],
        ['truck', 'Média no pátio', duration(total.averageYardSeconds)],
        ['parcel', 'Média de carga', duration(total.averageLoadingSeconds)]
    ]);
    const stays = total.stays === 1 ? '1 permanência' : total.stays + ' permanências';
    const loads = total.loads === 1 ? '1 carregamento' : total.loads + ' carregamentos';
    byId('counts').textContent = stays + ' · ' + loads;
    const headers = document.querySelectorAll('thead th');
    const body = document.querySelector('tbody');
    body.replaceChildren();
    for (const item of vehicles) {
        const row = body.insertRow();
        for (const value of [item.plate, item.entries, item.exits]) row.insertCell().textContent = value;
        for (const [average, count] of [[item.averageYardSeconds, item.stays], [item.averageLoadingSeconds, item.loads]]) {
            const cell = row.insertCell();
            cell.textContent = duration(average);
            if (count) {
                const small = document.createElement('small');
                small.textContent = count === 1 ? '1 medição' : count + ' medições';
                cell.append(small);
            }
        }
        row.insertCell().textContent = item.returns;
        const late = row.insertCell();
        late.textContent = item.forecasts ? item.lateReturns + ' de ' + item.forecasts : '—';
        if (item.lateReturns) late.className = 'danger';
        for (const cell of row.cells) cell.dataset.label = headers[cell.cellIndex].textContent;
    }
    document.querySelector('.empty').hidden = vehicles.length !== 0;
    byId('results').hidden = false;
}

function download(vehicles, first, last) {
    const header = ['Placa', 'Entradas', 'Saídas', 'Permanências', 'Média no pátio (s)', 'Carregamentos',
        'Média de carga (s)', 'Retornos', 'Com previsão', 'Atrasados'];
    const lines = vehicles.map(item => {
        const plate = /^[\s]*[=+@-]/.test(item.plate) ? "'" + item.plate : item.plate;
        return ['"' + plate.replaceAll('"', '""') + '"', item.entries, item.exits, item.stays,
            item.averageYardSeconds?.toFixed(1).replace('.', ','), item.loads,
            item.averageLoadingSeconds?.toFixed(1).replace('.', ','), item.returns, item.forecasts, item.lateReturns];
    });
    const csv = [header, ...lines].map(row => row.join(';')).join('\r\n');
    const link = document.createElement('a');
    link.href = URL.createObjectURL(new Blob(['\uFEFF', csv], { type: 'text/csv;charset=utf-8' }));
    link.download = 'truckyard-' + first + '-a-' + last + '.csv';
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 1000);
}

form.onsubmit = async event => {
    event.preventDefault();
    const revision = ++request;
    const first = start.value;
    const last = end.value;
    byId('notice').textContent = '';
    byId('results').hidden = true;
    byId('export').disabled = true;
    byId('period').textContent = 'Consultando…';
    try {
        if (first > last) throw new Error('A data inicial deve ser anterior ou igual à final.');
        const from = new Date(first + 'T00:00:00');
        const final = new Date(last + 'T00:00:00');
        const until = new Date(final);
        until.setDate(until.getDate() + 1);
        const query = new URLSearchParams({ from: from.toISOString(), until: until.toISOString() });
        const data = await readJson('/api/dashboard/report?' + query);
        if (revision !== request) return;
        byId('period').textContent = from.toLocaleDateString('pt-BR') + ' a ' + final.toLocaleDateString('pt-BR') + ' · hora local';
        render(data);
        byId('export').disabled = !data.vehicles.length;
        byId('export').onclick = () => download(data.vehicles, first, last);
    } catch (error) {
        if (revision !== request) return;
        byId('period').textContent = '';
        byId('notice').textContent = error.message;
    }
};

for (const button of form.querySelectorAll('[data-days]')) {
    button.onclick = () => preset(Number(button.dataset.days));
}
preset(7);
