import { Link, useLocation } from 'react-router';
import { useEffect, useState } from 'react';
import { get } from './api';
import { categories, money, type Category } from './costs/model';
import { names } from './auditFields';
import { statuses, type Status } from './model';
import { asDate, period } from './format';
import { fields, useAction, useQuery } from './shared';
import './styles/audit.css';

type Value = string | boolean | number | null;
interface EventRecord {
  id: number;
  plate: string | null;
  truckId: number | null;
  tripId: number | null;
  actor: string;
  account: string | null;
  action: string;
  reason: string | null;
  occurredAt: string;
  changes: Record<string, { before: Value; after: Value }>;
}
interface Page {
  items: EventRecord[];
  next: number | null;
}
function useTruckId() {
  return new URLSearchParams(useLocation().search).get('truckId');
}
const dateTime = (value: string) =>
  asDate(value).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'medium' });
function format(field: string, value: Value) {
  if (value == null || value === '') return '—';
  if (typeof value === 'boolean') return value ? 'Sim' : 'Não';
  if (field === 'Category') return categories[value as Category] || value;
  if (field === 'Amount') return money(Number(value));
  if (field === 'Status') return statuses[value as Status] || value;
  if (field === 'LicenseExpiresOn' || field === 'DueDate')
    return String(value).split('-').reverse().join('/');
  if (field.endsWith('At') || field === 'Timestamp') return dateTime(String(value));
  return value;
}
function RecordDetails({ item }: { item: EventRecord }) {
  return (
    <details>
      <summary>
        <i className="icon history" />
        <div>
          <strong>{item.action}</strong>
          <small className="subject">
            {[item.plate, item.tripId && 'Viagem #' + item.tripId, item.account]
              .filter(Boolean)
              .join(' · ') || 'Unidade'}
          </small>
        </div>
        <span className="actor">{item.actor}</span>
        <time>{dateTime(item.occurredAt)}</time>
        <i className="icon expand" />
      </summary>
      <div className="body">
        {!!Object.keys(item.changes).length && (
          <div className="change titles">
            <span>Campo</span>
            <span>Antes</span>
            <span>Depois</span>
          </div>
        )}
        <div className="changes">
          {Object.entries(item.changes).map(([field, change]) => (
            <div className="change" key={field}>
              <span>{names[field] || field}</span>
              <span>{format(field, change.before)}</span>
              <span>{format(field, change.after)}</span>
            </div>
          ))}
        </div>
        {item.reason && <p className="reason">Motivo · {item.reason}</p>}
        <small className="reference">
          Registro #{item.id}
          {item.truckId && ' · Veículo #' + item.truckId}
        </small>
      </div>
    </details>
  );
}
function Entries({ query }: { query: string }) {
  const truckId = useTruckId();
  const [page, setPage] = useState<Page>();
  const { data, error } = useQuery(query, (s) => get<Page>('admin/audit?' + query, s));
  const more = useAction();
  useEffect(() => {
    if (data) setPage(data);
  }, [data]);
  const count = page?.items.length;
  return (
    <section className="box">
      <header className="heading">
        <h2 id="heading">{truckId ? 'Histórico do veículo #' + truckId : 'Histórico de alterações'}</h2>
        <small id="count" role="status">
          {count === undefined
            ? error
              ? ''
              : 'Consultando…'
            : count === 1
              ? '1 registro'
              : count + ' registros'}
        </small>
      </header>
      <p role="alert">{error || more.error?.message}</p>
      <div id="events">
        {page?.items.map((item) => (
          <RecordDetails key={item.id} item={item} />
        ))}
        {count === 0 && (
          <div className="empty">
            <i className="icon history" />
            <strong>Nenhum registro encontrado</strong>Confira os filtros ou aguarde novas operações.
          </div>
        )}
      </div>
      {page?.next && (
        <button
          className="secondary"
          id="more"
          disabled={more.busy}
          onClick={() =>
            more.run(async () => {
              const next = await get<Page>('admin/audit?' + query + '&before=' + page.next);
              setPage({ items: [...page.items, ...next.items], next: next.next });
            })
          }
        >
          Carregar anteriores
        </button>
      )}
    </section>
  );
}
export default function Audit() {
  const truckId = useTruckId();
  const [filters, setFilters] = useState({
    query: truckId ? 'truckId=' + encodeURIComponent(truckId) : '',
    revision: 0,
  });
  const [error, setError] = useState('');
  return (
    <main className="workspace">
      <title>Auditoria · TruckYard</title>
      <header className="page-header">
        <div>
          <h1>Auditoria</h1>
          <small>Alterações registradas por usuário, veículo e viagem</small>
        </div>
        <button className="secondary" id="refresh" form="filters">
          <i className="icon refresh" />
          Atualizar
        </button>
      </header>
      <form
        id="filters"
        className="box"
        onSubmit={(e) => {
          e.preventDefault();
          const { plate, actor, tripId, start, end } = fields(e.currentTarget);
          if (start && end && start > end)
            return setError('A data inicial deve ser anterior ou igual à final.');
          setError('');
          const params = new URLSearchParams();
          for (const [key, value] of Object.entries({ truckId, plate, actor, tripId }))
            if (value?.trim()) params.set(key, value.trim());
          if (start) params.set('from', period(start, start).from);
          if (end) params.set('until', period(end, end).until);
          setFilters({ query: params.toString(), revision: filters.revision + 1 });
        }}
      >
        <label>
          Placa
          <input type="search" name="plate" placeholder="Atual ou anterior" />
        </label>
        <label>
          Responsável
          <input type="search" name="actor" placeholder="Usuário" />
        </label>
        <label>
          Viagem
          <input type="number" name="tripId" min="1" placeholder="Número" />
        </label>
        <label>
          De
          <input type="date" name="start" />
        </label>
        <label>
          Até
          <input type="date" name="end" />
        </label>
        <button>Filtrar</button>
        <Link to="/auditoria.html">Limpar</Link>
      </form>
      <p role="alert" id="notice">
        {error}
      </p>
      <Entries key={filters.revision} query={filters.query} />
    </main>
  );
}
