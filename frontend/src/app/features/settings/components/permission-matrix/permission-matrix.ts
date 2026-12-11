import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { PermissionGroup, PermissionItem } from '../../data-access/settings.models';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';

const ACTION_ORDER = ['View', 'Create', 'Edit', 'Delete', 'Manage', 'Post', 'Approve', 'Export'];

/** Role editor matrix (M03 §8): rows = modules, columns = actions, a checkbox where the permission exists. */
@Component({
  selector: 'app-permission-matrix',
  imports: [NgScrollbar, HlmScrollAreaImports, HlmCheckboxImports, HlmTableImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './permission-matrix.html',
})
export class PermissionMatrix {
  readonly groups = input.required<PermissionGroup[]>();
  readonly selected = input.required<ReadonlySet<string>>();
  readonly readonly = input(false);
  readonly selectedChange = output<ReadonlySet<string>>();

  protected readonly actions = computed(() => {
    const present = new Set(this.groups().flatMap((g) => g.permissions.map((p) => p.action)));
    return [...ACTION_ORDER.filter((a) => present.has(a)), ...[...present].filter((a) => !ACTION_ORDER.includes(a))];
  });

  protected cell(group: PermissionGroup, action: string): PermissionItem | undefined {
    return group.permissions.find((p) => p.action === action);
  }

  protected toggle(code: string, checked: boolean): void {
    const next = new Set(this.selected());
    if (checked) next.add(code);
    else next.delete(code);
    this.selectedChange.emit(next);
  }

  protected toggleRow(group: PermissionGroup, checked: boolean): void {
    const next = new Set(this.selected());
    for (const p of group.permissions) {
      if (checked) next.add(p.code);
      else next.delete(p.code);
    }
    this.selectedChange.emit(next);
  }

  protected rowState(group: PermissionGroup): boolean {
    return group.permissions.every((p) => this.selected().has(p.code));
  }
}
