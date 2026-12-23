const session = await sessionReady;
const create = document.querySelector('#create');
const settings = document.querySelector('#settings');
const notice = document.querySelector('#notice');
const list = document.querySelector('#users');
settings.elements.name.value = session.yard;

function bind(form, action) {
    form.onsubmit = async event => {
        event.preventDefault();
        const button = event.submitter;
        button.disabled = true;
        notice.textContent = '';
        try {
            await action(Object.fromEntries(new FormData(form)));
        } catch (error) {
            notice.textContent = error.message;
        } finally {
            button.disabled = false;
        }
    };
}

function accountRow(user) {
    const form = document.createElement('form');
    form.className = 'user-row';
    const title = document.createElement('strong');
    title.textContent = user.userName;
    form.append(title);
    if (user.userName === session.username) {
        title.textContent += ' · Administrador (você)';
        return form;
    }
    const roles = create.elements.role.cloneNode(true);
    roles.value = user.role;
    roles.setAttribute('aria-label', 'Perfil de ' + user.userName);
    form.append(roles);
    const controls = document.createElement('div');
    controls.className = 'buttons';
    controls.innerHTML = `
        <label><input type="checkbox" name="active"> Ativo</label>
        <button type="button" class="secondary">Redefinir senha</button>
        <button>Salvar</button>`;
    controls.querySelector('input').checked = user.active;
    controls.querySelector('.secondary').onclick = () => passwordDialog(user);
    form.append(controls);
    bind(form, async data => {
        await sendJson('/api/admin/users/' + user.id, 'PUT', { role: data.role, active: Boolean(data.active) });
        notice.textContent = 'Acesso atualizado para ' + user.userName + '.';
    });
    return form;
}

async function loadUsers() {
    const response = await yardRequest('/api/admin/users');
    if (!response.ok) throw new Error('Não foi possível listar as contas.');
    const users = await response.json();
    list.replaceChildren(...users.map(accountRow));
}

bind(create, async data => {
    await sendJson('/api/admin/users', 'POST', data);
    create.reset();
    notice.textContent = 'Conta criada para ' + data.username + '.';
    await loadUsers();
});

bind(settings, async data => {
    await sendJson('/api/admin/settings', 'PUT', data);
    document.querySelector('#account strong').textContent = data.name.trim();
    notice.textContent = 'Nome da unidade atualizado.';
});

try {
    await loadUsers();
} catch (error) {
    notice.textContent = error.message;
}
