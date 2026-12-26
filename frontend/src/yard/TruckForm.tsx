import { Link } from 'react-router';
import { get, send } from '../api';
import { statuses, type Driver, type Truck } from '../model';
import { ActionForm, useAccount, useQuery } from '../shared';
import { expectedState, type Actions } from './tasks';

export function TruckForm({ truck: t, close, done }: Actions & { truck?: Truck }) {
  const { session } = useAccount();
  const { data, error } = useQuery('drivers', (s) => get<Driver[]>('drivers', s));
  const moving = t?.status === 'InTransit',
    locked = moving || !!t?.trip;
  const title = t ? 'Editar caminhão' : 'Novo caminhão';
  return (
    <ActionForm
      close={close}
      title={title}
      saveDisabled={!data}
      label={t ? 'Salvar alterações' : 'Cadastrar caminhão'}
      onSave={async (v) => {
        await send(t ? 'trucks/' + t.id : 'trucks', t ? 'PUT' : 'POST', {
          plate: v.plate,
          model: v.model.trim(),
          status: v.status,
          capacityKg: v.capacityKg ? Number(v.capacityKg) : undefined,
          driverId: v.driverId === undefined ? undefined : Number(v.driverId),
          ...(t && expectedState(t)),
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
      {data ? (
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
      ) : (
        <small role={error ? 'alert' : 'status'}>{error || 'Consultando motoristas…'}</small>
      )}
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
