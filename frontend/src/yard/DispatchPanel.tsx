import { useState } from 'react';
import { send } from '../api';
import { money } from '../costs/model';
import { number } from '../format';
import { Modal, useAction } from '../shared';
import type { Truck } from '../model';
import type { Candidate } from './invoices';

interface Draft {
  origin: string;
  destination: string;
  loads: { destination: string; weightKg: number }[];
  plate?: string;
  truckId?: number;
  tripId?: number;
}

interface Vehicle {
  id: number;
  plate: string;
  tripId: number | null;
  capacityKg: number;
  remainingKg: number;
  occupancy: number;
  missingMileage: boolean;
  warning: string | null;
}
interface Result {
  vehicle: Vehicle | null;
  weightKg: number;
  avoidedTrips: number | null;
  route: {
    located: boolean;
    stops: {
      city: string;
      weightKg: number;
      loads: number;
      group: number | null;
      fromPreviousKm: number | null;
      invoiceIndexes: number[];
    }[];
  };
  estimate: { cost: number | null; profit: number | null; margin: number | null; historicalTrips: number };
}
interface PanelProps {
  draft: Draft;
  options?: Candidate[];
  invoices?: string[];
  choose?: (id: number) => void;
}

export function TripDispatch({ truck, close }: { truck: Truck; close: () => void }) {
  const trip = truck.trip!;
  return (
    <Modal title={'Simular rota · ' + truck.plate} close={close} id="trip-dispatch">
      <p>
        Viagem #{trip.id} · {trip.origin} → {trip.destination}
      </p>
      <DispatchPanel
        draft={{
          origin: trip.origin,
          destination: trip.destination,
          truckId: truck.id,
          tripId: trip.id,
          loads: [],
        }}
      />
    </Modal>
  );
}

export function DispatchPanel(props: PanelProps) {
  const [km, setKm] = useState('');
  const [unit, setUnit] = useState('');
  const [freight, setFreight] = useState('');
  const values = [km, unit, freight];
  const valid =
    values.every(
      (v) =>
        !v ||
        (/^\d+([,.]\d{1,2})?$/.test(v) &&
          Number(v.replace(',', '.')) > 0 &&
          Number(v.replace(',', '.')) <= 1000000)
    ) && !!km === !!unit;
  const [roadKm, costPerKm, revenue] = values.map((v) => (v ? Number(v.replace(',', '.')) : null));
  const input = { ...props.draft, roadKm, costPerKm, revenue };
  return (
    <section
      className="dispatch"
      aria-label="Simulação de transporte"
      onKeyDown={(e) => {
        if (e.key === 'Enter' && e.target instanceof HTMLInputElement) e.preventDefault();
      }}
    >
      <small>
        Use o histórico de despesas ou informe o percurso rodoviário total e o custo por km. O frete é
        opcional.
      </small>
      <div className="dispatch-fields">
        <label>
          Percurso (km)
          <input
            inputMode="decimal"
            value={km}
            onChange={(e) => setKm(e.target.value)}
            placeholder="Ex. 180"
          />
        </label>
        <label>
          Custo (R$/km)
          <input
            inputMode="decimal"
            value={unit}
            onChange={(e) => setUnit(e.target.value)}
            placeholder="Ex. 3,50"
          />
        </label>
        <label>
          Frete total (R$)
          <input
            inputMode="decimal"
            value={freight}
            onChange={(e) => setFreight(e.target.value)}
            placeholder="Ex. 900"
          />
        </label>
      </div>
      {!valid && (
        <small>
          Preencha km e custo por km juntos, com valores positivos até 1.000.000 e até duas casas decimais.
        </small>
      )}
      <Simulation key={JSON.stringify(input)} {...props} input={input} valid={valid} />
    </section>
  );
}

