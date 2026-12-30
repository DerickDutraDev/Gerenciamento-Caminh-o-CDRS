import { useState } from 'react';
import { DispatchPanel } from './DispatchPanel';
import { send } from '../api';
import { ActionForm, Modal, useAction } from '../shared';
import { suggestions, totals, type Preview, type PreviewFile } from './invoices';
import type { Actions } from './tasks';

type Controls = Pick<Actions, 'done' | 'close'>;
const kg = (n: number) => n.toLocaleString('pt-BR') + ' kg';

function payload(files: File[]) {
  const data = new FormData();
  for (const file of files) data.append('files', file);
  return data;
}

export function InvoiceImport({ close, done }: Controls) {
  const [batch, setBatch] = useState<{ preview: Preview; files: File[] }>();
  const { run, busy, error } = useAction();
  if (batch) return <Review {...batch} done={done} close={close} back={() => setBatch(undefined)} />;
  return (
    <Modal title="Importar NF-e" close={close} busy={busy}>
      <label>
        Arquivos XML
        <input
          type="file"
          accept=".xml,application/xml,text/xml"
          multiple
          disabled={busy}
          onChange={(e) => {
            const files = Array.from(e.target.files ?? []);
            e.target.value = '';
            if (!files.length) return;
            void run(async () => {
              if (files.length > 10 || files.reduce((sum, f) => sum + f.size, 0) > 10 * 1024 * 1024)
                throw new Error('Selecione até 10 XMLs e 10 MB no total.');
              const response = await send('nfe/preview', 'POST', payload(files));
              setBatch({ files, preview: await response.json() });
            });
          }}
        />
        <small>
          Selecione até 10 notas da mesma viagem, com até 10 MB no total. Você poderá conferir as cargas antes
          de salvar.
        </small>
      </label>
      {busy && <p role="status">Lendo as notas…</p>}
      <p role="alert">{error?.message}</p>
    </Modal>
  );
}

function Review({
  preview,
  files,
  done,
  close,
  back,
}: Controls & { preview: Preview; files: File[]; back: () => void }) {
  const [operationId] = useState(() => crypto.randomUUID());
  const notes = preview.files;
  const { origin, destination, warnings, options, truckId } = suggestions(preview);
  const [selected, select] = useState(truckId);
  const truck = options.find((t) => t.id === selected);
  const trip = truck?.trip;
  const [weights, setWeights] = useState(() => notes.map((f) => f.invoice.weightKg?.toString() ?? ''));
  const [start, setStart] = useState(origin);
  const [end, setEnd] = useState(destination);
  const [stops, setStops] = useState(() => notes.map((f) => f.invoice.destination ?? ''));
  const total = totals(notes, weights);
  const draft = {
    origin: trip?.origin ?? start,
    destination: trip?.destination ?? end,
    truckId: truck?.id,
    tripId: trip?.id,
    plate: notes.find((f) => f.invoice.plate)?.invoice.plate ?? undefined,
    loads: stops.map((city, index) => ({ destination: city, weightKg: Number(weights[index]) })),
  };
  const tooHeavy = truck && total.gross > truck.availableKg;
  const mismatch =
    trip &&
    notes.some(
      ({ invoice: i }) =>
        (i.origin && i.origin !== trip.origin) || (i.destination && i.destination !== trip.destination)
    );
  return (
    <ActionForm
      title="Conferir viagem e cargas"
      close={close}
      id="invoice-review"
      label={trip ? 'Adicionar à viagem' : 'Criar viagem e cargas'}
      saveDisabled={!truck || !total.complete || tooHeavy}
      onSave={async (values) => {
        if (!truck) return;
        const form = payload(files);
        form.append(
          'request',
          JSON.stringify({
            operationId,
            truckId: truck.id,
            expectedVersion: truck.version,
            expectedTripId: trip?.id ?? 0,
            expectedTripVersion: trip?.version,
            origin: trip?.origin ?? values.origin,
            destination: trip?.destination ?? values.destination,
            rows: notes.map((f, index) => ({
              hash: f.hash,
              description: values['description' + index],
              destination: values['stop' + index],
              weightKg: Number(weights[index]),
            })),
          })
        );
        const response = await send('nfe/import', 'POST', form);
        const { tripId } = await response.json();
        done('Importação concluída · ' + truck.plate + ' · Viagem #' + tripId);
      }}
    >
      <div className="invoice-summary">
        <strong>
          {notes.length} NF-e · {total.complete ? kg(total.gross) + ' para embarque' : 'Peso pendente'}
          {total.net != null && ' · Líquido ' + kg(total.net)}
          {total.volumes != null && ' · ' + total.volumes + ' vol.'}
        </strong>
        <button type="button" className="secondary" onClick={back}>
          Trocar arquivos
        </button>
      </div>
      {warnings && <p role="status">{warnings}</p>}
      <label>
        Caminhão no pátio
        <select required value={selected ?? ''} onChange={(e) => select(Number(e.target.value))}>
          <option value="">Selecione o caminhão</option>
          {options.map((t) => (
            <option key={t.id} value={t.id} disabled={total.gross > t.availableKg}>
              {t.plate} · {kg(t.availableKg)} livres ·{' '}
              {t.trip ? 'Viagem #' + t.trip.id + ' para ' + t.trip.destination : 'Nova viagem'}
            </option>
          ))}
        </select>
      </label>
      {(tooHeavy || (options.length > 0 && options.every((t) => t.availableKg < total.gross))) && (
        <p role="alert">Peso acima da capacidade disponível. Confira as cargas ou separe as notas.</p>
      )}
      {trip && (
        <small>
          A viagem #{trip.id} manterá a rota planejada.{' '}
          {mismatch && 'Há locais diferentes no XML. Confira as entregas.'}
        </small>
      )}
      <div className="invoice-fields" key={trip?.id ?? 0}>
        <label>
          Origem da viagem
          <input
            name="origin"
            required
            maxLength={120}
            value={draft.origin}
            onChange={(e) => setStart(e.target.value)}
            readOnly={!!trip}
          />
        </label>
        <label>
          Destino final
          <input
            name="destination"
            required
            maxLength={120}
            value={draft.destination}
            onChange={(e) => setEnd(e.target.value)}
            readOnly={!!trip}
          />
        </label>
      </div>
      <details className="dispatch-preview">
        <summary>Simular rota e custos</summary>
        {options.length &&
        total.complete &&
        draft.origin.trim() &&
        draft.destination.trim() &&
        stops.every((city) => city.trim()) ? (
          <DispatchPanel
            draft={draft}
            choose={select}
            options={options}
            invoices={notes.map((f) => String(Number(f.invoice.accessKey.slice(25, 34))))}
          />
        ) : (
          <small>
            Confira a placa e complete origem, destino final, destinos das cargas e pesos para simular.
          </small>
        )}
      </details>
      {notes.map((file, index) => (
        <Load
          key={file.hash}
          file={file}
          index={index}
          stop={stops[index]}
          changeStop={(v) => setStops(stops.map((s, i) => (i === index ? v : s)))}
          weight={weights[index]}
          change={(v) => setWeights(weights.map((w, i) => (i === index ? v : w)))}
        />
      ))}
    </ActionForm>
  );
}

