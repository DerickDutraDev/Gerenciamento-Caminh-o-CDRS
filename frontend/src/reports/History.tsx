import { Link } from 'react-router';
import { useState } from 'react';
import { asDate, localTime, number, overdue, percent } from '../format';
import { exportHistory } from './csv';
import { results, type Departure, type Range, type Result } from './types';
const pageSize = 10;
function options(rows: Departure[], byDriver: boolean) {
  const names = new Map<number | string, string>();
  for (const row of rows) {
    const key = byDriver ? (row.driverId ?? 'unknown') : row.truckId;
    if (!names.has(key))
      names.set(
        key,
        byDriver
          ? row.driverId
            ? row.driverName + ' #' + row.driverId
            : 'Sem identificação'
          : row.plate + ' #' + row.truckId
      );
  }
  return [...names]
    .sort((a, b) => a[1].localeCompare(b[1], 'pt-BR'))
    .map(([key, text]) => (
      <option key={key} value={key}>
        {text}
      </option>
    ));
}
function HistoryRow({ item: d }: { item: Departure }) {
  const { tripId, completedAt, expectedReturnAt, deliveries } = d;
  const late = completedAt ? expectedReturnAt && asDate(completedAt) > asDate(expectedReturnAt) : overdue(d);
  const exceptions = results
    .filter(([key]) => key !== 'delivered' && deliveries[key])
    .map(([key, label]) => label + ' ' + deliveries[key]);
  return (
    <tr>
      <td>
        {d.plate}
        <small>{d.driverName || 'Motorista não registrado'}</small>
      </td>
      <td data-label="Saída">{localTime(d.departedAt)}</td>
      <td data-label="Rota">
        {tripId ? (
          <Link to={'/dashboard.html?truck=' + d.truckId + '&trip=' + tripId}>
            {d.origin} → {d.destination} #{tripId}
          </Link>
        ) : (
          'Sem viagem vinculada'
        )}
      </td>
      <td data-label="Ocupação">
        {percent(d.occupancyPercent)}
        {d.loadedKg != null && d.capacityKg != null && (
          <small>
            {number.format(d.loadedKg)} / {number.format(d.capacityKg)} kg
          </small>
        )}
      </td>
      <td data-label="Entregas completas">
        {deliveries.total ? deliveries.delivered + ' de ' + deliveries.total : '—'}
        <small>{exceptions.join(' · ')}</small>
      </td>
      <td data-label="Retorno" className={late ? 'danger' : ''}>
        {!tripId ? (
          '—'
        ) : completedAt ? (
          <>
            {localTime(completedAt)}
            {late && <small>Com atraso</small>}
          </>
        ) : (
          <>
            {late ? 'Em atraso' : 'Em trânsito'}
            <small>{expectedReturnAt ? 'Previsto · ' + localTime(expectedReturnAt) : 'Sem previsão'}</small>
          </>
        )}
      </td>
    </tr>
  );
}
export default function History({
  departures,
  range,
  result,
  clearResult,
}: {
  departures: Departure[];
  range: Range;
  result?: Result;
  clearResult: () => void;
}) {
  const [vehicle, setVehicle] = useState(''),
    [driver, setDriver] = useState('');
  const rows = departures.filter(
    (d) =>
      (!result || d.deliveries[result] > 0) &&
      (!vehicle || String(d.truckId) === vehicle) &&
      (!driver || String(d.driverId ?? 'unknown') === driver)
  );
  return (
    <section className="box" id="dispatchHistory">
      <div className="heading">
        <div>
          <h2>Histórico de saídas</h2>
          <small role="status" id="historyCount">
            {rows.length} de {departures.length} saídas
            {result && ' · ' + results.find(([k]) => k === result)?.[1]}
          </small>
        </div>
        <div className="buttons">
          {(vehicle || driver || result) && (
            <button
              className="plain reset-filter"
              onClick={() => {
                setVehicle('');
                setDriver('');
                clearResult();
              }}
            >
              Limpar filtros
            </button>
          )}
          <select
            id="vehicle"
            aria-label="Filtrar histórico por veículo"
            value={vehicle}
            disabled={!departures.length}
            onChange={(e) => {
              setVehicle(e.target.value);
            }}
          >
            <option value="">Todos os veículos</option>
            {options(departures, false)}
          </select>
          <select
            id="driver"
            aria-label="Filtrar histórico por motorista"
            value={driver}
            disabled={!departures.length}
            onChange={(e) => {
              setDriver(e.target.value);
            }}
          >
            <option value="">Todos os motoristas</option>
            {options(departures, true)}
          </select>
          <button
            className="secondary"
            id="exportHistory"
            disabled={!rows.length}
            onClick={() => exportHistory(rows, range.first, range.last)}
          >
            <i className="icon report" />
            CSV de saídas
          </button>
        </div>
      </div>
      <HistoryTable key={JSON.stringify([vehicle, driver, result])} rows={rows} />
    </section>
  );
}

function HistoryTable({ rows }: { rows: Departure[] }) {
  const [page, setPage] = useState(0);
  const pages = Math.ceil(rows.length / pageSize);
  return (
    <>
      <div className="scroll">
        <table aria-label="Histórico de saídas">
          <thead>
            <tr>
              <th>Veículo e motorista</th>
              <th>Saída</th>
              <th>Rota</th>
              <th>Ocupação</th>
              <th>Entregas completas</th>
              <th>Retorno</th>
            </tr>
          </thead>
          <tbody>
            {rows.slice(page * pageSize, (page + 1) * pageSize).map((d) => (
              <HistoryRow key={d.truckId + ':' + d.departedAt} item={d} />
            ))}
          </tbody>
        </table>
      </div>
      {!rows.length && <div className="empty">Nenhuma saída encontrada.</div>}
      {pages > 1 && (
        <div id="pagination" className="buttons">
          <button className="secondary" id="previous" disabled={!page} onClick={() => setPage(page - 1)}>
            Anterior
          </button>
          <small id="page">
            {page + 1} de {pages}
          </small>
          <button
            className="secondary"
            id="next"
            disabled={page >= pages - 1}
            onClick={() => setPage(page + 1)}
          >
            Próxima
          </button>
        </div>
      )}
    </>
  );
}
