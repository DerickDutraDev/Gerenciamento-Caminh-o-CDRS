import type { Truck, Trip, TripTime } from './model';
export function asDate(value: string) {
  return new Date(/Z$|[+-]\d\d:\d\d$/.test(value) ? value : value + 'Z');
}
export function localTime(value: string) {
  return asDate(value).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' });
}
export function duration(seconds: number | null) {
  if (seconds == null) return '—';
  const minutes = Math.floor(seconds / 60);
  if (minutes < 1) return '< 1 min';
  if (minutes < 60) return minutes + ' min';
  const rest = minutes % 60;
  return Math.floor(minutes / 60) + ' h' + (rest ? ' ' + rest + ' min' : '');
}
export const elapsed = (start: string) => duration((Date.now() - asDate(start).getTime()) / 1000);
export function overdue(trip?: TripTime | null, now = Date.now()) {
  return Boolean(
    trip?.departedAt &&
    !trip.completedAt &&
    trip.expectedReturnAt &&
    asDate(trip.expectedReturnAt).getTime() < now
  );
}
export function forecastLabel(trip: Trip) {
  if (!trip.expectedReturnAt) return 'Sem previsão';
  return (
    (trip.estimatedFromHistory ? 'Estimativa da rota' : 'Retorno previsto') +
    ' · ' +
    localTime(trip.expectedReturnAt)
  );
}
export function timing(t: Truck) {
  return [
    t.yardSince && 'Pátio · ' + elapsed(t.yardSince),
    t.loadingSince && 'Carga · ' + elapsed(t.loadingSince),
    t.trip?.departedAt && 'Em viagem · ' + elapsed(t.trip.departedAt),
  ]
    .filter(Boolean)
    .join(' / ');
}
export function fleetWarnings(t: Truck) {
  const warnings: string[] = [];
  if (!t.driverId) warnings.push('Sem motorista');
  else if (t.licenseState === 'Missing') warnings.push('CNH sem validade informada');
  else if (t.licenseState === 'Expired') warnings.push('CNH vencida');
  else if (t.licenseState === 'Expiring') warnings.push('CNH a vencer');
  if (t.serviceState === 'Due') warnings.push('Preventiva vencida');
  else if (t.serviceState === 'Soon' && t.nextServiceKm != null && t.odometerKm != null)
    warnings.push('Revisão em ' + (t.nextServiceKm - t.odometerKm) + ' km');
  return warnings;
}
export function matchesPlate(plate: string | null, query: string) {
  const key = (s: string) => s.replace(/[ -]/g, '').toUpperCase();
  const term = key(query);
  return !query || Boolean(plate && term && key(plate).includes(term));
}
export function dateField(date: Date) {
  return [date.getFullYear(), date.getMonth() + 1, date.getDate()]
    .map((n) => String(n).padStart(2, '0'))
    .join('-');
}
export function preset(days: number) {
  const date = new Date();
  const last = dateField(date);
  date.setDate(date.getDate() - days + 1);
  return { first: dateField(date), last };
}
export function period(first: string, last: string) {
  if (first > last) throw new Error('A data inicial deve ser anterior ou igual à final.');
  const from = new Date(first + 'T00:00:00');
  const until = new Date(last + 'T00:00:00');
  until.setDate(until.getDate() + 1);
  return { from: from.toISOString(), until: until.toISOString() };
}
export const number = new Intl.NumberFormat('pt-BR', { maximumFractionDigits: 2 });
export const percent = (value: number | null) => (value == null ? '—' : number.format(value) + '%');
