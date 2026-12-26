import { useState } from 'react';
import { send } from '../api';
import { ActionForm, Modal } from '../shared';
import type { Truck } from '../model';
import type { Actions } from './tasks';

export function CargoForm({ truck: t, close, done }: Pick<Actions, 'close' | 'done'> & { truck: Truck }) {
  const [operationId] = useState(() => crypto.randomUUID());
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
