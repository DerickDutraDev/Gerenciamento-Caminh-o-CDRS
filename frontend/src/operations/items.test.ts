import { expect, it } from 'vitest';
import { action, description, label, type Item } from './items';

function item(kind: Item['kind']): Item {
  return {
    kind,
    id: 11,
    truckId: 4,
    tripId: 7,
    plate: 'ABC1D23',
    title: 'Ana & João',
    detail: null,
    at: null,
  };
}

it('abre o retorno com a placa e a viagem que geraram o alerta', () => {
  expect(action(item('late'), false)[1]).toBe('/patio.html?q=ABC1D23&returnTrip=7#transito');
  expect(action(item('late'), true)).toEqual(['Ver viagem', '/dashboard.html?truck=4&trip=7']);
});

it('mantém a carga selecionada na consulta do gestor sem instruí-lo a registrar uma entrega', () => {
  expect(action(item('delivery'), true)).toEqual([
    'Consultar carga',
    '/dashboard.html?truck=4&trip=7&cargo=11',
  ]);
  expect(action(item('delivery'), false)[0]).toBe('Registrar entrega');
});

it('preserva a seleção de um documento sem vínculo mesmo quando o caminhão tem outras viagens', () => {
  expect(action({ ...item('document'), tripId: null }, false)[1]).toBe(
    '/dashboard.html?truck=4&trip=0&document=11'
  );
});

it('distingue validade ausente de uma habilitação vencida e não desloca a data pelo fuso', () => {
  expect(label(item('license'))).toBe('CNH sem validade informada');
  const expired = { ...item('license'), detail: '2026-03-01' };
  expect(label(expired)).toBe('CNH vencida');
  expect(description(expired)).toBe('Venceu em 01/03/2026');
  expect(action(expired, true)[1]).toBe('/motoristas.html?q=Ana%20%26%20Jo%C3%A3o');
});

it('distingue a revisão vencida do serviço já iniciado', () => {
  expect(label(item('maintenance'))).toBe('Revisão vencida');
  expect(label({ ...item('maintenance'), detail: 'Revisão dos freios' })).toBe('Em manutenção');
});
