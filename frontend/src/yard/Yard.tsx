import { useNavigate, useLocation } from 'react-router';
import { useState, useEffect, useRef } from 'react';
import { Pagination } from './Pagination';
import { useFleetPage } from './useFleetPage';
import { notifyChange } from '../api';
import { elapsed, fleetWarnings, forecastLabel, overdue, timing } from '../format';
import { Badge, Metrics, Refresh, Search, useAccount } from '../shared';
import { statuses, type Truck } from '../model';
import { Editor } from './Editor';
import { Departure } from './TruckDetails';
import type { Task, Open } from './tasks';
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
  const params = new URLSearchParams(useLocation().search);
  const returnTrip = Number(params.get('returnTrip'));
  const checked = useRef(false);
  const [task, open] = useState<Task>();
  const isYard = hash !== '#frota' && hash !== '#transito';
  const title = isYard ? 'Controle do pátio' : hash === '#frota' ? 'Frota' : 'Em trânsito';
  const { data, lastData, error, updated, refresh, search, setSearch, filter, applyFilter, setPage } =
    useFleetPage(isYard ? 'yard' : hash === '#frota' ? 'all' : 'transit', params.get('q') ?? '');
  useEffect(() => {
    if (hash !== '#transito' || !returnTrip || !data || checked.current) return;
    checked.current = true;
    const truck = data.items.find(
      (t) => t.trip?.id === returnTrip && t.status === 'InTransit' && !t.isInYard
    );
    if (truck && !task) open({ kind: 'movement', truck });
    else if (!truck) toast('A viagem mudou. Confira a lista antes de registrar o retorno.', true);
  }, [data, hash, returnTrip, task, toast]);
  const noMatch = search.trim() || filter;
  const totals = lastData?.totals;
  function done(message: string) {
    if (task?.kind === 'create') {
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
          {isYard && (
            <button className="secondary" onClick={() => open({ kind: 'import' })}>
              <i className="icon parcel" />
              Importar NF-e
            </button>
          )}
          <button id="createTruck" className="secondary" onClick={() => open({ kind: 'create' })}>
            <i className="icon plus" />
            Novo caminhão
          </button>
          <button id="entry" disabled={!data} onClick={() => open({ kind: 'entry' })}>
            <i className="icon enter" />
            Registrar entrada
          </button>
        </div>
      </header>
      <Metrics
        items={[
          ['truck', 'Total no pátio', totals?.yard ?? '—'],
          ['parcel', 'Carregando', totals?.loading ?? '—'],
          ['unload', 'Descarregando', totals?.unloading ?? '—'],
          ['route', 'Em trânsito', totals?.transit ?? '—'],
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
              onChange={(e) => applyFilter(e.target.value)}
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
        {data && <Pagination {...data} change={setPage} />}
        <div className="row headings" aria-hidden="true">
          <span>Veículo</span>
          <span>Motorista</span>
          <span>Situação</span>
          <span>Destino</span>
          <span>Ações</span>
        </div>
        <div id="yard-list" aria-live="polite">
          {data?.items.map((t) => (
            <Vehicle key={t.id} truck={t} open={open} />
          ))}
          {!data
            ? !error && 'Carregando veículos…'
            : !data.items.length && (
                <div className="empty">
                  <i className="icon truck" />
                  <strong>{noMatch ? 'Nenhum resultado' : 'Nenhum veículo nesta lista'}</strong>
                  <span>
                    {noMatch
                      ? 'Revise a busca ou a situação selecionada.'
                      : !data.totals.fleet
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
