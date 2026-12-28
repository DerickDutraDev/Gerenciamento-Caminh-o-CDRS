import { useState } from 'react';
import { Link } from 'react-router';
import { get } from '../api';
import { money, route } from '../costs/model';
import { number } from '../format';
import { useAccount, useQuery } from '../shared';
import { countTrips, suggestionPath, type Suggestions, type Route } from './model';

function Candidates({ path, hasRoute }: { path: string; hasRoute: boolean }) {
  const { session } = useAccount();
  const { data, error } = useQuery(path, (s) => get<Suggestions>(path, s), true);
  if (error) return <p role="alert">{error}</p>;
  if (!data) return <p role="status">Consultando a frota…</p>;
  const { distance, matches } = data;
  return (
    <div className="candidates">
      <p role="status">
        {matches.length ? 'Sugestões por ordem de prioridade' : 'Nenhum caminhão atende aos critérios agora.'}
      </p>
      <small>
        {distance.median != null
          ? 'Distância de referência de ' +
            number.format(distance.median) +
            ' km em ' +
            countTrips(distance.count) +
            '.'
          : 'Sem distância de referência. Confira a quilometragem da rota antes de sair.'}
      </small>
      <div className="candidate-grid">
        {matches.map((t, i) => (
          <article className="candidate" key={t.truckId}>
            <h3>
              {i + 1}º · {t.plate}
            </h3>
            <small>
              {t.model} · {t.driver}
            </small>
            <p>
              Capacidade de <b>{number.format(t.capacityKg)} kg</b>
            </p>
            <p className={t.serviceSoon ? 'attention' : ''}>Revisão em {number.format(t.remainingKm)} km</p>
            {hasRoute && (
              <p>
                {countTrips(t.routeTrips)} na rota ·{' '}
                {t.costs.median == null
                  ? 'Sem estimativa própria'
                  : 'Custo mediano de ' +
                    money(t.costs.median) +
                    (t.costs.count === t.routeTrips ? '' : ' em ' + countTrips(t.costs.count))}
              </p>
            )}
            {session.role !== 'Gestor' && (
              <Link to={'/patio.html?q=' + encodeURIComponent(t.plate)}>Conferir no pátio →</Link>
            )}
          </article>
        ))}
      </div>
    </div>
  );
}

export default function Planner({ routes }: { routes: Route[] }) {
  const [tripId, select] = useState('');
  const [weight, setWeight] = useState('');
  const [searchId, setSearchId] = useState(0);
  const chosen = routes.find((r) => String(r.tripId) === tripId);
  return (
    <section className="box planner">
      <h2>Escolher caminhão</h2>
      <form
        onSubmit={(e) => {
          e.preventDefault();
          setSearchId((id) => id + 1);
        }}
      >
        <label>
          Rota de referência
          <select
            name="routeTrip"
            value={tripId}
            onChange={(e) => {
              select(e.target.value);
              setSearchId(0);
            }}
          >
            <option value="">Sem rota de referência</option>
            {tripId && !chosen && (
              <option disabled value={tripId}>
                Rota desatualizada
              </option>
            )}
            {routes.map((r) => (
              <option key={r.tripId} value={r.tripId}>
                {route(r)}
              </option>
            ))}
          </select>
        </label>
        <label>
          Peso da carga (kg)
          <input
            type="number"
            name="weightKg"
            inputMode="decimal"
            required
            min="0.01"
            max="1000000"
            step="0.01"
            placeholder="Ex. 8000"
            value={weight}
            onChange={(e) => {
              setWeight(e.target.value);
              setSearchId(0);
            }}
          />
        </label>
        <button disabled={!!tripId && !chosen}>Buscar caminhões</button>
      </form>
      {chosen && (
        <p className="estimate">
          Custo estimado da rota ·{' '}
          <b>{chosen.estimate.median == null ? 'Histórico insuficiente' : money(chosen.estimate.median)}</b> ·{' '}
          {countTrips(chosen.estimate.count)} com despesas
        </p>
      )}
      {tripId && !chosen && <p role="status">A lista de rotas mudou. Selecione a rota novamente.</p>}
      {searchId > 0 && (!tripId || chosen) && (
        <Candidates key={searchId} path={suggestionPath(weight, tripId)} hasRoute={!!chosen} />
      )}
      <details>
        <summary>Como as sugestões são escolhidas?</summary>
        <p>
          Somente caminhões livres no pátio, sem viagem aberta, carga ou manutenção em andamento, com
          capacidade suficiente, motorista com CNH válida e revisão preventiva em dia. Exigimos o hodômetro e
          a próxima revisão cadastrados.
        </p>
        <p>
          Quando há pelo menos três distâncias medidas, a quilometragem até a revisão deve superar a mediana
          da rota. Priorizamos quem tem mais de 500 km até a revisão, depois o menor custo mediano na rota,
          mais viagens e a menor capacidade suficiente. Mostramos até três opções. A consulta não reserva o
          veículo.
        </p>
      </details>
    </section>
  );
}
