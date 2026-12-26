import { useEffect, useState, useRef } from 'react';
import { get } from '../api';
import { statuses, type Truck } from '../model';
import { asDate, elapsed, fleetWarnings, forecastLabel, localTime, matchesPlate, overdue } from '../format';
import { Badge, Metrics, Refresh, Search, useQuery } from '../shared';
import Documents from './Documents';
import '../styles/dashboard.css';

interface Movement {
  id: number;
  type: 'Entry' | 'Exit';
  plate: string;
  timestamp: string;
}
const params = new URLSearchParams(location.search);
const initialTruck = Number(params.get('truck'));
const initialTrip = Number(params.get('trip'));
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
              <a
                key={t.id}
                href={
                  ['Due', 'Soon'].includes(t.serviceState)
                    ? '/manutencao.html?id=' + t.id
                    : '/motoristas.html' + (t.driverId ? '?id=' + t.driverId : '')
                }
              >
                {t.plate} · {notes.join(' · ')}
              </a>
            ))}
          </div>
        </section>
      )}
    </>
  );
}
export default function Dashboard() {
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
  const count = (state: string) => fleet.filter((t) => t.status === state).length;
  const visible = fleet.filter(
    (t) =>
      (scope === 'all' || (scope === 'yard' ? t.isInYard : t.status === 'InTransit')) &&
      matchesPlate(t.plate, search.trim())
  );
  const selected = visible.find((t) => t.id === selection.truck);
  useEffect(() => {
    if (initialTruck) history.current?.scrollIntoView();
  }, []);
  function select(t: Truck) {
    setScope('all');
    setSearch(t.plate);
    setSelection({ truck: t.id, trip: t.trip?.id ?? 0 });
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
        <a className="report-link" href="/relatorios.html">
          <i className="icon report" />
          Relatórios por período
        </a>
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
          <h2>Distribuição da frota</h2>
          <div id="distribution">
            {Object.entries(statuses).map(([key, label]) => (
              <div className="bar" key={key}>
                <span>{key === 'InYard' ? 'No pátio · livre' : label}</span>
                <div className="track">
                  <i className={key} style={{ width: (count(key) / (fleet.length || 1)) * 100 + '%' }} />
                </div>
                <b>{count(key)}</b>
              </div>
            ))}
          </div>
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
        <h2>Viagens e documentos</h2>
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
                <option value="yard">No pátio</option>
                <option value="transit">Em trânsito</option>
              </select>
            </div>
            <div className="scroll" id="truckList">
              {visible.map((t) => (
                <button
                  key={t.id}
                  className="truck-item"
                  data-id={t.id}
                  aria-pressed={t.id === selected?.id}
                  onClick={() => setSelection({ truck: t.id, trip: 0 })}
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
