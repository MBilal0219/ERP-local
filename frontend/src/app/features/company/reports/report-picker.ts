import { ChangeDetectionStrategy, Component, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { toastError } from '../../../core/http/error-toast.interceptor';
import { PermissionService } from '../../../core/permissions/permission.service';
import { Permissions } from '../../../core/permissions/permissions';
import { PrintDocumentKind } from '../../../core/print/print.service';
import { SelectImports } from '../../../shared/components/select/select';
import { ReportAssignment, ReportListItem, ReportsApi } from './reports.api';

/**
 * Which report a document prints with, picked in its module's settings (Sales settings → the invoice report). Only
 * reports built on that document's data are offered; empty = the default report. Needs Settings.Manage.
 */
@Component({
  selector: 'app-report-picker',
  imports: [RouterLink, HlmButtonImports, HlmFieldImports, SelectImports],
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
        <p hlmFieldDescription>Its templates (A4, A5, receipt) are offered when printing; the ★ one prints by default.</p>
      </div>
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
