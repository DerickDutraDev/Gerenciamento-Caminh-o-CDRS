import type { Session } from './model';
export class ApiError extends Error {
  constructor(
    message: string,
    readonly code?: string
  ) {
    super(message);
  }
}
export const message = (e: unknown) =>
  e instanceof Error ? e.message : 'Não foi possível concluir a operação.';
let session: Session;
export async function startSession() {
  const response = await fetch('/api/session', { cache: 'no-store' });
  if (!response.ok) throw new Error('Não foi possível consultar a sessão. Atualize a página.');
  session = await response.json();
  return session;
}
async function request(path: string, options: RequestInit = {}) {
  const headers = new Headers(options.headers);
  if (options.method && options.method !== 'GET') headers.set('X-CSRF-TOKEN', session.token);
  const response = await fetch('/api/' + path, { ...options, headers });
  if (response.status === 401 && session.username) {
    location.replace('/login.html');
    throw new Error('Sua sessão expirou.');
  }
  if (!response.ok) {
    const problem = await response.json().catch(() => null);
    throw new ApiError(
      problem?.detail || 'Não foi possível concluir a operação. Tente novamente.',
      problem?.code
    );
  }
  return response;
}
export async function get<T>(path: string, signal?: AbortSignal): Promise<T> {
  return (await request(path, { signal })).json();
}
export function send(path: string, method: 'POST' | 'PUT' | 'DELETE', data?: unknown) {
  return request(
    path,
    data instanceof FormData
      ? { method, body: data }
      : { method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(data) }
  );
}
export function notifyChange() {
  try {
    localStorage.setItem('yard-update', String(Date.now()));
  } catch {
    /* O navegador pode bloquear armazenamento entre abas. */
  }
}
