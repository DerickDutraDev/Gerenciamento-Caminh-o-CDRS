import { useState } from 'react';
import { get, send } from './api';
import { localTime } from './format';
import { ActionForm, Modal, useAccount, useAction, useQuery } from './shared';
import type { Account } from './account';
import './styles/security.css';

export const passwordHint = 'Use 12 caracteres ou mais, com maiúsculas, minúsculas e números.';

function NewPassword() {
  return (
    <>
      <label>
        Nova senha
        <input type="password" name="newPassword" required minLength={12} autoComplete="new-password" />
      </label>
      <small>{passwordHint}</small>
      <label>
        Confirme a nova senha
        <input type="password" name="confirm" required minLength={12} autoComplete="new-password" />
      </label>
    </>
  );
}

export function Recover({ close, done }: { close: () => void; done: () => void }) {
  return (
    <ActionForm
      title="Recuperar acesso"
      label="Salvar nova senha"
      close={close}
      onSave={async ({ username, code, newPassword, confirm }) => {
        if (confirm !== newPassword) throw new Error('As senhas não coincidem.');
        await send('session/recover', 'POST', { username, code, newPassword });
        done();
      }}
    >
      <small>
        Peça um código ao administrador da unidade. Ele vale por 15 minutos e só pode ser usado uma vez.
      </small>
      <label>
        Usuário
        <input name="username" required autoComplete="username" maxLength={256} />
      </label>
      <label>
        Código de recuperação
        <textarea name="code" autoComplete="off" spellCheck={false} rows={3} maxLength={2048} required />
      </label>
      <NewPassword />
    </ActionForm>
  );
}

export function IssueRecovery({ user, close }: { user: Account; close: () => void }) {
  const [code, setCode] = useState('');
  if (code)
    return (
      <Modal close={close} title="Código de recuperação">
        <div className="issued-code">
          <p>
            Entregue o código somente a <b>{user.userName}</b> por um canal privado. Ele vale por 15 minutos e
            só aparece aqui.
          </p>
          <label>
            Código de uso único
            <textarea
              name="issuedCode"
              readOnly
              rows={4}
              spellCheck={false}
              value={code}
              onFocus={(e) => e.target.select()}
            />
          </label>
          <small>
            Na tela de login, escolha “Esqueci minha senha”. A pessoa deverá definir a própria senha.
          </small>
          <button onClick={close}>Concluir</button>
        </div>
      </Modal>
    );
  return (
    <ActionForm
      title={'Recuperar acesso de ' + user.userName}
      close={close}
      label="Gerar código"
      onSave={async ({ currentPassword }) => {
        const response = await send('admin/users/' + user.id + '/recovery', 'POST', { currentPassword });
        setCode((await response.json()).code);
      }}
    >
      <p>
        Confirme a identidade da pessoa antes de emitir o código. A emissão encerra as sessões dessa conta e
        invalida códigos anteriores.
      </p>
      <label>
        Sua senha de administrador
        <input type="password" name="currentPassword" required autoComplete="current-password" />
      </label>
    </ActionForm>
  );
}

interface Device {
  id: string;
  device: string;
  startedAt: string;
  expiresAt: string;
  current: boolean;
}

export function Security({ close }: { close: () => void }) {
  const [changing, change] = useState(false);
  const { toast } = useAccount();
  const { data, error, refresh } = useQuery(
    'session/devices',
    (s) => get<Device[]>('session/devices', s),
    true
  );
  const action = useAction();
  if (changing)
    return (
      <ActionForm
        title="Alterar senha"
        label="Salvar senha"
        close={close}
        onSave={async ({ currentPassword, newPassword, confirm }) => {
          if (confirm !== newPassword) throw new Error('As senhas não coincidem.');
          await send('session/password', 'POST', { currentPassword, newPassword });
          close();
          toast('Senha alterada. Outras sessões encerradas.');
        }}
      >
        <small>A alteração encerra suas outras sessões.</small>
        <label>
          Senha atual
          <input type="password" name="currentPassword" autoComplete="current-password" required />
        </label>
        <NewPassword />
      </ActionForm>
    );
  return (
    <Modal title="Segurança da conta" close={close} busy={action.busy}>
      <button onClick={() => change(true)}>Alterar senha</button>
      <h3>Sessões ativas</h3>
      <small>Confira o navegador e a hora de entrada. Encerre sessões que você não reconhece.</small>
      <p role="alert">{error || action.error?.message}</p>
      {data?.map((d) => (
        <div key={d.id} className="device-row">
          <strong>{d.device}</strong>
          {d.current ? (
            <b>Neste navegador</b>
          ) : (
            <button
              className="secondary"
              disabled={action.busy}
              onClick={() =>
                action.run(async () => {
                  await send('session/devices/' + d.id, 'DELETE');
                  refresh();
                  toast('Sessão encerrada.');
                })
              }
            >
              Encerrar sessão
            </button>
          )}
          <small>
            Entrada em {localTime(d.startedAt)} · Expira em {localTime(d.expiresAt)}
          </small>
        </div>
      ))}
    </Modal>
  );
}

interface SystemStatus {
  database: string;
  backup: { status: 'disabled' | 'pending' | 'verified' | 'failed'; verifiedAt: string | null };
}
const statuses = {
  disabled: 'Não configurado',
  pending: 'Aguardando primeira cópia',
  verified: 'Verificado',
  failed: 'Falha na verificação',
};
export function SystemHealth() {
  const { data, error, refresh } = useQuery(
    'admin/status',
    (s) => get<SystemStatus>('admin/status', s),
    true
  );
  return (
    <section className="box system-health">
      <div className="buttons">
        <h2>Saúde do sistema</h2>
        <button className="secondary" onClick={refresh}>
          Verificar agora
        </button>
      </div>
      {error && <p role="alert">{error}</p>}
      {data && !error && (
        <div className="health-results">
          <div>
            <small>Banco de dados</small>
            <strong className={data.database === 'Healthy' ? 'ok' : 'danger'}>
              {data.database === 'Healthy' ? 'Disponível' : 'Indisponível'}
            </strong>
          </div>
          <div>
            <small>Backup diário</small>
            <strong
              className={
                data.backup.status === 'verified' ? 'ok' : data.backup.status === 'failed' ? 'danger' : ''
              }
            >
              {statuses[data.backup.status]}
            </strong>
            {data.backup.verifiedAt && (
              <small>Última verificação em {localTime(data.backup.verifiedAt)}</small>
            )}
          </div>
        </div>
      )}
    </section>
  );
}
