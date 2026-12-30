import { expect, it } from 'vitest';
import { suggestions, totals, type PreviewFile } from './invoices';

const trucks = [
  { id: 1, version: 'v1', plate: 'ABC-1234', availableKg: 200, trip: null },
  { id: 2, version: 'v2', plate: 'DEF1234', availableKg: 100, trip: null },
];

function note(fields: Partial<PreviewFile['invoice']> = {}): PreviewFile {
  return {
    name: 'carga.xml',
    hash: 'hash',
    invoice: {
      accessKey: '123',
      recipient: null,
      origin: 'Campinas/SP',
      destination: 'Itu/SP',
      description: 'Papel',
      plate: 'abc1234',
      pickup: true,
      delivery: true,
      carrier: 'Transportes',
      weightKg: 1.03,
      minimumKg: 1.03,
      netKg: 1,
      grossKg: 1.03,
      volumes: 2,
      ...fields,
    },
  };
}

it('seleciona a placa do XML e mantém a escolha manual quando ausente', () => {
  expect(suggestions({ files: [note()], trucks })).toMatchObject({
    truckId: 1,
    origin: 'Campinas/SP',
    destination: 'Itu/SP',
  });
  const manual = suggestions({ files: [note({ plate: null })], trucks });
  expect(manual.truckId).toBeUndefined();
  expect(manual.options).toEqual(trucks);
});

it('sinaliza divergências antes de consolidar as cargas', () => {
  const other = note({
    plate: 'DEF1234',
    origin: 'Santos/SP',
    destination: 'São Paulo/SP',
    carrier: 'Outra',
  });
  const result = suggestions({ files: [note(), other], trucks });
  expect(result.options).toEqual([]);
  expect(result.origin).toBe('');
  expect(result.destination).toBe('');
  expect(result.warnings).toContain('Placas diferentes');
  expect(result.warnings).toContain('transportadoras diferentes');
});

it('preserva o peso em centésimos e omite totais incompletos', () => {
  expect(totals([note({ minimumKg: 0.1 }), note({ minimumKg: 0.2 })], ['0.10', '0.20'])).toEqual({
    gross: 0.3,
    net: 2,
    volumes: 4,
    complete: true,
  });
  const files = [note(), note({ netKg: null, volumes: null, weightKg: null })];
  expect(totals(files, ['1.03', '1']).complete).toBe(false);
  expect(totals(files, ['1.03', ''])).toEqual({ gross: 1.03, net: null, volumes: null, complete: false });
});
