import type { Driver, Truck } from '../model';
import { expectedState } from '../yard/tasks';
import { get, send } from '../api';
import { localTime } from '../format';
import { ActionForm, Modal, useAccount, useQuery, type Fields } from '../shared';

type DriverTask = { kind: 'edit'; driver?: Driver } | { kind: 'link'; driver: Driver };
type ServiceTask = { kind: 'history' | 'finish' | 'mileage' | 'start'; truck: Truck };
export type Task = DriverTask | ServiceTask;
interface Actions {
  close: () => void;
  done: () => void;
}

export function DriverDialog({ task, fleet, close, done }: Actions & { task: DriverTask; fleet: Truck[] }) {
  if (task.kind === 'edit') {
    const d = task.driver;
    return (
      <ActionForm
        close={close}
        title={d ? 'Editar motorista' : 'Novo motorista'}
        label={d ? 'Salvar alterações' : 'Cadastrar motorista'}
        onSave={async (values) => {
          await send(d ? 'drivers/' + d.id : 'drivers', d ? 'PUT' : 'POST', {
            ...values,
            expectedVersion: d?.version,
          });
          done();
        }}
      >
        <label>
          Nome completo
          <input
            name="name"
            required
            maxLength={100}
            defaultValue={d?.name}
            readOnly={fleet.some((t) => t.id === d?.truckId && t.status === 'InTransit')}
          />
        </label>
        <label>
          Validade da CNH
          <input name="licenseExpiresOn" type="date" required defaultValue={d?.licenseExpiresOn ?? ''} />
        </label>
        <small>Uma CNH vencida bloqueia a saída do caminhão.</small>
      </ActionForm>
    );
  }
  const d = task.driver;
  const available = fleet.filter((t) => !t.driverId && t.status !== 'InTransit');
  if (!d.truckId && !available.length)
    return (
      <Modal title="Vincular motorista" close={close}>
        Não há caminhões livres. Para substituir um motorista, edite o caminhão em Frota.
      </Modal>
    );
  return (
    <ActionForm
      close={close}
      title={d.truckId ? 'Desvincular motorista' : 'Vincular · ' + d.name}
      label={d.truckId ? 'Confirmar desvínculo' : 'Confirmar vínculo'}
      onSave={async (data) => {
        const truck = fleet.find((t) => t.id === (d.truckId ?? Number(data.truck)));
        if (!truck || truck.driverId !== (d.truckId ? d.id : null))
          throw new Error('O vínculo mudou. Atualize a lista antes de continuar.');
        await send('trucks/' + truck.id, 'PUT', {
          driverId: d.truckId ? 0 : d.id,
          ...expectedState(truck),
        });
        done();
      }}
    >
      {d.truckId ? (
        <p>
          {d.name} · {d.plate}
        </p>
      ) : (
        <label>
          Caminhão
          <select name="truck" required>
            <option value="">Selecione a placa</option>
            {available.map((t) => (
              <option key={t.id} value={t.id}>
                {t.plate} · {t.model}
              </option>
            ))}
          </select>
        </label>
      )}
    </ActionForm>
  );
}
interface Service {
  id: number;
  kind: string;
  description: string;
  startedAt: string | null;
  finishedAt: string | null;
  startKm: number | null;
  endKm: number | null;
  nextServiceKm: number | null;
}
const km = (value: number | null) =>
  value == null ? 'Não informado' : value.toLocaleString('pt-BR') + ' km';
