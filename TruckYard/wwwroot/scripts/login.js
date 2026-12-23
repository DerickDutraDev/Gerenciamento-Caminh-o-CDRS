const form = document.querySelector('#login');
const notice = document.querySelector('#notice');
const submit = form.querySelector('button');

try {
    const { setup, username } = await sessionReady;
    if (username) {
        location.replace('/');
    } else {
        if (setup) {
            document.querySelector('#setup').hidden = false;
            document.querySelector('#hint').hidden = false;
            document.querySelector('#heading').textContent = 'Primeiro acesso';
            form.elements.code.required = true;
            form.elements.password.autocomplete = 'new-password';
            form.elements.password.minLength = 12;
            submit.textContent = 'Criar administrador';
        }
        form.hidden = false;
        form.onsubmit = async event => {
            event.preventDefault();
            submit.disabled = true;
            notice.textContent = '';
            try {
                await sendJson('/api/session/' + (setup ? 'setup' : 'login'), 'POST', Object.fromEntries(new FormData(form)));
                location.replace('/');
            } catch (error) {
                notice.textContent = error.message;
                submit.disabled = false;
            }
        };
    }
} catch (error) {
    notice.textContent = error.message;
}
