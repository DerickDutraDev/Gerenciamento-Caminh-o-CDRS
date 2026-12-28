import { describe, it, expect } from 'vitest';
import { suggestionPath, punctuality, countTrips } from './model';
describe('Análises da operação', () => {
  it('distingue falta de prazo de atrasos em todas as viagens', () => {
    expect(punctuality({ onTime: 0, scheduled: 0 })).toBeNull();
    expect(punctuality({ onTime: 0, scheduled: 2 })).toBe(0);
    expect(punctuality({ onTime: 3, scheduled: 4 })).toBe(75);
  });
  it('envia o peso decimal e só usa a viagem de referência quando selecionada', () => {
    expect(suggestionPath('150.25', '')).toBe('insights/suggestions?weightKg=150.25');
    expect(suggestionPath('150.25', '8')).toBe('insights/suggestions?weightKg=150.25&tripId=8');
  });
  it('mostra a quantidade usada no cálculo', () => {
    expect(countTrips(0)).toBe('0 viagens');
    expect(countTrips(1)).toBe('1 viagem');
    expect(countTrips(5)).toBe('5 viagens');
  });
});
