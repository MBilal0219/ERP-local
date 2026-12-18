/** Contracts of /api/menu (ERP module 02b): the sidebar designer. */

export interface MenuLayoutNode {
  type: 'page' | 'folder';
  id?: string | null;
  key?: string | null;
  label?: string | null;
  icon?: string | null;
  items?: MenuLayoutNode[] | null;
}

export interface MenuLayoutSection {
  id: string;
  label: string;
  items: MenuLayoutNode[];
}

export interface MenuLayout {
  sections: MenuLayoutSection[];
  hidden: string[];
}

export interface MenuCatalogPage {
  key: string;
  label: string;
  icon: string;
  route: string;
  permission: string | null;
  module: string;
}

export interface MenuRoleSummary {
  id: string;
  name: string;
  hasOwn: boolean;
  hasDraft: boolean;
}

export interface MenuDesignCatalog {
  pages: MenuCatalogPage[];
  defaultLayout: MenuLayout;
  maxDepth: number;
  maxLabelLength: number;
  companyState: MenuRoleSummary;
  roles: MenuRoleSummary[];
}

export interface MenuLayoutState {
  roleId: string | null;
  hasOwn: boolean;
  layout: MenuLayout;
  hasDraft: boolean;
  isPublished: boolean;
  version: number;
  publishedAt: string | null;
  draftSavedAt: string | null;
}
