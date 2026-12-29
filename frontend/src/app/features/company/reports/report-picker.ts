import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { toastError } from '../../../core/http/error-toast.interceptor';
import { PermissionService } from '../../../core/permissions/permission.service';
import { Permissions } from '../../../core/permissions/permissions';
import { PrintDocumentKind } from '../../../core/print/print.service';
import { SelectImports } from '../../../shared/components/select/select';
import { ReportAssignment, ReportListItem, ReportsApi } from './reports.api';
import { PAPERS, paperLabel } from './reports.model';

/**
 * Which report a document prints with, picked in its module's settings (Sales settings → the invoice report). Only
 * reports built on that document's data are offered; empty = the default report. Needs Settings.Manage.
 */
@Component({
  selector: 'app-report-picker',
  imports: [RouterLink, HlmButtonImports, HlmFieldImports, HlmToggleGroupImports, SelectImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    @if (allowed() && assignment(); as a) {
      <div hlmField>
        <label hlmFieldLabel [for]="'rp-' + kind()">{{ label() ?? a.label + ' prints with' }}</label>
        <div class="flex items-center gap-2">
          <app-select class="min-w-0 flex-1" [selectId]="'rp-' + kind()" [value]="a.reportId ?? ''" [disabled]="busy()" (valueChange)="pick($event)"
            [attr.data-testid]="'report-picker-' + kind()">
            <app-option value="">Default report</app-option>
            @for (r of reports(); track r.id) {
              <app-option [value]="r.id">{{ r.name }}{{ r.isSystem ? ' (default)' : '' }}</app-option>
            }
          </app-select>
          <a hlmBtn variant="link" size="sm" class="px-0" [routerLink]="a.reportId ? ['/app/settings/print/reports', a.reportId] : '/app/settings/print'">Design</a>
        </div>
        <p hlmFieldDescription>Its other papers stay in the print menu; the one below prints by default.</p>
      </div>
      @if (target(); as r) {
        <div hlmField class="mt-4">
          <span hlmFieldLabel [id]="'rp-paper-' + kind()">Prints on</span>
          <hlm-toggle-group type="single" variant="outline" class="flex-wrap" [attr.aria-labelledby]="'rp-paper-' + kind()" [disabled]="busy()"
            [value]="defaultOf(r)" (valueChange)="setPaper(r, $event)" [attr.data-testid]="'report-paper-' + kind()">
            @for (t of papers(r); track t.id) {
              <button hlmToggleGroupItem type="button" [value]="t.id">{{ t.label }}</button>
            }
          </hlm-toggle-group>
          <p hlmFieldDescription>Print and PDF use this paper.</p>
        </div>
      }
    }
  `,
})
export class ReportPicker {
  private readonly api = inject(ReportsApi);

  readonly kind = input.required<PrintDocumentKind>();
  readonly label = input<string | null>(null);

  protected readonly allowed = inject(PermissionService).can(Permissions.Settings.Manage);
  private readonly assignments = signal<ReportAssignment[]>([]);
  private readonly all = signal<ReportListItem[]>([]);
  protected readonly busy = signal(false);

  protected readonly assignment = computed(() => this.assignments().find((a) => a.kind === this.kind()) ?? null);
  protected readonly reports = computed(() => this.all().filter((r) => r.source === this.assignment()?.source));
  /** The report that prints: the one picked, else the source's own default. */
  protected readonly target = computed(() => {
    const a = this.assignment();
    return (a?.reportId ? this.all().find((r) => r.id === a.reportId) : this.reports().find((r) => r.isSystem)) ?? null;
  });

  /** Its templates in paper order (A4, A5, B5, 80 mm, 58 mm); two on one paper keep their own names. */
  protected papers(r: ReportListItem): { id: string; label: string }[] {
    const order = (p: string) => PAPERS.findIndex((x) => x.value === p);
    const shared = (p: string) => r.templates.filter((t) => t.paper === p).length > 1;
    return [...r.templates].sort((x, y) => order(x.paper) - order(y.paper)).map((t) => ({ id: t.id, label: shared(t.paper) ? t.name : paperLabel(t.paper) }));
  }

  protected defaultOf(r: ReportListItem): string | null {
    return r.templates.find((t) => t.isDefault)?.id ?? null;
  }

  /** The chosen paper becomes the ★ template (and is offered again if it was hidden). */
  protected async setPaper(r: ReportListItem, value: unknown): Promise<void> {
    if (typeof value !== 'string' || !value || value === this.defaultOf(r)) return;
    this.busy.set(true);
    try {
      const item = await firstValueFrom(this.api.report(r.id));
      const design = { ...item.design, templates: item.design.templates.map((t) => ({ ...t, isDefault: t.id === value, active: t.active || t.id === value })) };
      await firstValueFrom(this.api.save(r.id, item.name, design));
      this.all.set(await firstValueFrom(this.api.reports()));
      toast.success(`${this.assignment()?.label ?? 'It'} now prints on ${this.papers(r).find((t) => t.id === value)?.label}`);
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(false);
    }
  }

  constructor() {
    if (this.allowed()) void this.load();
  }

  private async load(): Promise<void> {
    try {
      const [assignments, reports] = await Promise.all([firstValueFrom(this.api.assignments()), firstValueFrom(this.api.reports())]);
      this.assignments.set(assignments);
      this.all.set(reports);
    } catch (error) {
      toastError(error);
    }
  }

  protected async pick(value: unknown): Promise<void> {
    const id = typeof value === 'string' && value ? value : null;
    const a = this.assignment();
    if (!a || id === a.reportId) return;
    this.busy.set(true);
    try {
      this.assignments.set(await firstValueFrom(this.api.saveAssignment(this.kind(), id)));
      const name = id ? this.reports().find((r) => r.id === id)?.name : 'the default report';
      toast.success(`${a.label} now prints with ${name}`);
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(false);
    }
  }
}
