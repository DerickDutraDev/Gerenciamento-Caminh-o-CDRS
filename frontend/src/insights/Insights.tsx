import { useState, type ReactNode } from 'react';
import { Link } from 'react-router';
import { get } from '../api';
import { money, route } from '../costs/model';
import { localTime, number, percent } from '../format';
import { Refresh, Search, useQuery } from '../shared';
import { Pagination } from '../yard/Pagination';
import { countTrips, punctuality, type InsightsReport, type Deviation } from './model';
import Planner from './Planner';
import '../styles/insights.css';

function Listing<T>({
  title,
  note,
  rows,
  find,
  render,
  empty,
}: {
  title: string;
  note: string;
  rows: T[];
  find: (row: T) => string;
  render: (row: T) => ReactNode;
  empty: string;
}) {
  const [q, filter] = useState('');
  const [page, change] = useState(1);
  const normalized = (v: string) => v.trim().toLowerCase().replaceAll('-', '');
  const filtered = rows.filter((row) => normalized(find(row)).includes(normalized(q)));
  const current = Math.min(page, Math.max(1, Math.ceil(filtered.length / 10)));
  return (
    <section className="box analysis-list">
      <div className="list-heading">
        <h2>{title}</h2>
        {(rows.length > 5 || q) && (
          <Search
            placeholder="Filtrar lista"
            value={q}
            onChange={(v) => {
              filter(v);
              change(1);
            }}
          />
        )}
      </div>
      <p>{note}</p>
      <Pagination page={current} size={10} total={filtered.length} change={change} />
      {filtered.slice((current - 1) * 10, current * 10).map(render)}
      {!filtered.length && <p className="empty">{q ? 'Nenhum resultado neste filtro.' : empty}</p>}
    </section>
  );
}

function Comparison({ value, usage = false }: { value: Deviation; usage?: boolean }) {
  const format = usage ? (v: number) => number.format(v) + ' L/100 km' : money;
  return (
    <div className="comparison">
      <div>
        <small>{usage ? 'Consumo' : 'Despesas'}</small>
        <b>{format(value.actual)}</b>
      </div>
      <span className="increase">+{percent(value.changePercent)}</span>
      <small>
        Mediana de {format(value.median)} em {countTrips(value.count)}
      </small>
    </div>
  );
}

const tabs = ['alerts', 'routes', 'vehicles', 'drivers'] as const;
type Tab = (typeof tabs)[number];

