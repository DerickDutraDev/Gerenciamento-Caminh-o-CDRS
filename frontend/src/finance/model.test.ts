import { describe, it, expect } from 'vitest';
import { collectionState, due } from './model';

describe('Recebimentos', () => {
  it.each([
    [null, 0, false, 'Sem frete'],
    [100, 0, false, 'Em aberto'],
    [45, 55, false, 'Parcial'],
    [45, 55, true, 'Em atraso'],
    [0, 100, false, 'Quitado'],
  ] as const)(
    'identifica saldo %s e valor recebido %s como %s / %s',
    (outstanding, received, overdue, label) => {
      expect(collectionState({ outstanding, received, overdue })).toBe(label);
    }
  );
  it('mantém o dia do vencimento sem conversão de fuso', () => {
    expect(due('2026-01-01')).toBe('01/01/2026');
    expect(due(null)).toBe('—');
  });
});
