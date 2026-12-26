const session = await sessionReady;
const byId = id => document.getElementById(id);
const dialog = byId('dialog');
const content = byId('content');
const search = byId('search');
const filter = byId('filter');
const views = {
    patio: ['Controle do pátio', 'Veículos no pátio', truck => truck.isInYard],
    transito: ['Em trânsito', 'Viagens em andamento', truck => truck.status === 'InTransit'],
    frota: ['Frota', 'Todos os veículos', () => true]
};
let fleet = [];
let view;
let revision = 0;

function button(label, action, className = 'secondary') {
    const element = document.createElement('button');
    element.type = 'button';
    element.className = className;
    element.textContent = label;
    element.onclick = action;
    return element;
}

function row(truck) {
    const element = document.createElement('div');
    element.className = 'row vehicle';
    element.dataset.id = truck.id;
    element.innerHTML = `
        <button class="plain vehicle-name"><span class="plate"></span><small></small></button>
        <span class="driver"></span><div class="state"></div><span class="destination"></span>
        <div class="row-actions"></div>`;
    element.querySelector('.plate').textContent = truck.plate;
    element.querySelector('small').textContent = truck.model;
    const driver = element.querySelector('.driver');
    driver.textContent = truck.driverName;
    for (const warning of fleetWarnings(truck)) {
        const note = document.createElement('small');
        note.textContent = warning;
        driver.append(note);
    }
    element.querySelector('.state').append(statusBadge(truck.status));
    const time = document.createElement('small');
    time.textContent = timing(truck);
    element.querySelector('.state').append(time);
    const destination = element.querySelector('.destination');
    destination.textContent = truck.trip?.destination || '—';
    if (truck.trip) {
        const forecast = document.createElement('small');
        forecast.textContent = forecastLabel(truck.trip);
        destination.append(forecast);
        if (overdue(truck.trip)) {
            const warning = document.createElement('small');
            warning.className = 'danger';
            warning.textContent = 'Atraso de ' + elapsed(truck.trip.expectedReturnAt);
            destination.append(warning);
        }
    }
    element.querySelector('.vehicle-name').onclick = () => details(truck);
    const actions = element.querySelector('.row-actions');
    if (truck.status === 'Maintenance' || (truck.isInYard && truck.serviceState === 'Due')) {
        actions.append(button('Manutenção', () => service(truck)));
    } else if (!truck.isInYard) {
        actions.append(button(truck.status === 'InTransit' ? 'Retorno' : 'Entrada', () => movement(truck)));
    } else if (truck.trip) {
        actions.append(departureButton(truck, 'Iniciar viagem'));
    } else {
        actions.append(button('Planejar viagem', () => plan(truck)));
    }
    const more = button('', () => details(truck), 'plain more');
    more.innerHTML = '<i class="icon more-icon"></i>';
    more.setAttribute('aria-label', 'Detalhes de ' + truck.plate);
    actions.append(more);
    return element;
}

function render() {
    const inside = fleet.filter(views.patio[2]);
    const metrics = [
        ['truck', 'Total no pátio', inside.length],
        ['parcel', 'Carregando', inside.filter(t => t.status === 'Loading').length],
        ['unload', 'Descarregando', inside.filter(t => t.status === 'Unloading').length],
        ['route', 'Em trânsito', fleet.filter(views.transito[2]).length]
    ];
    renderMetrics(byId('metrics'), metrics);
    const query = search.value.trim().toLowerCase();
    const visible = fleet.filter(views[view][2]).filter(truck =>
        (!filter.value || filter.value === truck.status) &&
        (matchesPlate(truck.plate, query) || truck.driverName.toLowerCase().includes(query)));
    const list = byId('yard-list');
    list.replaceChildren(...visible.map(row));
    if (!visible.length) {
        const empty = document.createElement('div');
        empty.className = 'empty';
        empty.innerHTML = '<i class="icon truck"></i><strong></strong><span></span>';
        const noMatch = query || filter.value;
        empty.querySelector('strong').textContent = noMatch ? 'Nenhum resultado' : 'Nenhum veículo nesta lista';
        empty.querySelector('span').textContent = noMatch ? 'Revise a busca ou a situação selecionada.'
            : !fleet.length ? 'Cadastre o primeiro caminhão para começar.'
            : view === 'patio' ? 'Registre uma entrada para acompanhar o veículo aqui.' : 'As saídas aparecem aqui até o retorno.';
        list.append(empty);
    }
}

