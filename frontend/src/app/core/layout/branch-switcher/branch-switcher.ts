import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideChevronsUpDown, lucideStore } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { BranchStore } from '../../company/branch.store';

/** Top-bar branch switcher (ERP module 02 §3). Hidden while the user has a single branch. */
@Component({
  selector: 'app-branch-switcher',
  imports: [NgIcon, HlmButtonImports, HlmDropdownMenuImports],
  providers: [provideIcons({ lucideStore, lucideCheck, lucideChevronsUpDown })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (store.branches().length > 1) {
      <button hlmBtn variant="outline" size="sm" type="button" [hlmDropdownMenuTrigger]="menu" align="end" aria-label="Switch branch">
        <ng-icon name="lucideStore" />
        <span class="max-w-24 truncate sm:max-w-40">{{ store.selected()?.name ?? 'All branches' }}</span>
        <ng-icon name="lucideChevronsUpDown" class="opacity-50" />
      </button>
      <ng-template #menu>
        <hlm-dropdown-menu class="w-56">
          <hlm-dropdown-menu-label>Branch</hlm-dropdown-menu-label>
          <button hlmDropdownMenuItem (triggered)="store.select(null)">
            <span>All branches</span>
            @if (!store.selected()) {
              <ng-icon name="lucideCheck" class="ms-auto" />
            }
          </button>
          @for (b of store.branches(); track b.id) {
            <button hlmDropdownMenuItem (triggered)="store.select(b.id)">
              <span class="truncate">{{ b.name }}</span>
              @if (store.selected()?.id === b.id) {
                <ng-icon name="lucideCheck" class="ms-auto" />
              }
            </button>
          }
        </hlm-dropdown-menu>
      </ng-template>
    }
  `,
})
export class BranchSwitcher {
  protected readonly store = inject(BranchStore);
}
