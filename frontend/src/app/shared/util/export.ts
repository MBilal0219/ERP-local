/** Small client-side exports for list pages: CSV download and a print-ready table (the browser's Print / Save as PDF). */

type Cell = string | number | null | undefined;

const csvCell = (value: Cell) => {
  const text = value === null || value === undefined ? '' : String(value);
  return /[",\n\r]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
};

/** Downloads rows as a UTF-8 CSV (with BOM, so Excel shows Urdu correctly). */
export function downloadCsv(fileName: string, headers: string[], rows: Cell[][]): void {
  const text = [headers, ...rows].map((row) => row.map(csvCell).join(',')).join('\r\n');
  const url = URL.createObjectURL(new Blob(['﻿', text], { type: 'text/csv;charset=utf-8' }));
  const link = Object.assign(document.createElement('a'), { href: url, download: fileName });
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

const escapeHtml = (value: Cell) =>
  (value === null || value === undefined ? '' : String(value)).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]!);

/** Opens a plain printable page with a title and a table, and the print dialog (Print or Save as PDF). */
export function printTable(title: string, subtitle: string, headers: string[], rows: Cell[][], numericColumns: number[] = []): void {
  const win = window.open('', '_blank', 'width=1000,height=800');
  if (!win) return;
  const align = (i: number) => (numericColumns.includes(i) ? ' style="text-align:right"' : '');
  win.document.write(`<!doctype html><html><head><meta charset="utf-8"><title>${escapeHtml(title)}</title><style>
    body{font:12px system-ui,sans-serif;margin:24px;color:#111}h1{font-size:18px;margin:0}p{margin:4px 0 16px;color:#555}
    table{border-collapse:collapse;width:100%}th,td{border:1px solid #ccc;padding:4px 6px;text-align:left;vertical-align:top}
    th{background:#f3f3f3}tr{page-break-inside:avoid}</style></head><body>
    <h1>${escapeHtml(title)}</h1><p>${escapeHtml(subtitle)}</p><table><thead><tr>${headers.map((h, i) => `<th${align(i)}>${escapeHtml(h)}</th>`).join('')}</tr></thead>
    <tbody>${rows.map((r) => `<tr>${r.map((c, i) => `<td${align(i)}>${escapeHtml(c)}</td>`).join('')}</tr>`).join('')}</tbody></table></body></html>`);
  win.document.close();
  win.focus();
  win.print();
}
