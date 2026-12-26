const session = await sessionReady;
const driversPage = location.pathname === '/motoristas.html';
const page = driversPage ? await import('./drivers.js') : await import('./maintenance.js');
const byId = id => document.getElementById(id);
const dialog = byId('dialog');
const content = byId('content');
const search = byId('search');
const scope = byId('scope');
const editable = session.role !== 'Gestor';
let rows = [];
let vehicles = [];
let revision = 0;
let modalRevision = 0;

function button(text, action, style = 'secondary') {
    const node = document.createElement('button');
    node.textContent = text;
    node.type = 'button';
    node.className = style;
    node.onclick = action;
    return node;
}

function open(title) {
    modalRevision++;
    byId('title').textContent = title;
    byId('error').textContent = '';
    content.replaceChildren();
    if (!dialog.open) dialog.showModal();
    return modalRevision;
}

function form(title, fields, label, save) {
    open(title);
    const editor = document.createElement('form');
    editor.innerHTML = fields + '<button type="submit"></button>';
    const submit = editor.querySelector('button');
    submit.textContent = label;
    editor.onsubmit = async event => {
        event.preventDefault();
        if (submit.disabled) return;
        submit.disabled = true;
        try {
            await save(Object.fromEntries(new FormData(editor)));
            if (content.contains(editor)) dialog.close();
            localStorage.setItem('yard-update', Date.now());
            showToast('Alterações salvas.');
            await refresh();
        } catch (error) {
            if (content.contains(editor)) byId('error').textContent = error.message;
        } finally {
            submit.disabled = false;
        }
    };
    content.append(editor);
    editor.querySelector('input, select, button').focus();
    return editor;
}

const ui = {
    editable, button, form, open, content,
    current: version => dialog.open && version === modalRevision,
    vehicles: () => vehicles
};

function render() {
    renderMetrics(byId('metrics'), page.metrics(rows));
    const query = search.value.trim().toLocaleLowerCase('pt-BR');
    const list = byId('list');
    list.replaceChildren();
    for (const row of rows) {
        if (scope.value && !page.matches(row, scope.value)) continue;
        const { name, detail, first, second, badge, color, actions } = page.describe(row, ui);
        const text = [name, detail, first, second].join(' ').toLocaleLowerCase('pt-BR');
        if (!text.includes(query) && !matchesPlate(row.plate, query)) continue;
        const line = document.createElement('div');
        line.className = 'line';
        line.innerHTML = '<div class="subject"><span></span><small></small></div><span></span><span></span><div class="badge"></div><div class="buttons"></div>';
        line.querySelector('span').textContent = name;
        line.querySelector('small').textContent = detail;
        line.children[1].dataset.label = page.config.columns[1];
        line.children[2].dataset.label = page.config.columns[2];
        line.children[1].textContent = first;
        line.children[2].textContent = second;
        line.children[3].textContent = badge;
        line.children[3].classList.add(color);
        line.lastChild.append(...actions);
        list.append(line);
    }
    if (!list.childElementCount) {
        const empty = document.createElement('div');
        empty.className = 'empty';
        empty.textContent = rows.length ? 'Nenhum resultado para este filtro.' : page.config.empty;
        list.append(empty);
    }
}

async function refresh() {
    const request = ++revision;
    try {
        const [fleet, drivers] = await Promise.all([
            readJson('/api/trucks/overview'), driversPage ? readJson('/api/drivers') : null
        ]);
        if (request !== revision) return;
        vehicles = fleet;
        rows = drivers ?? fleet;
        render();
        markUpdated(byId('refresh'));
    } catch (error) {
        showToast(error.message, 'error');
    }
}

const { title, heading, hint, columns, options } = page.config;
document.title = title + ' · TruckYard';
document.querySelector('h1').textContent = title;
byId('heading').textContent = heading;
byId('hint').textContent = hint;
for (const text of columns) {
    const label = document.createElement('span');
    label.textContent = text;
    document.querySelector('.titles').append(label);
}
for (const [value, text] of Object.entries(options)) scope.add(new Option(text, value));
const params = new URLSearchParams(location.search);
search.value = params.get('q') || '';
if (Object.hasOwn(options, params.get('scope'))) scope.value = params.get('scope');
if (driversPage && editable) {
    byId('create').hidden = false;
    byId('create').onclick = () => page.edit(ui);
}
byId('close').onclick = () => dialog.close();
byId('refresh').onclick = refresh;
search.oninput = render;
scope.onchange = render;
observeYard(refresh);
await refresh();
const selected = rows.find(row => row.id === Number(params.get('id')));
if (selected) page.show(ui, selected);
