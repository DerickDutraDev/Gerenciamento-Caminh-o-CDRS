export interface Balance {
  freight: number | null;
  received: number;
  costs: number;
  completed: boolean;
  dueDate: string | null;
  outstanding: number | null;
  overdue: boolean;
  profit: number | null;
  margin: number | null;
  loss: boolean;
}

export interface Line {
  id: number;
  truckId: number;
  plate: string;
  origin: string;
  destination: string;
  departedAt: string;
  customer: string | null;
  balance: Balance;
}

export interface Totals {
  trips: number;
  included: number;
  losses: number;
  revenue: number;
  costs: number;
  received: number;
  outstanding: number;
  overdue: number;
  profit: number | null;
  margin: number | null;
}

export interface Report {
  year: number;
  totals: Totals;
  trips: Line[];
  monthly: { month: number; totals: Totals }[];
  vehicles: { truckId: number; plate: string; totals: Totals }[];
  routes: { origin: string; destination: string; totals: Totals }[];
}

export interface Receivables {
  trips: Line[];
  outstanding: number;
  overdue: number;
}

export function collectionState(b: Pick<Balance, 'outstanding' | 'overdue' | 'received'>) {
  if (b.outstanding == null) return 'Sem frete';
  if (b.outstanding === 0) return 'Quitado';
  if (b.overdue) return 'Em atraso';
  return b.received > 0 ? 'Parcial' : 'Em aberto';
}

export const due = (date: string | null) => (date ? date.split('-').reverse().join('/') : '—');
export const months = [
  'Janeiro',
  'Fevereiro',
  'Março',
  'Abril',
  'Maio',
  'Junho',
  'Julho',
  'Agosto',
  'Setembro',
  'Outubro',
  'Novembro',
  'Dezembro',
];

export const tabs = {
  monthly: 'Mensal',
  vehicles: 'Veículos',
  routes: 'Rotas',
  trips: 'Viagens',
  losses: 'Com prejuízo',
  missing: 'Sem frete',
};
export type Tab = keyof typeof tabs;
