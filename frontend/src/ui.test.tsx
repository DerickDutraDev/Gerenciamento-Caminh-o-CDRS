// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { act, cleanup, render, screen, renderHook, fireEvent } from '@testing-library/react';
import { Context, useAction, useQuery } from './shared';
import { MemoryRouter } from 'react-router';
import { watchUpdates } from './live';
import { useFleetPage } from './yard/useFleetPage';
import { ThemeButton } from './Theme';
import History from './reports/History';
import type { Departure, Result } from './reports/types';
import Breakdown from './Breakdown';
import { Navigation } from './account';
import type { Role } from './model';
import { get, send, startSession } from './api';

afterEach(() => {
  cleanup();
  vi.useRealTimers();
  localStorage.removeItem('truckyard-theme');
  delete document.documentElement.dataset.theme;
  vi.unstubAllGlobals();
});

function menu(role: Role) {
  return (
    <Context.Provider
      value={{
        session: { username: 'Ana', role, token: 'test', yard: 'CD', setup: false },
        hash: '',
        setYard: vi.fn(),
        toast: vi.fn(),
      }}
    >
      <MemoryRouter>
        <Navigation />
      </MemoryRouter>
    </Context.Provider>
  );
}
it('respeita o perfil na navegação', () => {
  const { rerender } = render(menu('Gestor'));
  expect(screen.queryByText('Pátio')).toBeNull();
  expect(screen.queryByText('Administração')).toBeNull();
  expect(screen.getByText('Relatórios')).toBeTruthy();
  rerender(menu('Operador'));
  expect(screen.getByText('Pátio')).toBeTruthy();
  expect(screen.queryByText('Auditoria')).toBeNull();
  rerender(menu('Administrador'));
  expect(screen.getByText('Auditoria')).toBeTruthy();
});

it('ignora o segundo envio e libera nova tentativa se a conexão falhar', async () => {
  const pending = Promise.withResolvers<void>();
  const save = vi.fn(() => pending.promise);
  function Form() {
    const { run, error } = useAction();
    return (
      <>
        <button onClick={() => run(save)}>Registrar</button>
        {error?.message}
      </>
    );
  }
  render(<Form />);
  const button = screen.getByRole('button');
  fireEvent.click(button);
  fireEvent.click(button);
  expect(save).toHaveBeenCalledTimes(1);
  await act(async () => pending.reject(new Error('Sem conexão')));
  expect(screen.getByText('Sem conexão')).toBeTruthy();
  save.mockResolvedValueOnce(undefined);
  await act(async () => {
    fireEvent.click(button);
  });
  expect(save).toHaveBeenCalledTimes(2);
  expect(screen.queryByText('Sem conexão')).toBeNull();
});

it('descarta a resposta atrasada de outro caminhão', async () => {
  const first = Promise.withResolvers<string>();
  const second = Promise.withResolvers<string>();
  const { result, rerender } = renderHook(
    (id: string) => useQuery(id, () => (id === '1' ? first.promise : second.promise)),
    { initialProps: '1' }
  );
  rerender('2');
  await act(async () => second.resolve('Caminhão 2'));
  await act(async () => first.resolve('Caminhão 1'));
  expect(result.current.data).toBe('Caminhão 2');
});

it('envia o token nas gravações sem forçar Content-Type em anexos', async () => {
  const mock = vi
    .fn<typeof fetch>()
    .mockResolvedValueOnce(Response.json({ token: 'csrf' }))
    .mockResolvedValueOnce(Response.json([]))
    .mockResolvedValueOnce(Response.json({}));
  vi.stubGlobal('fetch', mock);
  await startSession();
  await get('trucks');
  await send('nfe/upload/1', 'POST', new FormData());
  expect(new Headers(mock.mock.calls[1][1]?.headers).has('X-CSRF-TOKEN')).toBe(false);
  const headers = new Headers(mock.mock.calls[2][1]?.headers);
  expect(headers.get('X-CSRF-TOKEN')).toBe('csrf');
  expect(headers.has('Content-Type')).toBe(false);
});

it('mantém o tema ao reabrir a tela e acompanha a escolha de outra aba', () => {
  const first = render(<ThemeButton />);
  const toggle = () => screen.getByRole('button', { name: 'Tema escuro' });
  fireEvent.click(toggle());
  expect(document.documentElement.dataset.theme).toBe('dark');
  first.unmount();
  render(<ThemeButton />);
  expect(toggle().getAttribute('aria-pressed')).toBe('true');
  localStorage.setItem('truckyard-theme', 'light');
  fireEvent(window, new StorageEvent('storage', { key: 'truckyard-theme' }));
  expect(toggle().getAttribute('aria-pressed')).toBe('false');
  expect(document.documentElement.dataset.theme).toBe('light');
});

