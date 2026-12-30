import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { NgScrollbar } from 'ngx-scrollbar';
import { ChangeDetectionStrategy, Component, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmDialogImports } from '@spartan-ng/helm/dialog';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LabelThumb } from '../../components/label-view/label-view';
import { LabelData, LabelsApi, LabelStarter, LabelTemplate, targetLabel } from '../../data-access/labels.api';

/**
 * Barcode settings → Templates (module 06b step 2): the company's label designs with a preview of a real item, and
 * "New template" from a built-in starter or blank. Editing opens the designer.
 */
@Component({
  selector: 'app-label-templates',
  imports: [HlmScrollAreaImports, NgScrollbar, RouterLink, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmDialogImports, HlmSpinnerImports, FormErrorAlert, LabelThumb],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-col gap-4">
      <div class="flex flex-wrap items-center justify-between gap-2">
        <p class="text-muted-foreground text-sm">
          One design per kind of label. The <span class="font-medium">default</span> of each kind is the one printing starts with.
        </p>
        @if (canManage()) {
          <button hlmBtn size="sm" type="button" (click)="picking.set(true)" data-testid="template-new">New template</button>
        }
      </div>

      <app-form-error-alert [message]="error()" title="Could not change the templates" />

      @if (loading()) {
        <div class="flex justify-center py-10"><hlm-spinner /></div>
      } @else if (templates().length === 0) {
        <section hlmCard>
          <div hlmCardContent class="flex flex-col items-center gap-3 py-8 text-center">
            <p class="font-medium">No label templates yet</p>
            <p class="text-muted-foreground max-w-md text-sm">Start from a ready design (item label, pack label, carton, rack…) and change it to suit your printer.</p>
            @if (canManage()) {
              <button hlmBtn size="sm" type="button" (click)="picking.set(true)">Choose a starter design</button>
            }
          </div>
        </section>
      } @else {
        <div class="grid gap-4 sm:grid-cols-2 xl:grid-cols-3" data-testid="template-list">
          @for (t of templates(); track t.id) {
            <section hlmCard [class.opacity-60]="!t.isActive" [attr.data-template]="t.name">
              <div hlmCardContent class="flex flex-col gap-3">
                <a class="bg-muted/50 flex h-36 items-center justify-center rounded-md" [routerLink]="['templates', t.id]" [attr.aria-label]="'Edit ' + t.name">
                  <app-label-thumb [widthMm]="t.widthMm" [heightMm]="t.heightMm" [design]="t.design" [data]="data()" [logo]="logo()"
                    [logoPercent]="logoPercent()" [boxWidth]="240" [boxHeight]="120" />
                </a>
                <div class="flex items-start justify-between gap-2">
                  <div class="flex min-w-0 flex-col">
                    <span class="truncate font-medium">{{ t.name }}</span>
                    <span class="text-muted-foreground text-xs">{{ t.widthMm }} × {{ t.heightMm }} mm · {{ targetLabel(t.targetType) }}
                      · {{ t.design.sheet.layout === 'Sheet' ? 'A4 sheet ' + t.design.sheet.columns + ' × ' + t.design.sheet.rows : 'Roll' }}</span>
                  </div>
                  <div class="flex shrink-0 gap-1">
                    @if (t.isDefault) {
                      <span hlmBadge>Default</span>
                    }
                    @if (!t.isActive) {
                      <span hlmBadge variant="secondary">Off</span>
                    }
                    @if (t.printed) {
                      <span hlmBadge variant="outline">Printed</span>
                    }
                  </div>
                </div>
                <div class="flex flex-wrap gap-2">
                  <a hlmBtn variant="outline" size="sm" [routerLink]="['templates', t.id]">{{ canManage() ? 'Edit' : 'View' }}</a>
                  @if (canManage()) {
                    <button hlmBtn variant="ghost" size="sm" type="button" [disabled]="busy() === t.id" (click)="duplicate(t)">Duplicate</button>
                    @if (!t.isActive) {
                      <button hlmBtn variant="ghost" size="sm" type="button" [disabled]="busy() === t.id" (click)="setActive(t, true)" data-testid="template-on">Switch on</button>
                    } @else if (t.printed) {
                      <button hlmBtn variant="ghost" size="sm" type="button" [disabled]="busy() === t.id" (click)="switchOff(t)">Switch off</button>
                    }
                    @if (!t.printed) {
                      <button hlmBtn variant="ghost" size="sm" type="button" class="text-destructive" [disabled]="busy() === t.id" (click)="remove(t)">Delete</button>
                    }
                  }
                </div>
              </div>
            </section>
          }
        </div>
      }
    </div>

    <hlm-dialog [state]="picking() ? 'open' : 'closed'" (stateChanged)="$event === 'closed' && picking.set(false)">
      <hlm-dialog-content *hlmDialogPortal="let ctx" class="sm:max-w-4xl">
        <hlm-dialog-header>
          <h3 hlmDialogTitle class="text-lg font-semibold pe-6">New label template</h3>
          <p hlmDialogDescription>Pick a ready design to start from; you can change everything on it.</p>
        </hlm-dialog-header>
        <ng-scrollbar hlm orientation="auto" class="min-w-0 max-h-[65vh]"><div class="grid gap-3 sm:grid-cols-2 lg:grid-cols-3" data-testid="starter-list">
          @for (s of starters(); track s.key) {
            <button type="button" class="hover:border-primary focus-visible:ring-ring flex flex-col gap-2 rounded-lg border p-3 text-start outline-none focus-visible:ring-2"
              (click)="start(s.key)" [attr.data-starter]="s.key">
              <div class="bg-muted/50 flex h-28 items-center justify-center rounded-md">
                <app-label-thumb [widthMm]="s.widthMm" [heightMm]="s.heightMm" [design]="s.design" [data]="data()" [logo]="logo()"
                  [logoPercent]="logoPercent()" [boxWidth]="200" [boxHeight]="100" />
              </div>
              <span class="font-medium">{{ s.name }}</span>
              <span class="text-muted-foreground text-xs">{{ s.widthMm }} × {{ s.heightMm }} mm · {{ s.description }}</span>
            </button>
          }
          <button type="button" class="hover:border-primary focus-visible:ring-ring flex flex-col items-center justify-center gap-2 rounded-lg border border-dashed p-3 outline-none focus-visible:ring-2"
            (click)="start('blank')" data-starter="blank">
            <span class="font-medium">Blank label</span>
            <span class="text-muted-foreground text-xs">50 × 25 mm, nothing on it</span>
          </button>
        </div></ng-scrollbar>
      </hlm-dialog-content>
    </hlm-dialog>
  `,
})
export class LabelTemplates {
  private readonly api = inject(LabelsApi);
  private readonly confirm = inject(ConfirmService);
  private readonly router = inject(Router);

  readonly canManage = input(false);
  readonly logo = input<string | null>(null);
  readonly logoPercent = input(16);

  protected readonly targetLabel = targetLabel;
  protected readonly templates = signal<LabelTemplate[]>([]);
  protected readonly starters = signal<LabelStarter[]>([]);
  protected readonly data = signal<LabelData | null>(null);
  protected readonly loading = signal(true);
  protected readonly picking = signal(false);
  protected readonly busy = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);

  protected readonly updatedAt = liveRefresh([LiveTopics.barcodes], () => this.load());

  constructor() {
    void this.load();
    void firstValueFrom(this.api.starters()).then((s) => this.starters.set(s), () => undefined);
    void firstValueFrom(this.api.data()).then((d) => this.data.set(d), () => undefined);
  }

  private async load(): Promise<void> {
    try {
      this.templates.set(await firstValueFrom(this.api.templates()));
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  protected start(key: string): void {
    this.picking.set(false);
    void this.router.navigate(['/app/products/barcodes/templates/new'], { queryParams: { starter: key } });
  }

  protected async duplicate(t: LabelTemplate): Promise<void> {
    this.busy.set(t.id);
    this.error.set(null);
    try {
      const copy = await firstValueFrom(this.api.duplicate(t.id));
      toast.success(`${copy.name} made`);
      await this.load();
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(null);
    }
  }

  /** A printed template stays for its print history; switching it off takes it out of the print screen. */
  protected async switchOff(t: LabelTemplate): Promise<void> {
    const ok = await this.confirm.ask({
      title: `Switch off "${t.name}"?`,
      description: 'It has been printed, so it is kept for the print history. Switched off, it is no longer offered when printing.',
      confirmLabel: 'Switch off',
    });
    if (ok) await this.setActive(t, false);
  }

  /** Off → on again (back in the print screen), or on → off. A template switched on is not made the default. */
  protected async setActive(t: LabelTemplate, isActive: boolean): Promise<void> {
    this.busy.set(t.id);
    try {
      await firstValueFrom(this.api.update(t.id, {
        name: t.name, targetType: t.targetType, widthMm: t.widthMm, heightMm: t.heightMm, design: t.design, isDefault: isActive && t.isDefault, isActive,
        starterKey: t.starterKey, printerProfileId: t.printerProfileId,
      }));
      toast.success(`${t.name} switched ${isActive ? 'on' : 'off'}`);
      await this.load();
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.busy.set(null);
    }
  }

  protected async remove(t: LabelTemplate): Promise<void> {
    const deleted = await this.confirm.remove({ what: `template "${t.name}"`, request: () => this.api.remove(t.id), success: `${t.name} deleted` });
    if (deleted) await this.load();
  }

}
