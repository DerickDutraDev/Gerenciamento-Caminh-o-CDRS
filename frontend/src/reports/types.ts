export interface Totals {
  plate: string;
  entries: number;
  exits: number;
  stays: number;
  averageYardSeconds: number | null;
  loads: number;
  averageLoadingSeconds: number | null;
  returns: number;
  forecasts: number;
  lateReturns: number;
}
export const results = [
  ['delivered', 'Completas'],
  ['partial', 'Parciais'],
  ['refused', 'Recusas'],
  ['returned', 'Devoluções'],
  ['pending', 'Pendentes'],
] as const;
export type Result = (typeof results)[number][0];
type Counts = Record<Result | 'total', number> & Record<`${Result}Percent`, number | null>;
export interface Departure {
  truckId: number;
  plate: string;
  driverId: number | null;
  driverName: string | null;
  departedAt: string;
  tripId: number | null;
  origin: string | null;
  destination: string | null;
  expectedReturnAt: string | null;
  completedAt: string | null;
  loadedKg: number | null;
  capacityKg: number | null;
  occupancyPercent: number | null;
  deliveries: Counts;
}
export interface Dispatch {
  measuredExits: number;
  occupancyPercent: number | null;
  loadedKg: number;
  capacityKg: number;
  departures: Departure[];
  deliveries: Counts;
}
export interface Report {
  total: Totals;
  vehicles: Totals[];
  dispatch: Dispatch;
}
export interface Range {
  first: string;
  last: string;
}
