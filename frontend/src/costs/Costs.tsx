import { useState } from 'react';
import { Link, useSearchParams } from 'react-router';
import { get } from '../api';
import { localTime, number, period, preset } from '../format';
import { fields, Refresh, Search, useQuery } from '../shared';
import { Pagination } from '../yard/Pagination';
import { tabs, type Tab, type Report, money, route, efficiency, exportCosts } from './model';
import { Summary } from './Summary';
import TripLedger from './TripLedger';
import '../styles/costs.css';

function Listing({ data, dates }: { data: Report; dates: string }) {
  const [tab, select] = useState<Tab>('trips');
  const [search, filter] = useState('');
  const [page, change] = useState(1);
  const all =
    tab === 'trips'
      ? data.trips.map((t) => ({
          key: t.id,
          title: t.plate + ' · #' + t.id,
          note: route(t) + ' · ' + localTime(t.departedAt),
          to: '/custos.html?' + dates + '&trip=' + t.id,
          values: [
            t.completedAt ? 'Concluída' : 'Em trânsito',
            t.costs.distanceKm != null ? number.format(t.costs.distanceKm) + ' km' : '—',
            money(t.costs.total),
          ],
        }))
      : (tab === 'vehicles'
          ? data.vehicles.map((v) => ({ name: v.plate + ' · #' + v.truckId, totals: v.totals }))
          : data.routes.map((r) => ({ name: route(r), totals: r.totals }))
        ).map(({ name, totals: t }, index) => ({
          key: index,
          title: name,
          note:
            t.trips +
            (t.trips === 1 ? ' viagem' : ' viagens') +
            ' · ' +
            (t.distanceKm ? number.format(t.distanceKm) + ' km' : 'Sem distância registrada'),
          to: null,
          values: [efficiency(t.kmPerLiter), money(t.costPerKm), money(t.costPerDelivery), money(t.total)],
        }));
  const term = search.toLowerCase().replaceAll('-', '').trim();
  const rows = all.filter((r) => (r.title + ' ' + r.note).toLowerCase().replaceAll('-', '').includes(term));
  const current = Math.min(page, Math.max(1, Math.ceil(rows.length / 20)));
  const headings =
    tab === 'trips'
      ? ['Situação', 'Distância', 'Custo total']
      : ['Consumo', 'R$/km', 'R$/entrega', 'Custo total'];
  return (
    <section className="box cost-list">
      <div className="cost-tools">
        <div className="buttons" role="group" aria-label="Agrupar custos">
          {Object.entries(tabs).map(([key, title]) => (
            <button
              className="secondary"
              key={key}
              aria-pressed={tab === key}
              onClick={() => {
                select(key as Tab);
                filter('');
                change(1);
              }}
            >
              {title}
            </button>
          ))}
        </div>
        <Search
          value={search}
          placeholder="Filtrar lista"
          onChange={(value) => {
            filter(value);
            change(1);
          }}
        />
        <button
          className="secondary"
          disabled={!all.length}
          onClick={() => {
            const range = new URLSearchParams(dates);
            exportCosts(data, tab, range.get('first')!, range.get('last')!);
          }}
        >
          Exportar período em CSV
        </button>
      </div>
      <Pagination page={current} size={20} total={rows.length} change={change} />
      <div className="cost-table" data-view={tab}>
        <div className="cost-row cost-head" aria-hidden="true">
          <span>{tabs[tab]}</span>
          {headings.map((h) => (
            <span key={h}>{h}</span>
          ))}
        </div>
        {rows.slice((current - 1) * 20, current * 20).map((row) => (
          <div key={tab + row.key} className="cost-row">
            <div>
              {row.to ? <Link to={row.to}>{row.title} →</Link> : <strong>{row.title}</strong>}
              <small>{row.note}</small>
            </div>
            {row.values.map((value, i) => (
              <span key={headings[i]}>
                <small>{headings[i]}</small>
                {value}
              </span>
            ))}
          </div>
        ))}
        {!rows.length && (
          <p className="empty">
            {term ? 'Nenhum resultado neste filtro.' : 'Nenhuma viagem com saída no período.'}
          </p>
        )}
      </div>
    </section>
  );
}

function ReportPage({ first, last }: { first: string; last: string }) {
  const [, change] = useSearchParams();
  const dates = new URLSearchParams({ first, last }).toString();
  const { data, error, updated, refresh } = useQuery(
    dates,
    async (signal) => {
      const params = new URLSearchParams(period(first, last));
      return get<Report>('costs?' + params, signal);
    },
    true
  );
  return (
    <main className="workspace">
      <title>Custos de viagem · TruckYard</title>
      <header className="page-header">
        <div>
          <h1>Custos de viagem</h1>
          <Refresh updated={updated} refresh={refresh} />
        </div>
        <div className="buttons">
          <Link to="/relatorios.html">Relatório da operação →</Link>
          <Link to="/financeiro.html">Financeiro →</Link>
        </div>
      </header>
      <form
        className="box cost-dates"
        onSubmit={(e) => {
          e.preventDefault();
          change(fields(e.currentTarget));
        }}
      >
        <label>
          Saída a partir de
          <input type="date" name="first" required defaultValue={first} />
        </label>
        <label>
          Até
          <input type="date" name="last" required defaultValue={last} />
        </label>
        <button>Consultar</button>
        <small>
          Datas locais da saída, inclusive. Abra a viagem pela placa para conferir despesas e quilometragem.
        </small>
      </form>
      <p role="alert">{error}</p>
      {data ? (
        <>
          <Summary data={data.totals} />
          <Listing data={data} dates={dates} />
        </>
      ) : (
        !error && 'Consultando custos…'
      )}
    </main>
  );
}

export default function Costs() {
  const [params] = useSearchParams();
  const defaults = preset(30);
  const first = params.get('first') || defaults.first;
  const last = params.get('last') || defaults.last;
  const id = Number(params.get('trip'));
  const finance = params.get('finance');
  const back = finance
    ? '/financeiro.html?' + finance
    : '/custos.html?' + new URLSearchParams({ first, last });
  return id ? <TripLedger id={id} back={back} /> : <ReportPage first={first} last={last} />;
}
