import { Link } from 'react-router';
import { useState } from 'react';
import { get } from '../api';
import { preset, duration, number, percent, period } from '../format';
import { Metrics, useQuery } from '../shared';
import { results, type Report, type Result, type Dispatch, type Range } from './types';
import Breakdown from '../Breakdown';
import History from './History';
import { exportActivity } from './csv';
import '../styles/reports.css';

const colors: Record<Result, string> = {
  delivered: '#0caa87',
  partial: '#ecab32',
  refused: '#db5970',
  returned: '#916adc',
  pending: '#91a3bb',
};
function Summary({
  dispatch: d,
  selected,
  select,
}: {
  dispatch: Dispatch;
  selected?: Result;
  select: (key?: Result) => void;
}) {
  return (
    <div className="dispatch">
      <section className="box" id="occupancy">
        <h2>Ocupação na saída</h2>
        <small>Peso embarcado sobre a capacidade medida</small>
        <strong id="utilization">{percent(d.occupancyPercent)}</strong>
        <div className="bar" aria-hidden="true">
          <span style={{ width: (d.occupancyPercent ?? 0) + '%' }} />
        </div>
        <p id="weights">
          {d.measuredExits
            ? number.format(d.loadedKg) + ' kg de ' + number.format(d.capacityKg) + ' kg disponíveis'
            : 'Sem medição de capacidade'}
        </p>
        {d.measuredExits > 0 && (
          <div className="spare">
            <span>Capacidade livre</span>
            <b>{number.format(d.capacityKg - d.loadedKg)} kg</b>
          </div>
        )}
        <small id="coverage">
          Saídas com medição · {d.measuredExits} de {d.departures.length}
        </small>
      </section>
      <section className="box" id="deliveryStats">
        <div className="chart-heading">
          <h2>Resultado das entregas</h2>
          {selected && (
            <button className="secondary reset-filter" onClick={() => select()}>
              Limpar resultado
            </button>
          )}
        </div>
        <small id="totalCargo">
          {d.deliveries.total
            ? 'Escolha um resultado para filtrar as saídas.'
            : 'Nenhuma carga vinculada a saídas no período.'}
        </small>
        <Breakdown
          id="outcomes"
          unit="Cargas"
          selected={selected}
          onChange={select}
          items={results.map(([key, label]) => ({
            key,
            label,
            color: colors[key],
            count: d.deliveries[key],
            share: d.deliveries[`${key}Percent`],
          }))}
        />
      </section>
    </div>
  );
}
function Time({ value, count, label }: { value: number | null; count: number; label: string }) {
  return (
    <td data-label={label}>
      {duration(value)}
      {!!count && <small>{count === 1 ? '1 medição' : count + ' medições'}</small>}
    </td>
  );
}
function Results({ report: { total: t, dispatch, vehicles }, range }: { report: Report; range: Range }) {
  const [result, setResult] = useState<Result>();
  return (
    <div id="results">
      <Metrics
        items={[
          ['enter', 'Entradas', t.entries],
          ['exit', 'Saídas', t.exits],
          ['truck', 'Média no pátio', duration(t.averageYardSeconds)],
          ['parcel', 'Média de carga', duration(t.averageLoadingSeconds)],
        ]}
      />
      <Summary dispatch={dispatch} selected={result} select={setResult} />
      <History
        departures={dispatch.departures}
        range={range}
        result={result}
        clearResult={() => setResult(undefined)}
      />
      <section className="box" id="activity">
        <div className="heading">
          <h2>Atividade por veículo</h2>
          <small id="counts">
            {t.stays === 1 ? '1 permanência' : t.stays + ' permanências'} ·{' '}
            {t.loads === 1 ? '1 carregamento' : t.loads + ' carregamentos'}
          </small>
          <button
            id="export"
            className="secondary"
            disabled={!vehicles.length}
            onClick={() => exportActivity(vehicles, range.first, range.last)}
          >
            <i className="icon report" />
            CSV por veículo
          </button>
        </div>
        <div className="scroll">
          <table>
            <thead>
              <tr>
                <th>Placa</th>
                <th>Entradas</th>
                <th>Saídas</th>
                <th>Permanência média</th>
                <th>Carga média</th>
                <th>Retornos</th>
                <th>Atrasos¹</th>
              </tr>
            </thead>
            <tbody>
              {vehicles.map((v) => (
                <tr key={v.plate}>
                  <td>{v.plate}</td>
                  <td data-label="Entradas">{v.entries}</td>
                  <td data-label="Saídas">{v.exits}</td>
                  <Time label="Permanência média" value={v.averageYardSeconds} count={v.stays} />
                  <Time label="Carga média" value={v.averageLoadingSeconds} count={v.loads} />
                  <td data-label="Retornos">{v.returns}</td>
                  <td data-label="Atrasos¹" className={v.lateReturns ? 'danger' : ''}>
                    {v.forecasts ? v.lateReturns + ' de ' + v.forecasts : '—'}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
        {!vehicles.length && <div className="empty">Nenhuma atividade registrada neste período.</div>}
        <div className="notes">
          <p>
            As médias consideram a duração completa das atividades encerradas no período. O traço indica falta
            de medições.
          </p>
          <p>¹ Retornos em atraso sobre o total de retornos com previsão.</p>
        </div>
      </section>
    </div>
  );
}
export default function Reports() {
  const [draft, setDraft] = useState(() => preset(7));
  const [days, setDays] = useState(7);
  const [range, setRange] = useState(draft);
  const [revision, change] = useState(0);
  function apply(next: Range) {
    setRange(next);
    change((v) => v + 1);
  }
  const { data, error } = useQuery(String(revision), async (signal) => {
    const query = new URLSearchParams(period(range.first, range.last));
    return get<Report>('dashboard/report?' + query, signal);
  });
  return (
    <main className="workspace">
      <title>Relatórios · TruckYard</title>
      <header className="page-header">
        <div>
          <h1>Relatório da operação</h1>
          <small id="period" role="status">
            {data
              ? range.first.split('-').reverse().join('/') +
                ' a ' +
                range.last.split('-').reverse().join('/') +
                ' · hora local'
              : error
                ? ''
                : 'Consultando…'}
          </small>
        </div>
        <div className="buttons">
          <Link to={'/custos.html?' + new URLSearchParams({ first: range.first, last: range.last })}>
            Custos de viagem
          </Link>
          <Link to="/dashboard.html">Ver painel ao vivo →</Link>
        </div>
      </header>
      <form
        className="box"
        id="range"
        onSubmit={(e) => {
          e.preventDefault();
          apply(draft);
        }}
      >
        <label>
          De
          <input
            type="date"
            name="start"
            required
            value={draft.first}
            onChange={(e) => {
              setDays(0);
              setDraft({ ...draft, first: e.target.value });
            }}
          />
        </label>
        <label>
          Até
          <input
            type="date"
            name="end"
            required
            value={draft.last}
            onChange={(e) => {
              setDays(0);
              setDraft({ ...draft, last: e.target.value });
            }}
          />
        </label>
        <button>Consultar</button>
        <div className="buttons">
          {[1, 7, 30].map((n) => (
            <button
              className="plain"
              type="button"
              key={n}
              data-days={n}
              aria-pressed={n === days}
              onClick={() => {
                const next = preset(n);
                setDays(n);
                setDraft(next);
                apply(next);
              }}
            >
              {n === 1 ? 'Hoje' : n + ' dias'}
            </button>
          ))}
        </div>
      </form>
      <p id="notice" role="alert">
        {error}
      </p>
      {data && <Results report={data} range={range} />}
    </main>
  );
}
