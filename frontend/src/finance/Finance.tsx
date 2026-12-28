import { Link, useSearchParams } from 'react-router';
import { get } from '../api';
import { percent } from '../format';
import { money } from '../costs/model';
import { Refresh, useQuery } from '../shared';
import { tabs, type Tab, type Report, type Receivables, type Totals } from './model';
import { Breakdown, Trips, exportTrips } from './FinanceList';
import '../styles/finance.css';

const yearNow = Number(
  new Intl.DateTimeFormat('pt-BR', { year: 'numeric', timeZone: 'America/Sao_Paulo' }).format(new Date())
);

function Summary({ totals: t, year }: { totals: Totals; year: number }) {
  return (
    <section className="box finance-summary">
      <div className="finance-stats">
        <div className={(t.profit ?? 0) < 0 ? 'negative' : 'positive'}>
          <small>Resultado das viagens</small>
          <strong>{money(t.profit)}</strong>
          {t.margin == null ? 'Margem indisponível' : 'Margem de ' + percent(t.margin)}
        </div>
        <div>
          <small>Receita de fretes</small>
          <strong>{money(t.revenue)}</strong>
          {t.included} de {t.trips} viagens incluídas
        </div>
        <div>
          <small>Despesas das viagens</small>
          <strong>{money(t.costs)}</strong>
          {t.losses > 0 ? (
            <Link className="negative" to={'?year=' + year + '&view=losses'}>
              {t.losses === 1 ? '1 viagem' : t.losses + ' viagens'} com prejuízo →
            </Link>
          ) : t.included ? (
            'Sem prejuízo registrado'
          ) : (
            'Sem viagens para calcular'
          )}
        </div>
        <div>
          <small>A receber das saídas do ano</small>
          <strong>{money(t.outstanding)}</strong>
          {money(t.received)} recebidos
        </div>
      </div>
      <p>
        Receita, despesas e margem consideram viagens concluídas com frete informado. Os saldos incluem
        viagens em trânsito. O mês de saída segue o horário de Brasília.
      </p>
    </section>
  );
}

function Annual({ year, tab }: { year: number; tab: Tab }) {
  const [, change] = useSearchParams();
  const path = 'finance?year=' + year;
  const { data, error, updated, refresh } = useQuery(path, (s) => get<Report>(path, s), true);
  const trips =
    tab === 'losses'
      ? data?.trips.filter((t) => t.balance.loss)
      : tab === 'missing'
        ? data?.trips.filter((t) => t.balance.freight == null)
        : data?.trips;
  return (
    <main className="workspace">
      <title>Financeiro · TruckYard</title>
      <header className="page-header">
        <div>
          <h1>Financeiro</h1>
          <Refresh updated={updated} refresh={refresh} />
        </div>
        <div className="finance-tools">
          <form
            className="finance-tools"
            onSubmit={(e) => {
              e.preventDefault();
              change({ year: String(new FormData(e.currentTarget).get('year')), view: tab });
            }}
          >
            <label>
              Ano de saída
              <input type="number" name="year" min="1" max="9998" defaultValue={year} required />
            </label>
            <button className="secondary">Consultar</button>
          </form>
          <Link to={'?view=receivables&year=' + year}>Contas a receber →</Link>
        </div>
      </header>
      <p role="alert">{error}</p>
      {data && trips ? (
        <>
          <Summary totals={data.totals} year={year} />
          <section className="box">
            <div className="finance-tools">
              <div className="buttons" role="group" aria-label="Rentabilidade">
                {Object.entries(tabs).map(([key, label]) => (
                  <button
                    key={key}
                    className="secondary"
                    aria-pressed={key === tab}
                    onClick={() => change({ year: String(year), view: key })}
                  >
                    {label}
                  </button>
                ))}
              </div>
              <button
                className="secondary"
                disabled={!trips.length}
                onClick={() => exportTrips(trips, 'viagens-' + tab + '-' + year)}
              >
                Exportar viagens em CSV
              </button>
            </div>
            {tab === 'trips' || tab === 'losses' || tab === 'missing' ? (
              <Trips trips={trips} />
            ) : (
              <>
                <div className="finance-key">
                  <span>Receita</span>
                  <span>Despesas</span>
                </div>
                <Breakdown data={data} tab={tab} />
              </>
            )}
          </section>
        </>
      ) : (
        !error && 'Consultando viagens…'
      )}
    </main>
  );
}

function ReceivablePage({ year }: { year: number }) {
  const path = 'finance/receivables';
  const { data, error, updated, refresh } = useQuery(path, (s) => get<Receivables>(path, s), true);
  return (
    <main className="workspace">
      <title>Contas a receber · TruckYard</title>
      <header className="page-header">
        <div>
          <Link to={'?year=' + year}>← Financeiro</Link>
          <h1>Contas a receber</h1>
          <Refresh updated={updated} refresh={refresh} />
        </div>
        {data && (
          <button
            className="secondary"
            disabled={!data.trips.length}
            onClick={() => exportTrips(data.trips, 'contas-a-receber')}
          >
            Exportar em CSV
          </button>
        )}
      </header>
      <p role="alert">{error}</p>
      {data ? (
        <section className="box receivables">
          <div className="finance-stats">
            <div>
              <small>Total em aberto</small>
              <strong>{money(data.outstanding)}</strong>
            </div>
            <div className={data.overdue ? 'negative' : ''}>
              <small>Em atraso</small>
              <strong>{money(data.overdue)}</strong>
            </div>
          </div>
          <p>Todos os anos, por vencimento. Abra a viagem pela placa para conferir os recebimentos.</p>
          {data.trips.length ? (
            <Trips trips={data.trips} receivables />
          ) : (
            <p className="empty">Nenhuma conta em aberto.</p>
          )}
        </section>
      ) : (
        !error && 'Consultando saldos…'
      )}
    </main>
  );
}

export default function Finance() {
  const [params] = useSearchParams();
  const view = params.get('view') || 'monthly';
  const year = Number(params.get('year')) || yearNow;
  return view === 'receivables' ? (
    <ReceivablePage year={year} />
  ) : (
    <Annual year={year} tab={Object.hasOwn(tabs, view) ? (view as Tab) : 'monthly'} />
  );
}
