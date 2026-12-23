import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { toastError } from '../../../core/http/error-toast.interceptor';
import { PermissionService } from '../../../core/permissions/permission.service';
import { Permissions } from '../../../core/permissions/permissions';
import { SelectImports } from '../../../shared/components/select/select';
import { Letterhead, ReportsApi } from './reports.api';

const PAPERS: { value: Letterhead['listPaper']; label: string }[] = [
  { value: 'A4', label: 'A4 (210 × 297 mm)' },
  { value: 'B5', label: 'B5 (176 × 250 mm)' },
  { value: 'A5', label: 'A5 (148 × 210 mm)' },
];

/** The sheet every list's PDF export prints on (Reports & print). Saved as soon as it changes. Needs Settings.Manage. */
@Component({
  selector: 'app-list-paper-picker',
  imports: [HlmFieldImports, SelectImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    @if (allowed() && paper(); as current) {
      <div hlmField>
        <label hlmFieldLabel for="list-paper">List exports (PDF)</label>
        <app-select selectId="list-paper" [value]="current" [disabled]="busy()" (valueChange)="pick($event)" data-testid="list-paper">
          @for (p of papers; track p.value) {
            <app-option [value]="p.value">{{ p.label }}</app-option>
          }
        </app-select>
        <p hlmFieldDescription>Always upright, inside the letterhead. More columns print smaller.</p>
      </div>
    }
  `,
})
export class ListPaperPicker {
  private readonly api = inject(ReportsApi);
  protected readonly allowed = inject(PermissionService).can(Permissions.Settings.Manage);
  protected readonly papers = PAPERS;
  protected readonly paper = signal<Letterhead['listPaper'] | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    if (this.allowed()) void this.load();
  }

  private async load(): Promise<void> {
    try {
      this.paper.set((await firstValueFrom(this.api.letterhead())).listPaper);
    } catch (error) {
      toastError(error);
    }
  }

  protected async pick(value: unknown): Promise<void> {
    const paper = PAPERS.find((p) => p.value === value)?.value;
    if (!paper || paper === this.paper()) return;
    this.busy.set(true);
    try {
      this.paper.set((await firstValueFrom(this.api.saveListPaper(paper))).listPaper);
      toast.success(`List exports now print on ${paper}`);
    } catch (error) {
      toastError(error);
    } finally {
      this.busy.set(false);
    }
  }
}
