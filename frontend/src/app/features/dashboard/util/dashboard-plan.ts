/** Whose dashboard this is, from the work their permissions cover (roles are the company's own, so no role names here). */
export type DashboardFocus = 'business' | 'finance' | 'inventory' | 'purchasing' | 'team' | 'none';

export type DashboardSection = 'money' | 'branches' | 'inventory' | 'purchasing' | 'team';

/** What the user may see (each flag is a permission; the server enforces the same ones). */
export interface DashboardAccess {
  /** AccountReports.View */
  money: boolean;
  /** Stock.View */
  stock: boolean;
  /** Purchases.View */
  buying: boolean;
  /** Users.View, Roles.View or Audit.View */
  team: boolean;
  /** Several branches in view ("All branches" with more than one). */
  manyBranches: boolean;
}

export interface DashboardPlan {
  focus: DashboardFocus;
  title: string;
  sections: DashboardSection[];
}

const TITLES: Record<DashboardFocus, string> = {
  business: 'Business overview',
  finance: 'Finance',
  inventory: 'Inventory & stores',
  purchasing: 'Purchasing',
  team: 'Team & access',
  none: 'Welcome',
};

/**
 * One dashboard composed per user. The focus is the widest work they cover:
 *   money with stock or purchasing → business (owner, admin): money first, then branches, stock, purchasing
 *   money alone                    → finance (accountant)
 *   stock without money            → inventory (store / godown keeper): stock first, purchasing after
 *   purchasing alone               → purchasing (buyer)
 * Branch comparison joins whenever several branches are in view and there is a figure to compare.
 */
export function dashboardPlan(a: DashboardAccess): DashboardPlan {
  const focus: DashboardFocus = a.money ? (a.stock || a.buying ? 'business' : 'finance')
    : a.stock ? 'inventory' : a.buying ? 'purchasing' : a.team ? 'team' : 'none';
  const order: DashboardSection[] = focus === 'inventory' ? ['inventory', 'purchasing', 'branches'] : ['money', 'branches', 'inventory', 'purchasing'];
  const allowed: Record<DashboardSection, boolean> = {
    money: a.money,
    inventory: a.stock,
    purchasing: a.buying,
    branches: a.manyBranches && (a.money || a.stock || a.buying),
    team: a.team,
  };
  return { focus, title: TITLES[focus], sections: [...order, 'team' as const].filter((s) => allowed[s]) };
}
