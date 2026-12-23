import { toSignal } from '@angular/core/rxjs-interop';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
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
import { categoryLevel, ProductCategory, ProductFamily, ProductsApi } from '../../data-access/products.api';

type Mode = 'categories' | 'families';

const status = (active: boolean | undefined) => [active ? { text: 'Active', variant: 'success' } : { text: 'Off', variant: 'neutral' }];

/**
 * Products → Categories & families (module 06), laid out like Units of measure: the form on the left, the list on the right.
 * Categories form a tree (Finished goods › Mora mechanisms); a family is one shape in many sizes, and its category is its
 * products' category.
 */
@Component({
  selector: 'app-catalog-setup-page',
  imports: [
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, SelectImports,
    HlmSpinnerImports, HlmTextareaImports, DataGrid, FormErrorAlert, LivePulse, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './catalog-setup.html',
})
export class CatalogSetupPage {
  private readonly api = inject(ProductsApi);
  private readonly confirm = inject(ConfirmService);

  protected readonly canManage = inject(PermissionService).can(Permissions.Products.Manage);
  protected readonly mode = signal<Mode>('categories');
  protected readonly categories = new ResourceState<ProductCategory[]>();
  protected readonly families = new ResourceState<ProductFamily[]>();
  protected readonly editingCategory = signal<ProductCategory | null>(null);
  protected readonly editingFamily = signal<ProductFamily | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly updatedAt = liveRefresh([LiveTopics.products], () => this.refresh());

  protected readonly categoryForm = new FormGroup({
    parentId: new FormControl('', { nonNullable: true }),
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    sortOrder: new FormControl<number | null>(null, { validators: [Validators.min(0), Validators.max(10000)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  protected readonly familyForm = new FormGroup({
    categoryId: new FormControl('', { nonNullable: true }),
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(150)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    isActive: new FormControl(true, { nonNullable: true }),
  });

  /** The level the edited category lands on, by what it is under: the top level is the department. */
  private readonly parentId = toSignal(this.categoryForm.controls.parentId.valueChanges, { initialValue: '' });
  protected readonly levelName = computed(() => {
    const parent = (this.categories.data() ?? []).find((c) => c.id === this.parentId());
    return categoryLevel(parent ? parent.depth + 1 : 0);
  });

  /** Categories the edited one may go under: not itself, not one of its own sub-categories. */
  protected readonly parentOptions = computed(() => {
    const all = this.categories.data() ?? [];
    const self = this.editingCategory();
    return self ? all.filter((c) => c.id !== self.id && !c.path.startsWith(self.path + ' › ')) : all;
  });

  protected readonly title = computed(() =>
    this.mode() === 'categories'
      ? (this.editingCategory()?.name ?? 'New category')
      : (this.editingFamily()?.name ?? 'New family'),
  );

  protected readonly categoryRowId = ({ data }: { data: ProductCategory }) => data.id;
  protected readonly familyRowId = ({ data }: { data: ProductFamily }) => data.id;
  protected readonly categoryContext = { actionsFor: (c: ProductCategory) => this.categoryActions(c) };
  protected readonly familyContext = { actionsFor: (f: ProductFamily) => this.familyActions(f) };

  protected readonly categoryColumns: ColDef<ProductCategory>[] = [
    {
      headerName: 'Category', field: 'name', minWidth: 220, tooltipField: 'path',
      // The tree shows by indent; the path is in the tooltip.
      valueFormatter: ({ data }) => (data ? `${'\u00a0'.repeat(data.depth * 4)}${data.depth ? '› ' : ''}${data.name}` : ''),
    },
    { headerName: 'Level', colId: 'level', minWidth: 120, maxWidth: 140, valueGetter: ({ data }) => (data ? categoryLevel(data.depth) : '') },
    { headerName: 'Products', field: 'productCount', type: 'rightAligned', minWidth: 100, maxWidth: 120, cellClass: 'text-end tabular-nums' },
    { headerName: 'Status', colId: 'status', minWidth: 95, maxWidth: 110, cellRenderer: BadgeCell, valueGetter: ({ data }) => status(data?.isActive) },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ];

  protected readonly familyColumns: ColDef<ProductFamily>[] = [
    { headerName: 'Family', field: 'name', minWidth: 180, tooltipField: 'description' },
    { headerName: 'Category', field: 'categoryPath', minWidth: 180, tooltipField: 'categoryPath' },
    { headerName: 'Variants', field: 'productCount', type: 'rightAligned', minWidth: 100, maxWidth: 120, cellClass: 'text-end tabular-nums' },
    { headerName: 'Status', colId: 'status', minWidth: 95, maxWidth: 110, cellRenderer: BadgeCell, valueGetter: ({ data }) => status(data?.isActive) },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, cellRenderer: ActionsCell },
  ];

  constructor() {
    void this.categories.load(this.api.categories());
    void this.families.load(this.api.families());
    if (!this.canManage()) {
      this.categoryForm.disable();
      this.familyForm.disable();
    }
  }

  protected setMode(mode: Mode): void {
    this.mode.set(mode);
    this.error.set(null);
  }

  protected startNew(): void {
    this.error.set(null);
    if (this.mode() === 'categories') {
      this.editingCategory.set(null);
      this.categoryForm.reset({ parentId: '', name: '', sortOrder: null, isActive: true });
    } else {
      this.editingFamily.set(null);
      this.familyForm.reset({ categoryId: '', name: '', description: '', isActive: true });
    }
  }

  protected editCategory(c: ProductCategory): void {
    this.mode.set('categories');
    this.error.set(null);
    this.editingCategory.set(c);
    this.categoryForm.reset({ parentId: c.parentId ?? '', name: c.name, sortOrder: c.sortOrder, isActive: c.isActive });
  }

  protected editFamily(f: ProductFamily): void {
    this.mode.set('families');
    this.error.set(null);
    this.editingFamily.set(f);
    this.familyForm.reset({ categoryId: f.categoryId ?? '', name: f.name, description: f.description ?? '', isActive: f.isActive });
  }

  protected async save(): Promise<void> {
    if (!this.canManage()) return;
    const categories = this.mode() === 'categories';
    const form = categories ? this.categoryForm : this.familyForm;
    if (form.invalid) return form.markAllAsTouched();
    this.pending.set(true);
    this.error.set(null);
    try {
      if (categories) {
        const v = this.categoryForm.getRawValue();
        const body = { parentId: v.parentId || null, name: v.name.trim(), sortOrder: v.sortOrder === null || `${v.sortOrder}` === '' ? null : Number(v.sortOrder), isActive: v.isActive };
        const id = this.editingCategory()?.id;
        const saved = await firstValueFrom(id ? this.api.updateCategory(id, body) : this.api.createCategory(body));
        toast.success(`${saved.name} saved`);
        await this.refresh();
        this.editCategory(this.categories.data()?.find((c) => c.id === saved.id) ?? saved);
      } else {
        const v = this.familyForm.getRawValue();
        const body = { categoryId: v.categoryId || null, name: v.name.trim(), description: v.description.trim() || null, isActive: v.isActive };
        const id = this.editingFamily()?.id;
        const saved = await firstValueFrom(id ? this.api.updateFamily(id, body) : this.api.createFamily(body));
        toast.success(`${saved.name} saved`);
        await this.refresh();
        this.editFamily(saved);
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async removeCategory(c: ProductCategory): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `category "${c.name}"`,
      description: 'A category with sub-categories, families or products cannot be deleted; switch it off instead.',
      request: () => this.api.deleteCategory(c.id),
      success: `${c.name} deleted`,
    });
    if (!deleted) return;
    if (this.editingCategory()?.id === c.id) this.startNew();
    await this.refresh();
  }

  protected async removeFamily(f: ProductFamily): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `family "${f.name}"`,
      description: 'A family with products cannot be deleted; switch it off instead.',
      request: () => this.api.deleteFamily(f.id),
      success: `${f.name} deleted`,
    });
    if (!deleted) return;
    if (this.editingFamily()?.id === f.id) this.startNew();
    await this.refresh();
  }

  protected reload(): void {
    void this.categories.load(this.api.categories());
    void this.families.load(this.api.families());
  }

  private async refresh(): Promise<void> {
    await Promise.all([this.categories.refresh(this.api.categories()), this.families.refresh(this.api.families())]);
  }

  private categoryActions(c: ProductCategory): RowAction[] {
    const actions: RowAction[] = [{ label: this.canManage() ? 'Edit' : 'Open', run: () => this.editCategory(c) }];
    if (this.canManage() && !c.used) actions.push({ label: 'Delete', destructive: true, run: () => void this.removeCategory(c) });
    return actions;
  }

  private familyActions(f: ProductFamily): RowAction[] {
    const actions: RowAction[] = [{ label: this.canManage() ? 'Edit' : 'Open', run: () => this.editFamily(f) }];
    if (this.canManage() && f.productCount === 0) actions.push({ label: 'Delete', destructive: true, run: () => void this.removeFamily(f) });
    return actions;
  }
}
