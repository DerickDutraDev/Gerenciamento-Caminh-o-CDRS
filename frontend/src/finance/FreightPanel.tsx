import { useState } from 'react';
import { send } from '../api';
import { localTime, percent } from '../format';
import { useAccount, ActionForm } from '../shared';
import { type Detail, money } from '../costs/model';
import { collectionState, due } from './model';
import '../styles/finance.css';

interface Props {
  data: Detail;
  done: (message: string) => void;
}

function FreightForm({ data: { trip, balance, customer }, done, close }: Props & { close: () => void }) {
  const [operationId] = useState(() => crypto.randomUUID());
  const payment = balance.freight != null;
  const action = payment ? 'Registrar recebimento' : 'Registrar frete';
  return (
    <ActionForm
      title={action + ' · ' + trip.plate}
      label={action}
      close={close}
      onSave={async (v) => {
        const path = 'finance/' + trip.id;
        const entry = { truckId: trip.truckId, amount: Number(v.amount) };
        if (payment) {
          await send(path + '/payments', 'POST', { ...entry, operationId, reference: v.reference });
          done('Recebimento registrado.');
        } else {
          await send(path + '/freight', 'PUT', { ...entry, customer: v.customer, dueDate: v.dueDate });
          done('Frete registrado.');
        }
      }}
    >
      <strong>
        Viagem #{trip.id} {payment && ' · ' + customer + ' · Saldo de ' + money(balance.outstanding)}
      </strong>
      {payment ? (
        <label>
          Referência única do pagamento
          <input
            required
            name="reference"
            maxLength={100}
            pattern=".*\S.*"
            placeholder="Ex. Identificador do Pix"
          />
        </label>
      ) : (
        <>
          <label>
            Cliente
            <input required name="customer" maxLength={120} pattern=".*\S.*" />
          </label>
          <label>
            Vencimento
            <input required name="dueDate" type="date" />
          </label>
        </>
      )}
      <label>
        {payment ? 'Valor recebido (R$)' : 'Valor do frete (R$)'}
        <input
          name="amount"
          required
          type="number"
          min="0.01"
          step="0.01"
          max={balance.outstanding ?? 1000000}
          inputMode="decimal"
        />
      </label>
      <small>Confira os dados antes de confirmar. Este lançamento é definitivo.</small>
    </ActionForm>
  );
}

export function FreightPanel({ data, done }: Props) {
  const { session } = useAccount();
  const [form, setForm] = useState<Detail>();
  const b = data.balance;
  const missing = b.freight == null;
  return (
    <section className="box billing">
      <div className="finance-tools">
        <div>
          <h2>Frete e recebimentos</h2>
          {missing ? (
            <small>Sem frete registrado. A viagem fica fora do cálculo de rentabilidade.</small>
          ) : (
            <p>
              {data.customer} · Vencimento em {due(b.dueDate)} ·{' '}
              <b className={b.overdue ? 'negative' : ''}>{collectionState(b)}</b>
            </p>
          )}
        </div>
        {session.role !== 'Gestor' && b.outstanding !== 0 && (
          <button className="secondary" onClick={() => setForm(data)}>
            {missing ? 'Registrar frete' : 'Registrar recebimento'}
          </button>
        )}
      </div>
      {!missing && (
        <>
          <div className="finance-stats">
            <div>
              <small>Frete</small>
              <strong>{money(b.freight)}</strong>
            </div>
            <div>
              <small>Recebido</small>
              <strong>{money(b.received)}</strong>
            </div>
            <div>
              <small>Em aberto</small>
              <strong>{money(b.outstanding)}</strong>
            </div>
            <div className={b.loss ? 'negative' : ''}>
              <small>{b.loss ? 'Prejuízo' : b.completed ? 'Resultado' : 'Resultado após retorno'}</small>
              <strong>{money(b.profit)}</strong>
              {b.completed && 'Margem de ' + percent(b.margin)}
            </div>
          </div>
          {data.payments.map((p) => (
            <div className="payment-line" key={p.id}>
              <span>
                {p.reference} · {localTime(p.receivedAt)}
              </span>
              <b>{money(p.amount)}</b>
            </div>
          ))}
        </>
      )}
      {form && (
        <FreightForm
          data={form}
          close={() => setForm(undefined)}
          done={(msg) => {
            setForm(undefined);
            done(msg);
          }}
        />
      )}
    </section>
  );
}

export function ExpenseAmount({
  expense: e,
  trip,
  done,
}: {
  expense: Detail['expenses'][number];
  trip: Detail['trip'];
  done: Props['done'];
}) {
  const { session } = useAccount();
  const [open, setOpen] = useState(false);
  if (e.reversedAt)
    return (
      <div className="reversed">
        <s>{money(e.amount)}</s>
        <small>
          Estornada em {localTime(e.reversedAt)} · {e.reversalReason}
        </small>
      </div>
    );
  return (
    <div className="expense-value">
      <b>{money(e.amount)}</b>
      {session.role === 'Administrador' && (
        <button className="secondary" aria-label={'Estornar ' + e.receipt} onClick={() => setOpen(true)}>
          Estornar
        </button>
      )}
      {open && (
        <ActionForm
          title={'Estornar despesa · ' + trip.plate}
          label="Confirmar estorno"
          close={() => setOpen(false)}
          onSave={async (v) => {
            await send('costs/' + trip.id + '/expenses/' + e.id + '/reversal', 'PUT', { reason: v.reason });
            setOpen(false);
            done('Despesa estornada.');
          }}
        >
          <strong>
            {e.receipt} · {money(e.amount)}
          </strong>
          <small>
            O lançamento ficará no histórico e deixará de entrar nos cálculos. O estorno é definitivo.
          </small>
          <label>
            Justificativa
            <input required name="reason" maxLength={500} pattern=".*\S.*" />
          </label>
        </ActionForm>
      )}
    </div>
  );
}
