import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePlus, lucideTrash2 } from '@ng-icons/lucide';
import { ColDef } from 'ag-grid-community';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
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
import { ResourceState } from '../../../../shared/util/resource-state';
import { ProductsApi, SaveVariantAttribute, VariantAttribute } from '../../data-access/products.api';

/** A value row being edited. Id null = new; Used = some variant has it (switch off, cannot remove). */
interface DraftValue {
  key: number;
  id: string | null;
  value: string;
  code: string;
  isActive: boolean;
  used: boolean;
}

let nextKey = 1;

/** The code the server makes when none is typed: letters and digits, upper case, at most 10 ("1/2"" → "12"). */
export function codeOf(value: string): string {
  return value.replace(/[^A-Za-z0-9]/g, '').toUpperCase().slice(0, 10);
}

const status = (active: boolean | undefined) => [active ? { text: 'Active', variant: 'success' } : { text: 'Off', variant: 'neutral' }];

/**
 * Products → Colours & sizes (module 06, variants under one product): the company's variant attributes and their values,
 * made once and used by every product. Laid out like Categories & families: the form on the left, the list on the right.
 */
@Component({
  selector: 'app-variant-attributes-page',
  imports: [
    ReactiveFormsModule, NgIcon, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports,
    DataGrid, FormErrorAlert, LivePulse, PageHeader,
  ],
  providers: [provideIcons({ lucidePlus, lucideTrash2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './variant-attributes.html',
})
export class VariantAttributesPage {
  private readonly api = inject(ProductsApi);
  private readonly confirm = inject(ConfirmService);

  protected readonly canManage = inject(PermissionService).can(Permissions.Products.Manage);
  protected readonly attributes = new ResourceState<VariantAttribute[]>();
  protected readonly editing = signal<VariantAttribute | null>(null);
  protected readonly values = signal<DraftValue[]>([]);
  protected readonly newValue = signal('');
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly updatedAt = liveRefresh([LiveTopics.products], () => this.attributes.refresh(this.api.variantAttributes()));
  protected readonly codeOf = codeOf;

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(60)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  protected readonly title = computed(() => this.editing()?.name ?? 'New attribute');

  protected readonly rowId = ({ data }: { data: VariantAttribute }) => data.id;
  protected readonly context = { actionsFor: (a: VariantAttribute) => this.actions(a) };
  protected readonly columns: ColDef<VariantAttribute>[] = [
    { headerName: 'Attribute', field: 'name', minWidth: 140, flex: 1 },
    {
      headerName: 'Values', colId: 'values', minWidth: 220, flex: 2.4,
      valueGetter: ({ data }) => data?.values.filter((v) => v.isActive).map((v) => v.value).join(', ') ?? '',
      tooltipValueGetter: ({ data }) => data?.values.map((v) => `${v.value} (${v.code})`).join(', ') ?? '',
    },
    { headerName: 'Products', field: 'productCount', type: 'rightAligned', minWidth: 100, maxWidth: 120, cellClass: 'ag-right-aligned-cell tabular-nums' },
    { headerName: 'Status', colId: 'status', minWidth: 95, maxWidth: 110, cellRenderer: BadgeCell, valueGetter: ({ data }) => status(data?.isActive) },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, resizable: false, cellRenderer: ActionsCell },
  ];

  constructor() {
    void this.attributes.load(this.api.variantAttributes());
    if (!this.canManage()) this.form.disable();
  }

  protected startNew(): void {
    this.error.set(null);
    this.editing.set(null);
    this.form.reset({ name: '', isActive: true });
    this.values.set([]);
    this.newValue.set('');
  }

  protected edit(a: VariantAttribute): void {
    this.error.set(null);
    this.editing.set(a);
    this.form.reset({ name: a.name, isActive: a.isActive });
    this.values.set(a.values.map((v) => ({ key: nextKey++, id: v.id, value: v.value, code: v.code, isActive: v.isActive, used: v.used })));
    this.newValue.set('');
  }

  /** Adds the typed value (Enter or the button); several at once when separated by commas. */
  protected addValue(): void {
    const typed = this.newValue().split(',').map((v) => v.trim()).filter(Boolean);
    if (!typed.length) return;
    const have = new Set(this.values().map((v) => v.value.trim().toLowerCase()));
    const fresh = typed.filter((v, i) => !have.has(v.toLowerCase()) && typed.findIndex((x) => x.toLowerCase() === v.toLowerCase()) === i);
    this.values.update((list) => [...list, ...fresh.map((value) => ({ key: nextKey++, id: null, value, code: '', isActive: true, used: false }))]);
    this.newValue.set('');
  }

  protected patchValue(key: number, change: Partial<DraftValue>): void {
    this.values.update((list) => list.map((v) => (v.key === key ? { ...v, ...change } : v)));
  }

  protected removeValue(key: number): void {
    this.values.update((list) => list.filter((v) => v.key !== key));
  }

  protected text(event: Event): string {
    return (event.target as HTMLInputElement).value;
  }

  protected async save(): Promise<void> {
    if (!this.canManage()) return;
    if (this.newValue().trim()) this.addValue();
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const body: SaveVariantAttribute = {
      name: v.name.trim(),
      isActive: v.isActive,
      values: this.values()
        .filter((x) => x.value.trim())
        .map((x) => ({ id: x.id, value: x.value.trim(), code: x.code.trim() || null, isActive: x.isActive })),
    };
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.editing()?.id;
      const saved = await firstValueFrom(id ? this.api.updateVariantAttribute(id, body) : this.api.createVariantAttribute(body));
      toast.success(`${saved.name} saved`);
      await this.attributes.refresh(this.api.variantAttributes());
      this.edit(saved);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async remove(a: VariantAttribute): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `attribute "${a.name}"`,
      description: 'An attribute that products use for their variants cannot be deleted; switch it off instead.',
      request: () => this.api.deleteVariantAttribute(a.id),
      success: `${a.name} deleted`,
    });
    if (!deleted) return;
    if (this.editing()?.id === a.id) this.startNew();
    await this.attributes.refresh(this.api.variantAttributes());
  }

  protected reload(): void {
    void this.attributes.load(this.api.variantAttributes());
  }

  private actions(a: VariantAttribute): RowAction[] {
    const actions: RowAction[] = [{ label: this.canManage() ? 'Edit' : 'Open', run: () => this.edit(a) }];
    if (this.canManage() && a.productCount === 0) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(a) });
    return actions;
  }
}
