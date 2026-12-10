import { formatAppDate } from '../../../shared/pipes/app-date.pipe';
import { formatMoney } from '../../../shared/pipes/money.pipe';
import { VoucherPrint } from '../data-access/accounts.models';
import { formatAmount, formatSide, voucherLabel } from './accounts.util';

const esc = (value: string | number | null | undefined) =>
  (value === null || value === undefined ? '' : String(value)).replace(/[&<>"]/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]!);

/**
 * Opens the print window while the click is still the user's action (a window opened after the data call is blocked
 * as a popup); fill it with {@link writeVoucherPrint} when the data arrives.
 */
export function openPrintWindow(): Window | null {
  const win = window.open('', '_blank', 'width=1024,height=768');
  win?.document.write('<p style="font:14px system-ui,sans-serif;padding:20px;color:#0f4c4c">Preparing the print…</p>');
  return win;
}

/** The A4 voucher, as eas-accounts' day book voucher print: company, voucher facts, lines, totals, signatures. */
export function voucherPrintHtml(p: VoucherPrint): string {
  const v = p.voucher;
  const title = `${voucherLabel(v.voucherType)} voucher`.toUpperCase();
  const rows = v.lines.map((l, i) => `
    <tr>
      <td class="sno">${i + 1}</td>
      <td>${esc(l.accountName)}<span class="code">${esc(l.accountCode)}</span></td>
      <td>${esc(l.narration)}</td>
      <td class="num">${formatAmount(l.debit)}</td>
      <td class="num">${formatAmount(l.credit)}</td>
      ${p.showBalance ? `<td class="num bal">${formatSide(p.balances[l.accountId] ?? 0)}</td>` : ''}
    </tr>`).join('');
  const contact = [p.branchName, p.branchAddress, p.branchPhone].filter(Boolean).map(esc).join(' · ');
  const reversal = v.status === 'Reversed'
    ? `<div class="stamp">Reversed${v.reversedBy ? ` by ${esc(v.reversedBy.voucherNo)}` : ''}${v.reversalReason ? ` — ${esc(v.reversalReason)}` : ''}</div>`
    : v.reversalOf ? `<div class="stamp">Reversal of ${esc(v.reversalOf.voucherNo)}</div>` : '';

  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><title>${esc(v.voucherNo)}</title><style>
    @page { size: A4; margin: 10mm; }
    * { box-sizing: border-box; }
    body { margin: 0; font: 12px system-ui, 'Segoe UI', Arial, sans-serif; color: #243b3b; }
    .sheet { max-width: 190mm; margin: 0 auto; }
    .top { display: flex; justify-content: space-between; align-items: flex-end; gap: 16px; padding-bottom: 10px; border-bottom: 2px solid #0f4c4c; }
    .top h1 { margin: 0; font-size: 20px; letter-spacing: .3px; text-transform: uppercase; }
    .top p { margin: 3px 0 0; color: #5a625e; font-size: 11px; }
    .title { text-align: right; }
    .title small { display: block; color: #5a625e; font-size: 10px; letter-spacing: 1px; }
    .title b { font-size: 15px; color: #0f4c4c; }
    .meta { display: grid; grid-template-columns: repeat(4, 1fr); gap: 8px; margin: 14px 0 10px; }
    .meta div { border: 1px solid #e3e5e1; border-radius: 6px; padding: 6px 8px; }
    .meta span, .note span { display: block; color: #5a625e; font-size: 10px; }
    .meta b { font-size: 13px; font-variant-numeric: tabular-nums; }
    .note { border: 1px solid #e3e5e1; border-radius: 6px; padding: 6px 8px; margin-bottom: 10px; min-height: 34px; }
    .stamp { display: inline-block; margin-bottom: 10px; padding: 3px 8px; border: 1px solid #b54747; color: #b54747; border-radius: 4px; font-weight: 600; }
    table { width: 100%; border-collapse: collapse; }
    th { background: #0f4c4c; color: #fff; font-weight: 600; text-align: left; }
    th, td { border: 1px solid #d6d2c9; padding: 5px 6px; vertical-align: top; }
    tr { page-break-inside: avoid; }
    .num { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
    .sno { width: 28px; text-align: center; }
    .code { display: block; color: #5a625e; font-size: 10px; }
    tfoot td { background: #f5f1e9; font-weight: 700; }
    .sign { display: grid; grid-template-columns: repeat(3, 1fr); gap: 28px; margin-top: 56px; }
    .sign div { border-top: 1px solid #243b3b; padding-top: 4px; text-align: center; font-size: 11px; }
    .foot { margin-top: 18px; display: flex; justify-content: space-between; color: #5a625e; font-size: 10px; }
  </style></head><body><div class="sheet">
    <div class="top">
      <div><h1>${esc(p.companyName)}</h1><p>${contact}</p></div>
      <div class="title"><small>ACCOUNTS</small><b>${esc(title)}</b></div>
    </div>
    <div class="meta">
      <div><span>Voucher no</span><b>${esc(v.voucherNo)}</b></div>
      <div><span>Date</span><b>${esc(formatAppDate(v.date))}</b></div>
      <div><span>Total debit</span><b>${formatMoney(v.amount, '', false)}</b></div>
      <div><span>Total credit</span><b>${formatMoney(v.amount, '', false)}</b></div>
    </div>
    ${reversal}
    <div class="note"><span>Narration${v.reference ? ` · Ref ${esc(v.reference)}` : ''}</span>${esc(v.narration) || '&nbsp;'}</div>
    <table>
      <thead><tr><th class="sno">#</th><th>Account</th><th>Narration</th><th class="num">Debit</th><th class="num">Credit</th>${p.showBalance ? '<th class="num">Balance</th>' : ''}</tr></thead>
      <tbody>${rows}</tbody>
      <tfoot><tr><td colspan="3" class="num">Totals</td><td class="num">${formatMoney(v.amount, '', false)}</td><td class="num">${formatMoney(v.amount, '', false)}</td>${p.showBalance ? '<td></td>' : ''}</tr></tfoot>
    </table>
    <div class="sign"><div>Prepared by${v.createdBy ? `<br><small>${esc(v.createdBy)}</small>` : ''}</div><div>Checked by</div><div>Approved by</div></div>
    <div class="foot"><span>EAS ERP</span><span>Printed ${esc(formatAppDate(new Date(), true))}</span></div>
  </div></body></html>`;
}

/** Writes the voucher into the window opened by {@link openPrintWindow} and opens the print dialog. */
export function writeVoucherPrint(win: Window, print: VoucherPrint): void {
  win.document.open();
  win.document.write(voucherPrintHtml(print));
  win.document.close();
  setTimeout(() => {
    win.focus();
    win.print();
  }, 300);
}
