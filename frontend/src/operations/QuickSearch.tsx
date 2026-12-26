import { useEffect, useState } from 'react';
import { createPortal } from 'react-dom';
import { Link, useLocation, useNavigate } from 'react-router';
import { get } from '../api';
import { Modal, useAccount, useQuery } from '../shared';
import { action, label, type Item } from './items';

function SearchDialog({ close }: { close: () => void }) {
  const { session } = useAccount();
  const navigate = useNavigate();
  const [input, setInput] = useState('');
  const [term, setTerm] = useState('');
  const value = input.trim();
  useEffect(() => {
    const timer = window.setTimeout(() => setTerm(value), 250);
    return () => window.clearTimeout(timer);
  }, [value]);
  const path = 'operations/search?q=' + encodeURIComponent(term);
  const { data, error } = useQuery(value && value === term ? path : null, (signal) =>
    get<{ items: Item[]; total: number }>(path, signal)
  );
  return (
    <Modal id="quick-search" title="Busca global" close={close}>
      <form
        role="search"
        onSubmit={(e) => {
          e.preventDefault();
          if (value) navigate('/operacao.html?q=' + encodeURIComponent(value));
        }}
      >
        <label>
          Placa, motorista, viagem ou documento
          <input
            type="search"
            maxLength={100}
            autoComplete="off"
            value={input}
            onKeyDown={(event) => {
              if (event.key === 'Escape') {
                event.preventDefault();
                close();
              }
            }}
            onChange={(e) => setInput(e.target.value)}
            aria-describedby="quick-status"
          />
        </label>
        <small id="quick-status" role="status">
          {!value
            ? 'Digite uma placa, nome, rota, arquivo ou chave de NF-e.'
            : error
              ? ''
              : !data
                ? 'Buscando…'
                : !data.total
                  ? 'Nenhum resultado.'
                  : data.total > 5
                    ? 'Exibindo 5 de ' + data.total + ' resultados.'
                    : data.total === 1
                      ? '1 resultado.'
                      : data.total + ' resultados.'}
        </small>
        {error && <p role="alert">{error}</p>}
        {data && data.total > 0 && (
          <ul>
            {data.items.slice(0, 5).map((item) => {
              const [name, to] = action(item, session.role === 'Gestor');
              return (
                <li key={item.kind + item.id}>
                  <Link to={to}>
                    <strong>{item.title}</strong>
                    <small>
                      {[label(item), item.plate, item.tripId && 'Viagem #' + item.tripId, name]
                        .filter(Boolean)
                        .join(' · ')}
                    </small>
                  </Link>
                </li>
              );
            })}
          </ul>
        )}
        <button type="submit" disabled={!value}>
          Ver todos os resultados
        </button>
      </form>
    </Modal>
  );
}

export function QuickSearch() {
  const [open, setOpen] = useState(false);
  const route = useLocation();
  useEffect(() => setOpen(false), [route.key]);
  useEffect(() => {
    function shortcut(event: KeyboardEvent) {
      if (
        !(event.ctrlKey || event.metaKey) ||
        event.altKey ||
        event.shiftKey ||
        event.key.toLowerCase() !== 'k'
      )
        return;
      event.preventDefault();
      if (!event.repeat && !document.querySelector('dialog[open]')) setOpen(true);
    }
    window.addEventListener('keydown', shortcut);
    return () => window.removeEventListener('keydown', shortcut);
  }, []);
  return (
    <>
      <button
        className="quick-open"
        aria-label="Abrir busca global"
        aria-haspopup="dialog"
        aria-keyshortcuts="Control+k Meta+k"
        title="Busca global (Ctrl + K)"
        onClick={() => setOpen(true)}
      >
        <i aria-hidden="true" className="icon search-icon" />
        <span>Buscar</span>
        <kbd>Ctrl K</kbd>
      </button>
      {open && createPortal(<SearchDialog close={() => setOpen(false)} />, document.body)}
    </>
  );
}
