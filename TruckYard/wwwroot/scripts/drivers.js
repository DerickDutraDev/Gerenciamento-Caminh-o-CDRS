export const config = {
    title: 'Motoristas',
    heading: 'Cadastros e habilitações',
    hint: 'O aviso de renovação aparece 30 dias antes do vencimento.',
    columns: ['Motorista', 'Caminhão', 'Validade da CNH', 'Situação', 'Ações'],
    options: { '': 'Todas as situações', Expiring: 'A vencer', Expired: 'Vencida', Missing: 'Sem validade', Free: 'Sem vínculo' },
    empty: 'Nenhum motorista cadastrado.'
};

const labels = {
    Valid: ['Em dia', 'InTransit'], Expiring: ['A vencer', 'Loading'],
    Expired: ['Vencida', 'Maintenance'], Missing: ['Sem validade', 'Available']
};

export function metrics(rows) {
    const count = state => rows.filter(row => row.licenseState === state).length;
    return [
        ['person', 'Motoristas', rows.length], ['truck', 'Vinculados', rows.filter(d => d.truckId).length],
        ['parcel', 'A vencer', count('Expiring')], ['wrench', 'Vencidas', count('Expired')]
    ];
}

export function matches(driver, value) {
    return value === 'Free' ? !driver.truckId : value === driver.licenseState;
}

export function describe(driver, ui) {
    const [badge, color] = labels[driver.licenseState];
    const actions = [];
    if (ui.editable) {
        actions.push(ui.button('Editar', () => edit(ui, driver)));
        const assigned = ui.vehicles().find(t => t.id === driver.truckId);
        if (assigned?.status !== 'InTransit') {
            actions.push(ui.button(driver.truckId ? 'Desvincular' : 'Vincular', () => link(ui, driver)));
        }
    }
    return {
        name: driver.name, detail: 'Cadastro #' + driver.id, first: driver.plate || 'Sem vínculo',
        second: driver.licenseExpiresOn?.split('-').reverse().join('/') || 'Não informada',
        badge, color, actions
    };
}

export function edit(ui, driver) {
    const editor = ui.form(driver ? 'Editar motorista' : 'Novo motorista', `
        <label>Nome completo<input name="name" required maxlength="100"></label>
        <label>Validade da CNH<input name="licenseExpiresOn" type="date" required></label>
        <small>Uma CNH vencida bloqueia a saída do caminhão.</small>`,
        driver ? 'Salvar alterações' : 'Cadastrar motorista',
        data => driver ? sendJson('/api/drivers/' + driver.id, 'PUT', data) : sendJson('/api/drivers', 'POST', data));
    editor.elements.name.value = driver?.name || '';
    editor.elements.name.readOnly = ui.vehicles().some(t => t.id === driver?.truckId && t.status === 'InTransit');
    editor.elements.licenseExpiresOn.value = driver?.licenseExpiresOn || '';
}

export function show(ui, driver) {
    if (ui.editable) edit(ui, driver);
}

function link(ui, driver) {
    if (driver.truckId) {
        const editor = ui.form('Desvincular motorista', '<p></p>', 'Confirmar desvínculo', () =>
            sendJson('/api/trucks/' + driver.truckId, 'PUT', { driverId: 0, expectedDriverId: driver.id }));
        editor.querySelector('p').textContent = driver.name + ' · ' + driver.plate;
        return;
    }
    const available = ui.vehicles().filter(t => !t.driverId && t.status !== 'InTransit');
    if (!available.length) {
        ui.open('Vincular motorista');
        ui.content.textContent = 'Não há caminhões livres. Para substituir um motorista, edite o caminhão em Frota.';
        return;
    }
    const editor = ui.form('Vincular · ' + driver.name, '<label>Caminhão<select name="truck" required></select></label>',
        'Confirmar vínculo', data => sendJson('/api/trucks/' + data.truck, 'PUT',
            { driverId: driver.id, expectedDriverId: 0 }));
    const picker = editor.elements.truck;
    picker.add(new Option('Selecione a placa', ''));
    for (const vehicle of available) picker.add(new Option(vehicle.plate + ' · ' + vehicle.model, vehicle.id));
}
