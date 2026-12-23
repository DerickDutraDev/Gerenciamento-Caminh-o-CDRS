const session = await sessionReady;
const readOnly = session.role === 'Gestor';
$id('backBtn').hidden = readOnly;

const api = {
    dashboard: '/api/dashboard',

    trucks: '/api/trucks',
    movements: '/api/movements',
    nfe: '/api/nfe',

};

function $id(id) { return document.getElementById(id); }

// Toast notification
function showToast(message, type = 'success') {
    const toast = document.createElement('div');
    toast.className = `toast ${type}`;
    toast.textContent = message;
    document.body.appendChild(toast);
    setTimeout(() => {
        toast.remove();
    }, 3000);
}

// Toggle loading state
function setLoading(button, isLoading) {
    if (isLoading) {
        button.setAttribute('data-original-text', button.textContent);
        button.innerHTML = '<span class="spinner"></span> Carregando...';
        button.classList.add('loading');
        button.disabled = true;
    } else {
        const originalText = button.getAttribute('data-original-text');
        if (originalText) {
            button.textContent = originalText;
        }
        button.classList.remove('loading');
        button.disabled = false;
    }
}

// Adicionar spinner CSS se não existir
if (!document.querySelector('style#spinner-dash')) {
    const style = document.createElement('style');
    style.id = 'spinner-dash';
    style.textContent = `
        .spinner {
            display: inline-block;
            width: 16px;
            height: 16px;
            border: 2px solid rgba(0,0,0,0.3);
            border-radius: 50%;
            border-top-color: #000;
            animation: spin 1s ease-in-out infinite;
        }
        @keyframes spin {
            to { transform: rotate(360deg); }
        }
    `;
    document.head.appendChild(style);
}

async function loadOverview() {
    try {
        const res = await yardRequest(api.dashboard);
        if (!res.ok) throw new Error('Falha ao carregar dados do dashboard');
        const data = await res.json();
        const stats = document.getElementById('stats');
        stats.innerHTML = `
        <div class="stat">
          <div class="small">Total</div>
          <div class="n">${data.totalTrucks}</div>
        </div>
        <div class="stat">
          <div class="small">No Pátio</div>
          <div class="n">${data.inYard}</div>
        </div>
        <div class="stat">
          <div class="small">Em carregamento</div>
          <div class="n">${data.loading}</div>
        </div>
        <div class="stat">
          <div class="small">Em trânsito</div>
          <div class="n">${data.inTransit}</div>
        </div>
        <div class="stat">
          <div class="small">Manutenção</div>
          <div class="n">${data.maintenance}</div>
        </div>
      `;
    } catch (error) {
        showToast(error.message, 'error');
    }
}

let fleet = [];
let selectedId;
let selectionVersion = 0;

async function readJson(url) {
    const response = await yardRequest(url);
    if (!response.ok) throw new Error('Falha ao consultar o painel. Tente atualizar.');
    return response.json();
}

function localTime(value) {
    // O SQLite devolve os horários UTC sem o indicador de fuso.
    return new Date(value.endsWith('Z') ? value : value + 'Z').toLocaleString('pt-BR');
}

function renderFleet() {
    const query = $id('search').value.trim().toUpperCase();
    const visible = fleet.filter(truck =>
        ($id('scope').value === 'all' || truck.isInYard) &&
        truck.plate.toUpperCase().includes(query));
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
        button.innerHTML = '<span class="plate"></span><span class="meta"></span>';
        button.firstChild.textContent = truck.plate + ' · ' + truck.driverName;
        const updated = truck.lastUpdate ? ' · ' + localTime(truck.lastUpdate) : '';
        button.lastChild.textContent = truck.model + ' · ' + statusLabels[truck.status] + updated;
        button.onclick = () => selectTruck(truck);
        list.append(button);
    }
}

async function loadMovements() {
    const movements = await readJson(api.movements);
    const container = $id('movements');
    container.replaceChildren();
    if (!movements.length) container.textContent = 'Nenhuma movimentação registrada.';
    for (const movement of movements.slice(0, 10)) {
        const row = document.createElement('div');
        row.className = 'nfe-item';
        row.innerHTML = '<strong></strong><span class="small"></span>';
        const action = movement.type === 'Entry' ? 'Entrada' : 'Saída';
        row.firstChild.textContent = action + ' · ' + movement.plate;
        row.lastChild.textContent = localTime(movement.timestamp);
        container.append(row);
    }
}

