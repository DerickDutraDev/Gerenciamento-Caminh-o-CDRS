import { useState } from 'react';
import { send } from '../api';
import { forecastLabel } from '../format';
import type { Truck } from '../model';
import { ActionForm } from '../shared';
import { Delay } from './Delay';
import { Pagination } from './Pagination';
import { expectedState, type Actions, type Open } from './tasks';
import { useFleetPage } from './useFleetPage';

function EntryPicker({
  selected,
  select,
  open,
}: {
  selected: Truck | undefined;
  select: (truck: Truck | undefined) => void;
  open: Open;
}) {
  const outside = useFleetPage('outside');
  return (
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
  );
}

export function MovementForm({ truck, close, done, open }: Actions & { truck?: Truck }) {
  const [selected, select] = useState(truck);
  const [operationId] = useState(() => crypto.randomUUID());

  const action = truck?.isInYard ? 'saída' : truck?.status === 'InTransit' ? 'retorno' : 'entrada';
  return (
    <ActionForm
      title={truck ? 'Confirmar ' + action + ' · ' + truck.plate : 'Registrar entrada'}
      label={'Confirmar ' + action}
      close={close}
      onSave={async (values) => {
        if (!selected) throw new Error('Selecione o caminhão.');
        const response = await send('movements/' + (selected.isInYard ? 'exit' : 'entry'), 'POST', {
          operationId,
          truckId: selected.id,
          ...expectedState(selected),
          delayReason: values.delayReason,
        });
        const movement: { id: number; type: string } = await response.json();
        const event = movement.type === 'Exit' ? 'Saída' : 'Entrada';
        done(event + ' confirmada no histórico · #' + movement.id);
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
            <EntryPicker selected={selected} select={select} open={open} />
          )}
          {selected && !selected.isInYard && (
            <Delay key={selected.id} trip={selected.trip} required={error?.code === 'delay_reason'} />
          )}
        </>
      )}
    </ActionForm>
  );
}
