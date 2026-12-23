let isAdmin = false;

function escapeHtml(value) {
    return String(value).replaceAll('&', '&amp;').replaceAll('<', '&lt;')
        .replaceAll('>', '&gt;').replaceAll('"', '&quot;').replaceAll("'", '&#39;');
}

const api = {
    trucks: '/api/trucks',
    patio: '/api/trucks/patio',
    movements: '/api/movements',
    cargo: '/api/cargo',
    dashboard: '/api/dashboard'
};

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
if (!document.querySelector('style#spinner')) {
    const style = document.createElement('style');
    style.id = 'spinner';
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

async function fetchYard() {
    const refreshBtn = document.getElementById('refresh');
    setLoading(refreshBtn, true);
    try {
        const res = await yardRequest(api.trucks);
        if (!res.ok) throw new Error('Falha ao carregar caminhões');
        const trucks = await res.json();
        const picker = document.getElementById('truckIdInput');
        const previous = picker.value;
        picker.replaceChildren(new Option('Selecione a placa', ''));
        for (const truck of trucks) {
            const option = new Option(truck.plate, truck.id);
            option.dataset.inside = String(truck.isInYard);
            picker.add(option);
        }
        picker.value = previous;
        updateActions();
        renderYard(trucks.filter(truck => truck.isInYard));
    } catch (error) {
        showToast(error.message, 'error');
        console.error(error);
    } finally {
        setLoading(refreshBtn, false);
    }
}

function renderYard(trucks) {
    const root = document.getElementById('yard-list');
    if (!trucks.length) {
        document.getElementById('yard-empty').style.display = 'block';
        root.innerHTML = '';
        return;
    }
    document.getElementById('yard-empty').style.display = 'none';
    root.innerHTML = trucks.map(t => `
    <div class="truck" data-id="${t.id}">
      <div>
        <div><b>${escapeHtml(t.plate)}</b> — ${escapeHtml(t.model)}</div>
        <div class="meta">Motorista: ${escapeHtml(t.driverName)} • Status: ${statusLabels[t.status]}</div>
        <div class="small">Última atualização: ${t.lastUpdate ? new Date(t.lastUpdate).toLocaleString() : '-'}</div>
      </div>
      <div class="actions">
        <button onclick="selectTruck(${t.id})">Ver detalhes</button>
        <button onclick="setStatus(${t.id}, 'Loading')">Carregar</button>
        <button onclick="registerExit(${t.id})" style="background:#db5245">Sair</button>
      </div>
    </div>
  `).join('');
}

window.selectTruck = async function (id) {
    try {
        const res = await yardRequest(`${api.trucks}/${id}`);
        if (!res.ok) throw new Error('Caminhão não encontrado');
        const t = await res.json();
        document.getElementById('selected-info').innerHTML = `
        <div><b>${escapeHtml(t.plate)}</b> — ${escapeHtml(t.model)}</div>
        <div class="small">Motorista: ${escapeHtml(t.driverName)}</div>
        <div class="small">Status: ${statusLabels[t.status]}</div>
        <div style="margin-top:12px">
          <button onclick="openEdit(${t.id})" class="btn">Editar</button>
          <button ${isAdmin ? '' : 'hidden'} onclick="deleteTruck(${t.id})" style="background:#db5245">Remover</button>
        </div>
        <div id="trip-panel"></div>
        <div style="margin-top:16px">
          <h4>Cargas</h4>
          <div id="cargo-list">${t.cargos.map(c => `<div class="small">${escapeHtml(c.description)} — ${c.weightKg}kg</div>`).join('') || '<div class="small">Nenhuma carga</div>'}</div>
          <hr/>
          <div style="margin-top:12px">
            <input id="newCargoDesc" placeholder="Descrição" class="small-input"/>
            <input id="newCargoWeight" placeholder="Peso kg" type="number" class="small-input"/>
            <button onclick="addCargo(${t.id})" class="btn">Adicionar carga</button>
          </div>
        </div>
      `;
        await renderTrip(t);
        document.getElementById('truckIdInput').value = t.id;
        updateActions();
    } catch (error) {
        showToast(error.message, 'error');
    }
};

async function renderTrip(truck) {
    const panel = document.getElementById('trip-panel');
    const url = api.trucks + '/' + truck.id + '/trips';
    const response = await yardRequest(url);
    if (!response.ok) throw new Error('Falha ao consultar viagens');
    const trips = await response.json();
    const open = trips.find(trip => !trip.completedAt);
    if (open) {
        panel.textContent = 'Viagem aberta: ' + open.origin + ' → ' + open.destination;
    } else if (truck.isInYard && truck.status !== 'Maintenance') {
        panel.innerHTML = '<h4>Planejar viagem</h4><form><input name="origin" aria-label="Origem" placeholder="Origem" required><input name="destination" aria-label="Destino" placeholder="Destino" required><button>Planejar</button></form>';
        panel.querySelector('form').onsubmit = async event => {
            event.preventDefault();
            const body = Object.fromEntries(new FormData(event.target));
            try {
                const result = await yardRequest(url, { method: 'POST', headers: {'Content-Type':'application/json'}, body: JSON.stringify(body) });
                if (!result.ok) throw new Error(await result.text());
                await selectTruck(truck.id);
            } catch (error) { showToast(error.message, 'error'); }
        };
    }
}

window.openEdit = async function (id) {
    try {
        const res = await yardRequest(`${api.trucks}/${id}`);
        if (!res.ok) throw new Error('Falha ao carregar dados do caminhão');
        const t = await res.json();
        const html = `
        <div>
          <div class="form-row">
            <input id="editPlate" value="${escapeHtml(t.plate)}" placeholder="Placa"/>
            <input id="editModel" value="${escapeHtml(t.model)}" placeholder="Modelo"/>
          </div>
          <div class="form-row">
            <input id="editDriver" value="${escapeHtml(t.driverName)}" placeholder="Motorista"/>
            <select id="editStatus">
              <option value='Available' ${t.status === 'Available' ? 'selected' : ''}>Disponível</option>
              <option value='InYard' ${t.status === 'InYard' ? 'selected' : ''}>No pátio</option>
              <option value='Loading' ${t.status === 'Loading' ? 'selected' : ''}>Em carregamento</option>
              <option value='Unloading' ${t.status === 'Unloading' ? 'selected' : ''}>Em descarga</option>
              <option value='InTransit' ${t.status === 'InTransit' ? 'selected' : ''}>Em trânsito</option>
              <option value='Maintenance' ${t.status === 'Maintenance' ? 'selected' : ''}>Em manutenção</option>
            </select>
          </div>
          <div style="margin-top:12px">
            <button onclick="saveEdit(${id})" class="btn">Salvar alterações</button>
          </div>
        </div>
      `;
        document.getElementById('selected-info').innerHTML = html;
    } catch (error) {
        showToast(error.message, 'error');
    }
};

window.saveEdit = async function (id) {
    const plate = document.getElementById('editPlate').value;
    const model = document.getElementById('editModel').value;
    const driver = document.getElementById('editDriver').value;
    const status = document.getElementById('editStatus').value;

    if (!plate || !model || !driver) {
        return showToast('Preencha todos os campos', 'error');
    }

    const payload = { plate, model, driverName: driver, status, isInYard: true };

    const btn = document.querySelector('#selected-info button');
    setLoading(btn, true);

    try {
        const res = await yardRequest(`/api/trucks/${id}`, {
            method: 'PUT',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload)
        });
        if (res.ok) {
            showToast('Caminhão atualizado com sucesso');
            fetchYard();
            // Recarrega os detalhes do caminhão
            await selectTruck(id);
        } else {
            const error = await res.text();
            throw new Error(error || 'Erro ao salvar');
        }
    } catch (error) {
        showToast(error.message, 'error');
    } finally {
        setLoading(btn, false);
    }
};

