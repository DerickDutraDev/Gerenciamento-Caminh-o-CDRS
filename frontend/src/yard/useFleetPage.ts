import { useEffect, useState } from 'react';
import { get } from '../api';
import type { Truck } from '../model';
import { useQuery } from '../shared';

interface FleetPage {
  items: Truck[];
  total: number;
  size: number;
  page: number;
  totals: { fleet: number; yard: number; transit: number; loading: number; unloading: number };
}

export function useFleetPage(scope: 'all' | 'transit' | 'yard' | 'outside' | null) {
  const [search, setSearch] = useState('');
  const [term, setTerm] = useState('');
  const [filter, setFilter] = useState('');
  const [page, setPage] = useState(1);
  const pending = term !== search.trim();
  useEffect(() => {
    if (!pending) return;
    const timer = setTimeout(() => {
      setTerm(search.trim());
      setPage(1);
    }, 220);
    return () => clearTimeout(timer);
  }, [search, pending]);
  const params = new URLSearchParams({ scope: scope ?? 'all', page: String(page) });
  if (filter) params.set('status', filter);
  if (term) params.set('q', term);
  const path = 'trucks/page?' + params;
  const result = useQuery(
    scope && !pending ? path : null,
    (signal) => get<FleetPage>(path, signal),
    !!scope && scope !== 'outside'
  );
  const current = result.data?.page;
  useEffect(() => {
    if (current && current !== page) setPage(current);
  }, [current, page]);
  return {
    ...result,
    search,
    setSearch,
    filter,
    applyFilter: (value: string) => {
      setFilter(value);
      setPage(1);
    },
    setPage,
  };
}
