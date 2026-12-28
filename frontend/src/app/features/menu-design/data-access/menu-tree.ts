import { MenuLayout, MenuLayoutNode } from './menu-design.models';

/**
 * The designer edits the sidebar as one flat list of rows with a depth (the VS Code / Notion pattern): a section at
 * depth 0, its folders and pages at 1, a folder's pages at 2. A row's "block" is the row plus the rows under it.
 * Every function here is pure; the page keeps the rows in a signal and pushes each result to undo history.
 */
export type RowKind = 'section' | 'folder' | 'page';

export interface MenuRow {
  /** Section or folder id; `p:<key>` for a page. */
  uid: string;
  kind: RowKind;
  depth: number;
  /** Page key. */
  key?: string;
  /** Section / folder name, or a page's own name (null = the catalog's). */
  label: string | null;
  /** Section or folder icon, or a page's own icon (null = the catalog's; a section may have none). */
  icon: string | null;
}

export type TreeResult = { rows: MenuRow[]; error?: undefined } | { rows?: undefined; error: string };

export const MAX_DEPTH = 2;

export function toRows(layout: MenuLayout): MenuRow[] {
  const rows: MenuRow[] = [];
  const node = (n: MenuLayoutNode, depth: number) => {
    if (n.type === 'folder') {
      rows.push({ uid: n.id ?? newId('f'), kind: 'folder', depth, label: n.label ?? '', icon: n.icon ?? 'lucideFolder' });
      for (const child of n.items ?? []) node(child, depth + 1);
    } else if (n.key) {
      rows.push({ uid: pageUid(n.key), kind: 'page', depth, key: n.key, label: n.label ?? null, icon: n.icon ?? null });
    }
  };
  for (const s of layout.sections) {
    rows.push({ uid: s.id, kind: 'section', depth: 0, label: s.label, icon: s.icon ?? null });
    for (const item of s.items) node(item, 1);
  }
  return rows;
}

/** Rows back to the saved shape. Assumes `problemOf(rows)` is null. */
export function toLayout(rows: MenuRow[], hidden: string[]): MenuLayout {
  const sections: MenuLayout['sections'] = [];
  let folder: MenuLayoutNode | null = null;
  for (const r of rows) {
    if (r.kind === 'section') {
      sections.push({ id: r.uid, label: r.label ?? '', items: [], ...(r.icon ? { icon: r.icon } : {}) });
      folder = null;
    } else if (r.kind === 'folder') {
      folder = { type: 'folder', id: r.uid, label: r.label ?? '', icon: r.icon ?? 'lucideFolder', items: [] };
      sections.at(-1)?.items.push(folder);
    } else {
      const page: MenuLayoutNode = { type: 'page', key: r.key, ...(r.label ? { label: r.label } : {}), ...(r.icon ? { icon: r.icon } : {}) };
      if (r.depth === 2 && folder) folder.items!.push(page);
      else {
        sections.at(-1)?.items.push(page);
        folder = null;
      }
    }
  }
  return { sections, hidden: [...hidden] };
}

export const pageUid = (key: string) => `p:${key}`;

export function newId(prefix: 's' | 'f'): string {
  return `${prefix}-${Math.random().toString(36).slice(2, 10)}`;
}

/** Index range [start, end) of the row and the rows under it. */
export function blockRange(rows: MenuRow[], index: number): [number, number] {
  const depth = rows[index].depth;
  let end = index + 1;
  while (end < rows.length && rows[end].depth > depth) end++;
  return [index, end];
}

/** Depths a row of `kind` may take when it lands right after `prev` (null = at the very top). */
export function allowedDepths(prev: MenuRow | null, kind: RowKind): number[] {
  if (kind === 'section') return [0];
  if (!prev) return [];
  if (kind === 'folder') return [1];
  const canNest = prev.kind === 'folder' || (prev.kind === 'page' && prev.depth === 2);
  return canNest ? [1, 2] : [1];
}

/** Why rows are not a valid sidebar, or null. */
export function problemOf(rows: MenuRow[]): string | null {
  if (rows.length && rows[0].kind !== 'section') return 'The first item must be a section.';
  for (let i = 1; i < rows.length; i++) {
    const r = rows[i];
    if (!allowedDepths(rows[i - 1], r.kind).includes(r.depth)) {
      if (r.kind === 'folder') return `Max ${MAX_DEPTH} levels: a folder cannot go inside a folder.`;
      if (r.depth > MAX_DEPTH) return `Max ${MAX_DEPTH} levels.`;
      return 'A page can only go one level in, inside a folder.';
    }
  }
  return null;
}

