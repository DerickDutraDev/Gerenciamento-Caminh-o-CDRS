export function Pagination({
  page,
  size,
  total,
  change,
}: {
  page: number;
  size: number;
  total: number;
  change: (page: number) => void;
}) {
  if (total <= size) return null;
  const start = (page - 1) * size;
  return (
    <div className="fleet-pager">
      <button type="button" className="secondary" disabled={page === 1} onClick={() => change(page - 1)}>
        Anterior
      </button>
      <span role="status">
        {start + 1}–{Math.min(total, start + size)} de {total}
      </span>
      <button
        type="button"
        className="secondary"
        disabled={start + size >= total}
        onClick={() => change(page + 1)}
      >
        Próxima
      </button>
    </div>
  );
}
