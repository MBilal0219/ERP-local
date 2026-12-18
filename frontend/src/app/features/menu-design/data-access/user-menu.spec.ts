import { MenuCatalogPage, MenuLayout } from './menu-design.models';
import { addablePages, OTHER_PAGES, userMenuRows } from './user-menu';

const page = (key: string): MenuCatalogPage => ({ key, label: key.toUpperCase(), icon: 'lucideFile', route: `/${key}`, permission: null, module: 'M' });
const pages = ['a', 'b', 'c', 'd', 'e'].map(page);
const base: MenuLayout = {
  sections: [
    { id: 's1', label: 'Main', items: [{ type: 'page', key: 'a' }, { type: 'folder', id: 'f1', label: 'Money', icon: 'lucideFolder', items: [{ type: 'page', key: 'b' }] }] },
    { id: 's2', label: 'More', items: [{ type: 'page', key: 'c' }, { type: 'page', key: 'x' }] },
  ],
  hidden: ['d'],
};

describe('user menu rows', () => {
  it('shows the role sidebar with hidden marks, added pages in place and lost ones under Other pages', () => {
    const rows = userMenuRows(base, { hide: ['a'], add: [{ key: 'c', under: 'f1' }, { key: 'd', under: 'gone' }] }, pages);
    expect(rows.map((r) => `${r.depth}${r.kind[0]}:${r.key ?? r.label}${r.hidden ? '-h' : ''}${r.added ? '+' : ''}`)).toEqual([
      '0s:Main', '1p:a-h', '1f:Money', '2p:b', '2p:c+', '0s:More', `0s:${OTHER_PAGES}`, '1p:d+',
    ]);
  });

  it('offers only pages the sidebar does not show and not already changed', () => {
    expect(addablePages(base, { hide: [], add: [] }, pages).map((p) => p.key)).toEqual(['d', 'e']);
    expect(addablePages(base, { hide: [], add: [{ key: 'e', under: 's1' }] }, pages).map((p) => p.key)).toEqual(['d']);
  });
});
