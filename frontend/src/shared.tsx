import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useState,
  useRef,
  useEffectEvent,
  type ReactNode,
} from 'react';
import { ApiError, message } from './api';
import { statuses, type Status, type UserSession } from './model';
type Toast = (text: string, error?: boolean) => void;
export const Context = createContext<{
  session: UserSession;
  toast: Toast;
  setYard: (name: string) => void;
  hash: string;
} | null>(null);
export function useAccount() {
  const value = useContext(Context);
  if (!value) throw new Error('Sessão indisponível');
  return value;
}

export function useQuery<T>(key: string | null, load: (signal: AbortSignal) => Promise<T>, poll = false) {
  const [result, setResult] = useState<{ key: string; data?: T; updated?: Date; error?: string }>();
  const [revision, setRevision] = useState(0);
  const refresh = useCallback(() => setRevision((v) => v + 1), []);
  const fetchData = useEffectEvent(load);
  useEffect(() => {
    if (key === null) return;
    const controller = new AbortController();
    const { signal } = controller;
    fetchData(signal)
      .then((data) => {
        if (!signal.aborted) setResult({ key, data, updated: new Date() });
      })
      .catch((error) => {
        if (!signal.aborted)
          setResult((previous) => ({
            ...(previous?.key === key ? previous : {}),
            key,
            error: message(error),
          }));
      });
    return () => controller.abort();
  }, [key, revision]);
  useEffect(() => {
    if (!poll) return;
    const update = () => {
      if (!document.hidden && !document.querySelector('dialog[open]')) refresh();
    };
    const onStorage = (e: StorageEvent) => {
      if (e.key === 'yard-update') update();
    };
    const timer = setInterval(update, 30000);
    window.addEventListener('storage', onStorage);
    document.addEventListener('visibilitychange', update);
    return () => {
      clearInterval(timer);
      window.removeEventListener('storage', onStorage);
      document.removeEventListener('visibilitychange', update);
    };
  }, [poll, refresh]);
  return { ...(result?.key === key ? result : undefined), refresh };
}

export function useAction() {
  const [error, setError] = useState<ApiError>();
  const [busy, setBusy] = useState(false);
  const lock = useRef(false);
  async function run(action: () => Promise<unknown>) {
    if (lock.current) return;
    lock.current = true;
    setBusy(true);
    setError(undefined);
    try {
      await action();
    } catch (e) {
      setError(e instanceof ApiError ? e : new ApiError(message(e)));
    } finally {
      lock.current = false;
      setBusy(false);
    }
  }
  return { busy, error, run };
}

export function Modal({
  title,
  close,
  children,
  busy,
  id = 'dialog',
}: {
  title: string;
  close: () => void;
  children: ReactNode;
  busy?: boolean;
  id?: string;
}) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const dialog = ref.current!;
    const trigger = document.activeElement;
    dialog.showModal();
    dialog
      .querySelector<HTMLElement>(
        'input:not(:disabled, [readonly], [type=hidden]),select:not(:disabled),textarea:not(:disabled, [readonly])'
      )
      ?.focus();
    return () => {
      dialog.close();
      if (trigger instanceof HTMLElement && trigger.isConnected) trigger.focus({ preventScroll: true });
    };
  }, []);
  return (
    <dialog
      ref={ref}
      className="box"
      id={id}
      aria-labelledby={id + '-title'}
      aria-busy={busy || undefined}
      onCancel={(e) => {
        e.preventDefault();
        if (!busy) close();
      }}
    >
      <header>
        <h2 id={id + '-title'}>{title}</h2>
        <button
          type="button"
          className="plain"
          id="close"
          aria-label="Fechar"
          disabled={busy}
          onClick={close}
        >
          <i className="icon close" />
        </button>
      </header>
      <div id="content">{children}</div>
    </dialog>
  );
}

export type Fields = Record<string, string>;
export function fields(form: HTMLFormElement): Fields {
  return Object.fromEntries(new FormData(form)) as Fields;
}
export function ActionForm({
  title,
  close,
  label,
  onSave,
  children,
  id,
}: {
  title: string;
  close: () => void;
  label: string;
  onSave: (values: Fields) => Promise<unknown>;
  children: ReactNode | ((error?: ApiError) => ReactNode);
  id?: string;
}) {
  const { busy, error, run } = useAction();
  return (
    <Modal title={title} id={id} close={close} busy={busy}>
      <form
        onSubmit={(e) => {
          e.preventDefault();
          const data = fields(e.currentTarget);
          void run(() => onSave(data));
        }}
      >
        {typeof children === 'function' ? children(error) : children}
        <p role="alert" id="error">
          {error?.message}
        </p>
        <div className="form-actions">
          <button type="button" className="secondary" onClick={close} disabled={busy}>
            Cancelar
          </button>
          <button type="submit" disabled={busy}>
            {busy ? (
              <>
                <span className="spinner" aria-hidden="true" />
                Salvando…
              </>
            ) : (
              label
            )}
          </button>
        </div>
      </form>
    </Modal>
  );
}

export function Refresh({
  updated,
  refresh,
  id = 'refresh',
}: {
  updated?: Date;
  refresh: () => void;
  id?: string;
}) {
  return (
    <button className="update" id={id} title="Atualizar agora" onClick={refresh}>
      <i className="icon refresh" />
      <span>
        {updated
          ? 'Atualizado às ' + updated.toLocaleTimeString('pt-BR', { hour: '2-digit', minute: '2-digit' })
          : 'Atualizar'}
      </span>
    </button>
  );
}
export function Metrics({
  items,
  id = 'metrics',
}: {
  items: [string, string, string | number][];
  id?: string;
}) {
  return (
    <div id={id} className="metrics">
      {items.map(([icon, label, value]) => (
        <div className="metric" key={label}>
          <i className={'icon ' + icon} />
          <div>
            <small>{label}</small>
            <b>{value}</b>
          </div>
        </div>
      ))}
    </div>
  );
}
export function Badge({ status }: { status: Status }) {
  return <span className={'badge ' + status}>{statuses[status]}</span>;
}
export function Search({
  value,
  onChange,
  placeholder = 'Placa ou motorista',
}: {
  value: string;
  onChange: (s: string) => void;
  placeholder?: string;
}) {
  return (
    <label className="search">
      <i className="icon search-icon" />
      <input
        id="search"
        type="search"
        value={value}
        onChange={(e) => onChange(e.target.value)}
        placeholder={placeholder}
        aria-label={placeholder}
      />
    </label>
  );
}
