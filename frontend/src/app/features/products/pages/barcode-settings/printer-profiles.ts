import { ChangeDetectionStrategy, Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePrinter } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { firstValueFrom } from 'rxjs';
import { AuthStore } from '../../../../core/auth/data-access/auth.store';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { SelectImports } from '../../../../shared/components/select/select';
import { LabelPrintService } from '../../data-access/label-print.service';
import { LabelsApi, PRINTER_DPIS, PRINTER_KINDS, PrinterKind, PrinterProfile, printerKindLabel, SavePrinterProfile } from '../../data-access/labels.api';

const EMPTY: SavePrinterProfile = {
  name: '', branchId: null, kind: 'LabelRoll', dpi: 203, offsetXMm: 0, offsetYMm: 0, isDefault: false, isActive: true, remarks: null,
};

/**
 * Barcode settings → Printers (module 06b step 3 §6): one profile per printer, per branch or for all. A print starts
 * with the template's printer, else the branch's default. Each profile can print a calibration page to set its offset.
 */
@Component({
  selector: 'app-printer-profiles',
  imports: [NgIcon, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmDialogImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports, HlmSwitchImports,
    FormErrorAlert, SelectImports],
  providers: [provideIcons({ lucidePrinter })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-col gap-4">
      <div class="flex flex-wrap items-center justify-between gap-3">
        <p class="text-muted-foreground max-w-2xl text-sm">
          Each printer's paper, resolution and offset. Bars are rounded to the printer's dots, which keeps thermal labels readable.
          Print the calibration page and correct the offset if it prints a little off.
        </p>
        @if (canManage()) {
          <button hlmBtn size="sm" type="button" (click)="edit(null)" data-testid="printer-new">New printer</button>
        }
      </div>

      @if (loading()) {
        <div class="flex justify-center py-10"><hlm-spinner /></div>
      } @else if (printers().length === 0) {
        <section hlmCard>
          <div hlmCardContent class="flex flex-col items-center gap-3 py-8 text-center">
            <ng-icon name="lucidePrinter" size="24" class="text-muted-foreground" />
            <p class="font-medium">No printers yet</p>
            <p class="text-muted-foreground max-w-md text-sm">Without one, labels print with the browser's defaults. Add your label printer to set its dpi and offset.</p>
            @if (canManage()) {
              <button hlmBtn size="sm" type="button" (click)="edit(null)">Add a printer</button>
            }
          </div>
        </section>
      } @else {
        <div class="grid gap-4 sm:grid-cols-2 xl:grid-cols-3" data-testid="printer-list">
          @for (p of printers(); track p.id) {
            <section hlmCard [class.opacity-60]="!p.isActive" [attr.data-printer]="p.name">
              <div hlmCardContent class="flex flex-col gap-3">
                <div class="flex items-start justify-between gap-2">
                  <div class="flex min-w-0 flex-col">
                    <span class="truncate font-medium">{{ p.name }}</span>
                    <span class="text-muted-foreground text-xs">{{ kindLabel(p.kind) }} · {{ p.dpi }} dpi · {{ p.branchName ?? 'All branches' }}</span>
                    <span class="text-muted-foreground text-xs tabular-nums">Offset {{ p.offsetXMm }} mm across, {{ p.offsetYMm }} mm down</span>
                  </div>
                  <div class="flex shrink-0 gap-1">
                    @if (p.isDefault) {
                      <span hlmBadge>Default</span>
                    }
                    @if (!p.isActive) {
                      <span hlmBadge variant="secondary">Off</span>
                    }
                  </div>
                </div>
                <div class="flex flex-wrap gap-2">
                  <button hlmBtn variant="outline" size="sm" type="button" (click)="calibrate(p)">Calibration page</button>
                  @if (canManage()) {
                    <button hlmBtn variant="ghost" size="sm" type="button" (click)="edit(p)">Edit</button>
                    <button hlmBtn variant="ghost" size="sm" type="button" class="text-destructive" (click)="remove(p)">Delete</button>
                  }
                </div>
              </div>
            </section>
          }
        </div>
      }
    </div>

    <hlm-dialog [state]="form() ? 'open' : 'closed'" (stateChanged)="$event === 'closed' && form.set(null)">
      <hlm-dialog-content *hlmDialogPortal="let ctx" class="sm:max-w-lg">
        <hlm-dialog-header>
          <h3 hlmDialogTitle class="text-lg font-semibold pe-8">{{ editingId() ? 'Edit printer' : 'New printer' }}</h3>
          <p hlmDialogDescription>What paper it takes and how sharp it prints.</p>
        </hlm-dialog-header>
        @if (form(); as f) {
          <form class="flex flex-col gap-4" (submit)="$event.preventDefault(); save()" data-testid="printer-form" novalidate>
            <app-form-error-alert [message]="error()" title="Could not save the printer" />
            <div hlmField>
              <label hlmFieldLabel for="pp-name">Name</label>
              <input hlmInput id="pp-name" maxlength="60" autocomplete="off" placeholder="Counter Zebra" [value]="f.name" (input)="set('name', $any($event.target).value)" />
            </div>
            <div class="grid gap-3 sm:grid-cols-2">
              <div hlmField>
                <span hlmFieldLabel>Paper</span>
                <app-select selectId="pp-kind" [value]="f.kind" (valueChange)="setKind($any($event))">
                  @for (k of kinds; track k.value) {
                    <app-option [value]="k.value">{{ k.label }}</app-option>
                  }
                </app-select>
              </div>
              <div hlmField>
                <span hlmFieldLabel>Resolution</span>
                <app-select selectId="pp-dpi" [value]="f.dpi" [disabled]="f.kind === 'Sheet'" (valueChange)="set('dpi', $any($event))">
                  @for (d of dpis; track d) {
                    <app-option [value]="d">{{ d }} dpi</app-option>
                  }
                </app-select>
              </div>
              <div hlmField>
                <span hlmFieldLabel>Branch</span>
                <app-select selectId="pp-branch" [value]="f.branchId ?? ''" (valueChange)="set('branchId', $any($event) || null)">
                  <app-option value="">All branches</app-option>
                  @for (b of branches(); track b.id) {
                    <app-option [value]="b.id">{{ b.name }}</app-option>
                  }
                </app-select>
              </div>
              <div class="grid grid-cols-2 gap-2">
                <div hlmField>
                  <label hlmFieldLabel for="pp-x">Offset across</label>
                  <input hlmInput id="pp-x" type="number" step="0.1" min="-10" max="10" class="text-end tabular-nums" [value]="f.offsetXMm"
                    (input)="set('offsetXMm', +$any($event.target).value || 0)" />
                </div>
                <div hlmField>
                  <label hlmFieldLabel for="pp-y">Offset down</label>
                  <input hlmInput id="pp-y" type="number" step="0.1" min="-10" max="10" class="text-end tabular-nums" [value]="f.offsetYMm"
                    (input)="set('offsetYMm', +$any($event.target).value || 0)" />
                </div>
              </div>
            </div>
            <p class="text-muted-foreground -mt-2 text-xs">In mm. Positive moves the print right and down. An A4 printer is treated as 600 dpi.</p>
            <div hlmField>
              <label hlmFieldLabel for="pp-remarks">Remarks</label>
              <input hlmInput id="pp-remarks" maxlength="200" autocomplete="off" [value]="f.remarks ?? ''" (input)="set('remarks', $any($event.target).value || null)" />
            </div>
            <div class="flex flex-wrap gap-6">
              <div class="flex items-center gap-2">
                <hlm-switch aria-labelledby="pp-default" [checked]="f.isDefault" (checkedChange)="set('isDefault', $event)" />
                <label hlmFieldLabel id="pp-default">Default for its branch</label>
              </div>
              <div class="flex items-center gap-2">
                <hlm-switch aria-labelledby="pp-active" [checked]="f.isActive" (checkedChange)="set('isActive', $event)" />
                <label hlmFieldLabel id="pp-active">In use</label>
              </div>
            </div>
            <hlm-dialog-footer>
              <button hlmBtn variant="outline" type="button" (click)="form.set(null)">Cancel</button>
              <button hlmBtn type="submit" [disabled]="saving()" data-testid="printer-save">
                @if (saving()) {
                  <hlm-spinner />
                }
                Save printer
              </button>
            </hlm-dialog-footer>
          </form>
        }
      </hlm-dialog-content>
    </hlm-dialog>
  `,
})
export class PrinterProfiles implements OnInit {
  private readonly api = inject(LabelsApi);
  private readonly confirm = inject(ConfirmService);
  private readonly printing = inject(LabelPrintService);
  private readonly auth = inject(AuthStore);

  readonly canManage = input(false);

  protected readonly kinds = PRINTER_KINDS;
  protected readonly dpis = PRINTER_DPIS;
  protected readonly kindLabel = printerKindLabel;
  protected readonly loading = signal(true);
  protected readonly printers = signal<PrinterProfile[]>([]);
  protected readonly form = signal<SavePrinterProfile | null>(null);
  protected readonly editingId = signal<string | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly branches = computed(() => this.auth.me()?.branches ?? []);
  protected readonly updatedAt = liveRefresh([LiveTopics.barcodes], () => this.reload());

  ngOnInit(): void {
    void this.reload();
  }

  private async reload(): Promise<void> {
    try {
      this.printers.set(await firstValueFrom(this.api.printers()));
    } catch (error) {
      toastError(error);
    } finally {
      this.loading.set(false);
    }
  }

  protected edit(p: PrinterProfile | null): void {
    this.error.set(null);
    this.editingId.set(p?.id ?? null);
    this.form.set(p ? {
      name: p.name, branchId: p.branchId, kind: p.kind, dpi: p.dpi, offsetXMm: p.offsetXMm, offsetYMm: p.offsetYMm, isDefault: p.isDefault,
      isActive: p.isActive, remarks: p.remarks,
    } : { ...EMPTY });
  }

  protected set<K extends keyof SavePrinterProfile>(key: K, value: SavePrinterProfile[K]): void {
    this.form.update((f) => (f ? { ...f, [key]: key === 'dpi' ? Number(value) : value } : f));
  }

  protected setKind(kind: PrinterKind): void {
    this.form.update((f) => (f ? { ...f, kind, dpi: kind === 'Sheet' ? 600 : f.dpi === 600 ? 203 : f.dpi } : f));
  }

  protected async save(): Promise<void> {
    const f = this.form();
    if (!f) return;
    if (!f.name.trim()) {
      this.error.set('Give the printer a name.');
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    try {
      const id = this.editingId();
      const saved = await firstValueFrom(id ? this.api.updatePrinter(id, f) : this.api.createPrinter(f));
      toast.success(`${saved.name} saved`);
      this.form.set(null);
      await this.reload();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.saving.set(false);
    }
  }

  protected async remove(p: PrinterProfile): Promise<void> {
    const removed = await this.confirm.remove({
      what: `printer "${p.name}"`,
      description: 'Templates that print on it start with the branch\'s default printer instead. The print log keeps its prints.',
      request: () => this.api.removePrinter(p.id),
      success: `${p.name} deleted`,
    });
    if (removed) await this.reload();
  }

  protected async calibrate(p: PrinterProfile): Promise<void> {
    try {
      await this.printing.calibrate(p);
    } catch (error) {
      toast.error(error instanceof Error ? error.message : 'Could not print the calibration page.');
    }
  }
}
