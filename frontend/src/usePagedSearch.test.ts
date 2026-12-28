// @vitest-environment jsdom
import { act, renderHook } from '@testing-library/react';
import { expect, it, vi } from 'vitest';
import { usePagedSearch } from './usePagedSearch';

const fleet = ['ABC-1234', 'ABC1235', 'ABC1236', 'DEF1234', 'XYZ-0123'];

it('volta à primeira página ao pesquisar uma placa ou limpar o filtro', () => {
  const { result } = renderHook(() => usePagedSearch(fleet, (plate) => plate, 2));
  act(() => result.current.pagination.change(3));
  expect(result.current.visible).toEqual(['XYZ-0123']);
  act(() => result.current.filter('  ab-c12  '));
  expect(result.current.visible).toEqual(['ABC-1234', 'ABC1235']);
  expect(result.current.pagination).toMatchObject({ page: 1, total: 3 });
  act(() => result.current.pagination.change(2));
  expect(result.current.visible).toEqual(['ABC1236']);
  act(() => result.current.filter(''));
  expect(result.current.pagination).toMatchObject({ page: 1, total: 5 });
});

it('limita a página visível quando a atualização remove os últimos registros', () => {
  const { result, rerender } = renderHook((items: string[]) => usePagedSearch(items, (t) => t, 2), {
    initialProps: fleet,
  });
  act(() => result.current.pagination.change(3));
  rerender(fleet.slice(0, 3));
  expect(result.current.visible).toEqual(['ABC1236']);
  expect(result.current.pagination.page).toBe(2);
  rerender([]);
  expect(result.current.visible).toEqual([]);
  expect(result.current.pagination).toMatchObject({ page: 1, total: 0 });
});

it('evita percorrer os rótulos sem filtro e preserva a lista original', () => {
  const label = vi.fn((text: string) => text);
  const { result } = renderHook(() => usePagedSearch(fleet, label, 10));
  expect(label).not.toHaveBeenCalled();
  act(() => result.current.filter('ausente'));
  expect(result.current.visible).toEqual([]);
  expect(fleet).toHaveLength(5);
});
