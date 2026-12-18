import { MenuCatalogPage, MenuLayout, UserMenuChanges } from './menu-design.models';

/** One line of the person's sidebar list on the user page. */
export interface UserMenuRow {
  kind: 'section' | 'folder' | 'page';
  /** Section or folder id (a place "Add a page" can use). */
  id?: string;
  key?: string;
  label: string;
  icon?: string;
  depth: 0 | 1 | 2;
  /** Hidden for this person (still shown here, dimmed, so it can be shown again). */
  hidden?: boolean;
  /** Added for this person. */
  added?: boolean;
}

export const OTHER_PAGES = 'Other pages';

/**
 * The person's sidebar as a list: the role's sidebar with their hidden pages marked and their added pages in place.
 * Pages they may not open are left out; an added page whose place is gone shows under "Other pages", as on the server.
 */
export function userMenuRows(base: MenuLayout, changes: UserMenuChanges, pages: MenuCatalogPage[]): UserMenuRow[] {
  const byKey = new Map(pages.map((p) => [p.key, p]));
  const hide = new Set(changes.hide);
  const moved = new Set(changes.add.map((a) => a.key));
  const places = new Set<string>();
  const rows: UserMenuRow[] = [];

  const page = (key: string, depth: 1 | 2, label?: string | null, icon?: string | null, added = false): void => {
    const p = byKey.get(key);
    if (p) rows.push({ kind: 'page', key, label: label ?? p.label, icon: icon ?? p.icon, depth, hidden: hide.has(key), added });
  };
  const addsUnder = (id: string, depth: 1 | 2): void => {
    for (const a of changes.add) if (a.under === id) page(a.key, depth, null, null, true);
  };

  for (const section of base.sections) {
    places.add(section.id);
    rows.push({ kind: 'section', id: section.id, label: section.label, depth: 0 });
    for (const node of section.items) {
      if (node.type === 'folder' && node.id) {
        places.add(node.id);
        rows.push({ kind: 'folder', id: node.id, label: node.label ?? '', icon: node.icon ?? 'lucideFolder', depth: 1 });
        for (const child of node.items ?? []) if (child.key && !moved.has(child.key)) page(child.key, 2, child.label, child.icon);
        addsUnder(node.id, 2);
      } else if (node.key && !moved.has(node.key)) page(node.key, 1, node.label, node.icon);
    }
    addsUnder(section.id, 1);
  }

  const lost = changes.add.filter((a) => !a.under || !places.has(a.under));
  if (lost.length) {
    rows.push({ kind: 'section', label: OTHER_PAGES, depth: 0 });
    for (const a of lost) page(a.key, 1, null, null, true);
  }
  return rows;
}

/** Pages the person may open that their role's sidebar does not show: what "Add a page" offers. */
export function addablePages(base: MenuLayout, changes: UserMenuChanges, pages: MenuCatalogPage[]): MenuCatalogPage[] {
  const shown = new Set<string>();
  const walk = (nodes: MenuLayout['sections'][number]['items']): void => {
    for (const n of nodes) {
      if (n.key) shown.add(n.key);
      walk(n.items ?? []);
    }
  };
  for (const s of base.sections) walk(s.items);
  const taken = new Set([...changes.add.map((a) => a.key), ...changes.hide]);
  return pages.filter((p) => !shown.has(p.key) && !taken.has(p.key));
}
