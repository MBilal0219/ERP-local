import { describe, expect, it } from 'vitest';
import { ActivatedRouteSnapshot } from '@angular/router';
import { touches } from '../live/live-refresh';
import { permissionGuard, requiredPermissions } from './permission.guard';

const snap = (canActivate: unknown[], child: ActivatedRouteSnapshot | null = null) =>
  ({ routeConfig: { canActivate }, firstChild: child }) as unknown as ActivatedRouteSnapshot;

describe('requiredPermissions', () => {
  it('collects permissionGuard codes from root to leaf and ignores other guards', () => {
    const other = () => true;
    const tree = snap([other], snap([permissionGuard('Users.View')], snap([permissionGuard('Users.Manage'), other])));
    expect(requiredPermissions(tree)).toEqual(['Users.View', 'Users.Manage']);
  });

  it('is empty when there is no route', () => {
    expect(requiredPermissions(null)).toEqual([]);
  });
});

describe('touches', () => {
  const at = new Date().toISOString();
  it('matches events naming the id or naming no ids', () => {
    const mine = touches(() => 'a');
    expect(mine({ topic: 'users.changed', ids: ['a', 'b'], at })).toBe(true);
    expect(mine({ topic: 'users.changed', ids: [], at })).toBe(true);
    expect(mine({ topic: 'users.changed', ids: ['b'], at })).toBe(false);
  });
});
