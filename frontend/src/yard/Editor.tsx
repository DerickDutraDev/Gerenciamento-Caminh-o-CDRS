import { TripDispatch } from './DispatchPanel';
import { InvoiceImport } from './InvoiceImport';
import { CargoForm } from './CargoForm';
import { MovementForm } from './MovementForm';
import { PlanTrip, UpdateTrip } from './TripForms';
import { Details } from './TruckDetails';
import { TruckForm } from './TruckForm';
import type { Actions, Task } from './tasks';

export function Editor({ task, ...actions }: Actions & { task: Task }) {
  switch (task.kind) {
    case 'dispatch':
      return <TripDispatch close={actions.close} truck={task.truck} />;
    case 'import':
      return <InvoiceImport {...actions} />;
    case 'create':
      return <TruckForm {...actions} />;
    case 'entry':
      return <MovementForm {...actions} />;
    case 'details':
      return <Details {...actions} truck={task.truck} />;
    case 'edit':
      return <TruckForm {...actions} truck={task.truck} />;
    case 'movement':
      return <MovementForm {...actions} truck={task.truck} />;
    case 'plan':
      return <PlanTrip {...actions} truck={task.truck} />;
    case 'cancel':
    case 'forecast':
      return <UpdateTrip {...actions} truck={task.truck} kind={task.kind} />;
    case 'cargo':
      return <CargoForm {...actions} truck={task.truck} />;
  }
}
