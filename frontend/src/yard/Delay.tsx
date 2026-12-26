import { useEffect, useState } from 'react';
import { asDate, overdue } from '../format';
import type { Trip } from '../model';

export function Delay({ trip, required }: { trip?: Trip | null; required: boolean }) {
  const [late, setLate] = useState(() => overdue(trip));
  useEffect(() => {
    if (!trip?.departedAt || !trip.expectedReturnAt || late) return;
    const due = asDate(trip.expectedReturnAt).getTime();
    let timer: number;
    function check() {
      if (Date.now() > due) setLate(true);
      else timer = window.setTimeout(check, Math.min(due - Date.now() + 100, 2147483647));
    }
    check();
    return () => clearTimeout(timer);
  }, [trip, late]);
  return late || required ? (
    <label className="delay-reason">
      Motivo do atraso
      <input name="delayReason" maxLength={500} required />
    </label>
  ) : null;
}
