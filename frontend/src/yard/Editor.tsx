import { Pagination } from './Pagination';
import { useFleetPage } from './useFleetPage';
import { Link, useNavigate } from 'react-router';
import { useEffect, useState } from 'react';
import { get, send } from '../api';
import { asDate, forecastLabel, overdue } from '../format';
import { statuses, type Driver, type Truck, type Trip, type Status } from '../model';
import { ActionForm, Badge, Modal, useAccount, useAction, useQuery } from '../shared';

export type Task =
  | { kind: 'create' }
  | { kind: 'entry' }
  | { kind: 'details' | 'movement' | 'edit' | 'plan' | 'cancel' | 'forecast' | 'cargo'; truck: Truck };
export type Open = (task: Task) => void;
interface Actions {
  close: () => void;
  done: (message: string) => void;
  open: Open;
}
export function Departure({ truck: t, open, label }: { truck: Truck; open: Open; label: string }) {
  const navigate = useNavigate();
  if (!t.driverId)
    return (
      <button className="secondary" onClick={() => open({ kind: 'edit', truck: t })}>
        Vincular motorista
      </button>
    );
  if (['Expired', 'Missing'].includes(t.licenseState))
    return (
      <button className="secondary" onClick={() => navigate('/motoristas.html?id=' + t.driverId)}>
        Atualizar CNH
      </button>
    );
  return (
    <button className="depart" onClick={() => open({ kind: 'movement', truck: t })}>
      {label}
    </button>
  );
}
function Details({ truck: t, open, close, done }: Actions & { truck: Truck }) {
  const navigate = useNavigate();
  const admin = useAccount().session.role === 'Administrador';
  const { busy, run, error } = useAction();
  const path = 'trucks/' + t.id;
  const choose = (kind: Extract<Task, { truck: Truck }>['kind']) => () => open({ kind, truck: t });
  function change(status: Status) {
    void run(async () => {
      await send(path, 'PUT', {
        status,
        expectedVersion: t.version,
        expectedStatus: t.status,
        expectedTripId: t.trip?.id ?? 0,
      });
      done('Situação atualizada');
    });
  }
  return (
    <Modal close={close} title={t.plate + ' · ' + t.model} busy={busy}>
      <div className="details">
        <div className="buttons">
          <strong>{t.driverName || 'Sem motorista'}</strong>
          <Badge status={t.status} />
        </div>
        <p>
          {t.trip ? (
            <>
              {t.trip.origin} → {t.trip.destination}
              <small>{forecastLabel(t.trip)}</small>
            </>
          ) : (
            'Sem viagem aberta'
          )}
        </p>
        <div className="buttons operations">
          {t.trip && (
            <>
              <button className="secondary" onClick={choose('forecast')}>
                Definir retorno
              </button>
              {!t.trip.departedAt && (
                <button className="secondary danger" onClick={choose('cancel')}>
                  Cancelar viagem
                </button>
              )}
            </>
          )}
          <button className="secondary" onClick={() => navigate('/manutencao.html?id=' + t.id)}>
            Manutenção
          </button>
          {t.status !== 'Maintenance' &&
            (t.isInYard ? (
              <>
                {!t.trip && t.serviceState !== 'Due' && (
                  <button className="secondary" onClick={choose('plan')}>
                    Planejar viagem
                  </button>
                )}
                {t.status !== 'Loading' && (
                  <button className="secondary" onClick={() => change('Loading')}>
                    Carregar
                  </button>
                )}
                {t.status !== 'Unloading' && (
                  <button className="secondary" onClick={() => change('Unloading')}>
                    Descarregar
                  </button>
                )}
                {['Loading', 'Unloading'].includes(t.status) && (
                  <button className="secondary" onClick={() => change('InYard')}>
                    Finalizar operação
                  </button>
                )}
                <button className="secondary" onClick={choose(!t.capacityKg && admin ? 'edit' : 'cargo')}>
                  {!t.capacityKg && admin ? 'Definir capacidade' : 'Adicionar carga'}
                </button>
                {t.serviceState !== 'Due' && <Departure truck={t} open={open} label="Registrar saída" />}
              </>
            ) : (
              <button onClick={choose('movement')}>
                {t.status === 'InTransit' ? 'Registrar retorno' : 'Registrar entrada'}
              </button>
            ))}
        </div>
        <div className="buttons manage">
          <button className="plain" onClick={choose('edit')}>
            Editar cadastro
          </button>
          <Link to={'/dashboard.html?truck=' + t.id}>Cargas e documentos</Link>
          {admin && (
            <>
              <Link to={'/auditoria.html?truckId=' + t.id}>Auditoria</Link>
              <button
                className="plain danger"
                onClick={() => {
                  if (confirm('Remover o caminhão ' + t.plate + '?'))
                    void run(async () => {
                      await send(path, 'DELETE');
                      done('Caminhão removido');
                    });
                }}
              >
                Remover
              </button>
            </>
          )}
        </div>
        <p id="error" role="alert">
          {error?.message}
        </p>
      </div>
    </Modal>
  );
}

