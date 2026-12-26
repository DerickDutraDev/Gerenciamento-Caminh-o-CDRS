import { useLocation } from 'react-router';
import { useEffect, useState, useRef, type ReactNode } from 'react';
import { get, notifyChange } from '../api';
import { matchesPlate } from '../format';
import type { Driver, Truck } from '../model';
import { Metrics, Refresh, Search, useAccount, useQuery } from '../shared';
import { DriverDialog, ServiceDialog, type Task } from './Forms';
import '../styles/fleet.css';

const labels = {
  Valid: ['Em dia', 'InTransit'],
  Expiring: ['A vencer', 'Loading'],
  Expired: ['Vencida', 'Maintenance'],
  Missing: ['Sem validade', 'Available'],
  Current: ['Em dia', 'InTransit'],
  Soon: ['Próxima', 'Loading'],
  Due: ['Vencida', 'Maintenance'],
  Active: ['Em manutenção', 'Unloading'],
  Unscheduled: ['Sem programação', 'Available'],
};
const km = (v: number | null) => (v == null ? 'Não informado' : v.toLocaleString('pt-BR') + ' km');
interface Row {
  id: number;
  plate: string | null;
  name: string;
  detail: string;
  first: string;
  second: string;
  state: keyof typeof labels;
  matches: (scope: string) => boolean;
  actions: ReactNode;
}

