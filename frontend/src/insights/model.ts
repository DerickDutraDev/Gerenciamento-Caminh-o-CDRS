export interface Sample {
  count: number;
  median: number | null;
}
export interface Route {
  tripId: number;
  origin: string;
  destination: string;
  trips: number;
  estimate: Sample;
  recentResults: number;
  losses: number;
  recurringLoss: boolean;
}
export interface Deviation {
  actual: number;
  median: number;
  count: number;
  changePercent: number;
}
export interface TravelAlert {
  tripId: number;
  plate: string;
  origin: string;
  destination: string;
  departure: string;
  expense: Deviation | null;
  consumption: Deviation | null;
}
export interface Vehicle {
  truckId: number;
  plate: string;
  trips: number;
  included: number;
  profit: number;
  margin: number;
}
export interface Driver {
  driverId: number;
  name: string;
  trips: number;
  distanceKm: number;
  measured: number;
  onTime: number;
  scheduled: number;
}
export interface InsightsReport {
  trips: number;
  withoutDriver: number;
  routes: Route[];
  alerts: TravelAlert[];
  vehicles: Vehicle[];
  drivers: Driver[];
}
export interface Suggestions {
  distance: Sample;
  matches: {
    truckId: number;
    plate: string;
    model: string;
    driver: string;
    capacityKg: number;
    remainingKm: number;
    serviceSoon: boolean;
    routeTrips: number;
    costs: Sample;
  }[];
}

export const countTrips = (n: number) => (n === 1 ? '1 viagem' : n + ' viagens');
export const punctuality = (d: Pick<Driver, 'onTime' | 'scheduled'>) =>
  d.scheduled ? (100 * d.onTime) / d.scheduled : null;

export function suggestionPath(weight: string, tripId: string) {
  const params = new URLSearchParams({ weightKg: weight });
  if (tripId) params.set('tripId', tripId);
  return 'insights/suggestions?' + params;
}
