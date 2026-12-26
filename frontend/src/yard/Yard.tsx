import { useNavigate } from 'react-router';
import { useState } from 'react';
import { get, notifyChange } from '../api';
import { elapsed, fleetWarnings, forecastLabel, matchesPlate, overdue, timing } from '../format';
import { Badge, Metrics, Refresh, Search, useAccount, useQuery } from '../shared';
import { statuses, type Truck } from '../model';
import { Editor, Departure, type Task, type Open } from './Editor';
import '../styles/patio.css';

function Primary({ truck: t, open }: { truck: Truck; open: Open }) {
  const navigate = useNavigate();
  if (t.status === 'Maintenance' || (t.isInYard && t.serviceState === 'Due'))
    return (
      <button className="secondary" onClick={() => navigate('/manutencao.html?id=' + t.id)}>
        Manutenção
      </button>
    );
  if (!t.isInYard)
    return (
      <button className="secondary" onClick={() => open({ kind: 'movement', truck: t })}>
        {t.status === 'InTransit' ? 'Retorno' : 'Entrada'}
      </button>
    );
  if (t.trip) return <Departure truck={t} open={open} label="Iniciar viagem" />;
  return (
    <button className="secondary" onClick={() => open({ kind: 'plan', truck: t })}>
      Planejar viagem
    </button>
  );
}
function Vehicle({ truck: t, open }: { truck: Truck; open: Open }) {
  const details = () => open({ kind: 'details', truck: t });
  return (
    <div className="row vehicle" data-id={t.id}>
      <button className="plain vehicle-name" onClick={details}>
        <span className="plate">{t.plate}</span>
        <small>{t.model}</small>
      </button>
      <span className="driver">
        {t.driverName}
        {fleetWarnings(t).map((w) => (
          <small key={w}>{w}</small>
        ))}
      </span>
      <div className="state">
        <Badge status={t.status} />
        <small>{timing(t)}</small>
      </div>
      <span className="destination">
        {t.trip?.destination || '—'}
        {t.trip && <small>{forecastLabel(t.trip)}</small>}
        {t.trip?.expectedReturnAt && overdue(t.trip) && (
          <small className="danger">Atraso de {elapsed(t.trip.expectedReturnAt)}</small>
        )}
      </span>
      <div className="row-actions">
        <Primary truck={t} open={open} />
        <button className="plain more" onClick={details} aria-label={'Detalhes de ' + t.plate}>
          <i className="icon more-icon" />
        </button>
      </div>
    </div>
  );
}
export default function Yard() {
  const navigate = useNavigate();
  const { hash, toast } = useAccount();
  const [task, open] = useState<Task>();
  const [search, setSearch] = useState('');
  const [filter, setFilter] = useState('');
  const { data, error, updated, refresh } = useQuery(
    'trucks',
    (s) => get<Truck[]>('trucks/overview', s),
    true
  );
  const fleet = data ?? [];
  const inside = fleet.filter((t) => t.isInYard),
    transit = fleet.filter((t) => t.status === 'InTransit');
  const isYard = hash !== '#frota' && hash !== '#transito';
  const title = isYard ? 'Controle do pátio' : hash === '#frota' ? 'Frota' : 'Em trânsito';
  const rows = isYard ? inside : hash === '#frota' ? fleet : transit;
  const query = search.trim().toLowerCase();
  const visible = rows.filter(
    (t) =>
      (!filter || filter === t.status) &&
      (matchesPlate(t.plate, query) || t.driverName.toLowerCase().includes(query))
  );
  const noMatch = query || filter;
  function done(message: string) {
    if (task?.kind === 'create') {
      setSearch('');
      setFilter('');
      navigate('/patio.html#frota');
    }
    open(undefined);
    notifyChange();
    refresh();
    toast(message);
  }
  return (
    <main className="workspace">
      <title>{title + ' · TruckYard'}</title>
      <header className="page-header">
        <div>
          <h1 id="title">{title}</h1>
          <Refresh updated={updated} refresh={refresh} />
        </div>
        <div className="buttons">
          <button id="createTruck" className="secondary" onClick={() => open({ kind: 'create' })}>
            <i className="icon plus" />
            Novo caminhão
          </button>
          <button
            id="entry"
            disabled={!data}
            onClick={() =>
              open({ kind: 'entry', outside: fleet.filter((t) => !t.isInYard && t.status !== 'Maintenance') })
            }
          >
            <i className="icon enter" />
            Registrar entrada
          </button>
        </div>
      </header>
      <Metrics
        items={[
          ['truck', 'Total no pátio', inside.length],
          ['parcel', 'Carregando', inside.filter((t) => t.status === 'Loading').length],
          ['unload', 'Descarregando', inside.filter((t) => t.status === 'Unloading').length],
          ['route', 'Em trânsito', transit.length],
        ]}
      />
      <p role="alert">{error}</p>
      <section className="box fleet">
        <div className="toolbar">
          <div className="list-heading">
            <h2 id="list-title">
              {isYard
                ? 'Veículos no pátio'
                : hash === '#frota'
                  ? 'Todos os veículos'
                  : 'Viagens em andamento'}
            </h2>
            {isYard && <small id="breakdown">Inclui veículos em carga e descarga</small>}
          </div>
          <Search value={search} onChange={setSearch} />
          {hash !== '#transito' && (
            <select
              id="filter"
              aria-label="Filtrar por situação"
              value={filter}
              onChange={(e) => setFilter(e.target.value)}
            >
              <option value="">Todas as situações</option>
              {Object.entries(statuses)
                .filter(([key]) => !isYard || key !== 'InTransit')
                .map(([key, label]) => (
                  <option value={key} key={key}>
                    {label}
                  </option>
                ))}
            </select>
          )}
        </div>
        <div className="row headings" aria-hidden="true">
          <span>Veículo</span>
          <span>Motorista</span>
          <span>Situação</span>
          <span>Destino</span>
          <span>Ações</span>
        </div>
        <div id="yard-list" aria-live="polite">
          {visible.map((t) => (
            <Vehicle key={t.id} truck={t} open={open} />
          ))}
          {!data
            ? !error && 'Carregando veículos…'
            : !visible.length && (
                <div className="empty">
                  <i className="icon truck" />
                  <strong>{noMatch ? 'Nenhum resultado' : 'Nenhum veículo nesta lista'}</strong>
                  <span>
                    {noMatch
                      ? 'Revise a busca ou a situação selecionada.'
                      : !fleet.length
                        ? 'Cadastre o primeiro caminhão para começar.'
                        : isYard
                          ? 'Registre uma entrada para acompanhar o veículo aqui.'
                          : 'As saídas aparecem aqui até o retorno.'}
                  </span>
                </div>
              )}
        </div>
      </section>
      {task && <Editor key={task.kind} task={task} open={open} close={() => open(undefined)} done={done} />}
    </main>
  );
}