export default function Fleet() {
  const location = useLocation();
  const driversPage = location.pathname === '/motoristas.html';
  const title = driversPage ? 'Motoristas' : 'Manutenção';
  const columns = driversPage
    ? ['Motorista', 'Caminhão', 'Validade da CNH', 'Situação', 'Ações']
    : ['Veículo', 'Hodômetro', 'Próxima revisão', 'Situação', 'Ações'];
  const options = driversPage
    ? {
        '': 'Todas as situações',
        Expiring: 'A vencer',
        Expired: 'Vencida',
        Missing: 'Sem validade',
        Free: 'Sem vínculo',
      }
    : {
        '': 'Toda a frota',
        Active: 'Em manutenção',
        Due: 'Revisão vencida',
        Soon: 'Revisão próxima',
        Missing: 'Sem programação',
      };
  const params = new URLSearchParams(location.search);

  const { session, toast } = useAccount();
  const editable = session.role !== 'Gestor';
  const [task, setTask] = useState<Task>();
  const [query, setQuery] = useState(params.get('q') ?? '');
  const [scope, setScope] = useState(
    Object.hasOwn(options, params.get('scope') ?? '') ? (params.get('scope') ?? '') : ''
  );
  const { data, error, updated, refresh } = useQuery(
    'fleet',
    (signal) =>
      Promise.all([
        get<Truck[]>('trucks/overview', signal),
        driversPage ? get<Driver[]>('drivers', signal) : Promise.resolve([]),
      ]),
    true
  );
  const [fleet, drivers] = data ?? [[], []];
  const opened = useRef(false);
  useEffect(() => {
    if (!data || opened.current) return;
    opened.current = true;
    const id = Number(params.get('id'));
    const truck = data[0].find((t) => t.id === id),
      driver = data[1].find((d) => d.id === id);
    if (driversPage && driver && editable) setTask({ kind: 'edit', driver });
    if (!driversPage && truck) setTask({ kind: 'history', truck });
  }, [data, editable]);

  const rows: Row[] = driversPage
    ? drivers.map((driver) => ({
        id: driver.id,
        plate: driver.plate,
        name: driver.name,
        detail: 'Cadastro #' + driver.id,
        first: driver.plate || 'Sem vínculo',
        second: driver.licenseExpiresOn?.split('-').reverse().join('/') || 'Não informada',
        state: driver.licenseState,
        matches: (value) => (value === 'Free' ? !driver.truckId : driver.licenseState === value),
        actions: editable && (
          <>
            <button className="secondary" onClick={() => setTask({ kind: 'edit', driver })}>
              Editar
            </button>
            {!fleet.some((t) => t.id === driver.truckId && t.status === 'InTransit') && (
              <button className="secondary" onClick={() => setTask({ kind: 'link', driver })}>
                {driver.truckId ? 'Desvincular' : 'Vincular'}
              </button>
            )}
          </>
        ),
      }))
    : fleet.map((truck) => ({
        id: truck.id,
        plate: truck.plate,
        name: truck.plate,
        detail: [truck.model, truck.driverName].filter(Boolean).join(' · '),
        first: km(truck.odometerKm),
        second: truck.nextServiceKm ? km(truck.nextServiceKm) : 'Sem revisão',
        state:
          truck.status === 'Maintenance'
            ? 'Active'
            : truck.serviceState === 'Missing'
              ? 'Unscheduled'
              : truck.serviceState,
        matches: (value) =>
          value === 'Active' ? truck.status === 'Maintenance' : truck.serviceState === value,
        actions: (
          <>
            <button className="secondary" onClick={() => setTask({ kind: 'history', truck })}>
              Histórico
            </button>
            {editable &&
              (truck.status === 'Maintenance' ? (
                <button onClick={() => setTask({ kind: 'finish', truck })}>Concluir</button>
              ) : (
                <>
                  <button className="secondary" onClick={() => setTask({ kind: 'mileage', truck })}>
                    Atualizar km
                  </button>
                  {truck.status !== 'InTransit' && (
                    <button onClick={() => setTask({ kind: 'start', truck })}>Iniciar</button>
                  )}
                </>
              ))}
          </>
        ),
      }));
  const count = (key: string) => rows.filter((r) => r.matches(key)).length;
  const q = query.trim().toLocaleLowerCase('pt-BR');
  const visible = rows.filter(
    (r) =>
      (!scope || r.matches(scope)) &&
      ([r.name, r.detail, r.first, r.second].join(' ').toLocaleLowerCase('pt-BR').includes(q) ||
        matchesPlate(r.plate, q))
  );
  const actions = {
    close: () => setTask(undefined),
    done: () => {
      setTask(undefined);
      notifyChange();
      refresh();
      toast('Alterações salvas.');
    },
  };
  return (
    <main className="workspace">
      <title>{title + ' · TruckYard'}</title>
      <header className="page-header">
        <div>
          <h1>{title}</h1>
          <Refresh updated={updated} refresh={refresh} />
        </div>
        {driversPage && editable && (
          <button id="create" onClick={() => setTask({ kind: 'edit' })}>
            <i className="icon plus" />
            Novo motorista
          </button>
        )}
      </header>
      <Metrics
        items={
          driversPage
            ? [
                ['person', 'Motoristas', rows.length],
                ['truck', 'Vinculados', drivers.filter((d) => d.truckId).length],
                ['parcel', 'A vencer', count('Expiring')],
                ['wrench', 'Vencidas', count('Expired')],
              ]
            : [
                ['truck', 'Frota total', rows.length],
                ['unload', 'Em manutenção', count('Active')],
                ['parcel', 'Próximas', count('Soon')],
                ['wrench', 'Vencidas', count('Due')],
              ]
        }
      />
      <p role="alert">{error}</p>
      <section className="box">
        <div className="toolbar">
          <div>
            <h2 id="heading">{driversPage ? 'Cadastros e habilitações' : 'Plano de manutenção'}</h2>
            <small>
              {driversPage
                ? 'O aviso de renovação aparece 30 dias antes do vencimento.'
                : 'Alerta a partir de 500 km da próxima revisão.'}
            </small>
          </div>
          <Search value={query} onChange={setQuery} placeholder="Nome ou placa" />
          <select
            id="scope"
            aria-label="Filtrar por situação"
            value={scope}
            onChange={(e) => setScope(e.target.value)}
          >
            {Object.entries(options).map(([key, text]) => (
              <option key={key} value={key}>
                {text}
              </option>
            ))}
          </select>
        </div>
        <div className="line titles" aria-hidden="true">
          {columns.map((c) => (
            <span key={c}>{c}</span>
          ))}
        </div>
        <div id="list" aria-live="polite">
          {visible.map((r) => (
            <div className="line" key={r.id}>
              <div className="subject">
                <span>{r.name}</span>
                <small>{r.detail}</small>
              </div>
              <span data-label={columns[1]}>{r.first}</span>
              <span data-label={columns[2]}>{r.second}</span>
              <div className={'badge ' + labels[r.state][1]}>{labels[r.state][0]}</div>
              <div className="buttons">{r.actions}</div>
            </div>
          ))}
          {!visible.length && (
            <div className="empty">
              {!data
                ? 'Consultando…'
                : rows.length
                  ? 'Nenhum resultado para este filtro.'
                  : driversPage
                    ? 'Nenhum motorista cadastrado.'
                    : 'Cadastre um caminhão em Frota para começar.'}
            </div>
          )}
        </div>
      </section>
      {task &&
        ('truck' in task ? (
          <ServiceDialog {...actions} key={task.kind} task={task} open={setTask} />
        ) : (
          <DriverDialog {...actions} task={task} fleet={fleet} />
        ))}
    </main>
  );
}
