import { Fragment, useEffect, useRef, useState } from 'react';
import { get, send, notifyChange } from '../api';
import { forecastLabel, localTime, number, timing } from '../format';
import { statuses, deliveryLabels as labels } from '../model';
import type { Truck, Trip, Invoice, Cargo, Outcome } from '../model';
import { ActionForm, useAccount, useAction, useQuery } from '../shared';
import { Link } from 'react-router';
const kg = (value: number) => number.format(value) + ' kg';
const heading = (c: Cargo) => '#' + c.id + ' · ' + c.description + ' · ' + kg(c.weightKg);
const state = (trip: Trip) =>
  trip.cancelledAt
    ? 'Cancelada'
    : trip.completedAt
      ? 'Concluída'
      : trip.departedAt
        ? 'Em trânsito'
        : 'Planejada';

function Delivery({
  cargo: c,
  trip,
  close,
  reload,
}: {
  cargo: Cargo;
  trip: Trip;
  close: () => void;
  reload: () => void;
}) {
  const [outcome, setOutcome] = useState<Outcome>('Delivered');
  const [weight, setWeight] = useState('');
  const partial = outcome === 'Partial',
    complete = outcome === 'Delivered';
  const deliveredKg = complete ? c.weightKg : partial ? Number(weight) : 0;
  const { toast } = useAccount();
  return (
    <ActionForm
      title="Registrar entrega"
      id="delivery"
      label="Confirmar entrega"
      close={close}
      onSave={async (data) => {
        await send('cargo/' + c.id + '/delivery', 'PUT', {
          truckId: c.truckId,
          tripId: c.tripId,
          outcome,
          deliveredKg,
          reason: data.reason ?? null,
        });
        close();
        reload();
        toast('Entrega registrada.');
        notifyChange();
      }}
    >
      <p id="delivery-summary">
        {c.description} · {c.destination || trip.destination} · {kg(c.weightKg)}
      </p>
      <label>
        Resultado
        <select name="outcome" value={outcome} onChange={(e) => setOutcome(e.target.value as Outcome)}>
          <option value="Delivered">Entrega completa</option>
          <option value="Partial" disabled={c.weightKg <= 0.01}>
            Entrega parcial
          </option>
          <option value="Refused">Recusa</option>
          <option value="Returned">Devolução</option>
        </select>
      </label>
      {partial && (
        <label>
          Peso entregue (kg)
          <input
            name="deliveredKg"
            type="number"
            min="0.01"
            max={(c.weightKg - 0.01).toFixed(2)}
            step="0.01"
            value={weight}
            onChange={(e) => setWeight(e.target.value)}
            required
          />
        </label>
      )}
      {!complete && (
        <label>
          Motivo
          <textarea name="reason" maxLength={500} required />
        </label>
      )}
      <small id="balance">
        {deliveredKg >= 0 && deliveredKg <= c.weightKg
          ? 'Peso a retornar ao CD · ' + kg(c.weightKg - deliveredKg)
          : 'Confira o peso entregue.'}
      </small>
      <small>Confira o resultado antes de confirmar. O registro é definitivo.</small>
    </ActionForm>
  );
}

