import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { BranchStore } from '../../../../core/company/branch.store';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { ResourceState } from '../../../../shared/util/resource-state';
import { STORE_KINDS, Store, StockApi, StoreKind, storeKindLabel, StoreUserOption } from '../../data-access/stock.api';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/**
 * Stock → Stores (module 07 step 1), laid out like Categories & families: the form on the left, the list on the right.
 * Every branch starts with Raw store, Factory floor, Finished store and Scrap yard. A store with movements can be closed,
 * not deleted, and stays in its branch.
 */
@Component({
  selector: 'app-stores-setup-page',
  imports: [HlmScrollAreaImports, NgScrollbar, ShortcutKey, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    SelectImports, DataGrid, FormErrorAlert, LivePulse, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Stores" description="Where stock is kept in each branch: raw store, factory floor, finished store, scrap yard.">
      <app-live-pulse [at]="updatedAt()" />
      @if (canManage()) {
        <button appShortcut="alt+n" hlmBtn variant="outline" type="button" (click)="startNew()">New store</button>
        <button hlmBtn type="submit" form="store-form" [disabled]="pending()">
          @if (pending()) {
            <hlm-spinner />
          }
          Save store
        </button>
      }
    </app-page-header>

    <div class="grid items-start gap-4 lg:grid-cols-[420px_minmax(0,1fr)]">
      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle>{{ editing()?.name ?? 'New store' }}</h2>
          @if (canManage() && editing(); as s) {
            @if (!s.inUse) {
              <div hlmCardAction>
                <button hlmBtn variant="ghost" size="sm" type="button" class="text-destructive" (click)="remove(s)">Delete</button>
              </div>
            }
          }
        </div>
        <div hlmCardContent class="flex flex-col gap-3">
          <app-form-error-alert [message]="error()" title="Could not save the store" />
          <form id="store-form" class="flex flex-col gap-3" [formGroup]="form" (ngSubmit)="save()" novalidate>
            @if (branches().length > 1) {
              <div hlmField>
                <label hlmFieldLabel for="store-branch">Branch</label>
                <app-select selectId="store-branch" formControlName="branchId">
                  @for (b of branches(); track b.id) {
                    <app-option [value]="b.id">{{ b.name }}</app-option>
                  }
                </app-select>
                @if (editing()?.inUse) {
                  <p hlmFieldDescription>This store has stock movements, so it stays in its branch.</p>
                }
              </div>
            }
            <div class="grid grid-cols-[minmax(0,1fr)_110px] gap-3">
              <div hlmField>
                <label hlmFieldLabel for="store-name">Store name</label>
                <input hlmInput id="store-name" formControlName="name" autocomplete="off" placeholder="Raw store" />
                <hlm-field-error validator="required">Enter the store name.</hlm-field-error>
              </div>
              <div hlmField>
                <label hlmFieldLabel for="store-sort">Sort order</label>
                <input hlmInput id="store-sort" type="number" min="0" class="text-end tabular-nums" formControlName="sortOrder" placeholder="0" />
              </div>
            </div>
            <div hlmField>
              <label hlmFieldLabel for="store-kind">Holds</label>
              <app-select selectId="store-kind" formControlName="kind">
                @for (k of kinds; track k.value) {
                  <app-option [value]="k.value">{{ k.label }}</app-option>
                }
              </app-select>
            </div>
            <div hlmField orientation="horizontal">
              <hlm-checkbox inputId="store-active" formControlName="isActive" />
              <label hlmFieldLabel for="store-active">Active</label>
            </div>
            @if (canManage() && users().length) {
              <fieldset hlmFieldSet>
                <legend hlmFieldLegend variant="label">Store users</legend>
                <p hlmFieldDescription>Only these may post in this store. None ticked: everyone in the branch. Stock managers always may.</p>
                <ng-scrollbar hlm orientation="vertical" class="min-w-0 max-h-48"><div class="flex flex-col gap-2">
                  @for (u of users(); track u.id) {
                    <div hlmField orientation="horizontal">
                      <hlm-checkbox [inputId]="'store-user-' + u.id" [checked]="userIds().has(u.id)" (checkedChange)="toggleUser(u.id)" />
                      <label hlmFieldLabel [for]="'store-user-' + u.id">{{ u.name }}</label>
                    </div>
                  }
                </div></ng-scrollbar>
              </fieldset>
            }
          </form>
        </div>
      </section>

      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle>Stores <span class="text-muted-foreground text-sm font-normal tabular-nums">{{ stores.data()?.length ?? 0 }}</span></h2>
        </div>
        <div hlmCardContent>
          <app-data-grid [rows]="stores.data()" [columns]="columns()" [loading]="stores.loading()" [error]="stores.error()" [context]="gridContext"
            [rowId]="rowId" emptyTitle="No stores" emptyDescription="Add the places stock is kept: raw store, factory floor, finished store…"
            (retry)="reload()" (rowClicked)="edit($event)" />
        </div>
      </section>
    </div>
  `,
})
export class StoresSetupPage {
  private readonly api = inject(StockApi);
  private readonly confirm = inject(ConfirmService);
  private readonly branchStore = inject(BranchStore);

  protected readonly canManage = inject(PermissionService).can(Permissions.Stock.Manage);
  protected readonly branches = this.branchStore.branches;
  protected readonly kinds = STORE_KINDS;
  protected readonly stores = new ResourceState<Store[]>();
  protected readonly editing = signal<Store | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly users = signal<StoreUserOption[]>([]);
  protected readonly userIds = signal<ReadonlySet<string>>(new Set());
  protected readonly updatedAt = liveRefresh([LiveTopics.stores, LiveTopics.branches], () => this.stores.refresh(this.api.stores()));

  protected readonly form = new FormGroup({
    branchId: new FormControl('', { nonNullable: true }),
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    kind: new FormControl<StoreKind>('Raw', { nonNullable: true }),
    sortOrder: new FormControl<number | null>(null, { validators: [Validators.min(0), Validators.max(10000)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  protected readonly rowId = ({ data }: { data: Store }) => data.id;
  protected readonly gridContext = { actionsFor: (s: Store) => this.actionsFor(s) };
  protected readonly columns = computed<ColDef<Store>[]>(() => [
    { headerName: 'Store', field: 'name', minWidth: 180 },
    ...(this.branches().length > 1 ? [{ headerName: 'Branch', field: 'branchName', minWidth: 150 } as ColDef<Store>] : []),
    { headerName: 'Holds', colId: 'kind', minWidth: 140, valueGetter: ({ data }) => (data ? storeKindLabel(data.kind) : '') },
    {
      headerName: 'Status', colId: 'status', minWidth: 130, maxWidth: 170, cellRenderer: BadgeCell, sortable: false,
      valueGetter: ({ data }) => (data ? [
        data.isActive ? { text: 'Active', variant: 'success' } : { text: 'Closed', variant: 'neutral' },
        ...(data.inUse ? [{ text: 'Has stock', variant: 'info' }] : []),
        ...(data.userIds.length ? [{ text: `${data.userIds.length} user${data.userIds.length === 1 ? '' : 's'}`, variant: 'neutral' }] : []),
      ] : []),
    },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ]);

  constructor() {
    void this.reload();
    if (!this.canManage()) this.form.disable();
    else firstValueFrom(this.api.storeUsers()).then((u) => this.users.set(u), (error) => toast.error('Could not load users', { description: problemMessage(error) }));
    effect(() => {
      const branch = this.branchStore.forNewRecords();
      untracked(() => {
        if (branch && !this.editing() && !this.form.controls.branchId.value) this.form.controls.branchId.setValue(branch.id);
      });
    });
  }

  protected reload(): Promise<void> {
    return this.stores.load(this.api.stores());
  }

  protected startNew(): void {
    this.editing.set(null);
    this.error.set(null);
    this.form.reset({ branchId: this.branchStore.forNewRecords()?.id ?? '', name: '', kind: 'Raw', sortOrder: null, isActive: true });
    this.userIds.set(new Set());
    if (this.canManage()) this.form.controls.branchId.enable();
  }

  protected edit(store: Store): void {
    this.editing.set(store);
    this.error.set(null);
    this.form.reset({ branchId: store.branchId, name: store.name, kind: store.kind, sortOrder: store.sortOrder, isActive: store.isActive });
    this.userIds.set(new Set(store.userIds));
    if (store.inUse) this.form.controls.branchId.disable();
    else if (this.canManage()) this.form.controls.branchId.enable();
  }

  protected async save(): Promise<void> {
    if (!this.canManage()) return;
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const body = {
      branchId: v.branchId || null, name: v.name.trim(), kind: v.kind,
      sortOrder: v.sortOrder === null || `${v.sortOrder}` === '' ? null : Number(v.sortOrder), isActive: v.isActive,
      userIds: [...this.userIds()],
    };
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.editing()?.id;
      const saved = await firstValueFrom(id ? this.api.updateStore(id, body) : this.api.createStore(body));
      toast.success(`${saved.name} saved`);
      await this.stores.refresh(this.api.stores());
      this.edit(saved);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected toggleUser(id: string): void {
    this.userIds.update((s) => {
      const next = new Set(s);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }

  protected async remove(store: Store): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `store "${store.name}"`,
      description: 'A store with stock movements cannot be deleted; close it instead.',
      request: () => this.api.deleteStore(store.id),
      success: `${store.name} deleted`,
    });
    if (!deleted) return;
    if (this.editing()?.id === store.id) this.startNew();
    await this.stores.refresh(this.api.stores());
  }

  private actionsFor(store: Store): RowAction[] {
    const actions: RowAction[] = [{ label: this.canManage() ? 'Edit' : 'Open', run: () => this.edit(store) }];
    if (this.canManage() && !store.inUse) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(store) });
    return actions;
  }
}
