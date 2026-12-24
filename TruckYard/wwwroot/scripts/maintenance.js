export const config = {
    title: 'Manutenção',
    heading: 'Plano de manutenção',
    hint: 'Alerta a partir de 500 km da próxima revisão.',
    columns: ['Veículo', 'Hodômetro', 'Próxima revisão', 'Situação', 'Ações'],
    options: { '': 'Toda a frota', Active: 'Em manutenção', Due: 'Revisão vencida', Soon: 'Revisão próxima', Missing: 'Sem programação' },
    empty: 'Cadastre um caminhão em Frota para começar.'
};

const km = value => value == null ? 'Não informado' : value.toLocaleString('pt-BR') + ' km';
const labels = {
    Current: ['Em dia', 'InTransit'], Soon: ['Próxima', 'Loading'], Due: ['Vencida', 'Maintenance'],
    Missing: ['Sem programação', 'Available'], Active: ['Em manutenção', 'Unloading']
};
const reading = '<label>Hodômetro atual (km)<input type="number" min="0" step="1" max="2147483647" name="odometerKm" required></label>';
const target = '<label>Próxima preventiva (km)<input type="number" min="1" step="1" max="2147483647" name="nextServiceKm"></label>';
const path = truck => '/api/trucks/' + truck.id + '/maintenance';
const active = truck => truck.status === 'Maintenance';

export function matches(truck, value) {
    return value === 'Active' ? active(truck) : truck.serviceState === value;
}

export function metrics(rows) {
    const count = value => rows.filter(row => matches(row, value)).length;
    return [
        ['truck', 'Frota total', rows.length], ['unload', 'Em manutenção', count('Active')],
        ['parcel', 'Próximas', count('Soon')], ['wrench', 'Vencidas', count('Due')]
    ];
}

export function describe(truck, ui) {
    const [badge, color] = labels[active(truck) ? 'Active' : truck.serviceState];
    const actions = [ui.button('Histórico', () => show(ui, truck))];
    if (ui.editable) {
        if (active(truck)) actions.push(ui.button('Concluir', () => show(ui, truck, true), ''));
        else {
            actions.push(ui.button('Atualizar km', () => mileage(ui, truck)));
            if (truck.status !== 'InTransit') actions.push(ui.button('Iniciar', () => start(ui, truck)));
        }
    }
    return {
        name: truck.plate, detail: [truck.model, truck.driverName].filter(Boolean).join(' · '),
        first: km(truck.odometerKm), second: truck.nextServiceKm ? km(truck.nextServiceKm) : 'Sem revisão',
        badge, color, actions
    };
}

function fillReading(editor, truck) {
    editor.elements.odometerKm.min = truck.odometerKm ?? 0;
    editor.elements.odometerKm.value = truck.odometerKm ?? '';
}

function mileage(ui, truck) {
    const editor = ui.form('Quilometragem · ' + truck.plate, reading + target +
        '<small>Informe a leitura do painel e a quilometragem prevista para a revisão.</small>',
        'Salvar quilometragem', data => sendJson('/api/trucks/' + truck.id + '/mileage', 'PUT', {
            odometerKm: Number(data.odometerKm), nextServiceKm: Number(data.nextServiceKm) || null
        }));
    fillReading(editor, truck);
    editor.elements.nextServiceKm.value = truck.nextServiceKm ?? '';
    editor.elements.nextServiceKm.readOnly = truck.serviceState === 'Due';
}

function start(ui, truck) {
    const editor = ui.form('Iniciar manutenção · ' + truck.plate, `
        <label>Tipo<select name="kind"><option>Preventiva</option><option>Corretiva</option></select></label>
        <label>Serviço<input name="description" required maxlength="500" placeholder="Ex. Troca de óleo e filtros"></label>
        ${reading}
        <small>O caminhão ficará indisponível até a conclusão do serviço.</small>`,
        'Iniciar manutenção', data => sendJson(path(truck), 'POST', { ...data, odometerKm: Number(data.odometerKm) }));
    fillReading(editor, truck);
}

function finish(ui, truck, order) {
    const preventive = order.kind === 'Preventiva';
    const editor = ui.form('Concluir manutenção · ' + truck.plate, '<p></p>' + reading + (preventive ? target :
        '<small>O prazo da preventiva permanece o mesmo.</small>'), 'Concluir serviço', data =>
        sendJson(path(truck) + '/' + order.id + '/finish', 'POST', {
            odometerKm: Number(data.odometerKm), nextServiceKm: Number(data.nextServiceKm) || null
        }));
    editor.querySelector('p').textContent = order.kind + ' · ' + order.description;
    fillReading(editor, truck);
    if (preventive) editor.elements.nextServiceKm.required = true;
}

export async function show(ui, truck, completing = false) {
    const version = ui.open('Manutenção · ' + truck.plate);
    ui.content.textContent = 'Consultando serviços…';
    try {
        const records = await readJson(path(truck));
        if (!ui.current(version)) return;
        ui.content.replaceChildren();
        const controls = document.createElement('div');
        controls.className = 'buttons';
        const open = records.find(r => !r.finishedAt);
        if (ui.editable && open && completing) return finish(ui, truck, open);
        if (ui.editable && open) controls.append(ui.button('Concluir serviço', () => finish(ui, truck, open), ''));
        if (ui.editable && !open) {
            controls.append(ui.button('Atualizar km', () => mileage(ui, truck)));
            if (truck.status !== 'InTransit') controls.append(ui.button('Iniciar manutenção', () => start(ui, truck), ''));
        }
        ui.content.append(controls);
        if (!records.length) ui.content.append('Nenhum serviço registrado.');
        for (const record of records) {
            const item = document.createElement('div');
            item.className = 'work';
            item.innerHTML = '<strong></strong><p></p><small></small><small></small>';
            item.firstChild.textContent = record.kind + (record.finishedAt ? ' · Concluída' : ' · Em andamento');
            item.querySelector('p').textContent = record.description;
            item.querySelector('small').textContent = record.startedAt
                ? 'Início · ' + localTime(record.startedAt) + ' · ' + km(record.startKm) : 'Início sem registro';
            if (record.finishedAt) item.lastChild.textContent = 'Conclusão · ' + localTime(record.finishedAt) + ' · ' +
                km(record.endKm) + (record.nextServiceKm ? ' · Próxima revisão em ' + km(record.nextServiceKm) : '');
            ui.content.append(item);
        }
    } catch (error) {
        if (ui.current(version)) ui.content.textContent = error.message;
    }
}