async function refresh() {
    const request = ++revision;
    try {
        const data = await readJson('/api/trucks/overview');
        if (request !== revision) return;
        const focused = document.activeElement;
        const id = focused.closest('.vehicle')?.dataset.id;
        fleet = data;
        render();
        if (id) {
            const selector = focused.classList.contains('more') ? '.more'
                : focused.classList.contains('vehicle-name') ? '.vehicle-name' : '.row-actions button';
            byId('yard-list').querySelector(`[data-id="${id}"] ${selector}`)?.focus({ preventScroll: true });
        }
        markUpdated(byId('refresh'));
    } catch (error) {
        showToast(error.message, 'error');
    }
}

function changeView() {
    const key = location.hash.slice(1);
    view = Object.hasOwn(views, key) ? key : 'patio';
    const [title, heading] = views[view];
    document.title = title + ' · TruckYard';
    byId('title').textContent = title;
    byId('list-title').textContent = heading;
    byId('breakdown').hidden = view !== 'patio';
    search.value = '';
    filter.value = '';
    filter.hidden = view === 'transito';
    filter.replaceChildren(new Option('Todas as situações', ''));
    for (const [status, label] of Object.entries(statusLabels)) {
        if (view === 'patio' && status === 'InTransit') continue;
        filter.add(new Option(label, status));
    }
    dialog.close();
    render();
}

function open(title) {
    byId('dialog-title').textContent = title;
    byId('error').textContent = '';
    content.replaceChildren();
    if (!dialog.open) dialog.showModal();
}

async function submit(action, message) {
    if (dialog.hasAttribute('aria-busy')) return;
    dialog.setAttribute('aria-busy', 'true');
    byId('error').textContent = '';
    try {
        await action();
        dialog.close();
        localStorage.setItem('yard-update', Date.now());
        await refresh();
        showToast(message);
    } catch (error) {
        byId('error').textContent = error.message;
        const reason = content.querySelector('.delay-reason');
        if (reason?.hidden && error.code === 'delay_reason') {
            reason.hidden = false;
            reason.firstElementChild.disabled = false;
            reason.firstElementChild.required = true;
            reason.firstElementChild.focus();
        }
        await refresh();
    } finally {
        dialog.removeAttribute('aria-busy');
    }
}

function form(title, fields, label, action, message) {
    open(title);
    const element = document.createElement('form');
    element.innerHTML = fields + '<button type="submit"></button>';
    element.querySelector('button').textContent = label;
    element.onsubmit = event => {
        event.preventDefault();
        const data = Object.fromEntries(new FormData(element));
        submit(() => action(data), message);
    };
    content.append(element);
    element.querySelector('input, select, button').focus();
    return element;
}