function Loads({
  cargos,
  trip,
  reload,
  cargoId,
}: {
  cargos: Cargo[];
  trip?: Trip;
  reload: () => void;
  cargoId: number;
}) {
  const { session } = useAccount();
  const [delivery, select] = useState<Cargo | undefined>(() =>
    session.role !== 'Gestor' && trip?.departedAt && !trip.cancelledAt
      ? cargos.find((c) => c.id === cargoId && !c.outcome)
      : undefined
  );
  const total = cargos.filter((c) => trip || !c.releasedAt).reduce((sum, c) => sum + c.weightKg, 0);
  return (
    <div id="cargos">
      {!cargos.length ? (
        'Nenhuma carga registrada.'
      ) : (
        <>
          <small>
            {trip ? 'Peso da viagem' : 'Avulsas em aberto'} · {kg(total)}
            {trip?.departedAt && ' · Sem resultado: ' + cargos.filter((c) => !c.outcome).length}
          </small>
          {cargos.map((c) => (
            <div
              key={c.id}
              className="delivery-card"
              tabIndex={-1}
              data-target={c.id === cargoId || undefined}
            >
              <strong>{heading(c)}</strong>
              <small>
                {c.destination ||
                  trip?.destination ||
                  (c.releasedAt ? 'Encerrada no retorno' : 'Avulsa em aberto')}
                {c.lot && ' · Lote ' + c.lot}
              </small>
              {c.outcome ? (
                <>
                  <span>
                    {labels[c.outcome]} · {kg(c.deliveredKg ?? 0)} entregues · {kg(c.returnedKg ?? 0)} de
                    retorno
                  </span>
                  {c.deliveryReason && <small>{c.deliveryReason}</small>}
                </>
              ) : (
                trip?.departedAt &&
                !trip.cancelledAt &&
                session.role !== 'Gestor' && (
                  <button className="secondary" onClick={() => select(c)}>
                    Registrar entrega
                  </button>
                )
              )}
            </div>
          ))}
        </>
      )}
      {delivery && trip && (
        <Delivery cargo={delivery} trip={trip} close={() => select(undefined)} reload={reload} />
      )}
    </div>
  );
}
function Upload({
  truckId,
  tripId,
  cargos,
  reload,
}: {
  truckId: number;
  tripId: number;
  cargos: Cargo[];
  reload: () => void;
}) {
  const { busy, error, run } = useAction();
  const { toast } = useAccount();
  const operation = useRef('');
  return (
    <form
      className="upload-row"
      onChange={() => {
        operation.current = '';
      }}
      onSubmit={(e) => {
        e.preventDefault();
        const form = e.currentTarget;
        void run(async () => {
          const data = new FormData(form);
          if (!data.get('cargoId')) data.delete('cargoId');
          operation.current ||= crypto.randomUUID();
          const query = new URLSearchParams({
            expectedTripId: String(tripId),
            operationId: operation.current,
          });
          await send('nfe/upload/' + truckId + '?' + query, 'POST', data);
          form.reset();
          operation.current = '';
          toast('NF-e enviada com sucesso');
          notifyChange();
          reload();
        });
      }}
    >
      <label>
        Vincular à carga
        <select name="cargoId" disabled={busy}>
          <option value="">Sem carga específica</option>
          {cargos.map((c) => (
            <option value={c.id} key={c.id}>
              {heading(c)}
            </option>
          ))}
        </select>
      </label>
      <label>
        Chave de acesso para PDF ou imagem (opcional)
        <input name="accessKey" maxLength={60} inputMode="numeric" placeholder="44 dígitos" disabled={busy} />
      </label>
      <small>O XML da NF-e preenche a chave e o destinatário. Limite de 10 MiB por arquivo.</small>
      <input
        type="file"
        name="file"
        required
        accept=".xml,.pdf,.png,.jpg,.jpeg"
        aria-label="Documento"
        disabled={busy}
      />
      <button disabled={busy}>{busy ? 'Enviando…' : 'Enviar NF-e'}</button>
      <p role="alert">{error?.message}</p>
    </form>
  );
}
function Dates({ trip: t }: { trip?: Trip }) {
  const dates = t && [
    t.driverAtDeparture && 'Motorista na saída · ' + t.driverAtDeparture,
    t.departedAt && 'Saída em ' + localTime(t.departedAt),
    t.expectedReturnAt && forecastLabel(t),
    t.cancelledAt && 'Cancelamento em ' + localTime(t.cancelledAt),
    t.completedAt && 'Retorno em ' + localTime(t.completedAt),
  ];
  return <small id="dates">{dates?.filter(Boolean).join(' · ')}</small>;
}
export default function Documents({
  truck,
  preferred,
  cargoId,
  documentId,
  updated,
}: {
  truck: Truck;
  preferred?: number;
  cargoId: number;
  documentId: number;
  updated?: Date;
}) {
  const { session } = useAccount();
  const [selected, select] = useState<number>();
  const id = truck.id;
  const { data, error, refresh } = useQuery(String(id), (signal) =>
    Promise.all([
      get<Cargo[]>('cargo/truck/' + id, signal),
      get<Trip[]>('trucks/' + id + '/trips', signal),
      get<Invoice[]>('nfe/truck/' + id, signal),
    ])
  );
  const last = useRef(updated);
  useEffect(() => {
    if (!data || selected !== undefined) return;
    const trips = data[1];
    select(
      preferred === 0 || (preferred && trips.some((trip) => trip.id === preferred))
        ? preferred
        : (trips[0]?.id ?? 0)
    );
  }, [data, preferred, selected]);
  useEffect(() => {
    if (last.current !== updated) {
      last.current = updated;
      refresh();
    }
  }, [updated, refresh]);
  useEffect(() => {
    if (selected === undefined || (!cargoId && !documentId)) return;
    const target = document.querySelector<HTMLElement>('#truckDetails [data-target]');
    target?.scrollIntoView({ block: 'center' });
    if (!document.querySelector('dialog[open]')) target?.focus({ preventScroll: true });
  }, [selected, cargoId, documentId]);
  if (!data || selected === undefined) return error ? <p role="alert">{error}</p> : 'Carregando viagens…';
  const [all, trips, files] = data;
  const tripId = selected;
  const trip = trips.find((t) => t.id === tripId);
  const available = trips.find((t) => !t.completedAt && !t.cancelledAt)?.id ?? 0;
  const cargos = all.filter((c) => (c.tripId ?? 0) === tripId);
  const invoices = files.filter((f) => (f.tripId ?? 0) === tripId);
  return (
    <>
      <div className="plate">{truck.plate}</div>
      <Link to={'/operacao.html?truck=' + id}>Histórico do caminhão</Link>
      <div className="meta">
        {[truck.driverName, truck.model, statuses[truck.status], timing(truck)].filter(Boolean).join(' · ')}
      </div>
      <p role="alert">{error}</p>
      <label htmlFor="trip">Viagem</label>
      <select id="trip" value={tripId} onChange={(e) => select(Number(e.target.value))}>
        {trips.map((t) => (
          <option key={t.id} value={t.id}>
            {t.origin} → {t.destination} · {state(t)} #{t.id}
          </option>
        ))}
        <option value="0">Sem viagem vinculada</option>
      </select>
      <Dates trip={trip} />
      {trip?.departedAt && !trip.cancelledAt && (
        <Link to={'/custos.html?trip=' + trip.id}>Custos e quilometragem →</Link>
      )}
      <h4>Cargas</h4>
      <Loads key={'loads' + tripId} cargos={cargos} trip={trip} cargoId={cargoId} reload={refresh} />
      <h4>NF-e e documentos</h4>
      <div id="nfeArea">
        {invoices.length
          ? invoices.map((f) => (
              <Fragment key={f.id}>
                <a href={f.downloadUrl} data-target={documentId === f.id || undefined}>
                  {f.fileName}
                </a>
                <small>
                  {[
                    f.cargoId && 'Carga #' + f.cargoId,
                    f.recipient,
                    f.carrier,
                    f.volumes && f.volumes + ' vol.',
                    f.grossKg && 'Bruto ' + f.grossKg.toLocaleString('pt-BR') + ' kg',
                    f.netKg && 'Líquido ' + f.netKg.toLocaleString('pt-BR') + ' kg',
                    f.accessKey && 'Chave ' + f.accessKey,
                  ]
                    .filter(Boolean)
                    .join(' · ')}
                </small>
              </Fragment>
            ))
          : 'Nenhum documento anexado.'}
      </div>
      {session.role !== 'Gestor' && available === tripId && (
        <Upload key={'upload' + tripId} truckId={id} tripId={tripId} cargos={cargos} reload={refresh} />
      )}
    </>
  );
}
