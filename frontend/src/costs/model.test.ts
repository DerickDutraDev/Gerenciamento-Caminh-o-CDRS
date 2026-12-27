import { expect, it } from 'vitest';
import { efficiency, liters, money, route } from './model';
import { preset } from '../format';

it('distingue a ausência de medição de um custo zerado', () => {
  expect(money(null)).toBe('—');
  expect(money(0).replace(/\s/g, ' ')).toBe('R$ 0,00');
  expect(efficiency(null)).toBe('—');
  expect(efficiency(3.75)).toBe('3,75 km/L');
  expect(liters.format(10.125)).toBe('10,125');
});
it('mantém o sentido da rota na identificação dos custos', () => {
  expect(route({ origin: 'Campinas', destination: 'Santos' })).toBe('Campinas → Santos');
});
it('considera o dia corrente no período inicial do relatório', () => {
  const { first, last } = preset(30);
  expect(Date.parse(last) - Date.parse(first)).toBe(29 * 86400000);
});
