import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { ColDef } from 'ag-grid-community';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmNativeSelectImports } from '@spartan-ng/helm/native-select';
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
import { formatQty, MeasureUnit, SaveUnit, UNIT_GROUPS, UnitGroup, UnitsApi } from '../../data-access/units.api';

/**
 * Products → Units of measure (module 05), laid out like Series setup and eas-accounts' Measurement (UOM) Setup: the form on
 * the left, the units of the chosen group on the right; a row click loads it into the form. A unit is defined by another
 * unit of its group ("1 MON = 40 KG") and keeps that factor even if the other unit is redefined later.
 */
@Component({
  selector: 'app-units-setup-page',
  imports: [
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmNativeSelectImports,
    HlmSpinnerImports, DataGrid, FormErrorAlert, LivePulse, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './units-setup.html',
})
export class UnitsSetupPage {
  private readonly api = inject(UnitsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  /** Route param: the unit to open in the form. */
  readonly id = input<string | undefined>(undefined);

  protected readonly groups = UNIT_GROUPS;
  protected readonly canManage = inject(PermissionService).can(Permissions.Products.Manage);
  protected readonly units = new ResourceState<MeasureUnit[]>();
  /** Grid filter; null = every group. */
  protected readonly filter = signal<UnitGroup | null>(null);
  /** The unit in the form; null = a new one. */
  protected readonly editing = signal<MeasureUnit | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly updatedAt = liveRefresh([LiveTopics.units], () => this.units.refresh(this.api.list()));

  protected readonly form = new FormGroup({
    group: new FormControl<UnitGroup>('Weight', { nonNullable: true }),
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(60)] }),
    code: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(20)] }),
    defQty: new FormControl<number | null>(null, { validators: [Validators.min(0.0000000001)] }),
    defUnitId: new FormControl('', { nonNullable: true }),
    sortOrder: new FormControl<number | null>(null, { validators: [Validators.min(0), Validators.max(10000)] }),
    isActive: new FormControl(true, { nonNullable: true }),
    allowItemOverride: new FormControl(true, { nonNullable: true }),
    allowLineOverride: new FormControl(true, { nonNullable: true }),
  });

  private readonly value = toSignal(this.form.valueChanges, { initialValue: this.form.getRawValue() });

  protected readonly rows = computed(() => {
    const all = this.units.data();
    const group = this.filter();
    return all ? (group ? all.filter((u) => u.group === group) : all) : null;
  });

  protected readonly counts = computed(() => {
    const all = this.units.data() ?? [];
    return Object.fromEntries(UNIT_GROUPS.map((g) => [g.value, all.filter((u) => u.group === g.value).length])) as Record<UnitGroup, number>;
  });

  /** The smallest unit is fixed at 1 of itself: no definition to edit. */
  protected readonly isBase = computed(() => this.editing()?.isGroupBase ?? false);

  /** Units a unit of the chosen group can be defined by (not itself). */
  protected readonly definers = computed(() => {
    const group = this.value().group ?? this.form.controls.group.value;
    const self = this.editing()?.id;
    return (this.units.data() ?? []).filter((u) => u.group === group && u.id !== self);
  });

  /** "1 Bag = 50 KG = 50,000 Gram", worked out the way the server will fix it. */
  protected readonly preview = computed(() => {
    const v = { ...this.form.getRawValue(), ...this.value() };
    const code = (v.code ?? '').trim() || '?';
    const editing = this.editing();
    if (editing?.isGroupBase) return `1 ${code} — the smallest ${UNIT_GROUPS.find((g) => g.value === editing.group)?.base} unit`;
    const definer = (this.units.data() ?? []).find((u) => u.id === v.defUnitId);
    const qty = Number(v.defQty);
    if (!definer || !(qty > 0)) return null;
    const head = `1 ${code} = ${formatQty(qty)} ${definer.code}`;
    return definer.isGroupBase ? head : `${head} = ${formatQty(Math.round(qty * definer.baseFactor * 1e10) / 1e10)} ${definer.baseCode}`;
  });

  protected readonly rowId = ({ data }: { data: MeasureUnit }) => data.id;
  protected readonly gridContext = { actionsFor: (u: MeasureUnit) => this.actionsFor(u) };
  protected readonly columns: ColDef<MeasureUnit>[] = [
    { headerName: 'Group', field: 'group', minWidth: 90, maxWidth: 110 },
    { headerName: 'Name', field: 'name', minWidth: 120, tooltipField: 'name' },
    { headerName: 'Short', field: 'code', minWidth: 80, maxWidth: 100, cellClass: 'font-medium' },
    { headerName: 'Definition', field: 'definition', minWidth: 210, flex: 1.6, tooltipField: 'definition', cellClass: 'bidi-ltr tabular-nums' },
    {
      headerName: 'In smallest unit',
      colId: 'base',
      minWidth: 150,
      type: 'rightAligned',
      cellClass: 'ag-right-aligned-cell bidi-ltr tabular-nums',
      valueGetter: ({ data }) => (data ? `${formatQty(data.baseFactor)} ${data.baseCode}` : ''),
    },
    {
      headerName: 'Status',
      colId: 'status',
      minWidth: 95,
      maxWidth: 110,
      cellRenderer: BadgeCell,
      valueGetter: ({ data }) => [data?.isActive ? { text: 'Active', variant: 'success' } : { text: 'Off', variant: 'neutral' }],
    },
    { headerName: '', colId: 'actions', minWidth: 56, maxWidth: 56, sortable: false, resizable: false, cellRenderer: ActionsCell },
  ];

  constructor() {
    void this.reload();
    // The route names a unit: open it once the list is here (and again after a live refresh, unless the user is typing).
    effect(() => {
      const id = this.id();
      const rows = this.units.data();
      if (!id || !rows) return;
      const found = rows.find((u) => u.id === id) ?? null;
      untracked(() => {
        if (!found) return this.error.set('Unit not found.');
        if (this.editing()?.id !== id || !this.form.dirty) this.fill(found);
      });
    });
    if (!this.canManage()) this.form.disable();
  }

  protected newUnit(): void {
    this.editing.set(null);
    this.error.set(null);
    this.form.reset({
      group: this.filter() ?? 'Weight', name: '', code: '', defQty: null, defUnitId: '', sortOrder: null, isActive: true,
      allowItemOverride: true, allowLineOverride: true,
    });
    this.applyLocks(null);
    if (this.id()) void this.router.navigate(['/app/products/units']);
  }

  protected edit(unit: MeasureUnit): void {
    void this.router.navigate(['/app/products/units', unit.id]);
    this.fill(unit);
  }

  protected groupChanged(): void {
    // A definer of the old group no longer fits.
    const c = this.form.controls;
    if (!this.definers().some((u) => u.id === c.defUnitId.value)) c.defUnitId.setValue('');
  }

  protected async save(): Promise<void> {
    if (!this.canManage()) return;
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const base = this.editing()?.isGroupBase ?? false;
    if (!base && (!v.defUnitId || !(Number(v.defQty) > 0)))
      return this.error.set('Say what one of this unit holds: a quantity above 0 and the unit it is counted in.');
    const body: SaveUnit = {
      group: v.group, name: v.name.trim(), code: v.code.trim(), defQty: base ? 1 : Number(v.defQty ?? 0), defUnitId: base ? null : v.defUnitId || null,
      allowItemOverride: v.allowItemOverride, allowLineOverride: v.allowLineOverride,
      sortOrder: v.sortOrder === null || `${v.sortOrder}` === '' ? null : Number(v.sortOrder), isActive: v.isActive,
    };
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.editing()?.id;
      const saved = await firstValueFrom(id ? this.api.update(id, body) : this.api.create(body));
      toast.success(`${saved.name} saved`);
      await this.units.refresh(this.api.list());
      this.edit(saved);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async remove(unit: MeasureUnit): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `unit "${unit.name}"`,
      description: 'A unit that other units are defined by cannot be deleted; switch it off instead.',
      request: () => this.api.remove(unit.id),
      success: `${unit.name} deleted`,
    });
    if (!deleted) return;
    if (this.editing()?.id === unit.id) this.newUnit();
    await this.units.refresh(this.api.list());
  }

  protected reload(): Promise<void> {
    return this.units.load(this.api.list());
  }

  private actionsFor(unit: MeasureUnit): RowAction[] {
    const actions: RowAction[] = [{ label: this.canManage() ? 'Edit' : 'Open', run: () => this.edit(unit) }];
    if (this.canManage() && !unit.isGroupBase && !unit.used) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(unit) });
    return actions;
  }

  private fill(u: MeasureUnit): void {
    this.editing.set(u);
    this.error.set(null);
    this.form.reset({
      group: u.group, name: u.name, code: u.code, defQty: u.isGroupBase ? null : u.defQty, defUnitId: u.defUnitId ?? '', sortOrder: u.sortOrder,
      isActive: u.isActive, allowItemOverride: u.allowItemOverride, allowLineOverride: u.allowLineOverride,
    });
    this.applyLocks(u);
  }

  /** What the server would refuse is locked in the form: the smallest unit's group, definition and switch; a used unit's group. */
  private applyLocks(u: MeasureUnit | null): void {
    if (!this.canManage()) return this.form.disable();
    this.form.enable();
    const c = this.form.controls;
    if (u?.isGroupBase || u?.used) c.group.disable();
    if (u?.isGroupBase) [c.defQty, c.defUnitId, c.isActive, c.allowItemOverride, c.allowLineOverride].forEach((x) => x.disable());
  }
}