async function edit(truck) {
    let drivers;
    try {
        drivers = await readJson('/api/drivers');
    } catch (error) {
        showToast(error.message, 'error');
        return;
    }
    const editor = form(truck ? 'Editar caminhão' : 'Novo caminhão', `
        <label>Placa<input name="plate" required maxlength="20" pattern=".*\\S.*"></label>
        <label>Modelo<input name="model" required maxlength="100" pattern=".*\\S.*"></label>
        ${session.role === 'Administrador' ? '<label>Capacidade útil (kg)<input name="capacityKg" type="number" min="0.01" max="1000000" step="0.01"></label><small>Necessária para registrar cargas.</small>' : ''}
        <label>Motorista<select name="driverId"></select></label>
        <small>Cadastre ou renove a CNH em <a href="/motoristas.html">Motoristas</a>.</small>
        ${truck ? '' : '<label>Situação inicial<select name="status"></select></label>'}`,
        truck ? 'Salvar alterações' : 'Cadastrar caminhão', data => {
            if (truck) data.expectedTripId = truck.trip?.id ?? 0;
            if (data.driverId !== undefined) {
                data.driverId = Number(data.driverId);
                if (truck) data.expectedDriverId = truck.driverId ?? 0;
            }
            if (data.capacityKg) data.capacityKg = Number(data.capacityKg);
            else delete data.capacityKg;
            data.model = data.model.trim();
            if (truck) return sendJson('/api/trucks/' + truck.id, 'PUT', data);
            return sendJson('/api/trucks', 'POST', data).then(() => {
                location.hash = 'frota';
                search.value = '';
                filter.value = '';
            });
        }, truck ? 'Cadastro atualizado' : 'Caminhão cadastrado');
    const picker = editor.elements.driverId;
    picker.add(new Option('Sem motorista', '0'));
    for (const driver of drivers) {
        if (driver.truckId && driver.truckId !== truck?.id) continue;
        picker.add(new Option(driver.name + ' · #' + driver.id, driver.id));
    }
    if (truck) {
        if (editor.elements.capacityKg) {
            editor.elements.capacityKg.value = truck.capacityKg ?? '';
            editor.elements.capacityKg.disabled = truck.status === 'InTransit';
        }
        picker.value = String(truck.driverId ?? 0);
        picker.disabled = truck.status === 'InTransit';
        if (truck.trip || truck.status === 'InTransit') {
            editor.elements.plate.disabled = true;
            const hint = document.createElement('small');
            hint.textContent = 'A placa fica bloqueada até a conclusão ou o cancelamento da viagem.';
            editor.elements.plate.after(hint);
        }
        for (const field of ['plate', 'model']) editor.elements[field].value = truck[field];
    } else {
        for (const [value, label] of Object.entries(statusLabels)) {
            if (value === 'Maintenance' || value === 'InTransit') continue;
            editor.elements.status.add(new Option(value === 'Available' ? 'Fora do pátio' : label, value));
        }
    }
}

function plan(truck) {
    form('Planejar viagem · ' + truck.plate, `
        <label>Origem<input required name="origin"></label>
        <label>Destino<input required name="destination"></label>
        <label>Retorno previsto (opcional)<input type="datetime-local" name="expectedReturnAt"></label>
        <small>Sem horário informado, o sistema estima o retorno na saída se houver histórico da rota.</small>`,
        'Planejar viagem', data => sendJson('/api/trucks/' + truck.id + '/trips', 'POST', {
            ...data, expectedReturnAt: data.expectedReturnAt ? new Date(data.expectedReturnAt).toISOString() : null
        }),
        'Viagem planejada. Confirme a saída quando o caminhão partir.');
}

function cancelTrip(truck) {
    const editor = form('Cancelar viagem · ' + truck.plate, `
        <p></p>
        <label>Motivo do cancelamento<input name="reason" required maxlength="500"></label>
        <small>O caminhão fica no pátio. As cargas e notas permanecem no histórico desta viagem.</small>`,
        'Confirmar cancelamento', data => sendJson('/api/trucks/' + truck.id + '/trips/' + truck.trip.id + '/cancel', 'POST', data),
        'Viagem cancelada. Você já pode planejar outra rota.');
    editor.querySelector('p').textContent = truck.trip.origin + ' → ' + truck.trip.destination;
}

let delayTimer;
dialog.addEventListener('close', () => clearTimeout(delayTimer));

function delayField(editor, truck) {
    clearTimeout(delayTimer);
    let label = editor.querySelector('.delay-reason');
    if (!label) {
        label = document.createElement('label');
        label.className = 'delay-reason';
        label.innerHTML = 'Motivo do atraso<input name="delayReason" maxlength="500">';
        editor.querySelector('button').before(label);
    }
    const late = Boolean(overdue(truck?.trip));
    label.hidden = !late;
    editor.elements.delayReason.disabled = !late;
    editor.elements.delayReason.required = late;
    editor.elements.delayReason.value = '';
    if (!late && truck?.trip?.departedAt && truck.trip.expectedReturnAt) {
        const remaining = asDate(truck.trip.expectedReturnAt) - Date.now();
        delayTimer = setTimeout(() => {
            if (editor.isConnected && dialog.open) delayField(editor, truck);
        }, Math.min(remaining + 100, 2147483647));
    }
}

