import { Link } from 'react-router';
import { useState, type SubmitEvent } from 'react';
import { get, send } from './api';
import type { Account } from './account';
import { IssueRecovery, passwordHint, SystemHealth } from './Security';
import { fields, useAccount, useAction, useQuery, type Fields } from './shared';

interface ApiSnapshot {
  startedAt: string;
  requests: number;
  clientErrors: number;
  serverErrors: number;
  slow: number;
  averageMs: number;
  maxMs: number;
}

function Performance() {
  const { data, error, refresh } = useQuery('performance', (signal) =>
    get<ApiSnapshot>('admin/performance', signal)
  );
  return (
    <section id="performance" className="box">
      <div className="buttons">
        <h2>Desempenho da API</h2>
        <button className="secondary" onClick={refresh}>
          Atualizar métricas
        </button>
      </div>
      {error && <p role="alert">{error}</p>}
      {data && (
        <>
          <small>
            Desde {new Date(data.startedAt).toLocaleString('pt-BR')} · Os contadores reiniciam com o servidor.
          </small>
          <dl>
            {[
              ['Requisições', data.requests],
              ['Tempo médio', data.averageMs.toLocaleString('pt-BR') + ' ms'],
              ['Maior tempo', data.maxMs.toLocaleString('pt-BR') + ' ms'],
              ['A partir de 500 ms', data.slow],
              ['Respostas 4xx', data.clientErrors],
              ['Erros 5xx', data.serverErrors],
            ].map(([label, value]) => (
              <div key={label}>
                <dt>{label}</dt>
                <dd>{value}</dd>
              </div>
            ))}
          </dl>
        </>
      )}
    </section>
  );
}

function Roles({ user }: { user?: Account }) {
  return (
    <select
      name="role"
      defaultValue={user?.role}
      aria-label={user ? 'Perfil de ' + user.userName : undefined}
    >
      <option>Gestor</option>
      <option>Operador</option>
      <option>Administrador</option>
    </select>
  );
}
export default function Admin() {
  const { session, setYard, toast } = useAccount();
  const users = useQuery('users', (signal) => get<Account[]>('admin/users', signal));
  const [selected, select] = useState<Account>();
  const { busy, run, error } = useAction();
  function save(action: (data: Fields, form: HTMLFormElement) => Promise<void>) {
    return (e: SubmitEvent<HTMLFormElement>) => {
      e.preventDefault();
      const form = e.currentTarget;
      void run(() => action(fields(form), form));
    };
  }
  return (
    <main className="workspace admin" aria-busy={busy || undefined}>
      <title>Administração · TruckYard</title>
      <header className="page-header">
        <h1>Administração</h1>
        <Link to="/auditoria.html">Consultar auditoria</Link>
      </header>
      <p id="notice" role="alert">
        {error?.message || users.error}
      </p>
      <div className="columns">
        <div>
          <section className="box">
            <h2>Novo usuário</h2>
            <form
              id="create"
              onSubmit={save(async (data, form) => {
                await send('admin/users', 'POST', data);
                form.reset();
                toast('Conta criada para ' + data.username + '.');
                users.refresh();
              })}
            >
              <label>
                Usuário
                <input name="username" required maxLength={256} autoComplete="off" />
              </label>
              <label>
                Perfil
                <Roles />
              </label>
              <label>
                Senha inicial
                <input name="password" type="password" autoComplete="new-password" minLength={12} required />
              </label>
              <small>{passwordHint}</small>
              <button>Criar usuário</button>
            </form>
          </section>
          <section className="box">
            <h2>Unidade</h2>
            <form
              id="settings"
              onSubmit={save(async (data) => {
                await send('admin/settings', 'PUT', data);
                setYard(data.name.trim());
                toast('Nome da unidade atualizado.');
              })}
            >
              <label>
                Nome da unidade
                <input name="name" defaultValue={session.yard} maxLength={80} required />
              </label>
              <button>Salvar nome</button>
            </form>
          </section>
        </div>
        <section className="box">
          <h2>Contas e permissões</h2>
          <div id="users">
            {users.data?.map((u) =>
              u.userName === session.username ? (
                <div className="user-row" key={u.id}>
                  <strong>{u.userName} · Administrador (você)</strong>
                </div>
              ) : (
                <form
                  className="user-row"
                  key={u.id}
                  onSubmit={save(async (data) => {
                    await send('admin/users/' + u.id, 'PUT', {
                      role: data.role,
                      active: Boolean(data.active),
                    });
                    toast('Acesso atualizado para ' + u.userName + '.');
                  })}
                >
                  <strong>{u.userName}</strong>
                  <Roles user={u} />
                  <div className="buttons">
                    <label>
                      <input type="checkbox" name="active" defaultChecked={u.active} /> Ativo
                    </label>
                    <button
                      type="button"
                      className="secondary"
                      disabled={!u.active}
                      onClick={() => select(u)}
                    >
                      Recuperar acesso
                    </button>
                    <button>Salvar</button>
                  </div>
                </form>
              )
            )}
          </div>
        </section>
      </div>
      <SystemHealth />
      <Performance />
      {selected && <IssueRecovery user={selected} close={() => select(undefined)} />}
    </main>
  );
}
