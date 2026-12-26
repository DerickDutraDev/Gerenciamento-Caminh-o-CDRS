await sessionReady;
const byId = id => document.getElementById(id);
const filters = byId('filters');
const events = byId('events');
const more = byId('more');
const truckId = new URLSearchParams(location.search).get('truckId');
const names = {
    Plate: 'Placa', Model: 'Modelo', DriverName: 'Motorista', Status: 'Situação',
    IsInYard: 'No pátio', Origin: 'Origem', Destination: 'Destino', DepartedAt: 'Partida',
    CompletedAt: 'Retorno', CancelledAt: 'Cancelamento', ExpectedReturnAt: 'Previsão de retorno',
    EstimatedFromHistory: 'Estimativa pela rota', Timestamp: 'Movimentação', Notes: 'Observações',
    Outcome: 'Resultado', DeliveredKg: 'Peso entregue (kg)', RecordedAt: 'Registro da entrega', CargoId: 'Carga',
    CapacityKg: 'Capacidade (kg)', Lot: 'Lote',
    FileName: 'Arquivo', Description: 'Descrição', WeightKg: 'Peso (kg)', Name: 'Nome',
    DriverId: 'Cadastro do motorista', LicenseExpiresOn: 'Validade da CNH', DriverAtDeparture: 'Motorista na saída',
    OdometerKm: 'Hodômetro (km)', NextServiceKm: 'Próxima revisão (km)', StartKm: 'Km inicial', EndKm: 'Km final',
    Kind: 'Tipo de serviço', StartedAt: 'Início', FinishedAt: 'Conclusão',
    Role: 'Perfil', Active: 'Ativo'
};
let next;
let query;
let revision = 0;

function dateTime(value) {
    return asDate(value).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'medium' });
}

function format(field, value) {
    if (value == null || value === '') return '—';
    if (field === 'LicenseExpiresOn') return value.split('-').reverse().join('/');
    if (field === 'Status') return statusLabels[value] || value;
    if (typeof value === 'boolean') return value ? 'Sim' : 'Não';
    if (field.endsWith('At') || field === 'Timestamp') return dateTime(value);
    return value;
}

function record(event) {
    const entry = byId('record').content.firstElementChild.cloneNode(true);
    const subject = [event.plate, event.tripId && 'Viagem #' + event.tripId, event.account].filter(Boolean);
    entry.querySelector('strong').textContent = event.action;
    entry.querySelector('.subject').textContent = subject.join(' · ') || 'Unidade';
    entry.querySelector('.actor').textContent = event.actor;
    entry.querySelector('time').textContent = dateTime(event.occurredAt);
    const changes = entry.querySelector('.changes');
    for (const [field, change] of Object.entries(event.changes)) {
        const row = document.createElement('div');
        row.className = 'change';
        for (const text of [names[field] || field, format(field, change.before), format(field, change.after)]) {
            const cell = document.createElement('span');
            cell.textContent = text;
            row.append(cell);
        }
        changes.append(row);
    }
    entry.querySelector('.titles').hidden = !changes.childElementCount;
    if (event.reason) {
        const reason = entry.querySelector('.reason');
        reason.textContent = 'Motivo · ' + event.reason;
        reason.hidden = false;
    }
    entry.querySelector('.reference').textContent = 'Registro #' + event.id +
        (event.truckId ? ' · Veículo #' + event.truckId : '');
    return entry;
}

async function load(append = false) {
    const current = ++revision;
    byId('notice').textContent = '';
    more.disabled = true;
    if (!append) {
        next = null;
        events.replaceChildren();
        more.hidden = true;
        byId('count').textContent = 'Consultando…';
    }
    try {
        const params = new URLSearchParams(query);
        if (append) params.set('before', next);
        const data = await readJson('/api/admin/audit?' + params);
        if (revision !== current) return;
        events.append(...data.items.map(record));
        const total = events.childElementCount;
        if (!total) {
            events.innerHTML = '<div class="empty"><i class="icon history"></i><strong>Nenhum registro encontrado</strong>Confira os filtros ou aguarde novas operações.</div>';
        }
        byId('count').textContent = total === 1 ? '1 registro' : total + ' registros';
        next = data.next;
        more.hidden = !next;
    } catch (error) {
        if (revision !== current) return;
        byId('notice').textContent = error.message;
        byId('count').textContent = '';
    } finally {
        if (revision === current) more.disabled = false;
    }
}

filters.onsubmit = event => {
    event.preventDefault();
    const { plate, actor, tripId, start, end } = Object.fromEntries(new FormData(filters));
    if (start && end && start > end) {
        byId('notice').textContent = 'A data inicial deve ser anterior ou igual à final.';
        return;
    }
    query = new URLSearchParams();
    for (const [key, value] of Object.entries({ truckId, plate, actor, tripId })) {
        if (value?.trim()) query.set(key, value.trim());
    }
    if (start) query.set('from', new Date(start + 'T00:00:00').toISOString());
    if (end) {
        const until = new Date(end + 'T00:00:00');
        until.setDate(until.getDate() + 1);
        query.set('until', until.toISOString());
    }
    load();
};

if (truckId) byId('heading').textContent = 'Histórico do veículo #' + truckId;
more.onclick = () => load(true);
byId('refresh').onclick = () => filters.requestSubmit();
filters.requestSubmit();
