// @vitest-environment jsdom
import { afterEach, expect, it, vi } from 'vitest';
import { act, cleanup, render, screen, renderHook, fireEvent } from '@testing-library/react';
import { Context, useAction, useQuery } from './shared';
import { Navigation } from './account';
import type { Role } from './model';
import { get, send, startSession } from './api';

afterEach(() => {
  cleanup();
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
      <Navigation />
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
