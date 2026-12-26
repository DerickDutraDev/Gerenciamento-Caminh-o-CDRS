import { Link, useSearchParams } from 'react-router';
import { get } from '../api';
import { Refresh, useAccount, useQuery } from '../shared';
import { Pagination } from '../yard/Pagination';
import { action, categories, description, label, type Item } from './items';
import '../styles/operations.css';

interface Page {
  items: Item[];
  page: number;
  total: number;
  size: number;
  plate: string | null;
  counts: Record<string, number> | null;
}

function Result({ item, history }: { item: Item; history: boolean }) {
  const { session } = useAccount();
  const [name, to] = action(item, session.role === 'Gestor');
  const detail = description(item);
  return (
    <li className={'op-item ' + item.kind}>
      <div className="op-type">
        <span>{label(item)}</span>
        {item.tripId && <small>Viagem #{item.tripId}</small>}
      </div>
      <div className="op-text">
        <strong>{item.title}</strong>
        {detail && <small>{detail}</small>}
      </div>
      {!history && (
        <div>
          {item.truckId ? (
            <Link
              className="op-history"
              to={'?truck=' + item.truckId}
              aria-label={'Histórico de ' + item.plate}
            >
              <i aria-hidden="true" className="icon history" />
              {item.plate}
            </Link>
          ) : (
            <small>Sem vínculo</small>
          )}
        </div>
      )}
      <Link
        className="op-action"
        to={to}
        aria-label={name + ' · ' + [item.plate, item.title].filter(Boolean).join(' · ')}
      >
        {name}
      </Link>
    </li>
  );
}

export default function Operations() {
  const [params, change] = useSearchParams();
  const q = params.get('q')?.trim() ?? '';
  const kind = params.get('kind') ?? '';
  const truck = Number(params.get('truck'));
  const page = Number(params.get('page')) || 1;
  const pending = !q && !truck;
  const query = new URLSearchParams({ page: String(page) });
  if (q) query.set('q', q);
  else if (kind && pending) query.set('kind', kind);
  const path = 'operations/' + (truck ? 'history/' + truck : q ? 'search' : 'pending') + '?' + query;
  const { data, error, updated, refresh } = useQuery(path, (signal) => get<Page>(path, signal), true);
  const heading = truck
    ? 'Histórico de ' + (data?.plate ?? 'veículo #' + truck)
    : q
      ? 'Busca global'
      : 'Central de pendências';
  const section = categories.find(([key]) => kind === key)?.[1] ?? 'Todas as pendências';
  return (
    <main className="workspace">
      <title>{heading + ' · TruckYard'}</title>
      <header className="page-header">
        <div>
          <h1>{heading}</h1>
          <Refresh updated={updated} refresh={refresh} />
        </div>
        {!pending && <Link to="/operacao.html">Voltar às pendências</Link>}
      </header>
      <form
        className="op-search"
        role="search"
        onSubmit={(e) => {
          e.preventDefault();
          const value = String(new FormData(e.currentTarget).get('term')).trim();
          change(value ? { q: value } : {});
        }}
      >
        <label className="search">
          <i className="icon search-icon" aria-hidden="true" />
          <input
            id="global-search"
            aria-label="Busca global"
            name="term"
            type="search"
            defaultValue={q}
            maxLength={100}
            placeholder="Busca global"
            aria-describedby="search-help"
          />
        </label>
        <button>Buscar</button>
        <small id="search-help">Busque por placa, modelo, motorista, rota, viagem (#123) ou NF-e.</small>
      </form>
      {pending && (
        <div className="op-filters" role="group" aria-label="Filtrar pendências">
          {categories.map(([key, title, icon]) => (
            <button
              key={key}
              className={'box op-filter ' + key}
              aria-pressed={kind === key}
              onClick={() => change(kind === key ? {} : { kind: key })}
            >
              <i aria-hidden="true" className={'icon ' + icon} />
              <span>{title}</span>
              <strong>{data ? (data.counts?.[key] ?? 0) : '—'}</strong>
            </button>
          ))}
        </div>
      )}
      <section className="box op-list" aria-label={heading}>
        <div className="op-heading">
          <h2>{truck ? 'Eventos mais recentes' : q ? 'Resultados para “' + q + '”' : section}</h2>
          {pending && kind && <Link to="/operacao.html">Limpar filtro</Link>}
          <small role="status">
            {data ? data.total + (data.total === 1 ? ' registro' : ' registros') : !error && 'Consultando…'}
          </small>
        </div>
        {error && <p role="alert">{error}</p>}
        {data && (
          <>
            <Pagination
              {...data}
              change={(n) => {
                const next = new URLSearchParams(params);
                next.set('page', String(n));
                change(next);
              }}
            />
            {data.items.length ? (
              <ol className={truck ? 'op-timeline' : ''}>
                {data.items.map((item) => (
                  <Result key={item.kind + item.id} item={item} history={!!truck} />
                ))}
              </ol>
            ) : (
              <div className="empty">
                <i
                  className={'icon ' + (q ? 'search-icon' : truck ? 'history' : 'grid')}
                  aria-hidden="true"
                />
                <strong>
                  {truck
                    ? 'Nenhum evento registrado'
                    : q
                      ? 'Nenhum resultado'
                      : 'Nenhuma pendência' + (kind ? ' neste filtro' : '')}
                </strong>
                {q && (
                  <span>Confira a placa, o motorista, a rota, o número da viagem ou a chave da NF-e.</span>
                )}
              </div>
            )}
          </>
        )}
      </section>
    </main>
  );
}