function renderDocuments(truck, trips, files) {
    const selected = Number($id('trip').value) || null;
    const trip = trips.find(item => item.id === selected);
    const dates = [];
    if (trip?.departedAt) dates.push('Saída em ' + localTime(trip.departedAt));
    if (trip?.completedAt) dates.push('Retorno em ' + localTime(trip.completedAt));
    $id('dates').textContent = dates.join(' · ');
    const cargos = truck.cargos.filter(cargo => cargo.tripId === selected);
    $id('cargos').replaceChildren();
    if (!cargos.length) $id('cargos').textContent = 'Nenhuma carga registrada.';
    for (const cargo of cargos) {
        const row = document.createElement('div');
        row.textContent = cargo.description + ' · ' + cargo.weightKg + ' kg';
        $id('cargos').append(row);
    }
    const documents = files.filter(file => file.tripId === selected);
    $id('nfeArea').replaceChildren();
    if (!documents.length) $id('nfeArea').textContent = 'Nenhum documento enviado.';
    for (const file of documents) {
        const link = document.createElement('a');
        link.href = file.downloadUrl;
        link.textContent = file.fileName;
        $id('nfeArea').append(link);
    }
    const form = $id('truckDetails').querySelector('form');
    form.hidden = readOnly || selected !== (trips.find(item => !item.completedAt)?.id ?? null);
    form.reset();
}

async function selectTruck(truck, preferredTrip) {
    selectedId = truck.id;
    const version = ++selectionVersion;
    const panel = $id('truckDetails');
    panel.textContent = 'Carregando viagens…';
    try {
        const [trips, files] = await Promise.all([
            readJson(api.trucks + '/' + truck.id + '/trips'),
            readJson(api.nfe + '/truck/' + truck.id)
        ]);
        if (version !== selectionVersion) return;
        panel.replaceChildren($id('tripDetails').content.cloneNode(true));
        panel.querySelector('.plate').textContent = truck.plate;
        panel.querySelector('.meta').textContent = truck.driverName + ' · ' + statusLabels[truck.status];
        const picker = $id('trip');
        for (const trip of trips) {
            const state = trip.completedAt ? 'Concluída' : trip.departedAt ? 'Em trânsito' : 'Planejada';
            const route = trip.origin + ' → ' + trip.destination;
            picker.add(new Option(route + ' · ' + state + ' #' + trip.id, trip.id));
        }
        picker.add(new Option('Sem viagem vinculada', ''));
        if (preferredTrip !== undefined) picker.value = preferredTrip;
        picker.onchange = () => renderDocuments(truck, trips, files);
        renderDocuments(truck, trips, files);
        panel.querySelector('form').onsubmit = async event => {
            event.preventDefault();
            const form = event.currentTarget;
            const button = form.querySelector('button');
            const data = new FormData(form);
            const url = api.nfe + '/upload/' + truck.id + '?expectedTripId=' + (picker.value || '0');
            setLoading(button, true);
            try {
                const response = await yardRequest(url, {method: 'POST', body: data});
                if (!response.ok) throw new Error(await response.text());
                showToast('NF-e enviada com sucesso');
                if (version === selectionVersion) await selectTruck(truck, picker.value);
            } catch (error) {
                showToast(error.message, 'error');
            } finally {
                setLoading(button, false);
            }
        };
    } catch (error) {
        if (version === selectionVersion) panel.textContent = error.message;
    }
}

async function refresh() {
    const button = $id('refreshBtn');
    setLoading(button, true);
    try {
        const [trucks] = await Promise.all([readJson(api.trucks), loadOverview(), loadMovements()]);
        fleet = trucks;
        renderFleet();
        const selected = fleet.find(truck => truck.id === selectedId);
        if (selected) await selectTruck(selected, $id('trip')?.value);
    } catch (error) {
        showToast(error.message, 'error');
    } finally {
        setLoading(button, false);
    }
}

$id('scope').onchange = renderFleet;
$id('search').oninput = renderFleet;
$id('refreshBtn').onclick = refresh;
$id('backBtn').onclick = () => location.href = '/patio.html';
refresh();