function Simulation({
  draft,
  choose,
  invoices,
  options,
  input,
  valid,
}: PanelProps & { input: Draft & { roadKm: number | null }; valid: boolean }) {
  const [result, setResult] = useState<Result>();
  const { run, busy, error } = useAction();
  const vehicle = result?.vehicle;
  const match = options?.find((o) => o.id === vehicle?.id && (o.trip?.id ?? null) === vehicle?.tripId);
  return (
    <>
      <button
        type="button"
        className="secondary"
        disabled={busy || !valid}
        onClick={() =>
          void run(async () => {
            setResult(undefined);
            const response = await send('insights/plan', 'POST', input);
            setResult(await response.json());
          })
        }
      >
        {busy ? 'Calculando…' : 'Simular rota'}
      </button>
      <p role="alert">{error?.message}</p>
      {result && (
        <div className="dispatch-result" aria-live="polite">
          {vehicle ? (
            <>
              <strong>
                {vehicle.plate} · {vehicle.tripId ? 'Viagem #' + vehicle.tripId : 'Nova viagem'}
              </strong>
              <div className="dispatch-weight">
                <span>
                  {number.format(result.weightKg)} de {number.format(vehicle.capacityKg)} kg
                </span>
                <strong>{number.format(vehicle.occupancy)}% ocupado</strong>
              </div>
              <progress aria-label="Ocupação prevista" value={vehicle.occupancy} max={100} />
              <small>{number.format(vehicle.remainingKg)} kg livres após o embarque</small>
              {vehicle.warning && <p className="dispatch-warning">{vehicle.warning}</p>}
              {vehicle.missingMileage && (
                <small>Quilometragem de revisão incompleta. Confira antes da saída.</small>
              )}
              {!!result.avoidedTrips && (
                <p>
                  Até {result.avoidedTrips} {result.avoidedTrips === 1 ? 'saída a menos' : 'saídas a menos'}{' '}
                  se cada nota saísse separadamente da mesma origem.
                </p>
              )}
              {!draft.truckId &&
                choose &&
                (match ? (
                  <button type="button" onClick={() => choose(match.id)}>
                    Usar {vehicle.plate}
                  </button>
                ) : (
                  <p role="alert">A frota mudou. Reabra a prévia para conferir.</p>
                ))}
            </>
          ) : (
            <p className="dispatch-warning">
              Sem recomendação para o lote. Confira capacidade, motorista, placa e revisão.
            </p>
          )}
          <Itinerary invoices={invoices} result={result} manual={input.roadKm != null} />
        </div>
      )}
    </>
  );
}

function Itinerary({ result, manual, invoices }: { result: Result; manual: boolean; invoices?: string[] }) {
  const { route, estimate } = result;
  return (
    <>
      <strong>{route.located ? 'Sequência sugerida' : 'Cargas por destino'}</strong>
      {!route.stops.length ? (
        <small>Nenhuma carga registrada.</small>
      ) : (
        <small>
          {route.located
            ? 'Distâncias em linha reta desde a parada anterior. Cada grupo reúne municípios a até 30 km do primeiro.'
            : 'Sem ordenação geográfica. Confira os municípios e as UFs das paradas e da rota.'}
        </small>
      )}
      <ol className="dispatch-stops">
        {route.stops.map((s, i) => (
          <li key={s.city}>
            {s.group && s.group !== route.stops[i - 1]?.group && <small>Grupo {s.group}</small>}
            <div>
              <b>
                {i + 1}. {s.city}
              </b>{' '}
              · {s.loads} {s.loads === 1 ? 'carga' : 'cargas'} · {number.format(s.weightKg)} kg
              {s.fromPreviousKm != null && ' · ' + number.format(s.fromPreviousKm) + ' km'}
            </div>
            {invoices && s.invoiceIndexes.length > 0 && (
              <small>NF-e {s.invoiceIndexes.map((index) => invoices[index]).join(', ')}</small>
            )}
          </li>
        ))}
      </ol>
      <strong>Estimativa da viagem</strong>
      {estimate.cost == null ? (
        <small>
          Histórico insuficiente ({estimate.historicalTrips} de 3 viagens comparáveis). Informe km e custo por
          km para estimar.
        </small>
      ) : (
        <>
          <small>
            {manual
              ? 'Percurso e custo por km informados'
              : 'Mediana de ' + estimate.historicalTrips + ' viagens comparáveis'}
          </small>
          <div className="dispatch-fields">
            <div>
              Custo<b>{money(estimate.cost)}</b>
            </div>
            <div>
              Resultado<b className={(estimate.profit ?? 0) < 0 ? 'loss' : ''}>{money(estimate.profit)}</b>
            </div>
            <div>
              Margem<b>{estimate.margin == null ? '—' : number.format(estimate.margin) + '%'}</b>
            </div>
          </div>
          {estimate.profit == null && <small>Informe o frete para ver o resultado e a margem.</small>}
        </>
      )}
      <small>A simulação não registra despesas, frete ou saída.</small>
    </>
  );
}
