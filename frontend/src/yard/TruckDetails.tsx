import { Link, useNavigate } from 'react-router';
import { send } from '../api';
import { forecastLabel } from '../format';
import type { Status, Truck } from '../model';
import { Badge, Modal, useAccount, useAction } from '../shared';
import { expectedState, type Actions, type Open, type Task } from './tasks';

export function Departure({ truck: t, open, label }: { truck: Truck; open: Open; label: string }) {
  const navigate = useNavigate();
  if (!t.driverId)
    return (
      <button className="secondary" onClick={() => open({ kind: 'edit', truck: t })}>
        Vincular motorista
      </button>
    );
  if (['Expired', 'Missing'].includes(t.licenseState))
    return (
      <button className="secondary" onClick={() => navigate('/motoristas.html?id=' + t.driverId)}>
        Atualizar CNH
      </button>
    );
  return (
    <button className="depart" onClick={() => open({ kind: 'movement', truck: t })}>
      {label}
    </button>
  );
}
export function Details({ truck: t, open, close, done }: Actions & { truck: Truck }) {
  const navigate = useNavigate();
  const admin = useAccount().session.role === 'Administrador';
  const { busy, run, error } = useAction();
  const path = 'trucks/' + t.id;
  const choose = (kind: Extract<Task, { truck: Truck }>['kind']) => () => open({ kind, truck: t });
  function change(status: Status) {
    void run(async () => {
      await send(path, 'PUT', {
        status,
        ...expectedState(t),
      });
      done('Situação atualizada');
    });
  }
  return (
    <Modal close={close} title={t.plate + ' · ' + t.model} busy={busy}>
      <div className="details">
        <div className="buttons">
          <strong>{t.driverName || 'Sem motorista'}</strong>
          <Badge status={t.status} />
        </div>
        <p>
          {t.trip ? (
            <>
              {t.trip.origin} → {t.trip.destination}
              <small>{forecastLabel(t.trip)}</small>
            </>
          ) : (
            'Sem viagem aberta'
          )}
        </p>
        <div className="buttons operations">
          {t.trip && (
            <>
              <button className="secondary" onClick={choose('forecast')}>
                Definir retorno
              </button>
              {t.isInYard && !t.trip.departedAt && t.capacityKg && (
                <button className="secondary" onClick={choose('dispatch')}>
                  Simular rota e custos
                </button>
              )}
              {!t.trip.departedAt && (
                <button className="secondary danger" onClick={choose('cancel')}>
                  Cancelar viagem
                </button>
              )}
            </>
          )}
          <button className="secondary" onClick={() => navigate('/manutencao.html?id=' + t.id)}>
            Manutenção
          </button>
          {t.status !== 'Maintenance' &&
            (t.isInYard ? (
              <>
                {!t.trip && t.serviceState !== 'Due' && (
                  <button className="secondary" onClick={choose('plan')}>
                    Planejar viagem
                  </button>
                )}
                {t.status !== 'Loading' && (
                  <button className="secondary" onClick={() => change('Loading')}>
                    Carregar
                  </button>
                )}
                {t.status !== 'Unloading' && (
                  <button className="secondary" onClick={() => change('Unloading')}>
                    Descarregar
                  </button>
                )}
                {['Loading', 'Unloading'].includes(t.status) && (
                  <button className="secondary" onClick={() => change('InYard')}>
                    Finalizar operação
                  </button>
                )}
                <button className="secondary" onClick={choose(!t.capacityKg && admin ? 'edit' : 'cargo')}>
                  {!t.capacityKg && admin ? 'Definir capacidade' : 'Adicionar carga'}
                </button>
                {t.serviceState !== 'Due' && <Departure truck={t} open={open} label="Registrar saída" />}
              </>
            ) : (
              <button onClick={choose('movement')}>
                {t.status === 'InTransit' ? 'Registrar retorno' : 'Registrar entrada'}
              </button>
            ))}
        </div>
        <div className="buttons manage">
          <button className="plain" onClick={choose('edit')}>
            Editar cadastro
          </button>
          <Link to={'/dashboard.html?truck=' + t.id}>Cargas e documentos</Link>
          <Link to={'/operacao.html?truck=' + t.id}>Histórico do caminhão</Link>
          {admin && (
            <>
              <Link to={'/auditoria.html?truckId=' + t.id}>Auditoria</Link>
              <button
                className="plain danger"
                onClick={() => {
                  if (confirm('Remover o caminhão ' + t.plate + '?'))
                    void run(async () => {
                      await send(path + '?expectedVersion=' + encodeURIComponent(t.version), 'DELETE');
                      done('Caminhão removido');
                    });
                }}
              >
                Remover
              </button>
            </>
          )}
        </div>
        <p id="error" role="alert">
          {error?.message}
        </p>
      </div>
    </Modal>
  );
}
