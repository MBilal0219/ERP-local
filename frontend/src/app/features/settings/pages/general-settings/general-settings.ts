import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { HlmToggleGroupImports } from '@spartan-ng/helm/toggle-group';
import { GeneralSettingsApi } from '../../../../core/company/general-settings.api';
import { problemMessage } from '../../../../core/http/problem';
import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { applyDateSettings, DateSettings, formatAppDate } from '../../../../shared/pipes/app-date.pipe';

/** Same list the API accepts (GeneralSettingsService.DateFormats). */
const DATE_FORMATS = ['dd-MMM-yyyy', 'dd MMM yyyy', 'dd/MM/yyyy', 'MM/dd/yyyy', 'yyyy-MM-dd', 'dd.MM.yyyy'];

/** Every IANA zone the browser knows, with its offset now: "Asia/Karachi (GMT+5)". */
function timeZones(): { id: string; label: string }[] {
  const now = new Date();
  return Intl.supportedValuesOf('timeZone').map((id) => {
    const offset = new Intl.DateTimeFormat('en-GB', { timeZone: id, timeZoneName: 'shortOffset' })
      .formatToParts(now).find((p) => p.type === 'timeZoneName')?.value;
    return { id, label: `${id.replaceAll('_', ' ')} (${offset})` };
  });
}

/**
 * /app/settings/general — company-wide settings, one tab per area. General: how dates and times show on every screen.
 * The business day (today, posting dates, prints) stays Pakistan time; the time zone here only changes the times shown.
 */
@Component({
  selector: 'app-general-settings-page',
  imports: [
    ShortcutKey, HlmButtonImports, HlmFieldImports, HlmSkeletonImports, HlmSpinnerImports, HlmTabsImports, HlmToggleGroupImports,
    FormErrorAlert, FormSection, PageHeader, SelectImports,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="General settings" description="Company-wide settings for every screen.">
      <button appShortcut="mod+s" hlmBtn type="button" [disabled]="saving() || !value()" (click)="save()" data-testid="general-save">
        @if (saving()) {
          <hlm-spinner />
        }
        Save
      </button>
    </app-page-header>

    <div hlmTabs tab="general" class="gap-4">
      <div hlmTabsList aria-label="Settings area">
        <button hlmTabsTrigger="general">General</button>
      </div>

      <div hlmTabsContent="general" class="flex flex-col gap-4">
        <app-form-error-alert [message]="error()" title="Could not save the settings" />
        @if (value(); as v) {
          <app-form-section title="Date & time" description="How dates and times show on screens, lists and exports." [cols]="2">
            <div hlmField>
              <label hlmFieldLabel for="gs-format">Date format</label>
              <app-select selectId="gs-format" [value]="v.dateFormat" (valueChange)="set('dateFormat', $event)">
                @for (f of formats; track f) {
                  <app-option [value]="f">{{ example(f) }} · {{ f }}</app-option>
                }
              </app-select>
            </div>
            <div hlmField>
              <label hlmFieldLabel for="gs-zone">Time zone</label>
              <app-select selectId="gs-zone" [value]="v.timeZone" (valueChange)="set('timeZone', $event)">
                @for (z of zones; track z.id) {
                  <app-option [value]="z.id">{{ z.label }}</app-option>
                }
              </app-select>
              <p hlmFieldDescription>Changes the times shown. Today's date and posting dates stay Pakistan time.</p>
            </div>
            <div hlmField>
              <span hlmFieldLabel id="gs-clock">Time format</span>
              <hlm-toggle-group type="single" variant="outline" aria-labelledby="gs-clock" [value]="v.use12Hour ? '12' : '24'"
                (valueChange)="setClock($event)" data-testid="gs-clock">
                <button hlmToggleGroupItem type="button" value="24">24-hour · 14:05</button>
                <button hlmToggleGroupItem type="button" value="12">12-hour · 02:05 PM</button>
              </hlm-toggle-group>
            </div>
            <div hlmField>
              <span hlmFieldLabel>Preview</span>
              <p class="bg-muted flex h-9 items-center rounded-md px-3 text-sm font-medium tabular-nums bidi-ltr" data-testid="gs-preview">{{ preview() }}</p>
            </div>
          </app-form-section>
        } @else {
          <hlm-skeleton class="h-64 w-full" />
        }
      </div>
    </div>
  `,
})
export class GeneralSettingsPage {
  private readonly api = inject(GeneralSettingsApi);

  protected readonly formats = DATE_FORMATS;
  protected readonly zones = timeZones();
  protected readonly value = signal<DateSettings | null>(null);
  protected readonly saving = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly preview = computed(() => {
    const v = this.value();
    return v ? formatAppDate(new Date(), true, v) : '';
  });

  constructor() {
    void this.load();
  }

  protected example(format: string): string {
    return formatAppDate('2026-12-31', false, { ...this.value()!, dateFormat: format });
  }

  protected set(key: 'dateFormat' | 'timeZone', picked: unknown): void {
    if (typeof picked === 'string' && picked) this.value.update((v) => (v ? { ...v, [key]: picked } : v));
  }

  protected setClock(picked: unknown): void {
    if (picked === '12' || picked === '24') this.value.update((v) => (v ? { ...v, use12Hour: picked === '12' } : v));
  }

  protected async save(): Promise<void> {
    const body = this.value();
    if (!body || this.saving()) return;
    this.saving.set(true);
    this.error.set(null);
    try {
      applyDateSettings(await firstValueFrom(this.api.save(body)));
      toast.success('General settings saved', { description: 'Reloading so every screen uses them…' });
      // Dates are formatted once per render (pure pipe, grid cells): a reload shows the new format everywhere.
      setTimeout(() => location.reload(), 900);
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error('Could not save the settings', { description: problemMessage(error) });
      this.saving.set(false);
    }
  }

  private async load(): Promise<void> {
    try {
      this.value.set(await firstValueFrom(this.api.get()));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