function forecast(truck) {
    const url = '/api/trucks/' + truck.id + '/trips/' + truck.trip.id + '/forecast';
    const editor = form('Previsão de retorno · ' + truck.plate,
        '<small></small><label>Novo horário<input type="datetime-local" name="expectedReturnAt" required></label>',
        'Salvar previsão', data => sendJson(url, 'PUT', {
            expectedReturnAt: new Date(data.expectedReturnAt).toISOString(), delayReason: data.delayReason
        }), 'Previsão de retorno atualizada.');
    editor.querySelector('small').textContent = forecastLabel(truck.trip);
    delayField(editor, truck);
}

function cargo(truck) {
    if (!truck.capacityKg) {
        if (session.role === 'Administrador') return edit(truck);
        return showToast('Peça ao administrador que informe a capacidade do caminhão.', 'error');
    }
    const operationId = crypto.randomUUID();
    form('Adicionar carga · ' + truck.plate, `
        <small>Capacidade útil de ${truck.capacityKg.toLocaleString('pt-BR')} kg</small>
        <label>Descrição<input required name="description" maxlength="200"></label>
        ${truck.trip ? '<label>Destino da carga (opcional)<input name="destination" maxlength="120" placeholder="Usar destino da viagem"></label>' : ''}
        <label>Lote (opcional)<input name="lot" maxlength="60"></label>
        <small>Para outro volume igual, use um lote distinto.</small>
        <label>Peso em kg<input required name="weightKg" type="number" min="0.01" step="0.01"></label>`,
        'Adicionar carga', data => sendJson('/api/cargo', 'POST',
            { truckId: truck.id, expectedTripId: truck.trip?.id ?? 0,
                operationId, destination: data.destination, lot: data.lot, description: data.description, weightKg: Number(data.weightKg) }),
        'Carga adicionada');
}

function record(truck, delayReason) {
    const payload = {
        truckId: truck.id, delayReason, expectedTripId: truck.trip?.id ?? 0,
        expectedStatus: truck.status, expectedDriverId: truck.driverId ?? 0
    };
    return sendJson('/api/movements/' + (truck.isInYard ? 'exit' : 'entry'), 'POST', payload);
}

function movement(truck) {
    const action = truck.isInYard ? 'saída' : truck.status === 'InTransit' ? 'retorno' : 'entrada';
    const editor = form('Confirmar ' + action + ' · ' + truck.plate, '<p></p>', 'Confirmar ' + action,
        data => record(truck, data.delayReason), truck.isInYard ? 'Saída registrada. Caminhão em trânsito.' : truck.trip ? 'Retorno registrado. Viagem concluída.' : 'Entrada registrada.');
    if (!truck.isInYard) delayField(editor, truck);
    const route = truck.trip ? truck.trip.origin + ' → ' + truck.trip.destination : truck.model;
    editor.querySelector('p').textContent = truck.driverName + ' · ' + route;
    if (truck.trip?.expectedReturnAt) {
        const current = document.createElement('small');
        current.textContent = forecastLabel(truck.trip);
        editor.querySelector('p').append(current);
    }
}

function entry() {
    const outside = fleet.filter(truck => !truck.isInYard && truck.status !== 'Maintenance');
    if (!outside.length) {
        open('Registrar entrada');
        content.textContent = 'Nenhum caminhão disponível fora do pátio.';
        content.append(button('Novo caminhão', () => edit()));
        return;
    }
    const editor = form('Registrar entrada', '<label>Caminhão<select required name="truck"></select></label>',
        'Confirmar entrada', data => record(outside.find(t => t.id === Number(data.truck)), data.delayReason), 'Entrada registrada.');
    const picker = editor.elements.truck;
    picker.onchange = () => delayField(editor, outside.find(t => t.id === Number(picker.value)));
    picker.add(new Option('Selecione a placa', ''));
    for (const truck of outside) {
        picker.add(new Option(truck.plate + ' · ' + truck.driverName + (truck.trip ? ' · Retorno de ' + truck.trip.destination : ''), truck.id));
    }
}