/**
 * Moves the block at `from` so it lands before the row `beforeUid` (null = the end), at the depth closest to
 * `wantDepth` that the spot allows. Children keep their place relative to the moved row.
 */
export function moveBlock(rows: MenuRow[], from: number, beforeUid: string | null, wantDepth: number): TreeResult {
  const [start, end] = blockRange(rows, from);
  const block = rows.slice(start, end);
  if (beforeUid && block.some((r) => r.uid === beforeUid)) return { rows };   // dropped inside itself: nothing to do
  const rest = [...rows.slice(0, start), ...rows.slice(end)];
  const at = beforeUid ? rest.findIndex((r) => r.uid === beforeUid) : rest.length;
  if (at < 0) return { error: 'That place no longer exists.' };
  return insertBlock(rest, at, block, wantDepth);
}

/** Puts `block` (a row and its children) at index `at` of `rows`. */
export function insertBlock(rows: MenuRow[], at: number, block: MenuRow[], wantDepth: number): TreeResult {
  const head = block[0];
  const depths = allowedDepths(at > 0 ? rows[at - 1] : null, head.kind);
  if (!depths.length) return { error: head.kind === 'section' ? 'Sections go on the top level.' : 'Put it inside a section.' };
  if (block.length > 1 && head.kind === 'folder' && !depths.includes(1)) return { error: `Max ${MAX_DEPTH} levels.` };
  const depth = depths.reduce((best, d) => (Math.abs(d - wantDepth) < Math.abs(best - wantDepth) ? d : best), depths[0]);
  const shift = depth - head.depth;
  const moved = block.map((r) => ({ ...r, depth: r.depth + shift }));
  const next = [...rows.slice(0, at), ...moved, ...rows.slice(at)];
  // A section or folder dropped in the middle of a list takes the rows after it; pages under a folder that now follow a
  // plain page must step out a level, which `settle` does.
  const settled = settle(next);
  const problem = problemOf(settled);
  return problem ? { error: problem } : { rows: settled };
}

/** Fixes depth-2 pages that no longer follow a folder (they move out one level). */
function settle(rows: MenuRow[]): MenuRow[] {
  const out: MenuRow[] = [];
  for (const r of rows) {
    const prev = out.at(-1) ?? null;
    if (r.kind === 'page' && r.depth === 2 && !allowedDepths(prev, 'page').includes(2)) out.push({ ...r, depth: 1 });
    else out.push(r);
  }
  return out;
}

/** Alt+↑: before the previous sibling (or out of a folder's top). */
export function moveUp(rows: MenuRow[], index: number): TreeResult {
  const depth = rows[index].depth;
  let target = index - 1;
  while (target >= 0 && rows[target].depth > depth) target--;
  if (target < 0) return { error: 'Already at the top.' };
  return moveBlock(rows, index, rows[target].uid, rows[target].kind === 'folder' && depth === 2 ? 1 : depth);
}

/** Alt+↓: after the next sibling (or out of a folder's bottom). */
export function moveDown(rows: MenuRow[], index: number): TreeResult {
  const [, end] = blockRange(rows, index);
  if (end >= rows.length) return { error: 'Already at the bottom.' };
  const [, nextEnd] = blockRange(rows, end);
  const before = nextEnd < rows.length ? rows[nextEnd].uid : null;
  const wantDepth = rows[end].depth < rows[index].depth ? rows[end].depth : rows[index].depth;
  return moveBlock(rows, index, before, wantDepth);
}

/** Alt+→: a page goes into the folder above it. */
export function indent(rows: MenuRow[], index: number): TreeResult {
  const r = rows[index];
  if (r.kind !== 'page' || r.depth !== 1) return { error: r.kind === 'page' ? `Max ${MAX_DEPTH} levels.` : 'Only pages go inside a folder.' };
  if (!allowedDepths(rows[index - 1] ?? null, 'page').includes(2)) return { error: 'Put a folder above it first.' };
  return { rows: rows.map((x, i) => (i === index ? { ...x, depth: 2 } : x)) };
}