export function ServiceDialog({
  task,
  close,
  done,
  open,
}: Actions & { task: ServiceTask; open: (task: ServiceTask) => void }) {
  const { truck, kind } = task;
  const editable = useAccount().session.role !== 'Gestor';
  const path = 'trucks/' + truck.id + '/maintenance';
  const { data, error } = useQuery(kind === 'history' || kind === 'finish' ? path : null, (signal) =>
    get<Service[]>(path, signal)
  );
  const active = data?.find((r) => !r.finishedAt);
  if (kind === 'history' || (kind === 'finish' && !active))
    return (
      <Modal title={'Manutenção · ' + truck.plate} close={close}>
        {error ? (
          <p role="alert">{error}</p>
        ) : !data ? (
          'Consultando serviços…'
        ) : (
          <>
            {editable && (
              <div className="buttons">
                {active ? (
                  <button onClick={() => open({ kind: 'finish', truck })}>Concluir serviço</button>
                ) : (
                  <>
                    <button className="secondary" onClick={() => open({ kind: 'mileage', truck })}>
                      Atualizar km
                    </button>
                    {truck.status !== 'InTransit' && (
                      <button onClick={() => open({ kind: 'start', truck })}>Iniciar manutenção</button>
                    )}
                  </>
                )}
              </div>
            )}
            {!data.length && 'Nenhum serviço registrado.'}
            {data.map((record) => (
              <div className="work" key={record.id}>
                <strong>
                  {record.kind} · {record.finishedAt ? 'Concluída' : 'Em andamento'}
                </strong>
                <p>{record.description}</p>
                <small>
                  {record.startedAt
                    ? 'Início · ' + localTime(record.startedAt) + ' · ' + km(record.startKm)
                    : 'Início sem registro'}
                </small>
                {record.finishedAt && (
                  <small>
                    Conclusão · {localTime(record.finishedAt)} · {km(record.endKm)}
                    {record.nextServiceKm ? ' · Próxima revisão em ' + km(record.nextServiceKm) : ''}
                  </small>
                )}
              </div>
            ))}
          </>
        )}
      </Modal>
    );
  const [title, label] = {
    mileage: ['Quilometragem', 'Salvar quilometragem'],
    start: ['Iniciar manutenção', 'Iniciar manutenção'],
    finish: ['Concluir manutenção', 'Concluir serviço'],
  }[kind];
  async function save(data: Fields) {
    const odometerKm = Number(data.odometerKm);
    const reading = {
      expectedVersion: truck.version,
      odometerKm,
      nextServiceKm: Number(data.nextServiceKm) || null,
    };
    if (kind === 'mileage') await send('trucks/' + truck.id + '/mileage', 'PUT', reading);
    else if (kind === 'start')
      await send(path, 'POST', { ...data, odometerKm, expectedVersion: truck.version });
    else await send(path + '/' + active!.id + '/finish', 'POST', reading);
    done();
  }
  return (
    <ActionForm title={title + ' · ' + truck.plate} label={label} close={close} onSave={save}>
      {kind === 'start' && (
        <>
          <label>
            Tipo
            <select name="kind">
              <option>Preventiva</option>
              <option>Corretiva</option>
            </select>
          </label>
          <label>
            Serviço
            <input name="description" required maxLength={500} placeholder="Ex. Troca de óleo e filtros" />
          </label>
        </>
      )}
      {active && (
        <p>
          {active.kind} · {active.description}
        </p>
      )}
      <label>
        Hodômetro atual (km)
        <input
          name="odometerKm"
          type="number"
          min={truck.odometerKm ?? 0}
          defaultValue={truck.odometerKm ?? ''}
          max={2147483647}
          required
        />
      </label>
      {kind === 'start' ? (
        <small>O caminhão ficará indisponível até a conclusão do serviço.</small>
      ) : kind === 'mileage' || active?.kind === 'Preventiva' ? (
        <label>
          Próxima preventiva (km)
          <input
            name="nextServiceKm"
            type="number"
            min={1}
            max={2147483647}
            defaultValue={kind === 'mileage' ? (truck.nextServiceKm ?? '') : ''}
            readOnly={kind === 'mileage' && truck.serviceState === 'Due'}
            required={kind === 'finish'}
          />
        </label>
      ) : (
        <small>O prazo da preventiva permanece o mesmo.</small>
      )}
    </ActionForm>
  );
}
