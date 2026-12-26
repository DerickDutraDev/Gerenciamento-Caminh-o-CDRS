const labels = { Delivered: 'Entregue', Partial: 'Parcial', Returned: 'Devolvida', Refused: 'Recusada' };
const kg = value => value.toLocaleString('pt-BR', { maximumFractionDigits: 2 }) + ' kg';

function deliveryDialog(cargo, destination, reload) {
    const dialog = document.querySelector('#delivery');
    const form = dialog.querySelector('form');
    const error = dialog.querySelector('[role=alert]');
    const submit = form.querySelector('[type=submit]');
    const { outcome, deliveredKg, reason } = form.elements;
    form.reset();
    error.textContent = '';
    dialog.querySelector('#delivery-summary').textContent =
        [cargo.description, destination, kg(cargo.weightKg)].join(' · ');
    deliveredKg.max = (cargo.weightKg - 0.01).toFixed(2);
    outcome.querySelector('[value=Partial]').disabled = cargo.weightKg <= 0.01;
    function update() {
        const partial = outcome.value === 'Partial';
        const complete = outcome.value === 'Delivered';
        deliveredKg.closest('label').hidden = deliveredKg.disabled = !partial;
        deliveredKg.required = partial;
        reason.closest('label').hidden = reason.disabled = complete;
        reason.required = !complete;
        const delivered = partial ? Number(deliveredKg.value) : complete ? cargo.weightKg : 0;
        dialog.querySelector('#balance').textContent = delivered >= 0 && delivered <= cargo.weightKg
            ? 'Peso a retornar ao CD · ' + kg(cargo.weightKg - delivered) : 'Confira o peso entregue.';
    }
    form.oninput = update;
    update();
    form.querySelector('[type=button]').onclick = () => dialog.close();
    form.onsubmit = async event => {
        event.preventDefault();
        if (submit.disabled) return;
        submit.disabled = true;
        try {
            await sendJson('/api/cargo/' + cargo.id + '/delivery', 'PUT', {
                truckId: cargo.truckId, tripId: cargo.tripId, outcome: outcome.value,
                deliveredKg: outcome.value === 'Delivered' ? cargo.weightKg :
                    outcome.value === 'Partial' ? Number(deliveredKg.value) : 0,
                reason: reason.disabled ? null : reason.value
            });
            dialog.close();
            showToast('Entrega registrada.');
            await reload();
        } catch (failure) {
            error.textContent = failure.message;
        } finally {
            submit.disabled = false;
        }
    };
    dialog.showModal();
}

export function renderLoads(cargos, trip, readOnly, reload) {
    const list = document.querySelector('#cargos');
    const picker = document.querySelector('.upload-row select');
    list.replaceChildren();
    picker.replaceChildren(new Option('Sem carga específica', ''));
    if (!cargos.length) {
        list.textContent = 'Nenhuma carga registrada.';
        return;
    }

    const total = cargos.filter(cargo => trip || !cargo.releasedAt).reduce((value, cargo) => value + cargo.weightKg, 0);
    const pending = cargos.filter(cargo => !cargo.outcome).length;
    const summary = document.createElement('small');
    summary.textContent = (trip ? 'Peso da viagem · ' : 'Avulsas em aberto · ') + kg(total);
    if (trip?.departedAt) summary.textContent += ' · Sem resultado: ' + pending;
    list.append(summary);
    for (const cargo of cargos) {
        const destination = cargo.destination || trip?.destination || (cargo.releasedAt ? 'Encerrada no retorno' : 'Avulsa em aberto');
        const row = document.createElement('div');
        row.className = 'delivery-card';
        const heading = document.createElement('strong');
        heading.textContent = '#' + cargo.id + ' · ' + cargo.description + ' · ' + kg(cargo.weightKg);
        row.append(heading);
        picker.add(new Option(heading.textContent, cargo.id));
        const detail = document.createElement('small');
        detail.textContent = [destination, cargo.lot && 'Lote ' + cargo.lot].filter(Boolean).join(' · ');
        row.append(detail);
        if (cargo.outcome) {
            const result = document.createElement('span');
            result.textContent = labels[cargo.outcome] + ' · ' + kg(cargo.deliveredKg) + ' entregues · ' +
                kg(cargo.returnedKg) + ' de retorno';
            row.append(result);
            if (cargo.deliveryReason) {
                const note = document.createElement('small');
                note.textContent = cargo.deliveryReason;
                row.append(note);
            }
        } else if (trip?.departedAt && !trip.cancelledAt && !readOnly) {
            const button = document.createElement('button');
            button.className = 'secondary';
            button.textContent = 'Registrar entrega';
            button.onclick = () => deliveryDialog(cargo, destination, reload);
            row.append(button);
        }
        list.append(row);
    }
}
