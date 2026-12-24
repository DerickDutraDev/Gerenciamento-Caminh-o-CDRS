const sessionReady = loadSession();

async function loadSession() {
    const response = await fetch('/api/session', { cache: 'no-store' });
    if (!response.ok) throw new Error('Não foi possível consultar a sessão. Atualize a página.');
    const session = await response.json();
    const nav = document.querySelector('#account');
    if (!nav) return session;
    if (!session.username) {
        location.replace('/login.html');
        throw new Error('Entre novamente para continuar.');
    }
    const links = [
        ['/patio.html', 'grid', 'Pátio'],
        ['/patio.html#transito', 'route', 'Em trânsito'],
        ['/patio.html#frota', 'truck', 'Frota'],
        ['/motoristas.html', 'person', 'Motoristas'],
        ['/manutencao.html', 'wrench', 'Manutenção'],
        ['/dashboard.html', 'chart', 'Painel'],
        ['/relatorios.html', 'report', 'Relatórios'],
        ['/admin.html', 'users', 'Administração'],
        ['/auditoria.html', 'history', 'Auditoria']
    ];
    nav.innerHTML = `
        <a class="brand" href="/"><i class="icon truck"></i>TruckYard</a>
        <div class="site"><i class="icon building"></i><strong></strong></div>
        <div class="navlinks"></div>
        <div class="profile">
            <div class="identity"><b></b><div><span></span><small></small></div></div>
            <button id="changePassword" title="Alterar senha"><i class="icon key"></i>Alterar senha</button>
            <button id="logout" title="Sair"><i class="icon logout"></i>Sair</button>
        </div>`;
    nav.querySelector('strong').textContent = session.yard;
    nav.querySelector('.identity b').textContent = session.username.slice(0, 2).toUpperCase();
    nav.querySelector('.identity span').textContent = session.username;
    nav.querySelector('.identity small').textContent = session.role;
    const items = nav.querySelector('.navlinks');
    for (const [url, icon, label] of links) {
        if (session.role === 'Gestor' && !['/dashboard.html', '/relatorios.html', '/motoristas.html', '/manutencao.html'].includes(url)) continue;
        if (['/admin.html', '/auditoria.html'].includes(url) && session.role !== 'Administrador') continue;
        const link = document.createElement('a');
        link.href = url;
        link.innerHTML = `<i class="icon ${icon}"></i>${label}`;
        items.append(link);
    }
    function highlight() {
        for (const item of items.children) {
            if (item.pathname === location.pathname && item.hash === location.hash) item.setAttribute('aria-current', 'page');
            else item.removeAttribute('aria-current');
        }
    }
    highlight();
    window.addEventListener('hashchange', highlight);
    nav.querySelector('#changePassword').onclick = () => passwordDialog();
    nav.querySelector('#logout').onclick = async () => {
        try {
            await sendJson('/api/session/logout', 'POST');
            location.replace('/login.html');
        } catch (error) {
            alert(error.message);
        }
    };
    return session;
}

async function yardRequest(url, options = {}) {
    const { token, username } = await sessionReady;
    const headers = new Headers(options.headers);
    if (options.method && options.method !== 'GET') headers.set('X-CSRF-TOKEN', token);
    const response = await fetch(url, { ...options, headers });
    if (response.status === 401 && username) {
        location.replace('/login.html');
        throw new Error('Sua sessão expirou.');
    }
    return response;
}

async function sendJson(url, method, data) {
    const response = await yardRequest(url, {
        method,
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(data)
    });
    if (!response.ok) {
        const message = response.headers.get('content-type')?.includes('text/plain') && await response.text();
        throw new Error(message || 'Não foi possível salvar. Atualize a página e confira os dados.');
    }
    return response;
}

function passwordDialog(user) {
    const dialog = document.createElement('dialog');
    dialog.className = 'account box';
    dialog.innerHTML = `
        <h2></h2>
        <form>
            <label>Senha atual<input type="password" name="currentPassword" autocomplete="current-password" required></label>
            <label>Nova senha<input type="password" name="password" autocomplete="new-password" minlength="12" required></label>
            <small>Use 12 caracteres ou mais, com maiúsculas, minúsculas e números.</small>
            <p role="alert"></p>
            <div class="buttons"><button type="button" class="secondary">Cancelar</button><button>Salvar senha</button></div>
        </form>`;
    const form = dialog.querySelector('form');
    dialog.querySelector('h2').textContent = user ? 'Redefinir senha de ' + user.userName : 'Alterar senha';
    if (user) form.elements.currentPassword.closest('label').remove();
    dialog.querySelector('.secondary').onclick = () => dialog.close();
    dialog.onclose = () => dialog.remove();
    form.onsubmit = async event => {
        event.preventDefault();
        const password = form.elements.password.value;
        try {
            if (user) {
                await sendJson('/api/admin/users/' + user.id + '/password', 'POST', { password });
            } else {
                await sendJson('/api/session/password', 'POST', {
                    currentPassword: form.elements.currentPassword.value, newPassword: password
                });
            }
            dialog.close();
            showToast('Senha atualizada.');
        } catch (error) {
            dialog.querySelector('[role=alert]').textContent = error.message;
        }
    };
    document.body.append(dialog);
    dialog.showModal();
}

window.addEventListener('pageshow', event => {
    if (event.persisted) location.reload();
});

function showToast(message, type = 'success') {
    const toast = document.createElement('div');
    toast.className = 'toast ' + type;
    toast.setAttribute('role', type === 'error' ? 'alert' : 'status');
    toast.textContent = message;
    document.querySelector('.toast')?.remove();
    document.body.append(toast);
    setTimeout(() => toast.remove(), 4200);
}

async function readJson(url) {
    const response = await yardRequest(url);
    if (!response.ok) throw new Error('Falha ao consultar os dados. Tente atualizar.');
    return response.json();
}

function asDate(value) {
    // O SQLite devolve os horários UTC sem o indicador de fuso.
    return new Date(value.endsWith('Z') ? value : value + 'Z');
}

function localTime(value) {
    return asDate(value).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
}

function observeYard(refresh) {
    const update = () => {
        if (!document.hidden && !document.querySelector('dialog[open]')) refresh();
    };
    document.addEventListener('visibilitychange', update);
    window.addEventListener('storage', event => {
        if (event.key === 'yard-update') update();
    });
    setInterval(update, 30000);
}