/** Alt+←: a page leaves its folder and lands right after it. */
export function outdent(rows: MenuRow[], index: number): TreeResult {
  const r = rows[index];
  if (r.kind !== 'page' || r.depth !== 2) return { error: 'It is already on the first level.' };
  let folder = index - 1;
  while (rows[folder].kind !== 'folder') folder--;
  const [, end] = blockRange(rows, folder);
  return moveBlock(rows, index, end < rows.length ? rows[end].uid : null, 1);
}

/** Adds a page at the end of a section or folder (`parentUid`), or at the end of the sidebar. */
export function addPage(rows: MenuRow[], key: string, parentUid: string | null): TreeResult {
  if (rows.some((r) => r.key === key)) return { error: 'That page is already in the sidebar.' };
  const parent = parentUid ? rows.findIndex((r) => r.uid === parentUid) : -1;
  const at = parent >= 0 ? blockRange(rows, parent)[1] : rows.length;
  const depth = parent >= 0 ? rows[parent].depth + 1 : 1;
  return insertBlock(rows, at, [{ uid: pageUid(key), kind: 'page', depth, key, label: null, icon: null }], depth);
}

export function addSection(rows: MenuRow[], label: string): MenuRow[] {
  return [...rows, { uid: newId('s'), kind: 'section', depth: 0, label, icon: 'lucideFolder' }];
}

export function addFolder(rows: MenuRow[], sectionUid: string, label: string, icon = 'lucideFolder'): TreeResult {
  const s = rows.findIndex((r) => r.uid === sectionUid);
  if (s < 0) return { error: 'Choose a section first.' };
  const at = blockRange(rows, s)[1];
  return insertBlock(rows, at, [{ uid: newId('f'), kind: 'folder', depth: 1, label, icon }], 1);
}

/** Removes a row and everything under it; returns the page keys that went back to the list of pages. */
export function removeBlock(rows: MenuRow[], index: number): { rows: MenuRow[]; pages: string[] } {
  const [start, end] = blockRange(rows, index);
  return { rows: settle([...rows.slice(0, start), ...rows.slice(end)]), pages: rows.slice(start, end).flatMap((r) => (r.key ? [r.key] : [])) };
}

export function update(rows: MenuRow[], uid: string, change: Partial<Pick<MenuRow, 'label' | 'icon'>>): MenuRow[] {
  return rows.map((r) => (r.uid === uid ? { ...r, ...change } : r));
}

/** The sections and folders a row can be moved into, for "Move to…". */
export function targets(rows: MenuRow[], forKind: RowKind): MenuRow[] {
  if (forKind === 'section') return [];
  return rows.filter((r) => r.kind === 'section' || (forKind === 'page' && r.kind === 'folder'));
}

/** Moves a row to the end of a section or folder. */
export function moveInto(rows: MenuRow[], index: number, parentUid: string): TreeResult {
  const [start, end] = blockRange(rows, index);
  const block = rows.slice(start, end);
  if (block.some((r) => r.uid === parentUid)) return { error: 'It cannot go inside itself.' };
  const rest = [...rows.slice(0, start), ...rows.slice(end)];
  const parent = rest.findIndex((r) => r.uid === parentUid);
  if (parent < 0) return { error: 'That place no longer exists.' };
  return insertBlock(rest, blockRange(rest, parent)[1], block, rest[parent].depth + 1);
}

/** Things worth a second look before publishing (they do not block it). */
export function publishWarnings(rows: MenuRow[], placedOrHidden: Set<string>, catalogKeys: string[], labelOf: (r: MenuRow) => string): string[] {
  const out: string[] = [];
  rows.forEach((r, i) => {
    const [, end] = blockRange(rows, i);
    if (r.kind === 'folder' && end === i + 1) out.push(`The folder "${r.label}" is empty; it will not show.`);
    if (r.kind === 'section' && end === i + 1) out.push(`The section "${r.label}" is empty; it will not show.`);
  });
  const seen = new Map<string, string>();
  let parent = '';
  for (const r of rows) {
    if (r.kind === 'section') parent = r.uid;
    const name = `${parent}/${r.kind === 'page' && r.depth === 2 ? 'f' : ''}/${labelOf(r).toLowerCase()}`;
    if (r.kind !== 'section' && seen.has(name)) out.push(`"${labelOf(r)}" appears twice in the same place.`);
    seen.set(name, r.uid);
  }
  const unplaced = catalogKeys.filter((k) => !placedOrHidden.has(k)).length;
  if (unplaced) out.push(`${unplaced} page(s) are not placed; people who may open them find them under "Other pages".`);
  return out;
}
