export type Role = 'Administrador' | 'Operador' | 'Gestor';
export interface Session {
  username: string | null;
  role: Role | null;
  yard: string | null;
  setup: boolean;
  token: string;
}
export type UserSession = Session & { username: string; role: Role; yard: string };
export interface Driver {
  version: string;
  id: number;
  name: string;
  truckId: number | null;
  plate: string | null;
  licenseExpiresOn: string | null;
  licenseState: 'Missing' | 'Expired' | 'Expiring' | 'Valid';
}
export interface TripTime {
  departedAt: string | null;
  expectedReturnAt: string | null;
  completedAt?: string | null;
}
export interface Trip extends TripTime {
  version: string;
  id: number;
  origin: string;
  destination: string;
  estimatedFromHistory: boolean;
  driverAtDeparture?: string | null;
  cancelledAt?: string | null;
}
export const statuses = {
  Available: 'Disponível',
  InYard: 'No pátio',
  Loading: 'Carregando',
  Unloading: 'Descarregando',
  InTransit: 'Em trânsito',
  Maintenance: 'Manutenção',
};
export type Status = keyof typeof statuses;
export interface Truck {
  version: string;
  id: number;
  plate: string;
  model: string;
  driverName: string;
  driverId: number | null;
  licenseState: Driver['licenseState'];
  licenseExpiresOn: string | null;
  capacityKg: number | null;
  status: Status;
  isInYard: boolean;
  yardSince: string | null;
  loadingSince: string | null;
  trip: Trip | null;
  odometerKm: number | null;
  nextServiceKm: number | null;
  serviceState: 'Due' | 'Soon' | 'Current' | 'Missing';
}
export type Outcome = 'Delivered' | 'Partial' | 'Refused' | 'Returned';
export const deliveryLabels = {
  Delivered: 'Entregue',
  Partial: 'Parcial',
  Returned: 'Devolvida',
  Refused: 'Recusada',
};
export interface Cargo {
  truckId: number;
  releasedAt: string | null;
  id: number;
  tripId: number | null;
  description: string;
  weightKg: number;
  destination: string | null;
  lot: string | null;
  outcome: Outcome | null;
  deliveredKg: number | null;
  returnedKg: number | null;
  deliveryReason: string | null;
}
export interface Invoice {
  id: number;
  tripId: number | null;
  fileName: string;
  downloadUrl: string;
  cargoId: number | null;
  recipient: string | null;
  carrier?: string | null;
  grossKg?: number | null;
  netKg?: number | null;
  volumes?: number | null;
  accessKey: string | null;
}
