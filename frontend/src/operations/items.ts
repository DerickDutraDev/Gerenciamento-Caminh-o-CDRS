import { localTime } from '../format';
import { deliveryLabels, type Outcome } from '../model';

export const categories = [
  ['late', 'Retornos em atraso', 'route'],
  ['license', 'CNHs irregulares', 'person'],
  ['maintenance', 'Manutenção', 'wrench'],
  ['delivery', 'Entregas pendentes', 'parcel'],
] as const;

const labels = {
  late: 'Retorno em atraso',
  license: 'CNH vencida',
  maintenance: 'Revisão vencida',
  delivery: 'Entrega pendente',
  trip: 'Viagem',
  truck: 'Caminhão',
  driver: 'Motorista',
  document: 'Documento',
  entry: 'Entrada',
  exit: 'Saída',
  cancel: 'Viagem cancelada',
  deliveryResult: 'Entrega',
  serviceStart: 'Início da manutenção',
  serviceEnd: 'Fim da manutenção',
  loading: 'Início do carregamento',
};

export interface Item {
  kind: keyof typeof labels;
  id: number;
  truckId: number | null;
  tripId: number | null;
  plate: string | null;
  title: string;
  detail: string | null;
  at: string | null;
}

export function label(item: Item) {
  if (item.kind === 'maintenance' && (item.at || item.detail)) return 'Em manutenção';
  if (item.kind === 'license' && !item.detail) return 'CNH sem validade informada';
  if (item.kind === 'deliveryResult' && item.detail)
    return 'Entrega · ' + deliveryLabels[item.detail as Outcome];
  return labels[item.kind];
}

export function description(item: Item) {
  if (item.kind === 'license')
    return item.detail && 'Venceu em ' + item.detail.split('-').reverse().join('/');
  const date = item.at && localTime(item.at);
  const when =
    date &&
    (item.kind === 'delivery' ? 'Saída em ' : item.kind === 'late' ? 'Previsão de retorno em ' : '') + date;
  return [item.kind !== 'deliveryResult' && item.detail, when].filter(Boolean).join(' · ');
}

export function action(item: Item, readOnly: boolean): [string, string] {
  const { kind, truckId, tripId, id } = item;
  const panel = '/dashboard.html?truck=' + truckId;
  const trip = panel + '&trip=' + (tripId ?? 0);
  switch (kind) {
    case 'driver':
    case 'license':
      return readOnly
        ? ['Consultar motorista', '/motoristas.html?q=' + encodeURIComponent(item.title)]
        : [kind === 'driver' ? 'Editar motorista' : 'Atualizar CNH', '/motoristas.html?id=' + id];
    case 'maintenance':
    case 'serviceStart':
    case 'serviceEnd':
      return ['Ver manutenção', '/manutencao.html?id=' + truckId];
    case 'late':
      return readOnly
        ? ['Ver viagem', trip]
        : [
            'Registrar retorno',
            '/patio.html?q=' + encodeURIComponent(item.plate ?? '') + '&returnTrip=' + tripId + '#transito',
          ];
    case 'document':
      return ['Ver documento', trip + '&document=' + id];
    case 'delivery':
      return readOnly
        ? ['Consultar carga', trip + '&cargo=' + id]
        : ['Registrar entrega', trip + '&cargo=' + id];
    case 'deliveryResult':
      return ['Ver entrega', trip + '&cargo=' + id];
    case 'truck':
      return readOnly
        ? ['Ver no painel', panel]
        : ['Ver na frota', '/patio.html?q=' + encodeURIComponent(item.plate ?? '') + '#frota'];
    default:
      return tripId ? ['Ver viagem', trip] : ['Ver no painel', panel];
  }
}
