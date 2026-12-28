import { MenuGroup } from '../../../core/layout/menu.config';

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
  /** The module's icon; optional, layouts saved before it have none. */
  icon?: string | null;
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

/** ERP module 02b step 4: one person's sidebar (`/api/users/{id}/menu`). */
export interface UserMenuAdd {
  key: string;
  /** A section or folder id of the person's sidebar; null or gone = "Other pages". */
  under: string | null;
}

export interface UserMenuChanges {
  hide: string[];
  add: UserMenuAdd[];
}

export interface UserMenuRole {
  id: string;
  name: string;
  hasOwn: boolean;
}

export interface UserMenu {
  userId: string;
  isOwner: boolean;
  roles: UserMenuRole[];
  menuRoleId: string | null;
  baseRoleId: string | null;
  base: MenuLayout;
  changes: UserMenuChanges;
  /** Pages the person may open. */
  pages: MenuCatalogPage[];
  /** The sidebar the person sees now. */
  result: MenuGroup[];
}

/** ERP module 02b step 5: platform sidebar templates. */
export interface MenuTemplateItem {
  id: string;
  name: string;
  usedBy: number;
  updatedAt: string;
}

export interface TenantMenuSummary {
  company: MenuLayoutState;
  fromTemplate: string | null;
  /** The live company sidebar, as someone who may open every page. */
  live: MenuGroup[];
}
