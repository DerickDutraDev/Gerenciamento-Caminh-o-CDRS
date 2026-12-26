import { useState } from 'react';
import { send } from './api';
import { ActionForm, fields, useAccount, useAction } from './shared';
import type { Role } from './model';

export const passwordHint = 'Use 12 caracteres ou mais, com maiúsculas, minúsculas e números.';
export interface Account {
  id: string;
  userName: string;
  role: Role;
  active: boolean;
}
export function Password({ user, close }: { user?: Account; close: () => void }) {
  const { toast } = useAccount();
  return (
    <ActionForm
      close={close}
      title={user ? 'Redefinir senha de ' + user.userName : 'Alterar senha'}
      label="Salvar senha"
      onSave={async ({ password, currentPassword }) => {
        if (user) await send('admin/users/' + user.id + '/password', 'POST', { password });
        else await send('session/password', 'POST', { currentPassword, newPassword: password });
        close();
        toast('Senha atualizada.');
      }}
    >
      {!user && (
        <label>
          Senha atual
          <input type="password" name="currentPassword" autoComplete="current-password" required />
        </label>
      )}
      <label>
        Nova senha
        <input type="password" name="password" autoComplete="new-password" minLength={12} required />
      </label>
      <small>{passwordHint}</small>
    </ActionForm>
  );
}
export function Login({ setup }: { setup: boolean }) {
  const { run, busy, error } = useAction();
  return (
    <div className="account login">
      <title>Entrar · TruckYard</title>
      <main className="box">
        <div className="brand-name">
          <i className="icon truck" />
          TruckYard
        </div>
        <h1 id="heading">{setup ? 'Primeiro acesso' : 'Entrar'}</h1>
        <form
          id="login"
          onSubmit={(event) => {
            event.preventDefault();
            const values = fields(event.currentTarget);
            void run(async () => {
              await send('session/' + (setup ? 'setup' : 'login'), 'POST', values);
              location.replace('/');
            });
          }}
        >
          {setup && (
            <div id="setup">
              <p>Execute o comando na pasta do projeto e cole o código para criar a primeira conta.</p>
              <code>docker compose exec web cat /app/data/first-access.txt</code>
              <label>
                Código de primeiro acesso
                <input name="code" autoComplete="off" spellCheck={false} required />
              </label>
            </div>
          )}
          <label>
            Usuário
            <input name="username" autoComplete="username" required maxLength={256} autoCapitalize="none" />
          </label>
          <label>
            Senha
            <input
              name="password"
              type="password"
              autoComplete={setup ? 'new-password' : 'current-password'}
              minLength={setup ? 12 : undefined}
              required
            />
          </label>
          {setup && <small>{passwordHint}</small>}
          <button disabled={busy}>{setup ? 'Criar administrador' : 'Entrar'}</button>
        </form>
        <p role="alert" id="notice">
          {error?.message}
        </p>
      </main>
    </div>
  );
}

const links = [
  ['patio.html', 'grid', 'Pátio'],
  ['patio.html#transito', 'route', 'Em trânsito'],
  ['patio.html#frota', 'truck', 'Frota'],
  ['motoristas.html', 'person', 'Motoristas'],
  ['manutencao.html', 'wrench', 'Manutenção'],
  ['dashboard.html', 'chart', 'Painel'],
  ['relatorios.html', 'report', 'Relatórios'],
  ['admin.html', 'users', 'Administração'],
  ['auditoria.html', 'history', 'Auditoria'],
];
export function canView(path: string, role: Role) {
  if (['admin.html', 'auditoria.html'].includes(path)) return role === 'Administrador';
  return !path.startsWith('patio.html') || role !== 'Gestor';
}
export function Navigation() {
  const {
    session: { username, role, yard },
    hash,
  } = useAccount();
  const [editing, setEditing] = useState(false);
  const { busy, error, run } = useAction();
  return (
    <nav id="account" aria-label="Navegação principal">
      <a className="brand" href="/">
        <i className="icon truck" />
        TruckYard
      </a>
      <div className="site">
        <i className="icon building" />
        <strong>{yard}</strong>
      </div>
      <div className="navlinks">
        {links
          .filter(([path]) => canView(path, role))
          .map(([path, icon, label]) => (
            <a
              key={path}
              href={'/' + path}
              aria-current={location.pathname + hash === '/' + path ? 'page' : undefined}
            >
              <i className={'icon ' + icon} />
              {label}
            </a>
          ))}
      </div>
      <div className="profile">
        <div className="identity">
          <b>{username.slice(0, 2).toUpperCase()}</b>
          <div>
            <span>{username}</span>
            <small>{role}</small>
          </div>
        </div>
        <button id="changePassword" title="Alterar senha" onClick={() => setEditing(true)}>
          <i className="icon key" />
          Alterar senha
        </button>
        <button
          id="logout"
          disabled={busy}
          title="Sair"
          onClick={() =>
            run(async () => {
              await send('session/logout', 'POST');
              location.replace('/login.html');
            })
          }
        >
          <i className="icon logout" />
          Sair
        </button>
        {error && <p role="alert">{error.message}</p>}
      </div>
      {editing && <Password close={() => setEditing(false)} />}
    </nav>
  );
}