it('permite selecionar e remover um filtro e desativa categorias sem registros', () => {
  const change = vi.fn();
  const props = {
    id: 'distribution',
    unit: 'Veículos',
    onChange: change,
    items: [
      { key: 'Loading', label: 'Carregando', count: 2, share: 100, color: 'orange' },
      { key: 'InTransit', label: 'Em trânsito', count: 0, share: 0, color: 'green' },
    ],
  };
  const { rerender } = render(<Breakdown {...props} />);
  const inactive = screen.getByRole('button', { name: /Em trânsito/ });
  expect(inactive.hasAttribute('disabled')).toBe(true);
  fireEvent.click(inactive);
  expect(change).not.toHaveBeenCalled();
  const loading = screen.getByRole('button', { name: /Carregando/ });
  fireEvent.click(loading);
  expect(change).toHaveBeenCalledWith('Loading');
  rerender(<Breakdown {...props} selected="Loading" />);
  expect(loading.getAttribute('aria-pressed')).toBe('true');
  fireEvent.click(loading);
  expect(change).toHaveBeenLastCalledWith(undefined);
});

it('combina o resultado com o motorista e conta cada saída uma única vez', () => {
  function departure(id: number, partial: number): Departure {
    return {
      truckId: id,
      plate: 'ABC100' + id,
      driverId: id,
      driverName: 'Motorista ' + id,
      tripId: id,
      origin: 'Campinas',
      destination: 'Santos',
      departedAt: '2026-12-18T12:00:00Z',
      expectedReturnAt: null,
      completedAt: null,
      loadedKg: null,
      capacityKg: null,
      occupancyPercent: null,
      deliveries: {
        total: 2,
        delivered: 2 - partial,
        partial,
        refused: 0,
        returned: 0,
        pending: 0,
        deliveredPercent: (2 - partial) * 50,
        partialPercent: partial * 50,
        refusedPercent: 0,
        returnedPercent: 0,
        pendingPercent: 0,
      },
    };
  }
  const departures = [departure(1, 2), departure(2, 0), departure(3, 1)];
  const view = (result?: Result) => (
    <MemoryRouter>
      <History
        departures={departures}
        range={{ first: '2026-12-18', last: '2026-12-18' }}
        result={result}
        clearResult={vi.fn()}
      />
    </MemoryRouter>
  );
  const { rerender } = render(view('partial'));
  expect(screen.getByRole('status').textContent).toContain('2 de 3');
  expect(screen.queryByText('ABC1002')).toBeNull();
  fireEvent.change(screen.getByLabelText('Filtrar histórico por motorista'), { target: { value: '1' } });
  expect(screen.getByRole('status').textContent).toContain('1 de 3');
  rerender(view('delivered'));
  expect(screen.getByText('Nenhuma saída encontrada.')).toBeTruthy();
  expect(screen.getByRole('button', { name: 'CSV de saídas' }).hasAttribute('disabled')).toBe(true);
});

it('agrupa a digitação e volta à primeira página ao pesquisar', async () => {
  vi.useFakeTimers();
  const mock = vi.fn<typeof fetch>().mockImplementation(async () => Response.json({ items: [] }));
  vi.stubGlobal('fetch', mock);
  const { result } = renderHook(() => useFleetPage('yard'));
  await act(async () => result.current.setPage(3));
  expect(mock.mock.calls.at(-1)?.[0]).toContain('page=3');
  mock.mockClear();
  act(() => result.current.setSearch('A'));
  act(() => result.current.setSearch('Ana & Luís'));
  expect(mock).not.toHaveBeenCalled();
  await act(async () => {
    await vi.advanceTimersByTimeAsync(250);
  });
  expect(mock).toHaveBeenCalledTimes(1);
  const params = new URL(String(mock.mock.calls[0][0]), 'http://localhost').searchParams;
  expect(params.get('page')).toBe('1');
  expect(params.get('scope')).toBe('yard');
  expect(params.get('q')).toBe('Ana & Luís');
});
it('mantém a consulta periódica sem conexão e pausa durante uma edição', () => {
  vi.useFakeTimers();
  const refresh = vi.fn();
  const stop = watchUpdates(refresh);
  const dialog = document.createElement('dialog');
  dialog.open = true;
  document.body.append(dialog);
  try {
    vi.advanceTimersByTime(30000);
    expect(refresh).not.toHaveBeenCalled();
    dialog.open = false;
    vi.advanceTimersByTime(30000);
    expect(refresh).toHaveBeenCalledTimes(1);
  } finally {
    stop();
    dialog.remove();
  }
  vi.advanceTimersByTime(30000);
  expect(refresh).toHaveBeenCalledTimes(1);
});
