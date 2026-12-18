import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { NgScrollbar } from 'ngx-scrollbar';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { Barcode } from '../../../../shared/components/barcode/barcode';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { SelectImports } from '../../../../shared/components/select/select';
import {
  BarcodeItem, BarcodesApi, BarcodeSettings, BarcodeSymbology, SOURCE_LABELS, SYMBOLOGIES, symbologyLabel,
} from '../../data-access/barcodes.api';
import { Product } from '../../data-access/products.api';
import { activeVariants } from '../../data-access/variants';

/**
 * Codes of a saved product (module 06b step 1): several per colour / size, its own (made by the company's number rule),
 * the supplier's, and one per pack so a scan of the carton adds the carton. The first code of each item and pack is the
 * one labels print; a code that is switched off no longer scans. Saved one by one, not with the product form.
 */
@Component({
  selector: 'app-product-barcodes',
  imports: [
    RouterLink, NgScrollbar, HlmScrollAreaImports, HlmBadgeImports, HlmButtonImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports, HlmSwitchImports,
    HlmTableImports, Barcode, FormErrorAlert, FormSection, SelectImports,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './product-barcodes.html',
})
export class ProductBarcodes {
  private readonly api = inject(BarcodesApi);
  private readonly permissions = inject(PermissionService);

  readonly product = input.required<Product>();

  protected readonly canManage = this.permissions.can(Permissions.Barcodes.Manage);
  protected readonly canSeeRules = this.permissions.can(Permissions.Barcodes.View);
  protected readonly symbologies = SYMBOLOGIES;
  protected readonly sourceLabels = SOURCE_LABELS;
  protected readonly symbologyLabel = symbologyLabel;

  protected readonly codes = signal<BarcodeItem[]>([]);
  protected readonly loading = signal(true);
  protected readonly settings = signal<BarcodeSettings | null>(null);
  protected readonly logo = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly busyId = signal<string | null>(null);

  // the add row
  protected readonly variantId = signal('');
  protected readonly unitId = signal('');
  protected readonly symbology = signal<BarcodeSymbology | ''>('');
  protected readonly code = signal('');
  protected readonly supplier = signal(false);

  protected readonly variants = computed(() => activeVariants(this.product()));
  private readonly defaultVariant = computed(() => this.product().variants.find((v) => v.isDefault) ?? null);
  /** Base unit first, then the active packs and other units. */
  protected readonly units = computed(() => this.product().units.filter((u) => u.isActive && !u.isBase));
  protected readonly qrLogo = computed(() => (this.settings()?.qrLogo ?? true ? this.logo() : null));
  protected readonly logoPercent = computed(() => this.settings()?.qrLogoPercent ?? 16);

  /** Codes grouped as the table shows them: by colour / size, then pack, primary first. */
  protected readonly rows = computed(() => {
    const order = new Map(this.product().variants.map((v, i) => [v.id, v.isDefault ? -1 : i]));
    return [...this.codes()].sort(
      (a, b) =>
        (order.get(a.variantId) ?? 0) - (order.get(b.variantId) ?? 0) ||
        (a.productUnitId ?? '').localeCompare(b.productUnitId ?? '') ||
        Number(b.isPrimary) - Number(a.isPrimary) ||
        a.createdAt.localeCompare(b.createdAt),
    );
  });

  protected readonly updatedAt = liveRefresh([LiveTopics.barcodes], () => this.load());

  constructor() {
    effect(() => {
      this.product().id;
      untracked(() => {
        this.variantId.set(this.variants()[0]?.id ?? '');
        this.unitId.set('');
        void this.load();
      });
    });
    void this.loadLook();
  }

  protected itemName(row: BarcodeItem): string {
    return row.variantName ?? '—';
  }

  protected packName(row: BarcodeItem): string {
    return row.productUnitId ? `${row.unitCode} (${row.qty} ${this.product().baseUnitCode})` : this.product().baseUnitCode;
  }

  protected async load(): Promise<void> {
    try {
      this.codes.set(await firstValueFrom(this.api.list(this.product().id)));
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.loading.set(false);
    }
  }

  /** The rule and the logo, for the previews; a member without Barcodes.View sees the defaults. */
  private async loadLook(): Promise<void> {
    const [settings, logo] = await Promise.allSettled([
      this.canSeeRules() ? firstValueFrom(this.api.settings()) : Promise.resolve(null),
      firstValueFrom(this.api.logo()),
    ]);
    if (settings.status === 'fulfilled') this.settings.set(settings.value);
    if (logo.status === 'fulfilled') this.logo.set(logo.value?.dataUrl ?? null);
  }

  protected async add(): Promise<void> {
    if (this.pending()) return;
    const variantId = this.variantId() || this.defaultVariant()?.id;
    if (!variantId) return;
    const code = this.code().trim();
    this.pending.set(true);
    this.error.set(null);
    try {
      const made = await firstValueFrom(
        this.api.add(this.product().id, {
          variantId,
          productUnitId: this.unitId() || null,
          code: code || null,
          symbology: this.symbology() || null,
          source: code ? (this.supplier() ? 'Supplier' : 'Manual') : 'Generated',
        }),
      );
      this.code.set('');
      this.supplier.set(false);
      toast.success(`Code ${made.code} added`);
      await this.load();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  /** A code for every colour / size that has none, by the number rule. */
  protected async generate(): Promise<void> {
    if (this.pending()) return;
    this.pending.set(true);
    this.error.set(null);
    try {
      const made = await firstValueFrom(this.api.generate(this.product().id));
      toast.success(made === 0 ? 'Every item already has a code' : `${made} ${made === 1 ? 'code' : 'codes'} made`);
      await this.load();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async change(row: BarcodeItem, isPrimary: boolean, isActive: boolean): Promise<void> {
    this.busyId.set(row.id);
    this.error.set(null);
    try {
      await firstValueFrom(this.api.update(row.id, isPrimary, isActive));
      await this.load();
    } catch (error) {
      this.error.set(problemMessage(error));
      await this.load();
    } finally {
      this.busyId.set(null);
    }
  }
}
