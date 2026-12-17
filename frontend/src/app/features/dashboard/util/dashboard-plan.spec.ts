import { DashboardAccess, dashboardPlan } from './dashboard-plan';

const none: DashboardAccess = { money: false, stock: false, buying: false, team: false, manyBranches: false };

describe('dashboardPlan', () => {
  it('gives an owner the whole business, money first, branches when several are in view', () => {
    const p = dashboardPlan({ money: true, stock: true, buying: true, team: true, manyBranches: true });
    expect(p.focus).toBe('business');
    expect(p.sections).toEqual(['money', 'branches', 'inventory', 'purchasing', 'team']);
  });

  it('drops the branch comparison with one branch in view', () => {
    expect(dashboardPlan({ money: true, stock: true, buying: true, team: false, manyBranches: false }).sections).toEqual(['money', 'inventory', 'purchasing']);
  });

  it('gives an accountant finance only', () => {
    const p = dashboardPlan({ ...none, money: true });
    expect([p.focus, p.sections]).toEqual(['finance', ['money']]);
  });

  it('puts stock first for a store keeper, purchasing after, and no money', () => {
    const p = dashboardPlan({ ...none, stock: true, buying: true, manyBranches: true });
    expect([p.focus, p.sections]).toEqual(['inventory', ['inventory', 'purchasing', 'branches']]);
  });

  it('shows a buyer purchasing and an admin without business rights the team', () => {
    expect(dashboardPlan({ ...none, buying: true }).sections).toEqual(['purchasing']);
    expect(dashboardPlan({ ...none, team: true, manyBranches: true })).toEqual({ focus: 'team', title: 'Team & access', sections: ['team'] });
    expect(dashboardPlan(none).sections).toEqual([]);
  });
});
