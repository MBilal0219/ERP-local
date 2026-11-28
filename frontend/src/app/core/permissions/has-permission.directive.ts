import { Directive, effect, inject, input, TemplateRef, ViewContainerRef } from '@angular/core';
import { PermissionService } from './permission.service';

/**
 * `*hasPermission="'Users.Manage'"` or `*hasPermission="['Users.View', 'Roles.View']"` (any of).
 * Removes the element when the session lacks the permission. UX only — never a security boundary.
 */
@Directive({ selector: '[hasPermission]' })
export class HasPermissionDirective {
  private readonly permissions = inject(PermissionService);
  private readonly template = inject(TemplateRef<unknown>);
  private readonly view = inject(ViewContainerRef);
  private rendered = false;

  readonly hasPermission = input.required<string | readonly string[]>();

  constructor() {
    effect(() => {
      const required = this.hasPermission();
      const allowed = typeof required === 'string' ? this.permissions.has(required) : this.permissions.hasAny(required);
      if (allowed && !this.rendered) {
        this.view.createEmbeddedView(this.template);
        this.rendered = true;
      } else if (!allowed && this.rendered) {
        this.view.clear();
        this.rendered = false;
      }
    });
  }
}