function Results({ data, tab }: { data: InsightsReport; tab: Tab }) {
  switch (tab) {
    case 'alerts':
      return (
        <Listing
          title="Desvios de custo e consumo"
          note="Destacamos despesas mais de 30% acima da mediana da rota e consumo estimado mais de 20% acima da mediana do caminhão nessa rota. Usamos os litros abastecidos e de 3 a 10 viagens anteriores à saída."
          rows={data.alerts}
          find={(a) => a.plate + ' ' + route(a) + ' #' + a.tripId}
          empty="Nenhum desvio identificado com o histórico disponível."
          render={(a) => (
            <article className="analysis-row" key={a.tripId}>
              <div>
                <Link to={'/custos.html?trip=' + a.tripId}>
                  {a.plate} · #{a.tripId} →
                </Link>
                <strong>{route(a)}</strong>
                <small>Saída em {localTime(a.departure)}</small>
              </div>
              {a.expense && <Comparison value={a.expense} />}
              {a.consumption && <Comparison value={a.consumption} usage />}
            </article>
          )}
        />
      );
    case 'routes':
      return (
        <Listing
          title="Custo previsto por rota"
          note="Estimamos pela mediana das últimas 3 a 10 viagens com despesas. Há prejuízo recorrente quando pelo menos 2 das últimas 3 viagens com frete e despesas deram prejuízo."
          rows={data.routes}
          find={route}
          empty="Ainda não há rotas concluídas."
          render={(r) => (
            <article key={r.tripId} className="analysis-row">
              <div>
                <b>{route(r)}</b>
                <small>{countTrips(r.trips)} no período</small>
              </div>
              <div>
                <small>Custo estimado</small>
                <b>{r.estimate.median == null ? 'Histórico insuficiente' : money(r.estimate.median)}</b>
                <small>{countTrips(r.estimate.count)} com despesas</small>
              </div>
              <div>
                {r.recurringLoss && <span className="increase">Prejuízo recorrente</span>}
                <small>
                  {r.recentResults
                    ? r.losses + ' de ' + r.recentResults + ' com prejuízo'
                    : 'Sem resultado apurado'}
                </small>
                <Link to={'/custos.html?trip=' + r.tripId}>Última viagem →</Link>
              </div>
            </article>
          )}
        />
      );
    case 'vehicles':
      return (
        <Listing
          title="Caminhões por resultado acumulado"
          note="Do maior para o menor resultado. Incluímos apenas viagens com frete e despesas lançadas. A margem é o resultado dividido pela receita dessas viagens."
          rows={data.vehicles}
          find={(v) => v.plate + ' #' + v.truckId}
          empty="Registre fretes e despesas para comparar os caminhões."
          render={(v) => (
            <article key={v.truckId} className="analysis-row">
              <div>
                <b>
                  {v.plate} · #{v.truckId}
                </b>
                <small>
                  {v.included} de {countTrips(v.trips)} no cálculo
                </small>
              </div>
              <div>
                <small>Resultado</small>
                <b className={v.profit < 0 ? 'loss' : 'gain'}>{money(v.profit)}</b>
              </div>
              <div>
                <small>Margem</small>
                <b>{percent(v.margin)}</b>
              </div>
            </article>
          )}
        />
      );
    case 'drivers':
      return (
        <Listing
          title="Atividade dos motoristas"
          note={
            'Usamos o motorista da saída e apenas prazos de retorno informados pela equipe. ' +
            (data.withoutDriver ? countTrips(data.withoutDriver) + ' sem identificação na saída.' : '')
          }
          rows={data.drivers}
          find={(d) => d.name + ' #' + d.driverId}
          empty="Nenhuma viagem concluída com motorista identificado."
          render={(d) => (
            <article className="analysis-row" key={d.driverId}>
              <div>
                <b>
                  {d.name} · #{d.driverId}
                </b>
                <small>{countTrips(d.trips)}</small>
              </div>
              <div>
                <small>Distância registrada</small>
                <b>{d.measured ? number.format(d.distanceKm) + ' km' : '—'}</b>
                <small>{countTrips(d.measured)} com leituras</small>
              </div>
              <div>
                <small>Retornos no prazo</small>
                <b>{percent(punctuality(d))}</b>
                <small>{d.scheduled ? d.onTime + ' de ' + d.scheduled : 'Sem prazo informado'}</small>
              </div>
            </article>
          )}
        />
      );
  }
}

function Analysis({ data }: { data: InsightsReport }) {
  const [tab, select] = useState<Tab>(data.alerts.length ? 'alerts' : 'routes');
  const lossCount = data.routes.filter((r) => r.recurringLoss).length;
  const cards = {
    alerts: ['Desvios', data.alerts.length, 'Viagens para conferir', 'history'],
    routes: ['Rotas', data.routes.length, lossCount + ' com prejuízo recorrente', 'route'],
    vehicles: ['Caminhões', data.vehicles.length, 'Com resultado apurado', 'truck'],
    drivers: ['Motoristas', data.drivers.length, 'Com viagens concluídas', 'person'],
  } as const;
  return (
    <>
      <div className="analysis-cards" role="group" aria-label="Analisar por">
        {tabs.map((key) => {
          const [label, value, hint, icon] = cards[key];
          return (
            <button
              type="button"
              className="box"
              key={key}
              aria-pressed={tab === key}
              aria-controls="analysis-results"
              onClick={() => {
                select(key);
                const results = document.getElementById('analysis-results');
                if (results && results.getBoundingClientRect().top > window.innerHeight - 170)
                  results.scrollIntoView({ block: 'start' });
              }}
            >
              <span>
                <i className={'icon ' + icon} aria-hidden="true" />
                {label}
              </span>
              <strong>{number.format(value)}</strong>
              <small>{hint}</small>
            </button>
          );
        })}
      </div>
      <Planner routes={data.routes} />
      <div id="analysis-results">
        <Results key={tab} tab={tab} data={data} />
      </div>
    </>
  );
}

export default function Insights() {
  const { data, error, updated, refresh } = useQuery(
    'insights',
    (s) => get<InsightsReport>('insights', s),
    true
  );
  return (
    <main className="workspace">
      <title>Análises · TruckYard</title>
      <header className="page-header">
        <div>
          <h1>Análise da operação</h1>
          <Refresh updated={updated} refresh={refresh} />
        </div>
        <div className="analysis-period">
          <strong>{data ? countTrips(data.trips) : 'Viagens'}</strong> com retorno nos últimos 365 dias
        </div>
      </header>
      <p role="alert">{error}</p>
      {data ? <Analysis data={data} /> : !error && 'Consultando histórico…'}
    </main>
  );
}
