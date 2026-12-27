import { number } from '../format';
import { money, efficiency, liters, type Totals } from './model';

export function Summary({ data: t }: { data: Totals }) {
  const counted = (count: number) => count + ' de ' + t.trips + (t.trips === 1 ? ' viagem' : ' viagens');
  return (
    <>
      <div className="cost-metrics">
        {[
          ['Total lançado', money(t.total), t.trips === 1 ? '1 viagem' : t.trips + ' viagens'],
          ['Custo por km', money(t.costPerKm), counted(t.measuredTrips)],
          ['Consumo estimado', efficiency(t.kmPerLiter), counted(t.fueledTrips)],
          ['Custo por entrega', money(t.costPerDelivery), counted(t.settledTrips)],
        ].map(([name, value, note]) => (
          <div className="box" key={name}>
            <small>{name}</small>
            <strong>{value}</strong>
            <small>{note}</small>
          </div>
        ))}
      </div>
      <section className="box cost-breakdown">
        <div className="buttons">
          <h2>Distribuição dos custos</h2>
          <small>
            {t.distanceKm ? number.format(t.distanceKm) + ' km' : 'Sem distância registrada'} ·{' '}
            {liters.format(t.liters)} L · {t.deliveries} {t.deliveries === 1 ? 'entrega' : 'entregas'} ·{' '}
            {t.pending} {t.pending === 1 ? 'pendente' : 'pendentes'}
          </small>
        </div>
        {t.total > 0 && (
          <div className="cost-bar" aria-hidden="true">
            {[t.fuel, t.toll, t.maintenance].map((amount, i) => (
              <span key={i} style={{ width: (amount / t.total) * 100 + '%' }} />
            ))}
          </div>
        )}
        <div className="cost-legend">
          <span>
            Combustível <b>{money(t.fuel)}</b>
          </span>
          <span>
            Pedágios <b>{money(t.toll)}</b>
          </span>
          <span>
            Manutenção <b>{money(t.maintenance)}</b>
          </span>
        </div>
        <details>
          <summary>Como os indicadores são calculados</summary>
          <p>
            O total soma todas as despesas registradas. Os índices usam apenas viagens concluídas com despesas
            e dividem a soma dos valores pela soma das unidades.
          </p>
          <p>
            O custo por km exige distância registrada. O consumo usa a distância das viagens com abastecimento
            dividida pelos litros comprados. A diferença de combustível no tanque pode alterar o consumo real.
          </p>
          <p>
            O custo por entrega considera viagens sem cargas pendentes. Cada carga entregue integral ou
            parcialmente conta uma vez. Recusas e devoluções mantêm os custos, sem acrescentar entregas. O
            traço indica dados insuficientes.
          </p>
        </details>
      </section>
    </>
  );
}
