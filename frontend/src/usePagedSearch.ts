import { useState } from 'react';

const normalize = (text: string) => text.toLowerCase().replaceAll('-', '').trim();

export function usePagedSearch<T>(items: readonly T[], label: (item: T) => string, size: number) {
  const [search, setSearch] = useState('');
  const [page, change] = useState(1);
  const term = normalize(search);
  const rows = term ? items.filter((item) => normalize(label(item)).includes(term)) : items;
  const current = Math.min(page, Math.max(1, Math.ceil(rows.length / size)));
  const start = (current - 1) * size;

  function filter(value: string) {
    setSearch(value);
    change(1);
  }

  return {
    search,
    filter,
    visible: rows.slice(start, start + size),
    pagination: { page: current, size, total: rows.length, change },
  };
}
