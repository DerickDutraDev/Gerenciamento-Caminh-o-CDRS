import { useState } from 'react';
import { send } from '../api';
import { ActionForm, Modal } from '../shared';
import type { Truck } from '../model';
import type { Actions } from './tasks';
import { forecastLabel } from '../format';
import { Delay } from './Delay';

type TripActions = Pick<Actions, 'close' | 'done'> & { truck: Truck };

export function PlanTrip({ truck: t, close, done }: TripActions) {
  const [operationId] = useState(() => crypto.randomUUID());
  const path = 'trucks/' + t.id + '/trips';
  return (
    <ActionForm
      close={close}
      title={'Planejar viagem · ' + t.plate}
      label="Planejar viagem"
      onSave={async (data) => {
        const response = await send(path, 'POST', {
          operationId,
          expectedVersion: t.version,
          ...data,
          expectedReturnAt: data.expectedReturnAt ? new Date(data.expectedReturnAt).toISOString() : null,
        });
        const trip: { id: number } = await response.json();
        done('Planejamento registrado · viagem #' + trip.id);
      }}
    >
      <label>
        Origem
        <input required name="origin" maxLength={120} />
      </label>
      <label>
        Destino
        <input required name="destination" maxLength={120} />
      </label>
      <label>
        Retorno previsto (opcional)
        <input type="datetime-local" name="expectedReturnAt" />
      </label>
      <small>Sem horário informado, o sistema estima o retorno na saída se houver histórico da rota.</small>
    </ActionForm>
  );
}

export function UpdateTrip({ truck: t, close, done, kind }: TripActions & { kind: 'cancel' | 'forecast' }) {
  const trip = t.trip;
  if (!trip)
    return (
      <Modal title="Viagem indisponível" close={close}>
        Atualize a lista para consultar a viagem atual.
      </Modal>
    );
  const tripPath = 'trucks/' + t.id + '/trips/' + trip.id;
  if (kind === 'cancel') {
    return (
      <ActionForm
        close={close}
        title={'Cancelar viagem · ' + t.plate}
        label="Confirmar cancelamento"
        onSave={async (data) => {
          await send(tripPath + '/cancel', 'POST', { ...data, expectedVersion: trip.version });
          done('Cancelamento registrado.');
        }}
      >
        <p>
          {trip.origin} → {trip.destination}
        </p>
        <label>
          Motivo do cancelamento
          <input name="reason" required maxLength={500} />
        </label>
        <small>O caminhão fica no pátio. As cargas e notas permanecem no histórico desta viagem.</small>
      </ActionForm>
    );
  }
  return (
    <ActionForm
      close={close}
      title={'Previsão de retorno · ' + t.plate}
      label="Salvar previsão"
      onSave={async (data) => {
        await send(tripPath + '/forecast', 'PUT', {
          expectedVersion: trip.version,
          ...data,
          expectedReturnAt: new Date(data.expectedReturnAt).toISOString(),
        });
        done('Previsão de retorno atualizada.');
      }}
    >
      {(error) => (
        <>
          <small>{forecastLabel(trip)}</small>
          <label>
            Novo horário
            <input type="datetime-local" name="expectedReturnAt" required />
          </label>
          <Delay trip={trip} required={error?.code === 'delay_reason'} />
        </>
      )}
    </ActionForm>
  );
}
