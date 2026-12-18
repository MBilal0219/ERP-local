import { ChangeDetectionStrategy, Component, computed, DestroyRef, effect, inject, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { Barcode } from '../../../../shared/components/barcode/barcode';
import { MAX_LOGO_PERCENT, scanCheck, ScanResult } from '../../../../shared/components/barcode/barcode-render';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { LabelTemplates } from './label-templates';
import { PrinterProfiles } from './printer-profiles';
import { BarcodesApi, BarcodeSettings, BarcodeSymbology, SYMBOLOGIES } from '../../data-access/barcodes.api';

/** The number rule's tokens, as buttons that add them to the pattern. */
export const PATTERN_TOKENS: { token: string; hint: string }[] = [
  { token: '{PREFIX}', hint: 'The prefix below' },
  { token: '{SKU}', hint: "The item's SKU (with its colour / size)" },
  { token: '{CATEGORY}', hint: 'First word of the category' },
  { token: '{FAMILY}', hint: 'First word of the family' },
  { token: '{UNIT}', hint: "The pack's unit, for pack codes" },
  { token: '{YEAR}', hint: 'Year it was made' },
  { token: '{SEQ:5}', hint: 'Running number, 5 digits' },
];

const SCAN_TEXT: Record<ScanResult, string> = {
  ok: 'Scans correctly',
  wrong: 'Scans as a different code',
  unreadable: 'Does not scan: make the logo smaller',
  unavailable: 'This browser cannot test scans',
};

/** What the sample shows for a pattern before the server has answered. */
const QR_SAMPLE = 'https://eas.local/i/TAP-1';

/**
 * Products → Barcode settings (module 06b step 1): how codes are made (type and number rule), whether QR codes carry the
 * company logo, and the logo itself. A live sample shows the next code; the QR preview can be scan-tested in the browser.
 */
@Component({
  selector: 'app-barcode-settings-page',
  imports: [
    HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports, HlmSwitchImports, HlmTabsImports,
    Barcode, FormErrorAlert, FormSection, LabelTemplates, PrinterProfiles, LivePulse, PageHeader, SelectImports,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './barcode-settings.html',
})
export class BarcodeSettingsPage {
  private readonly api = inject(BarcodesApi);
  private readonly confirm = inject(ConfirmService);
  private readonly permissions = inject(PermissionService);

  protected readonly canManage = this.permissions.can(Permissions.Barcodes.Manage);
  protected readonly canLogo = this.permissions.can(Permissions.Settings.Manage);
  protected readonly symbologies = SYMBOLOGIES;
  protected readonly tokens = PATTERN_TOKENS;
  protected readonly maxLogo = MAX_LOGO_PERCENT;
  protected readonly qrSample = QR_SAMPLE;

  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  protected readonly tab = signal<SettingsTab>(tabOf(this.route.snapshot.queryParamMap.get('tab')));
  /** Templates and printers use the whole width (no sample card). */
  protected readonly wide = computed(() => this.tab() === 'templates' || this.tab() === 'printers');
  protected readonly saved = signal<BarcodeSettings | null>(null);
  protected readonly draft = signal<BarcodeSettings | null>(null);
  protected readonly sample = signal<{ code: string | null; error: string | null }>({ code: null, error: null });
  protected readonly logo = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly logoBusy = signal(false);
  protected readonly generating = signal(false);
  protected readonly scan = signal<ScanResult | 'checking' | null>(null);

  protected readonly dirty = computed(() => {
    const a = this.saved();
    const b = this.draft();
    return !!a && !!b && JSON.stringify(strip(a)) !== JSON.stringify(strip(b));
  });
  protected readonly isEan = computed(() => this.draft()?.itemSymbology === 'Ean13');
  protected readonly qrLogo = computed(() => (this.draft()?.qrLogo ? this.logo() : null));
  protected readonly scanText = computed(() => {
    const s = this.scan();
    return s && s !== 'checking' ? SCAN_TEXT[s] : null;
  });

  protected readonly updatedAt = liveRefresh([LiveTopics.barcodes], () => this.load(!this.dirty()));

  constructor() {
    void this.load(true);
    // the live sample: the next code these rules would make, asked a moment after the last keystroke
    let timer: ReturnType<typeof setTimeout> | undefined;
    inject(DestroyRef).onDestroy(() => clearTimeout(timer));
    effect(() => {
      const d = this.draft();
      if (!d) return;
      clearTimeout(timer);
      timer = setTimeout(() => untracked(() => void this.preview(d)), 300);
    });
    // a new logo or size needs a new scan check
    effect(() => {
      this.qrLogo();
      this.draft()?.qrLogoPercent;
      untracked(() => this.scan.set(null));
    });
  }

  protected go(tab: SettingsTab): void {
    this.tab.set(tab);
    void this.router.navigate([], { queryParams: { tab: tab === 'general' ? null : tab }, replaceUrl: true });
  }

  protected set<K extends keyof BarcodeSettings>(key: K, value: BarcodeSettings[K]): void {
    this.draft.update((d) => (d ? { ...d, [key]: value } : d));
  }

  protected setNumber(key: 'nextSeq' | 'qrLogoPercent', event: Event): void {
    const value = Number((event.target as HTMLInputElement).value);
    if (Number.isFinite(value)) this.set(key, value);
  }

  protected setText(key: 'itemPattern' | 'prefix' | 'gs1Prefix', event: Event): void {
    const value = (event.target as HTMLInputElement).value;
    this.set(key, key === 'itemPattern' ? value : value.trim() || null);
  }

  protected addToken(token: string): void {
    const pattern = this.draft()?.itemPattern ?? '';
    this.set('itemPattern', pattern ? `${pattern}-${token}` : token);
  }

  protected undo(): void {
    this.draft.set(this.saved());
  }

  private async load(replaceDraft: boolean): Promise<void> {
    try {
      const [settings, logo] = await Promise.all([firstValueFrom(this.api.settings()), firstValueFrom(this.api.logo())]);
      this.saved.set(settings);
      if (replaceDraft || !this.draft()) this.draft.set(settings);
      this.logo.set(logo?.dataUrl ?? null);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async preview(d: BarcodeSettings): Promise<void> {
    try {
      const p = await firstValueFrom(this.api.preview(d));
      if (this.draft() === d) this.sample.set({ code: p.sample ?? null, error: p.sampleError ?? null });
    } catch (error) {
      if (this.draft() === d) this.sample.set({ code: null, error: problemMessage(error) });
    }
  }

  protected async save(): Promise<void> {
    const d = this.draft();
    if (!d || this.pending()) return;
    this.pending.set(true);
    this.error.set(null);
    try {
      const saved = await firstValueFrom(this.api.saveSettings(d));
      this.saved.set(saved);
      this.draft.set(saved);
      toast.success('Barcode settings saved');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async uploadLogo(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.logoBusy.set(true);
    this.error.set(null);
    try {
      this.logo.set((await firstValueFrom(this.api.uploadLogo(file))).dataUrl);
      toast.success('Logo saved');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.logoBusy.set(false);
    }
  }

  protected async removeLogo(): Promise<void> {
    const sure = await this.confirm.ask({
      title: 'Remove the company logo?',
      description: 'QR codes and prints will no longer show it. You can upload it again any time.',
      confirmLabel: 'Remove',
      destructive: true,
    });
    if (!sure) return;
    this.logoBusy.set(true);
    try {
      await firstValueFrom(this.api.removeLogo());
      this.logo.set(null);
      toast.success('Logo removed');
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.logoBusy.set(false);
    }
  }

  /** Draws the sample QR with the logo as shown and reads it back. */
  protected async checkScan(): Promise<void> {
    this.scan.set('checking');
    try {
      this.scan.set(await scanCheck(QR_SAMPLE, 'QrCode', this.qrLogo(), this.draft()?.qrLogoPercent ?? 16));
    } catch {
      this.scan.set('unavailable');
    }
  }

  protected async generateAll(): Promise<void> {
    if (this.dirty()) {
      toast.error('Save the settings first');
      return;
    }
    const sure = await this.confirm.ask({
      title: 'Make codes for every item?',
      description: 'Every product, colour and size without a code gets one by the number rule. Codes it already has stay as they are.',
      confirmLabel: 'Make codes',
    });
    if (!sure) return;
    this.generating.set(true);
    this.error.set(null);
    try {
      const made = await firstValueFrom(this.api.generate());
      toast.success(made === 0 ? 'Every item already has a code' : `${made} ${made === 1 ? 'code' : 'codes'} made`);
      await this.load(true);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.generating.set(false);
    }
  }

  protected symbologyChanged(value: BarcodeSymbology): void {
    this.set('itemSymbology', value);
  }
}

type SettingsTab = 'general' | 'rules' | 'templates' | 'printers';

function tabOf(value: string | null): SettingsTab {
  return value === 'rules' || value === 'templates' || value === 'printers' ? value : 'general';
}

/** The fields a user edits (the sample is the server's). */
function strip(s: BarcodeSettings): BarcodeSettings {
  const { sample: _sample, sampleError: _error, ...rest } = s;
  return rest;
}