window.deleteTruck = async function (id) {
    if (!confirm('Tem certeza que deseja remover este caminhão? Esta ação não pode ser desfeita.')) return;
    try {
        const res = await yardRequest(`/api/trucks/${id}`, { method: 'DELETE' });
        if (res.ok) {
            showToast('Caminhão removido com sucesso');
            fetchYard();
            document.getElementById('selected-info').innerHTML = '<div class="small">Selecione um caminhão para ver detalhes.</div>';
        } else {
            throw new Error('Erro ao remover caminhão');
        }
    } catch (error) {
        showToast(error.message, 'error');
    }
};

window.setStatus = async function (id, status) {
    try {
        const r = await yardRequest(`/api/trucks/${id}`);
        if (!r.ok) throw new Error('Falha ao carregar caminhão');
        const t = await r.json();
        const payload = {
            plate: t.plate,
            model: t.model,
            driverName: t.driverName,
            status,
            isInYard: t.isInYard
        };
        const res = await yardRequest(`/api/trucks/${id}`, {
            method: 'PUT',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload)
        });
        if (res.ok) {
            showToast('Status atualizado');
            fetchYard();
        } else {
            throw new Error('Erro ao atualizar status');
        }
    } catch (error) {
        showToast(error.message, 'error');
    }
};

