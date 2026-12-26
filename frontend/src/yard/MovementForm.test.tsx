// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { startSession } from '../api';
import type { Truck } from '../model';
import { Editor } from './Editor';

// O jsdom ainda não implementa a abertura e o fechamento nativos do diálogo.
HTMLDialogElement.prototype.showModal = function () {
  this.open = true;
};
HTMLDialogElement.prototype.close = function () {
  this.open = false;
};

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
});

const truck: Truck = {
  id: 10,
  plate: 'ABC1234',
  model: 'FH',
  version: 'v1',
  driverId: 5,
  driverName: 'Ana',
  licenseState: 'Valid',
  licenseExpiresOn: null,
  capacityKg: 6000,
  status: 'Loading',
  isInYard: true,
  yardSince: null,
  loadingSince: null,
  trip: null,
  odometerKm: null,
  nextServiceKm: null,
  serviceState: 'Current',
};

async function movement(vehicle: Truck) {
  const mock = vi.fn<typeof fetch>().mockResolvedValueOnce(Response.json({ token: 'csrf' }));
  vi.stubGlobal('fetch', mock);
  await startSession();
  const done = vi.fn();
  render(<Editor task={{ kind: 'movement', truck: vehicle }} open={vi.fn()} close={vi.fn()} done={done} />);
  return { mock, done };
}

it('reenvia a mesma saída após perder a resposta sem recarregar o caminhão', async () => {
  const { mock, done } = await movement(truck);
  mock.mockRejectedValueOnce(new TypeError('Failed to fetch')).mockResolvedValueOnce(Response.json({}));
  const confirm = screen.getByRole('button', { name: 'Confirmar saída' });
  fireEvent.click(confirm);
  expect(await screen.findByText(/Confira o registro/)).toBeTruthy();
  expect(done).not.toHaveBeenCalled();
  fireEvent.click(confirm);
  await waitFor(() => expect(done).toHaveBeenCalledTimes(1));
  expect(mock).toHaveBeenCalledTimes(3);
  const [, first, retry] = mock.mock.calls;
  expect(first[0]).toBe('/api/movements/exit');
  expect(JSON.parse(String(first[1]?.body))).toMatchObject({
    operationId: expect.any(String),
    truckId: 10,
    expectedVersion: 'v1',
    expectedStatus: 'Loading',
    expectedDriverId: 5,
    expectedTripId: 0,
  });
  expect(retry[1]?.body).toBe(first[1]?.body);
});

it('pede o motivo do atraso se o prazo vencer durante a confirmação de retorno', async () => {
  const trip = {
    id: 3,
    version: 'v3',
    origin: 'CD',
    destination: 'Santos',
    departedAt: '2026-01-10T10:00:00Z',
    expectedReturnAt: new Date(Date.now() + 60000).toISOString(),
    estimatedFromHistory: false,
  };
  const { mock, done } = await movement({ ...truck, isInYard: false, status: 'InTransit', trip });
  mock
    .mockResolvedValueOnce(
      Response.json({ detail: 'Informe o atraso.', code: 'delay_reason' }, { status: 400 })
    )
    .mockResolvedValueOnce(Response.json({}));
  const confirm = screen.getByRole('button', { name: 'Confirmar retorno' });
  expect(screen.queryByLabelText('Motivo do atraso')).toBeNull();
  fireEvent.click(confirm);
  const reason = await screen.findByLabelText('Motivo do atraso');
  expect(screen.getByRole('alert').textContent).toBe('Informe o atraso.');
  fireEvent.change(reason, { target: { value: 'Trânsito' } });
  fireEvent.click(confirm);
  await waitFor(() => expect(done).toHaveBeenCalledTimes(1));
  expect(JSON.parse(String(mock.mock.calls[2][1]?.body))).toMatchObject({
    delayReason: 'Trânsito',
    expectedTripId: 3,
  });
});