function service(truck) {
    location.href = '/manutencao.html?id=' + truck.id;
}

function departureButton(truck, label) {
    if (!truck.driverId) return button('Vincular motorista', () => edit(truck));
    if (['Expired', 'Missing'].includes(truck.licenseState)) {
        return button('Atualizar CNH', () => location.href = '/motoristas.html?id=' + truck.driverId);
    }
    return button(label, () => movement(truck), 'depart');
}

function details(truck) {
    open(truck.plate + ' · ' + truck.model);
    const info = document.createElement('div');
    info.className = 'details';
    info.innerHTML = '<div class="buttons"><strong></strong></div><p></p><div class="buttons operations"></div><div class="buttons manage"></div>';
    info.querySelector('strong').textContent = truck.driverName || 'Sem motorista';
    info.firstChild.append(statusBadge(truck.status));
    info.querySelector('p').textContent = truck.trip ? truck.trip.origin + ' → ' + truck.trip.destination : 'Sem viagem aberta';
    const actions = info.querySelector('.operations');
    if (truck.trip) {
        const current = document.createElement('small');
        current.textContent = forecastLabel(truck.trip);
        info.querySelector('p').append(current);
        actions.append(button('Definir retorno', () => forecast(truck)));
        if (!truck.trip.departedAt) actions.append(button('Cancelar viagem', () => cancelTrip(truck), 'secondary danger'));
    }
    function status(label, next) {
        actions.append(button(label, () => submit(() => sendJson('/api/trucks/' + truck.id, 'PUT',
            { status: next, expectedStatus: truck.status, expectedTripId: truck.trip?.id ?? 0 }), 'Situação atualizada')));
    }
    actions.append(button('Manutenção', () => service(truck)));
    if (truck.status !== 'Maintenance') {
        if (truck.isInYard) {
            if (!truck.trip && truck.serviceState !== 'Due') actions.append(button('Planejar viagem', () => plan(truck)));
            if (truck.status !== 'Loading') status('Carregar', 'Loading');
            if (truck.status !== 'Unloading') status('Descarregar', 'Unloading');
            if (['Loading', 'Unloading'].includes(truck.status)) status('Finalizar operação', 'InYard');
            actions.append(button(!truck.capacityKg && session.role === 'Administrador' ? 'Definir capacidade' : 'Adicionar carga', () => cargo(truck)));
        }
        if (truck.isInYard) {
            if (truck.serviceState !== 'Due') actions.append(departureButton(truck, 'Registrar saída'));
        } else {
            actions.append(button(truck.status === 'InTransit' ? 'Registrar retorno' : 'Registrar entrada', () => movement(truck), ''));
        }
    }
    const manage = info.querySelector('.manage');
    manage.append(button('Editar cadastro', () => edit(truck), 'plain'));
    const history = document.createElement('a');
    history.href = '/dashboard.html?truck=' + truck.id;
    history.textContent = 'Cargas e documentos';
    manage.append(history);
    if (session.role === 'Administrador') {
        const audit = document.createElement('a');
        audit.href = '/auditoria.html?truckId=' + truck.id;
        audit.textContent = 'Auditoria';
        manage.append(audit);
        manage.append(button('Remover', () => {
            if (confirm('Remover o caminhão ' + truck.plate + '?')) {
                submit(() => sendJson('/api/trucks/' + truck.id, 'DELETE'), 'Caminhão removido');
            }
        }, 'plain danger'));
    }
    content.append(info);
}

byId('close').onclick = () => dialog.close();
byId('refresh').onclick = refresh;
byId('createTruck').onclick = () => edit();
byId('entry').onclick = entry;
filter.onchange = render;
search.oninput = render;
window.addEventListener('hashchange', () => {
    changeView();
    refresh();
});
changeView();
observeYard(refresh);
refresh();