function TruckForm({ truck: t, close, done }: Actions & { truck?: Truck }) {
  const { session } = useAccount();
  const { data, error } = useQuery('drivers', (s) => get<Driver[]>('drivers', s));
  const moving = t?.status === 'InTransit',
    locked = moving || !!t?.trip;
  const title = t ? 'Editar caminhão' : 'Novo caminhão';
  if (!data)
    return (
      <Modal close={close} title={title}>
        {error || 'Consultando motoristas…'}
      </Modal>
    );
  return (
    <ActionForm
      close={close}
      title={title}
      label={t ? 'Salvar alterações' : 'Cadastrar caminhão'}
      onSave={async (v) => {
        await send(t ? 'trucks/' + t.id : 'trucks', t ? 'PUT' : 'POST', {
          plate: v.plate,
          model: v.model.trim(),
          status: v.status,
          capacityKg: v.capacityKg ? Number(v.capacityKg) : undefined,
          driverId: v.driverId === undefined ? undefined : Number(v.driverId),
          expectedVersion: t?.version,
          expectedTripId: t ? (t.trip?.id ?? 0) : undefined,
          expectedDriverId: t && !moving ? (t.driverId ?? 0) : undefined,
        });
        done(t ? 'Cadastro atualizado' : 'Caminhão cadastrado');
      }}
    >
      <label>
        Placa
        <input
          name="plate"
          defaultValue={t?.plate}
          required
          disabled={locked}
          maxLength={20}
          pattern=".*\S.*"
        />
      </label>
      {locked && <small>A placa fica bloqueada até a conclusão ou o cancelamento da viagem.</small>}
      <label>
        Modelo
        <input name="model" defaultValue={t?.model} required maxLength={100} pattern=".*\S.*" />
      </label>
      {session.role === 'Administrador' && (
        <>
          <label>
            Capacidade útil (kg)
            <input
              type="number"
              name="capacityKg"
              min="0.01"
              max="1000000"
              step="0.01"
              defaultValue={t?.capacityKg ?? ''}
              disabled={moving}
            />
          </label>
          <small>Necessária para registrar cargas.</small>
        </>
      )}
      <label>
        Motorista
        <select name="driverId" defaultValue={t?.driverId ?? 0} disabled={moving}>
          <option value="0">Sem motorista</option>
          {data
            .filter((d) => !d.truckId || d.truckId === t?.id)
            .map((d) => (
              <option value={d.id} key={d.id}>
                {d.name} · #{d.id}
              </option>
            ))}
        </select>
      </label>
      <small>
        Cadastre ou renove a CNH em <Link to="/motoristas.html">Motoristas</Link>.
      </small>
      {!t && (
        <label>
          Situação inicial
          <select name="status">
            {Object.entries(statuses)
              .filter(([s]) => !['Maintenance', 'InTransit'].includes(s))
              .map(([s, label]) => (
                <option key={s} value={s}>
                  {s === 'Available' ? 'Fora do pátio' : label}
                </option>
              ))}
          </select>
        </label>
      )}
    </ActionForm>
  );
}
function Delay({ trip, required }: { trip?: Trip | null; required: boolean }) {
  const [late, setLate] = useState(() => overdue(trip));
  useEffect(() => {
    if (!trip?.departedAt || !trip.expectedReturnAt || late) return;
    const due = asDate(trip.expectedReturnAt).getTime();
    let timer: number;
    function check() {
      if (Date.now() > due) setLate(true);
      else timer = window.setTimeout(check, Math.min(due - Date.now() + 100, 2147483647));
    }
    check();
    return () => clearTimeout(timer);
  }, [trip, late]);
  return late || required ? (
    <label className="delay-reason">
      Motivo do atraso
      <input name="delayReason" maxLength={500} required />
    </label>
  ) : null;
}
function Movement({ truck, close, done, open }: Actions & { truck?: Truck }) {
  const [selected, select] = useState(truck);
  const [operationId] = useState(() => crypto.randomUUID());
  const outside = useFleetPage(truck ? null : 'outside');

  const action = truck?.isInYard ? 'saída' : truck?.status === 'InTransit' ? 'retorno' : 'entrada';
  return (
    <ActionForm
      title={truck ? 'Confirmar ' + action + ' · ' + truck.plate : 'Registrar entrada'}
      label={'Confirmar ' + action}
      close={close}
      onSave={async (values) => {
        if (!selected) throw new Error('Selecione o caminhão.');
        await send('movements/' + (selected.isInYard ? 'exit' : 'entry'), 'POST', {
          operationId,
          expectedVersion: selected.version,
          truckId: selected.id,
          expectedTripId: selected.trip?.id ?? 0,
          expectedStatus: selected.status,
          expectedDriverId: selected.driverId ?? 0,
          delayReason: values.delayReason,
        });
        done(
          selected.isInYard
            ? 'Saída registrada. Caminhão em trânsito.'
            : selected.trip
              ? 'Retorno registrado. Viagem concluída.'
              : 'Entrada registrada.'
        );
      }}
    >
      {(error) => (
        <>
          {truck ? (
            <p>
              {truck.driverName} ·{' '}
              {truck.trip ? truck.trip.origin + ' → ' + truck.trip.destination : truck.model}
              {truck.trip?.expectedReturnAt && <small>{forecastLabel(truck.trip)}</small>}
            </p>
          ) : (
            <>
              <label>
                Buscar placa ou motorista
                <input
                  type="search"
                  maxLength={100}
                  value={outside.search}
                  onChange={(e) => {
                    select(undefined);
                    outside.setSearch(e.target.value);
                  }}
                />
              </label>
              {outside.error && <p role="alert">{outside.error}</p>}
              {outside.data && (
                <Pagination
                  {...outside.data}
                  change={(page) => {
                    select(undefined);
                    outside.setPage(page);
                  }}
                />
              )}
              <label>
                Caminhão
                <select
                  value={selected?.id ?? ''}
                  name="truck"
                  required
                  onChange={(e) => select(outside.data?.items.find((t) => t.id === Number(e.target.value)))}
                >
                  <option value="">Selecione a placa</option>
                  {outside.data?.items.map((t) => (
                    <option key={t.id} value={t.id}>
                      {t.plate} · {t.driverName}
                      {t.trip ? ' · Retorno de ' + t.trip.destination : ''}
                    </option>
                  ))}
                </select>
              </label>
              {outside.data?.total === 0 &&
                (outside.search.trim() ? (
                  <small>Nenhum veículo encontrado fora do pátio.</small>
                ) : (
                  <>
                    <small>Nenhum caminhão disponível fora do pátio.</small>
                    <button type="button" onClick={() => open({ kind: 'create' })}>
                      Novo caminhão
                    </button>
                  </>
                ))}
            </>
          )}
          {selected && !selected.isInYard && (
            <Delay key={selected.id} trip={selected.trip} required={error?.code === 'delay_reason'} />
          )}
        </>
      )}
    </ActionForm>
  );
}