window.registerEntry = async function (id) {
    const btn = document.getElementById('btn-entry');
    setLoading(btn, true);
    try {
        const payload = { truckId: id, notes: 'Entrada registrada via UI' };
        const res = await yardRequest(api.movements + '/entry', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload)
        });
        if (res.ok) {
            showToast('Entrada registrada');
            fetchYard();
        } else {
            throw new Error('Erro ao registrar entrada');
        }
    } catch (error) {
        showToast(error.message, 'error');
    } finally {
        setLoading(btn, false);
    }
};

window.registerExit = async function (id) {
    try {
        const response = await yardRequest(api.trucks + '/' + id + '/trips');
        if (!response.ok) throw new Error('Falha ao consultar destino.');
        const open = (await response.json()).find(trip => !trip.completedAt);
        const question = open ? 'Confirmar saída para ' + open.destination + '?' : 'Registrar saída deste caminhão?';
        if (!confirm(question)) return;
    } catch (error) { return showToast(error.message, 'error'); }
    const btn = document.getElementById('btn-exit');
    setLoading(btn, true);
    try {
        const payload = { truckId: id, notes: 'Saída registrada via UI' };
        const res = await yardRequest(api.movements + '/exit', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload)
        });
        if (res.ok) {
            showToast('Saída registrada');
            fetchYard();
        } else {
            throw new Error('Erro ao registrar saída');
        }
    } catch (error) {
        showToast(error.message, 'error');
    } finally {
        setLoading(btn, false);
    }
};

window.addCargo = async function (truckId) {
    const desc = document.getElementById('newCargoDesc').value;
    const weight = parseFloat(document.getElementById('newCargoWeight').value || 0);
    if (!desc) return showToast('Descrição vazia', 'error');
    if (weight <= 0) return showToast('Peso inválido', 'error');

    const btn = document.querySelector('#selected-info button[onclick^="addCargo"]');
    setLoading(btn, true);

    try {
        const payload = { description: desc, weightKg: weight, truckId };
        const res = await yardRequest(api.cargo, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload)
        });
        if (res.ok) {
            showToast('Carga adicionada');
            selectTruck(truckId);
            document.getElementById('newCargoDesc').value = '';
            document.getElementById('newCargoWeight').value = '';
            fetchYard();
        } else {
            throw new Error('Erro ao adicionar carga');
        }
    } catch (error) {
        showToast(error.message, 'error');
    } finally {
        setLoading(btn, false);
    }
};

function updateActions() {
    const option = document.getElementById('truckIdInput').selectedOptions[0];
    document.getElementById('btn-entry').hidden = !option?.value || option.dataset.inside === 'true';
    document.getElementById('btn-exit').hidden = !option?.value || option.dataset.inside !== 'true';
}
document.getElementById('truckIdInput').addEventListener('change', updateActions);
document.getElementById('refresh').addEventListener('click', fetchYard);

document.getElementById('createTruck').addEventListener('click', async () => {
    const plate = document.getElementById('newPlate').value;
    const model = document.getElementById('newModel').value;
    const driver = document.getElementById('newDriver').value;
    const status = document.getElementById('newStatus').value;

    if (!plate) return showToast('Informe a placa', 'error');
    if (!model) return showToast('Informe o modelo', 'error');
    if (!driver) return showToast('Informe o motorista', 'error');

    const btn = document.getElementById('createTruck');
    setLoading(btn, true);

    const payload = { plate, model, driverName: driver, status, isInYard: status === 'InYard' };
    try {
        const res = await yardRequest('/api/trucks', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(payload)
        });
        if (res.ok) {
            showToast('Caminhão criado com sucesso');
            fetchYard();
            document.getElementById('newPlate').value = '';
            document.getElementById('newModel').value = '';
            document.getElementById('newDriver').value = '';
        } else {
            const error = await res.text();
            throw new Error(error || 'Erro ao criar caminhão');
        }
    } catch (error) {
        showToast(error.message, 'error');
    } finally {
        setLoading(btn, false);
    }
});

document.getElementById('btn-entry').addEventListener('click', () => {
    const id = parseInt(document.getElementById('truckIdInput').value || '0');
    if (!id) return showToast('Informe o ID do caminhão', 'error');
    registerEntry(id);
});

document.getElementById('btn-exit').addEventListener('click', () => {
    const id = parseInt(document.getElementById('truckIdInput').value || '0');
    if (!id) return showToast('Informe o ID do caminhão', 'error');
    registerExit(id);
});

document.getElementById('open-dashboard').addEventListener('click', () => location.href = '/dashboard.html');

sessionReady.then(session => {
    isAdmin = session.role === 'Administrador';
    return fetchYard();
}).catch(error => showToast(error.message, 'error'));
