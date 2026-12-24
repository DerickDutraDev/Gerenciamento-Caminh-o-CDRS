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
    container.innerHTML = metrics.map(([icon, label, value]) => `
        <div class="metric"><i class="icon ${icon}"></i><div><small>${label}</small><b>${value}</b></div></div>
    `).join('');
}

function markUpdated(button) {
    button.title = 'Atualizar agora';
    button.querySelector('span').textContent = 'Atualizado às ' +
        new Date().toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' });
}
