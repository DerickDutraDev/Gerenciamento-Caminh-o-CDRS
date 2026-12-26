import { describe, expect, it } from 'vitest';
import { asDate, duration, matchesPlate, overdue, percent, period } from './format';
import { field } from './reports/csv';

describe('Consulta da operação', () => {
  it('compara placas com e sem separadores', () => {
    expect(matchesPlate('abc-1234', 'ABC 12')).toBe(true);
    expect(matchesPlate('abc-1234', '-')).toBe(false);
    expect(matchesPlate(null, 'ABC')).toBe(false);
  });
  it('considera horários do SQLite em UTC e respeita o fuso informado', () => {
    expect(asDate('2026-12-25T12:00:00')).toEqual(asDate('2026-12-25T09:00:00-03:00'));
  });
  it('só indica atraso de uma viagem que partiu e ainda não retornou', () => {
    const trip = { departedAt: '2026-12-25T12:00:00', expectedReturnAt: '2026-12-25T13:00:00' };
    const now = Date.parse('2026-12-25T13:00:00Z');
    expect(overdue(trip, now)).toBe(false);
    expect(overdue(trip, now + 1)).toBe(true);
    expect(overdue({ ...trip, departedAt: null }, now + 1)).toBe(false);
    expect(overdue({ ...trip, completedAt: trip.expectedReturnAt }, now + 1)).toBe(false);
    expect(overdue({ ...trip, expectedReturnAt: null }, now + 1)).toBe(false);
  });
  it('inclui o último dia no calendário local, mesmo na virada de ano', () => {
    const range = period('2026-12-31', '2026-12-31');
    expect(new Date(range.from)).toEqual(new Date(2026, 11, 31));
    expect(new Date(range.until)).toEqual(new Date(2027, 0, 1));
    expect(() => period('2027-01-01', '2026-12-31')).toThrow();
  });
  it('distingue ocupação zero de medição indisponível', () => {
    expect(percent(0)).toBe('0%');
    expect(percent(null)).toBe('—');
    expect(duration(3660)).toBe('1 h 1 min');
  });
  it('exporta decimais locais e protege textos interpretados como fórmulas', () => {
    expect(field(15.25)).toBe('15,25');
    expect(field(' =1+2')).toBe('"\' =1+2"');
    expect(field('CD "Sul"; A')).toBe('"CD ""Sul""; A"');
  });
});
