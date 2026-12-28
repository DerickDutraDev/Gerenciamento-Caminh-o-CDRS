import { afterEach, expect, it, vi } from 'vitest';
import { get } from './api';

afterEach(() => {
  vi.unstubAllGlobals();
});

it('mostra o tempo de espera informado pelo servidor', async () => {
  const response = Response.json({ code: 'rate_limited' }, { status: 429, headers: { 'Retry-After': '12' } });
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response));
  await expect(get('trucks')).rejects.toMatchObject({
    code: 'rate_limited',
    message: expect.stringContaining('12 s'),
  });
});

it('trata uma resposta de erro sem JSON sem exibir o conteúdo do proxy', async () => {
  vi.stubGlobal(
    'fetch',
    vi.fn().mockResolvedValue(new Response('<html>bad gateway</html>', { status: 502 }))
  );
  await expect(get('trucks')).rejects.toThrow('Não foi possível concluir a operação.');
});

it('identifica falhas internas sem exibir detalhes do servidor', async () => {
  const response = Response.json({ traceId: 'req-23', detail: 'Erro interno do banco' }, { status: 500 });
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(response));
  await expect(get('trucks')).rejects.toThrow('Falha interna. Informe ao administrador o código req-23.');
});

it('preserva o cancelamento de uma consulta ao sair da tela', async () => {
  const signal = AbortSignal.abort();
  vi.stubGlobal('fetch', vi.fn().mockRejectedValue(signal.reason));
  await expect(get('trucks', signal)).rejects.toBe(signal.reason);
});