export function Editor({ task, ...actions }: Actions & { task: Task }) {
  const { close, done } = actions;
  const [operationId] = useState(() => crypto.randomUUID());
  if (task.kind === 'create') return <TruckForm {...actions} />;
  if (task.kind === 'entry') return <Movement {...actions} />;
  const t = task.truck;
  const path = 'trucks/' + t.id + '/trips';
  const tripPath = path + '/' + t.trip?.id;
  switch (task.kind) {
    case 'details':
      return <Details {...actions} truck={t} />;
    case 'edit':
      return <TruckForm {...actions} truck={t} />;
    case 'movement':
      return <Movement {...actions} truck={t} />;
    case 'plan':
      return (
        <ActionForm
          close={close}
          title={'Planejar viagem · ' + t.plate}
          label="Planejar viagem"
          onSave={async (data) => {
            await send(path, 'POST', {
              operationId,
              expectedVersion: t.version,
              ...data,
              expectedReturnAt: data.expectedReturnAt ? new Date(data.expectedReturnAt).toISOString() : null,
            });
            done('Viagem planejada. Confirme a saída quando o caminhão partir.');
          }}
        >
          <label>
            Origem
            <input required name="origin" />
          </label>
          <label>
            Destino
            <input required name="destination" />
          </label>
          <label>
            Retorno previsto (opcional)
            <input type="datetime-local" name="expectedReturnAt" />
          </label>
          <small>
            Sem horário informado, o sistema estima o retorno na saída se houver histórico da rota.
          </small>
        </ActionForm>
      );
    case 'cancel':
      return (
        <ActionForm
          close={close}
          title={'Cancelar viagem · ' + t.plate}
          label="Confirmar cancelamento"
          onSave={async (data) => {
            await send(tripPath + '/cancel', 'POST', { ...data, expectedVersion: t.trip?.version });
            done('Viagem cancelada. Você já pode planejar outra rota.');
          }}
        >
          <p>
            {t.trip?.origin} → {t.trip?.destination}
          </p>
          <label>
            Motivo do cancelamento
            <input name="reason" required maxLength={500} />
          </label>
          <small>O caminhão fica no pátio. As cargas e notas permanecem no histórico desta viagem.</small>
        </ActionForm>
      );
    case 'forecast':
      return (
        <ActionForm
          close={close}
          title={'Previsão de retorno · ' + t.plate}
          label="Salvar previsão"
          onSave={async (data) => {
            await send(tripPath + '/forecast', 'PUT', {
              expectedVersion: t.trip?.version,
              ...data,
              expectedReturnAt: new Date(data.expectedReturnAt).toISOString(),
            });
            done('Previsão de retorno atualizada.');
          }}
        >
          {(error) => (
            <>
              <small>{t.trip && forecastLabel(t.trip)}</small>
              <label>
                Novo horário
                <input type="datetime-local" name="expectedReturnAt" required />
              </label>
              <Delay trip={t.trip} required={error?.code === 'delay_reason'} />
            </>
          )}
        </ActionForm>
      );
    case 'cargo':
      return t.capacityKg ? (
        <ActionForm
          close={close}
          title={'Adicionar carga · ' + t.plate}
          label="Adicionar carga"
          onSave={async (values) => {
            await send('cargo', 'POST', {
              ...values,
              operationId,
              truckId: t.id,
              expectedTripId: t.trip?.id ?? 0,
              weightKg: Number(values.weightKg),
            });
            done('Carga adicionada');
          }}
        >
          <small>Capacidade útil de {t.capacityKg.toLocaleString('pt-BR')} kg</small>
          <label>
            Descrição
            <input required name="description" maxLength={200} />
          </label>
          {t.trip && (
            <label>
              Destino da carga (opcional)
              <input name="destination" maxLength={120} placeholder="Usar destino da viagem" />
            </label>
          )}
          <label>
            Lote (opcional)
            <input name="lot" maxLength={60} />
          </label>
          <small>Para outro volume igual, use um lote distinto.</small>
          <label>
            Peso em kg
            <input required name="weightKg" type="number" min="0.01" step="0.01" max={t.capacityKg} />
          </label>
        </ActionForm>
      ) : (
        <Modal title="Adicionar carga" close={close}>
          Peça ao administrador que informe a capacidade do caminhão.
        </Modal>
      );
  }
}
