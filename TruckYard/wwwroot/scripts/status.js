const statusLabels = {
    Available: 'Disponível',
    InYard: 'No pátio',
    Loading: 'Carregando',
    Unloading: 'Descarregando',
    InTransit: 'Em trânsito',
    Maintenance: 'Manutenção'
};

function statusBadge(status) {
    const badge = document.createElement('span');
    badge.className = 'badge ' + status;
    badge.textContent = statusLabels[status] || 'Indefinido';
    return badge;
}

function renderMetrics(container, metrics) {
    container.replaceChildren(...metrics.map(([icon, label, value]) => {
        const metric = document.createElement('div');
        metric.className = 'metric';
        metric.innerHTML = '<i></i><div><small></small><b></b></div>';
        metric.firstChild.className = 'icon ' + icon;
        metric.querySelector('small').textContent = label;
        metric.querySelector('b').textContent = value;
        return metric;
    }));
}

function markUpdated(button) {
    button.title = 'Atualizar agora';
    button.querySelector('span').textContent = 'Atualizado às ' +
        new Date().toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' });
}

function duration(seconds) {
    if (seconds == null) return '—';
    const minutes = Math.floor(seconds / 60);
    if (minutes < 1) return '< 1 min';
    if (minutes < 60) return minutes + ' min';
    const rest = minutes % 60;
    return Math.floor(minutes / 60) + ' h' + (rest ? ' ' + rest + ' min' : '');
}

function elapsed(start) {
    return duration((Date.now() - asDate(start).getTime()) / 1000);
}

function overdue(trip) {
    return trip?.departedAt && !trip.completedAt && trip.expectedReturnAt && asDate(trip.expectedReturnAt) < Date.now();
}

function forecastLabel(trip) {
    if (!trip?.expectedReturnAt) return 'Sem previsão';
    const source = trip.estimatedFromHistory ? 'Estimativa da rota' : 'Retorno previsto';
    return source + ' · ' + localTime(trip.expectedReturnAt);
}

function timing(truck) {
    const labels = [];
    if (truck.yardSince) labels.push('Pátio · ' + elapsed(truck.yardSince));
    if (truck.loadingSince) labels.push('Carga · ' + elapsed(truck.loadingSince));
    if (truck.trip?.departedAt) labels.push('Em viagem · ' + elapsed(truck.trip.departedAt));
    return labels.join('  /  ');
}

function fleetWarnings(truck) {
    const warnings = [];
    if (!truck.driverId) warnings.push('Sem motorista');
    else if (truck.licenseState === 'Missing') warnings.push('CNH sem validade informada');
    else if (truck.licenseState === 'Expired') warnings.push('CNH vencida');
    else if (truck.licenseState === 'Expiring') warnings.push('CNH a vencer');
    if (truck.serviceState === 'Due') warnings.push('Preventiva vencida');
    if (truck.serviceState === 'Soon') warnings.push('Revisão em ' + (truck.nextServiceKm - truck.odometerKm) + ' km');
    return warnings;
}

function matchesPlate(plate, query) {
    const key = value => value.replace(/[ -]/g, '').toUpperCase();
    const term = key(query);
    return !query || Boolean(plate && term && key(plate).includes(term));
}
