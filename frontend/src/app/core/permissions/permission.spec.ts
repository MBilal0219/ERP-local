import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { AuthStore } from '../auth/data-access/auth.store';
import { HasPermissionDirective } from './has-permission.directive';
import { PermissionService } from './permission.service';

const granted = signal<string[]>([]);

@Component({
  imports: [HasPermissionDirective],
  template: `
    <button id="invite" *hasPermission="'Users.Manage'">Invite</button>
    <a id="any" *hasPermission="['Roles.View', 'Audit.View']">Settings</a>
  `,
})
class Host {}

describe('PermissionService / *hasPermission', () => {
  beforeEach(() => {
    granted.set([]);
    TestBed.configureTestingModule({ providers: [{ provide: AuthStore, useValue: { permissions: granted } }] });
  });

  it('checks single and any-of permissions; null means "no permission needed"', () => {
    const service = TestBed.inject(PermissionService);
    granted.set(['Users.View']);
    expect(service.has('Users.View')).toBe(true);
    expect(service.has('Users.Manage')).toBe(false);
    expect(service.has(null)).toBe(true);
    expect(service.hasAny(['Roles.View', 'Users.View'])).toBe(true);
    expect(service.hasAny(['Roles.View'])).toBe(false);
  });

  it('adds and removes elements as permissions change', () => {
    const fixture = TestBed.createComponent(Host);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('#invite')).toBeNull();
    expect(el.querySelector('#any')).toBeNull();

    granted.set(['Users.Manage', 'Audit.View']);
    fixture.detectChanges();
    expect(el.querySelector('#invite')).not.toBeNull();
    expect(el.querySelector('#any')).not.toBeNull();

    granted.set([]);
    fixture.detectChanges();
    expect(el.querySelector('#invite')).toBeNull();
  });
});
