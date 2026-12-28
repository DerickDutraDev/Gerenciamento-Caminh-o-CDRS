import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { localTime, percent } from '../format';
import { money, route } from '../costs/model';
import { Search } from '../shared';
import { Pagination } from '../yard/Pagination';
import { downloadCsv } from '../reports/csv';
import { collectionState, due, months, type Report, type Line, tabs, type Tab } from './model';

export function Breakdown({ data, tab }: { data: Report; tab: Tab }) {
  const groups =
    tab === 'monthly'
      ? data.monthly.map((m) => ({ name: months[m.month - 1], totals: m.totals }))
      : tab === 'vehicles'
        ? data.vehicles.map((v) => ({ name: v.plate + ' · #' + v.truckId, totals: v.totals }))
        : data.routes.map((r) => ({ name: route(r), totals: r.totals }));
  const peak = groups.reduce((max, g) => Math.max(max, g.totals.revenue, g.totals.costs), 1);
  return (
    <div className="finance-table">
      <div className="finance-row finance-head" aria-hidden="true">
        <span>{tab === 'monthly' ? 'Mês de saída' : tabs[tab]}</span>
        <span>Incluídas / total</span>
        <span>Receita</span>
        <span>Despesas</span>
        <span>Resultado</span>
        <span>Margem</span>
      </div>
      <Listing
        items={groups}
        title={(g) => g.name}
        render={({ name, totals: t }) => (
          <div className="finance-row" key={name}>
            <div>
              <b>{name}</b>
              {t.included > 0 && (
                <div aria-hidden="true" className="finance-bars">
                  <i style={{ width: (100 * t.revenue) / peak + '%' }} />
                  <i style={{ width: (100 * t.costs) / peak + '%' }} />
                </div>
              )}
            </div>
            <span>
              <small>Incluídas / total</small>
              {t.included} / {t.trips}
            </span>
            <span>
              <small>Receita</small>
              {money(t.included ? t.revenue : null)}
            </span>
            <span>
              <small>Despesas</small>
              {money(t.included ? t.costs : null)}
            </span>
            <span className={(t.profit ?? 0) < 0 ? 'negative' : 'positive'}>
              <small>Resultado</small>
              <b>{money(t.profit)}</b>
            </span>
            <span>
              <small>Margem</small>
              {percent(t.margin)}
            </span>
          </div>
        )}
      />
    </div>
  );
}

function Listing<T>({
  items,
  title,
  render,
}: {
  items: T[];
  title: (item: T) => string;
  render: (item: T) => React.ReactNode;
}) {
  const [search, filter] = useState('');
  const [page, change] = useState(1);
  const normalize = (v: string) => v.toLowerCase().replaceAll('-', '').trim();
  const rows = items.filter((item) => normalize(title(item)).includes(normalize(search)));
  const current = Math.min(page, Math.max(1, Math.ceil(rows.length / 20)));
  return (
    <>
      {(items.length > 12 || search) && (
        <Search
          value={search}
          placeholder="Filtrar lista"
          onChange={(v) => {
            filter(v);
            change(1);
          }}
        />
      )}
      <Pagination page={current} size={20} total={rows.length} change={change} />
      {rows.slice((current - 1) * 20, current * 20).map(render)}
      {!rows.length && (
        <p className="empty">{search ? 'Nenhum resultado neste filtro.' : 'Nenhuma viagem nesta seleção.'}</p>
      )}
    </>
  );
}

export function exportTrips(trips: Line[], name: string) {
  downloadCsv(
    name,
    [
      'Viagem',
      'Placa',
      'Origem',
      'Destino',
      'Saída',
      'Cliente',
      'Vencimento',
      'Situação',
      'Frete (R$)',
      'Recebido (R$)',
      'Em aberto (R$)',
      'Despesas (R$)',
      'Resultado (R$)',
      'Margem (%)',
    ],
    trips.map((t) => {
      const b = t.balance;
      return [
        t.id,
        t.plate,
        t.origin,
        t.destination,
        localTime(t.departedAt),
        t.customer,
        due(b.dueDate),
        collectionState(b),
        b.freight,
        b.received,
        b.outstanding,
        b.costs,
        b.profit,
        b.margin,
      ];
    })
  );
}

export function Trips({ trips, receivables = false }: { trips: Line[]; receivables?: boolean }) {
  const [params] = useSearchParams();
  return (
    <Listing
      items={trips}
      title={(t) => [t.id, t.plate, route(t), t.customer].join(' ')}
      render={(t) => {
        const b = t.balance;
        const target = new URLSearchParams({
          trip: String(t.id),
          finance: params.toString() || 'view=trips',
        });
        return (
          <div className="finance-row trip-line" key={t.id}>
            <div>
              <Link to={'/custos.html?' + target}>
                {t.plate} · #{t.id} →
              </Link>
              <small>
                {route(t)} · {localTime(t.departedAt)}
              </small>
            </div>
            <div>
              <b>{t.customer}</b>
              <small className={b.overdue ? 'negative' : ''}>
                {collectionState(b)} {b.dueDate && ' · ' + due(b.dueDate)}
              </small>
            </div>
            <span>
              <small>Frete</small>
              {money(b.freight)}
            </span>
            <span>
              <small>{receivables ? 'Recebido' : 'Despesas'}</small>
              {money(receivables ? b.received : b.costs)}
            </span>
            <span className={b.overdue ? 'negative' : ''}>
              <small>Em aberto</small>
              <b>{money(b.outstanding)}</b>
            </span>
            {!receivables && (
              <span className={b.loss ? 'negative' : ''}>
                <small>Resultado</small>
                <b>{b.completed ? money(b.profit) : 'Em trânsito'}</b>
              </span>
            )}
          </div>
        );
      }}
    />
  );
}
