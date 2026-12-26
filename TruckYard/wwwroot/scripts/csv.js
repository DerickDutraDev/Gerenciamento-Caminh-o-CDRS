function field(value) {
    if (value == null) return '';
    if (typeof value === 'number') return String(value).replace('.', ',');
    const text = /^[\s]*[=+@-]/.test(value) ? "'" + value : value;
    return '"' + text.replaceAll('"', '""') + '"';
}

export function downloadCsv(name, header, rows) {
    const csv = [header, ...rows].map(row => row.map(field).join(';')).join('\r\n');
    const link = document.createElement('a');
    link.href = URL.createObjectURL(new Blob(['\uFEFF', csv], { type: 'text/csv;charset=utf-8' }));
    link.download = name + '.csv';
    link.click();
    setTimeout(() => URL.revokeObjectURL(link.href), 1000);
}
