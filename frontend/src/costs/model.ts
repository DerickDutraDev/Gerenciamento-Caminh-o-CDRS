import type { Balance } from '../finance/model';
import { number } from '../format';
import { downloadCsv } from '../reports/csv';

export const categories = { Fuel: 'Abastecimento', Toll: 'Pedágio', Maintenance: 'Manutenção' };
export type Category = keyof typeof categories;
export interface Totals {
  trips: number;
  distanceKm: number;
  total: number;
  fuel: number;
  toll: number;
  maintenance: number;
  liters: number;
  deliveries: number;
  pending: number;
  costPerKm: number | null;
  kmPerLiter: number | null;
  costPerDelivery: number | null;
  measuredTrips: number;
  fueledTrips: number;
  settledTrips: number;
}
export interface Journey {
  id: number;
  truckId: number;
  origin: string;
  destination: string;
  plate: string;
  departedAt: string;
  completedAt: string | null;
  departureOdometerKm: number | null;
  startKm: number | null;
  endKm: number | null;
  costs: Pick<Totals, 'total' | 'fuel' | 'toll' | 'maintenance' | 'liters' | 'deliveries' | 'pending'> & {
    distanceKm: number | null;
  };
}
export interface Detail {
  trip: Journey;
  balance: Balance;
  customer: string | null;
  payments: { id: number; reference: string; amount: number; receivedAt: string }[];
  totals: Totals;
  expenses: {
    id: number;
    category: Category;
    receipt: string;
    amount: number;
    liters: number | null;
    recordedAt: string;
    reversedAt: string | null;
    reversalReason: string | null;
  }[];
}
export interface Report {
  trips: Journey[];
  vehicles: { truckId: number; plate: string; totals: Totals }[];
  routes: { origin: string; destination: string; totals: Totals }[];
  totals: Totals;
}
export const tabs = { trips: 'Viagens', vehicles: 'Veículos', routes: 'Rotas' };
export type Tab = keyof typeof tabs;
const currency = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });
export const money = (value: number | null) => (value == null ? '—' : currency.format(value));
export const efficiency = (value: number | null) => (value == null ? '—' : number.format(value) + ' km/L');
export const liters = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 3 });
export const route = (t: Pick<Journey, 'origin' | 'destination'>) => t.origin + ' → ' + t.destination;

export function exportCosts(data: Report, tab: Tab, first: string, last: string) {
  const filename = 'custos-' + tab + '-' + first + '-' + last;
  const fields = [
    'Combustível (R$)',
    'Pedágios (R$)',
    'Manutenção (R$)',
    'Total (R$)',
    'Litros',
    'Km',
    'Entregas',
    'Pendentes',
  ];
  const amounts = (t: Journey['costs']) => [
    t.fuel,
    t.toll,
    t.maintenance,
    t.total,
    t.liters,
    t.distanceKm,
    t.deliveries,
    t.pending,
  ];
  if (tab === 'trips') {
    downloadCsv(
      filename,
      ['Viagem', 'Veículo', 'Placa', 'Origem', 'Destino', 'Saída (UTC)', 'Retorno (UTC)', ...fields],
      data.trips.map((t) => [
        t.id,
        t.truckId,
        t.plate,
        t.origin,
        t.destination,
        t.departedAt,
        t.completedAt,
        ...amounts(t.costs),
      ])
    );
    return;
  }
  const values = (t: Totals) => [t.trips, ...amounts(t), t.costPerKm, t.kmPerLiter, t.costPerDelivery];
  const header = ['Viagens', ...fields, 'R$/km', 'Km/L', 'R$/entrega'];
  if (tab === 'vehicles')
    downloadCsv(
      filename,
      ['Veículo', 'Placa', ...header],
      data.vehicles.map((v) => [v.truckId, v.plate, ...values(v.totals)])
    );
  else
    downloadCsv(
      filename,
      ['Origem', 'Destino', ...header],
      data.routes.map((r) => [r.origin, r.destination, ...values(r.totals)])
    );
}
