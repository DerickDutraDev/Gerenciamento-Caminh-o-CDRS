import { Link, useLocation } from 'react-router';
import { useEffect, useState, useRef } from 'react';
import { get } from '../api';
import Breakdown from '../Breakdown';
import { statuses, type Truck, type Status } from '../model';
import { asDate, elapsed, fleetWarnings, forecastLabel, localTime, matchesPlate, overdue } from '../format';
import { Badge, Metrics, Refresh, Search, useQuery } from '../shared';
import Documents from './Documents';
import '../styles/dashboard.css';

const fleetColors: Record<Status, string> = {
  Available: '#91a3bb',
  InYard: '#4381e3',
  Loading: '#edaa29',
  Unloading: '#9573df',
  InTransit: '#12ab8b',
  Maintenance: '#db5870',
};
interface Movement {
  id: number;
  type: 'Entry' | 'Exit';
  plate: string;
  timestamp: string;
}
function Alerts({ fleet, select }: { fleet: Truck[]; select: (truck: Truck) => void }) {
  const late = fleet
    .filter((t) => overdue(t.trip))
    .sort(
      (a, b) => asDate(a.trip!.expectedReturnAt!).getTime() - asDate(b.trip!.expectedReturnAt!).getTime()
    );
  const warnings = fleet.map((t) => ({ t, notes: fleetWarnings(t) })).filter((item) => item.notes.length);
  return (
    <>
      {!!late.length && (
        <section className="box delays" id="delays">
          <h2>Retornos em atraso</h2>
          <div id="alerts">
            {late.map((t) => (
              <button key={t.id} className="plain" onClick={() => select(t)}>
                {t.plate} · {t.trip!.destination} · {elapsed(t.trip!.expectedReturnAt!)} de atraso ·{' '}
                {forecastLabel(t.trip!)}
              </button>
            ))}
          </div>
        </section>
      )}
      {!!warnings.length && (
        <section className="box notices" id="notices">
          <h2>Atenção à frota</h2>
          <div className="buttons" id="fleet-alerts">
            {warnings.map(({ t, notes }) => (
              <Link
                key={t.id}
                to={
                  ['Due', 'Soon'].includes(t.serviceState)
                    ? '/manutencao.html?id=' + t.id
                    : '/motoristas.html' + (t.driverId ? '?id=' + t.driverId : '')
                }
              >
                {t.plate} · {notes.join(' · ')}
              </Link>
            ))}
          </div>
        </section>
      )}
    </>
  );
}
export default function Dashboard() {
  const params = new URLSearchParams(useLocation().search);
  const initialTruck = Number(params.get('truck'));
  const initialTrip = params.has('trip') ? Number(params.get('trip')) : undefined;

  const [search, setSearch] = useState('');
  const [scope, setScope] = useState('all');
  const [selection, setSelection] = useState({ truck: initialTruck, trip: initialTrip });
  const history = useRef<HTMLElement>(null);
  const { data, error, updated, refresh } = useQuery(
    'dashboard',
    (signal) =>
      Promise.all([get<Truck[]>('trucks/overview', signal), get<Movement[]>('movements?limit=10', signal)]),
    true
  );
  const [fleet, movements] = data ?? [[], []];
  const counts = new Map<Status, number>();
  for (const { status } of fleet) counts.set(status, (counts.get(status) ?? 0) + 1);
  const count = (state: Status) => counts.get(state) ?? 0;
  function filterByStatus(key?: string) {
    setSearch('');
    setScope(key ?? 'all');
  }
  const visible = fleet.filter(
    (t) =>
      (scope === 'all' || (scope === 'yard' ? t.isInYard : t.status === scope)) &&
      matchesPlate(t.plate, search.trim())
  );
  const selected = visible.find((t) => t.id === selection.truck);
  useEffect(() => {
    if (initialTruck) history.current?.scrollIntoView();
  }, [initialTruck]);
  function select(t: Truck) {
    setScope('all');
    setSearch(t.plate);
    setSelection({ truck: t.id, trip: t.trip?.id });
    history.current?.scrollIntoView();
  }
  return (
    <main className="workspace">
      <title>Painel · TruckYard</title>
      <header className="page-header">
        <div>
          <h1>Painel da operação</h1>
          <Refresh id="refreshBtn" updated={updated} refresh={refresh} />
        </div>
        <Link className="report-link" to="/relatorios.html">
          <i className="icon report" />
          Relatórios por período
        </Link>
      </header>
      <p role="alert">{error}</p>
      <Metrics
        id="stats"
        items={[
          ['grid', 'Frota total', fleet.length],
          ['truck', 'Total no pátio', fleet.filter((t) => t.isInYard).length],
          ['route', 'Em trânsito', count('InTransit')],
          ['wrench', 'Manutenção', count('Maintenance')],
        ]}
      />
      <Alerts fleet={fleet} select={select} />
      <div className="summary">
        <section className="box">
          <div className="chart-heading">
            <h2>Distribuição da frota</h2>
            {scope !== 'all' && (
              <button className="secondary reset-filter" onClick={() => filterByStatus()}>
                Ver todos
              </button>
            )}
          </div>
          <small>Escolha uma situação para filtrar os veículos.</small>
          <Breakdown
            id="distribution"
            unit="Veículos"
            selected={scope}
            onChange={filterByStatus}
            items={(Object.keys(statuses) as Status[]).map((key) => ({
              key,
              label: key === 'InYard' ? 'Pátio livre' : statuses[key],
              count: count(key),
              color: fleetColors[key],
              share: fleet.length ? Math.round((count(key) * 1000) / fleet.length) / 10 : null,
            }))}
          />
        </section>
        <section className="box">
          <h2>Últimas movimentações</h2>
          <div id="movements" className="scroll">
            {movements.map((m) => (
              <div key={m.id} className="movement">
                <i className={m.type === 'Entry' ? 'icon enter InYard' : 'icon exit InTransit'} />
                <span>{m.type === 'Entry' ? 'Entrada' : 'Saída'}</span>
                <strong>{m.plate}</strong>
                <small>{localTime(m.timestamp)}</small>
              </div>
            ))}
            {data && !movements.length && 'Nenhuma movimentação registrada.'}
          </div>
        </section>
      </div>
      <section id="history" className="box" ref={history}>
        <div className="chart-heading">
          <h2>Viagens e documentos</h2>
          <small role="status" id="matches">
            {visible.length} de {fleet.length} veículos
          </small>
        </div>
        <div className="lookup">
          <div>
            <div className="buttons">
              <Search value={search} onChange={setSearch} placeholder="Buscar placa" />
              <select
                id="scope"
                aria-label="Veículos exibidos"
                value={scope}
                onChange={(e) => setScope(e.target.value)}
              >
                <option value="all">Toda a frota</option>
                <option value="yard">Todos no pátio</option>
                {Object.entries(statuses).map(([key, label]) => (
                  <option key={key} value={key}>
                    {key === 'InYard' ? 'Pátio livre' : label}
                  </option>
                ))}
              </select>
            </div>
            <div className="scroll" id="truckList">
              {visible.map((t) => (
                <button
                  key={t.id}
                  className="truck-item"
                  data-id={t.id}
                  aria-pressed={t.id === selected?.id}
                  onClick={() => setSelection({ truck: t.id, trip: undefined })}
                >
                  <div>
                    <span className="plate">{t.plate}</span>
                    <small>{t.driverName}</small>
                  </div>
                  <Badge status={t.status} />
                </button>
              ))}
              {data && !visible.length && 'Nenhum caminhão encontrado neste filtro.'}
            </div>
          </div>
          <div id="truckDetails" aria-live="polite">
            {selected ? (
              <Documents
                key={selected.id + ':' + selection.trip}
                truck={selected}
                preferred={selection.trip}
                cargoId={selected.id === initialTruck ? Number(params.get('cargo')) : 0}
                documentId={selected.id === initialTruck ? Number(params.get('document')) : 0}
                updated={updated}
              />
            ) : (
              'Selecione uma placa para consultar as viagens.'
            )}
          </div>
        </div>
      </section>
    </main>
  );
}
