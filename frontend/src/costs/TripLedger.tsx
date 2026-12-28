import { useState } from 'react';
import { Link } from 'react-router';
import { get, send, notifyChange } from '../api';
import { localTime, number } from '../format';
import { ActionForm, Refresh, useAccount, useQuery } from '../shared';
import { categories, liters, money, route, type Category, type Detail, type Journey } from './model';
import { FreightPanel, ExpenseAmount } from '../finance/FreightPanel';
import { Summary } from './Summary';

interface Props {
  trip: Journey;
  close: () => void;
  done: (message: string) => void;
}

function ExpenseForm({ trip, close, done }: Props) {
  const [category, choose] = useState<Category>('Fuel');
  const [operationId] = useState(() => crypto.randomUUID());
  return (
    <ActionForm
      title={'Nova despesa · ' + trip.plate}
      label="Registrar despesa"
      close={close}
      onSave={async (v) => {
        await send('costs/' + trip.id + '/expenses', 'POST', {
          operationId,
          truckId: trip.truckId,
          category,
          receipt: v.receipt.trim(),
          amount: Number(v.amount),
          liters: category === 'Fuel' ? Number(v.liters) : null,
        });
        done('Despesa registrada.');
      }}
    >
      <small>
        Viagem #{trip.id} · {route(trip)}
      </small>
      <label>
        Categoria
        <select name="category" value={category} onChange={(e) => choose(e.target.value as Category)}>
          {Object.entries(categories).map(([key, name]) => (
            <option value={key} key={key}>
              {name}
            </option>
          ))}
        </select>
      </label>
      <label>
        Emissor e número do comprovante
        <input
          name="receipt"
          required
          maxLength={100}
          pattern=".*\S.*"
          placeholder="Ex. Posto Central 5021"
        />
      </label>
      <small>
        Use uma identificação única. Confira o valor antes de confirmar. Apenas administradores podem estornar
        despesas.
      </small>
      <label>
        Valor total (R$)
        <input
          name="amount"
          type="number"
          required
          min="0.01"
          step="0.01"
          max="1000000"
          inputMode="decimal"
        />
      </label>
      {category === 'Fuel' && (
        <label>
          Litros abastecidos
          <input
            name="liters"
            type="number"
            required
            min="0.001"
            step="0.001"
            max="10000"
            inputMode="decimal"
          />
        </label>
      )}
    </ActionForm>
  );
}

function DistanceForm({ trip, close, done }: Props) {
  const [start, setStart] = useState('');
  const [end, setEnd] = useState('');
  const km = Number(end) - Number(start);
  return (
    <ActionForm
      title={'Quilometragem · ' + trip.plate}
      label="Confirmar leituras"
      close={close}
      onSave={async () => {
        await send('costs/' + trip.id + '/distance', 'PUT', {
          truckId: trip.truckId,
          startKm: Number(start),
          endKm: Number(end),
        });
        done('Quilometragem registrada.');
      }}
    >
      <small>
        Viagem #{trip.id} · {route(trip)}
      </small>
      {trip.departureOdometerKm != null && (
        <small>Última leitura conhecida antes da saída · {number.format(trip.departureOdometerKm)} km</small>
      )}
      <label>
        Hodômetro na saída (km)
        <input
          name="startKm"
          required
          type="number"
          inputMode="numeric"
          min={trip.departureOdometerKm ?? 0}
          max="2147483646"
          value={start}
          onChange={(e) => setStart(e.target.value)}
        />
      </label>
      <label>
        Hodômetro no retorno (km)
        <input
          name="endKm"
          required
          type="number"
          inputMode="numeric"
          min={Number(start) + 1}
          max="2147483647"
          value={end}
          onChange={(e) => setEnd(e.target.value)}
        />
      </label>
      <strong role="status">
        {start && end && km > 0 ? number.format(km) + ' km percorridos' : 'Informe as duas leituras.'}
      </strong>
      <small>
        Confira antes de confirmar. As leituras são definitivas e podem atualizar a revisão preventiva.
      </small>
    </ActionForm>
  );
}

export default function TripLedger({ id, back }: { id: number; back: string }) {
  const { session, toast } = useAccount();
  const editable = session.role !== 'Gestor';
  const [task, open] = useState<'expense' | 'distance'>();
  const path = 'costs/' + id;
  const { data, error, refresh, updated } = useQuery(path, (s) => get<Detail>(path, s), true);
  const trip = data?.trip;
  const close = () => open(undefined);
  const done = (msg: string) => {
    close();
    toast(msg);
    notifyChange();
    refresh();
  };
  return (
    <main className="workspace">
      <title>{'Custos da viagem #' + id + ' · TruckYard'}</title>
      <header className="page-header">
        <div>
          <Link to={back}>← {back.startsWith('/financeiro') ? 'Financeiro' : 'Custos por período'}</Link>
          <h1>
            Viagem #{id}
            {trip && ' · ' + trip.plate}
          </h1>
          <Refresh updated={updated} refresh={refresh} />
        </div>
        {trip && editable && (
          <div className="buttons">
            {trip.completedAt && trip.endKm == null && (
              <button className="secondary" onClick={() => open('distance')}>
                Informar quilometragem
              </button>
            )}
            <button onClick={() => open('expense')}>
              <i className="icon plus" aria-hidden="true" />
              Nova despesa
            </button>
          </div>
        )}
      </header>
      <p role="alert">{error}</p>
      {data && trip ? (
        <>
          <section className="box cost-route">
            <div>
              <h2>{route(trip)}</h2>
              <small>
                Saída em {localTime(trip.departedAt)} ·{' '}
                {trip.completedAt ? 'Retorno em ' + localTime(trip.completedAt) : 'Em trânsito'}
              </small>
              <p>
                {trip.startKm != null && trip.endKm != null
                  ? 'Hodômetro de ' + number.format(trip.startKm) + ' a ' + number.format(trip.endKm) + ' km'
                  : trip.completedAt
                    ? 'Quilometragem pendente'
                    : 'Informe a quilometragem após o retorno.'}
              </p>
            </div>
            <Link to={'/dashboard.html?truck=' + trip.truckId + '&trip=' + trip.id}>
              Ver cargas e documentos →
            </Link>
          </section>
          <Summary data={data.totals} />
          <FreightPanel data={data} done={done} />
          <section className="box cost-list">
            <h2>Despesas da viagem</h2>
            {data.expenses.map((e) => (
              <div className="cost-entry" key={e.id}>
                <div>
                  <strong>{categories[e.category]}</strong>
                  <small>{localTime(e.recordedAt)}</small>
                </div>
                <div>
                  {e.receipt}
                  {e.liters != null && (
                    <small>
                      {liters.format(e.liters)} L · {money(e.amount / e.liters)}/L
                    </small>
                  )}
                </div>
                <ExpenseAmount expense={e} trip={trip} done={done} />
              </div>
            ))}
            {!data.expenses.length && <p className="empty">Nenhuma despesa registrada.</p>}
          </section>
          {task === 'expense' && <ExpenseForm trip={trip} close={close} done={done} />}
          {task === 'distance' && <DistanceForm trip={trip} close={close} done={done} />}
        </>
      ) : (
        !error && 'Consultando viagem…'
      )}
    </main>
  );
}
