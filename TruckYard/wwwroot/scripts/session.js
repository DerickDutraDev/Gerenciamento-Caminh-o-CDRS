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
    nav.innerHTML = `
        <strong></strong><span></span>
        <a href="/admin.html" hidden>Administração</a>
        <button type="button" id="changePassword">Alterar senha</button>
        <button type="button" id="logout">Sair</button>`;
    nav.querySelector('strong').textContent = session.yard;
    nav.querySelector('span').textContent = session.username + ' · ' + session.role;
    nav.querySelector('a').hidden = session.role !== 'Administrador';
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
            alert('Senha atualizada.');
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
