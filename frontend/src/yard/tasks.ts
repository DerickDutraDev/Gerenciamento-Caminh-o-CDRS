import type { Truck } from '../model';

export type Task =
  | { kind: 'create' }
  | { kind: 'entry' }
  | { kind: 'import' }
  | {
      kind: 'details' | 'movement' | 'edit' | 'plan' | 'cancel' | 'forecast' | 'dispatch' | 'cargo';
      truck: Truck;
    };
export type Open = (task: Task) => void;
export interface Actions {
  close: () => void;
  done: (message: string) => void;
  open: Open;
}

export function expectedState(truck: Truck) {
  return {
    expectedVersion: truck.version,
    expectedStatus: truck.status,
    expectedDriverId: truck.driverId ?? 0,
    expectedTripId: truck.trip?.id ?? 0,
  };
}
