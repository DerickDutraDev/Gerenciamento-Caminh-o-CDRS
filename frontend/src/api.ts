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
  const response = await request('session', { cache: 'no-store' });
  session = await response.json();
  return session;
}

async function readProblem(response: Response) {
  const problem = await response.json().catch(() => null);
  const code = typeof problem?.code === 'string' ? problem.code : undefined;
  const seconds = Number(response.headers.get('Retry-After'));
  if (response.status === 429 && Number.isSafeInteger(seconds) && seconds > 0) {
    return new ApiError(`Limite de solicitações atingido. Tente novamente em ${seconds} s.`, code);
  }
  if (response.status >= 500 && typeof problem?.traceId === 'string') {
    return new ApiError('Falha interna. Informe ao administrador o código ' + problem.traceId + '.', code);
  }
  const detail = typeof problem?.detail === 'string' ? problem.detail.trim() : '';
  return new ApiError(detail || 'Não foi possível concluir a operação. Tente novamente.', code);
}

async function request(path: string, options: RequestInit = {}) {
  const headers = new Headers(options.headers);
  const writing = options.method && options.method !== 'GET';
  if (writing) headers.set('X-CSRF-TOKEN', session.token);

  let response: Response;
  try {
    response = await fetch('/api/' + path, { ...options, headers });
  } catch (error) {
    if (options.signal?.aborted) throw error;
    throw new ApiError(
      writing
        ? 'Não foi possível confirmar o envio. Confira o registro antes de tentar novamente.'
        : 'Não foi possível consultar o sistema. Verifique sua conexão e tente novamente.'
    );
  }
  if (response.status === 401 && session?.username) {
    location.replace('/login.html');
    throw new ApiError('Sua sessão expirou.');
  }
  if (!response.ok) throw await readProblem(response);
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