function Load({
  file,
  index,
  weight,
  stop,
  changeStop,
  change,
}: {
  file: PreviewFile;
  index: number;
  stop: string;
  changeStop: (value: string) => void;
  weight: string;
  change: (value: string) => void;
}) {
  const i = file.invoice;
  const info = [
    i.plate,
    i.carrier,
    i.volumes && i.volumes + ' vol.',
    i.netKg && 'Líquido ' + kg(i.netKg),
    i.grossKg && 'Bruto ' + kg(i.grossKg),
  ].filter(Boolean);
  return (
    <section className="invoice-load">
      <strong>
        NF-e {Number(i.accessKey.slice(25, 34))} · {i.recipient || file.name}
      </strong>
      <small>{i.accessKey}</small>
      {info.length > 0 && <small>{info.join(' · ')}</small>}
      <small>
        {i.pickup ? 'Retirada' : 'Emitente'} · {i.origin || 'Não informado'} →{' '}
        {i.delivery ? 'Entrega' : 'Destinatário'} · {i.destination || 'Não informado'}
      </small>
      <label>
        Descrição da carga
        <input required name={'description' + index} maxLength={200} defaultValue={i.description ?? ''} />
      </label>
      <div className="invoice-fields">
        <label>
          Destino da carga
          <input
            required
            name={'stop' + index}
            maxLength={120}
            value={stop}
            onChange={(e) => changeStop(e.target.value)}
          />
        </label>
        <label>
          Peso bruto (kg)
          <input
            value={weight}
            required
            type="number"
            min="0.01"
            max="1000000"
            step="0.01"
            readOnly={i.weightKg != null}
            onChange={(e) => change(e.target.value)}
          />
        </label>
      </div>
      {weight && Number(weight) < i.minimumKg && (
        <p role="alert">O peso informado é menor que o indicado nos volumes.</p>
      )}
      {i.weightKg == null && (
        <small>
          Informe o peso bruto total. O XML não traz o peso de todos os volumes.
          {i.minimumKg > 0 && ' Mínimo indicado de ' + kg(i.minimumKg) + '.'}
        </small>
      )}
      {i.weightKg != null && i.weightKg !== i.grossKg && (
        <small>Peso arredondado para cima para reservar capacidade em centésimos de kg.</small>
      )}
    </section>
  );
}
