import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { NgScrollbar } from 'ngx-scrollbar';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { SelectImports } from '../../../../shared/components/select/select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { FormDef, FormDesignApi, FormFieldDef, FormFieldSetting } from '../../../../shared/form-design/form-design';
import { PRODUCT_FORM } from '../../data-access/product-form-fields';

/** The forms the designer can set; more join as they get [appFormField]. */
const FORMS: FormDef[] = [PRODUCT_FORM];

type Row = FormFieldDef & { s: FormFieldSetting };

const asBuilt = (key: string): FormFieldSetting => ({ fieldKey: key, caption: null, isVisible: true, isRequired: false, isReadOnly: false, sortOrder: null });
const changed = (s: FormFieldSetting) => !!s.caption?.trim() || !s.isVisible || s.isRequired || s.isReadOnly || s.sortOrder != null;

/**
 * /app/products/form-designer — the Form Designer (eas-accounts' Inventory Form Designer, applied to the live form): each
 * field's caption, whether it shows, is required or is locked after save, and its place in its card. Required is checked by
 * the server too. Everyone reads it (the forms show by it); changing it needs Settings.Manage.
 */
@Component({
  selector: 'app-form-designer-page',
  imports: [
    NgScrollbar, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmInputImports, HlmScrollAreaImports, HlmSkeletonImports,
    HlmSpinnerImports, HlmSwitchImports, HlmTableImports, SelectImports, FormErrorAlert, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Form designer" description="Rename, hide, require or lock the fields of a form, and set their order in each card.">
      @if (canManage()) {
        <button hlmBtn variant="outline" type="button" [disabled]="saving() || !changedCount()" (click)="resetAll()">Reset all</button>
        <button hlmBtn type="button" [disabled]="saving() || !rows()" (click)="save()" data-testid="form-design-save">
          @if (saving()) {
            <hlm-spinner />
          }
          Save
        </button>
      }
    </app-page-header>
    <app-form-error-alert [message]="error()" title="Could not save the form design" />

    <section hlmCard>
      <div hlmCardHeader class="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
        <div class="flex flex-col gap-1">
          <label class="text-sm font-medium" for="form-designer-form">Form</label>
          <app-select selectId="form-designer-form" class="w-full sm:w-64" [value]="formKey()" (valueChange)="pickForm($event ?? formKey())">
            @for (f of forms; track f.key) {
              <app-option [value]="f.key">{{ f.title }}</app-option>
            }
          </app-select>
        </div>
        <div class="flex items-center gap-2">
          <input hlmInput type="search" class="w-full sm:w-64" placeholder="Search fields" aria-label="Search fields"
            [value]="search()" (input)="search.set($any($event.target).value)" />
          <span hlmBadge variant="secondary">{{ changedCount() }} changed</span>
        </div>
      </div>
      <div hlmCardContent>
        @if (visibleRows(); as list) {
          <ng-scrollbar hlm orientation="horizontal">
            <table hlmTable class="min-w-[760px]">
              <thead hlmTHead>
                <tr hlmTr>
                  <th hlmTh class="w-36">Card</th>
                  <th hlmTh class="w-44">Field</th>
                  <th hlmTh>Caption</th>
                  <th hlmTh class="w-20 text-center">Show</th>
                  <th hlmTh class="w-24 text-center">Required</th>
                  <th hlmTh class="w-28 text-center" title="Filled when the record is made, locked after">Locked after save</th>
                  <th hlmTh class="w-24 text-end">Order</th>
                </tr>
              </thead>
              <tbody hlmTBody>
                @for (r of list; track r.key) {
                  <tr hlmTr [attr.data-testid]="'fd-' + r.key">
                    <td hlmTd class="text-muted-foreground">{{ r.card }}</td>
                    <td hlmTd>
                      <div class="font-medium">{{ r.label }}</div>
                      <div class="text-muted-foreground font-mono text-xs">{{ r.key }}</div>
                    </td>
                    <td hlmTd>
                      <input hlmInput class="h-8 w-full" maxlength="60" [placeholder]="r.label" [value]="r.s.caption ?? ''" [disabled]="!canManage()"
                        [attr.aria-label]="r.label + ' caption'" (input)="patch(r.key, { caption: $any($event.target).value || null })" />
                    </td>
                    <td hlmTd class="text-center">
                      <hlm-switch [inputId]="'fd-show-' + r.key" [checked]="r.s.isVisible" [disabled]="!canManage() || !r.canHide || r.s.isRequired"
                        [attr.aria-label]="'Show ' + r.label" (checkedChange)="patch(r.key, { isVisible: $event })" />
                    </td>
                    <td hlmTd class="text-center">
                      <hlm-checkbox [inputId]="'fd-req-' + r.key" [checked]="r.s.isRequired" [disabled]="!canManage() || !r.canRequire"
                        [attr.aria-label]="r.label + ' required'" (checkedChange)="patch(r.key, $event ? { isRequired: true, isVisible: true } : { isRequired: false })" />
                    </td>
                    <td hlmTd class="text-center">
                      <hlm-checkbox [inputId]="'fd-lock-' + r.key" [checked]="r.s.isReadOnly" [disabled]="!canManage() || !r.canLock"
                        [attr.aria-label]="r.label + ' locked after save'" (checkedChange)="patch(r.key, { isReadOnly: $event })" />
                    </td>
                    <td hlmTd class="text-end">
                      <input hlmInput type="number" min="0" max="999" class="h-8 w-20 text-end tabular-nums" placeholder="—" [value]="r.s.sortOrder ?? ''"
                        [disabled]="!canManage()" [attr.aria-label]="r.label + ' order'"
                        (input)="patch(r.key, { sortOrder: $any($event.target).value === '' ? null : +$any($event.target).value })" />
                    </td>
                  </tr>
                } @empty {
                  <tr hlmTr><td hlmTd colspan="7" class="text-muted-foreground py-6 text-center">No field matches.</td></tr>
                }
              </tbody>
            </table>
          </ng-scrollbar>
          <p class="text-muted-foreground mt-3 text-sm">Order: lower comes first within its card; empty keeps the built place. A required field always shows and the server checks it too.</p>
        } @else {
          <div class="h-64 w-full animate-pulse rounded-md bg-muted"></div>
        }
      </div>
    </section>
  `,
})
export class FormDesignerPage {
  private readonly api = inject(FormDesignApi);

  protected readonly canManage = inject(PermissionService).can(Permissions.Settings.Manage);
  protected readonly forms = FORMS;
  protected readonly formKey = signal(FORMS[0].key);
  protected readonly rows = signal<Row[] | null>(null);
  protected readonly search = signal('');
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);

  protected readonly visibleRows = computed(() => {
    const q = this.search().trim().toLowerCase();
    const rows = this.rows();
    return rows && (q ? rows.filter((r) => `${r.card} ${r.label} ${r.key} ${r.s.caption ?? ''}`.toLowerCase().includes(q)) : rows);
  });
  protected readonly changedCount = computed(() => (this.rows() ?? []).filter((r) => changed(r.s)).length);

  constructor() {
    void this.load();
  }

  protected pickForm(key: string): void {
    this.formKey.set(key);
    void this.load();
  }

  protected patch(key: string, change: Partial<FormFieldSetting>): void {
    this.rows.update((rows) => rows?.map((r) => (r.key === key ? { ...r, s: { ...r.s, ...change } } : r)) ?? null);
  }

  protected resetAll(): void {
    this.rows.update((rows) => rows?.map((r) => ({ ...r, s: asBuilt(r.key) })) ?? null);
  }

  protected async save(): Promise<void> {
    const rows = this.rows();
    if (!rows || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      const saved = await firstValueFrom(this.api.save(this.formKey(), rows.filter((r) => changed(r.s)).map((r) => r.s)));
      this.fill(saved);
      toast.success('Form design saved');
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error('Could not save the form design', { description: problemMessage(error) });
    } finally {
      this.saving.set(false);
    }
  }

  private async load(): Promise<void> {
    this.rows.set(null);
    try {
      this.fill(await firstValueFrom(this.api.get(this.formKey())));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private fill(saved: FormFieldSetting[]): void {
    const form = FORMS.find((f) => f.key === this.formKey())!;
    const byKey = new Map(saved.map((s) => [s.fieldKey, s]));
    this.rows.set(form.fields.map((f) => ({ ...f, s: byKey.get(f.key) ?? asBuilt(f.key) })));
  }
}
