// @vitest-environment jsdom
import { afterEach, it, vi, expect } from 'vitest';
import { cleanup, render, screen, fireEvent } from '@testing-library/react';
import { startSession } from '../api';
import { DispatchPanel } from './DispatchPanel';

const draft = { origin: 'Campinas', destination: 'Itu', loads: [{ destination: 'Itu', weightKg: 23 }] };
const candidate = { id: 5, plate: 'ABC1234', version: 'a', trip: null, availableKg: 100 };
const response = {
  route: {
    located: true,
    stops: [{ city: 'Itu', group: 1, weightKg: 23, loads: 1, fromPreviousKm: 47, invoiceIndexes: [0] }],
  },
  vehicle: { ...candidate, tripId: null, capacityKg: 100, remainingKg: 77, occupancy: 23 },
  weightKg: 23,
  avoidedTrips: 0,
  estimate: { cost: 50, profit: -10, margin: -25, historicalTrips: 0 },
};
async function setup() {
  const mock = vi.fn<typeof fetch>().mockResolvedValueOnce(Response.json({ token: 'csrf' }));
  vi.stubGlobal('fetch', mock);
  await startSession();
  return mock;
}
afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

it('converte decimais, identifica as notas e aplica o caminhão com confirmação', async () => {
  const mock = await setup();
  const choose = vi.fn();
  render(<DispatchPanel draft={draft} options={[candidate]} choose={choose} invoices={['123']} />);
  mock.mockResolvedValueOnce(Response.json(response));
  fireEvent.change(screen.getByLabelText('Percurso (km)'), { target: { value: '20' } });
  expect(screen.getByRole('button').hasAttribute('disabled')).toBe(true);
  fireEvent.change(screen.getByLabelText('Custo (R$/km)'), { target: { value: '2,50' } });
  fireEvent.change(screen.getByLabelText('Frete total (R$)'), { target: { value: '40' } });
  fireEvent.click(screen.getByText('Simular rota'));
  expect(await screen.findByText('-25%')).toBeTruthy();
  expect(screen.getByText('NF-e 123')).toBeTruthy();
  expect(JSON.parse(String(mock.mock.calls[1][1]?.body))).toMatchObject({
    roadKm: 20,
    costPerKm: 2.5,
    revenue: 40,
  });
  expect(choose).not.toHaveBeenCalled();
  fireEvent.click(screen.getByText('Usar ABC1234'));
  expect(choose).toHaveBeenCalledWith(5);
  fireEvent.change(screen.getByLabelText('Frete total (R$)'), { target: { value: '51' } });
  expect(screen.queryByText('-25%')).toBeNull();
});

it('impede aplicar uma recomendação de viagem que mudou desde a prévia', async () => {
  const mock = await setup();
  render(<DispatchPanel draft={draft} options={[candidate]} choose={vi.fn()} />);
  mock.mockResolvedValueOnce(Response.json({ ...response, vehicle: { ...response.vehicle, tripId: 8 } }));
  fireEvent.click(screen.getByText('Simular rota'));
  expect(await screen.findByText(/A frota mudou/)).toBeTruthy();
  expect(screen.queryByText('Usar ABC1234')).toBeNull();
});
