import type { Departure, Totals } from './types';
import { localTime } from '../format';
type Cell = string | number | null | undefined;
export function field(value: Cell) {
  if (value == null) return '';
  if (typeof value === 'number') return String(value).replace('.', ',');
  const text = /^[\s]*[=+@-]/.test(value) ? "'" + value : value;
  return '"' + text.replaceAll('"', '""') + '"';
}

export function downloadCsv(name: string, header: string[], rows: Cell[][]) {
  const csv = [header, ...rows].map((row) => row.map(field).join(';')).join('\r\n');
  const link = document.createElement('a');
  link.href = URL.createObjectURL(new Blob(['\uFEFF', csv], { type: 'text/csv;charset=utf-8' }));
  link.download = name + '.csv';
  link.click();
  setTimeout(() => URL.revokeObjectURL(link.href), 1000);
}

export function exportHistory(rows: Departure[], first: string, last: string) {
  const header = [
    'Veículo',
    'Placa',
    'Código do motorista',
    'Motorista',
    'Saída',
    'Viagem',
    'Origem',
    'Destino',
    'Previsão',
    'Retorno',
    'Carga (kg)',
    'Capacidade (kg)',
    'Ocupação (%)',
    'Completas',
    'Parciais',
    'Recusas',
    'Devoluções',
    'Pendentes',
  ];
  const data = rows.map((d) => [
    d.truckId,
    d.plate,
    d.driverId,
    d.driverName,
    localTime(d.departedAt),
    d.tripId,
    d.origin,
    d.destination,
    d.expectedReturnAt && localTime(d.expectedReturnAt),
    d.completedAt && localTime(d.completedAt),
    d.loadedKg,
    d.capacityKg,
    d.occupancyPercent,
    d.deliveries.delivered,
    d.deliveries.partial,
    d.deliveries.refused,
    d.deliveries.returned,
    d.deliveries.pending,
  ]);
  downloadCsv('saidas-' + first + '-a-' + last, header, data);
}

export function exportActivity(vehicles: Totals[], first: string, last: string) {
  const header = [
    'Placa',
    'Entradas',
    'Saídas',
    'Permanências',
    'Média no pátio (s)',
    'Carregamentos',
    'Média de carga (s)',
    'Retornos',
    'Com previsão',
    'Atrasados',
  ];
  const rows = vehicles.map((item) => [
    item.plate,
    item.entries,
    item.exits,
    item.stays,
    item.averageYardSeconds == null ? null : Number(item.averageYardSeconds.toFixed(1)),
    item.loads,
    item.averageLoadingSeconds == null ? null : Number(item.averageLoadingSeconds.toFixed(1)),
    item.returns,
    item.forecasts,
    item.lateReturns,
  ]);
  downloadCsv('truckyard-' + first + '-a-' + last, header, rows);
}
