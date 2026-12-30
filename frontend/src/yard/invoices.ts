export interface Candidate {
  id: number;
  version: string;
  plate: string;
  availableKg: number;
  trip: { id: number; version: string; origin: string; destination: string } | null;
}
export interface PreviewFile {
  name: string;
  hash: string;
  invoice: {
    accessKey: string;
    recipient: string | null;
    origin: string | null;
    destination: string | null;
    pickup: boolean;
    delivery: boolean;
    description: string | null;
    plate: string | null;
    carrier: string | null;
    volumes: number | null;
    grossKg: number | null;
    netKg: number | null;
    weightKg: number | null;
    minimumKg: number;
  };
}
export interface Preview {
  files: PreviewFile[];
  trucks: Candidate[];
}
function distinct(values: (string | null)[]) {
  return Array.from(new Set(values.filter((v): v is string => !!v)));
}
function plateKey(value: string) {
  return value.replace(/[- ]/g, '').toUpperCase();
}

export function suggestions({ files, trucks }: Preview) {
  const invoices = files.map((f) => f.invoice);
  const plates = distinct(invoices.map((i) => i.plate && plateKey(i.plate)));
  const origins = distinct(invoices.map((i) => i.origin));
  const destinations = distinct(invoices.map((i) => i.destination));
  const carriers = distinct(invoices.map((i) => i.carrier));
  const options = trucks.filter(
    (t) => !plates.length || (plates.length === 1 && plateKey(t.plate) === plates[0])
  );
  return {
    options,
    truckId: plates.length === 1 ? options[0]?.id : undefined,
    origin: origins.length === 1 ? origins[0] : '',
    destination: destinations.length === 1 ? destinations[0] : '',
    warnings: [
      plates.length > 1 && 'Placas diferentes. Separe as notas por caminhão.',
      !options.length &&
        plates.length < 2 &&
        'Nenhum caminhão compatível no pátio. Confira placa, capacidade e manutenção.',
      origins.length > 1 && 'Origens diferentes. Confira o ponto de partida.',
      destinations.length > 1 && 'Entregas em locais diferentes. Confira o destino final da viagem.',
      carriers.length > 1 && 'As notas indicam transportadoras diferentes.',
    ]
      .filter(Boolean)
      .join(' '),
  };
}

export function totals(files: PreviewFile[], weights: string[]) {
  function sum(field: 'netKg' | 'volumes') {
    return files.every((f) => f.invoice[field] != null)
      ? files.reduce((total, f) => total + (f.invoice[field] ?? 0), 0)
      : null;
  }
  const complete = weights.every((w, index) => Number(w) > 0 && Number(w) >= files[index].invoice.minimumKg);
  const gross = weights.reduce((acc, w) => acc + Math.round(Number(w) * 100), 0) / 100;
  return { gross, complete, net: sum('netKg'), volumes: sum('volumes') };
}
