import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCircleAlert, lucideFileSpreadsheet } from '@ng-icons/lucide';
import { ColDef } from 'ag-grid-community';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmAlertImports } from '@spartan-ng/helm/alert';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { BadgeCell, BadgeCellValue } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { ImportPreview, ImportRow, ImportRowStatus, ProductsApi } from '../../data-access/products.api';
import { formatQty } from '../../data-access/units.api';

const STATUS: Record<ImportRowStatus, BadgeCellValue> = {
  Ready: { text: 'Ready', variant: 'success' },
  Exists: { text: 'Already there', variant: 'neutral' },
  Error: { text: 'Fix', variant: 'danger' },
};

/**
 * /app/products/items/import (Products.Manage) — module 06 step 4: the first product list from Excel.
 * Choose the file: the server checks every row and saves nothing. Import creates every new product, or none while a row has a problem.
 */
@Component({
  selector: 'app-product-import-page',
  imports: [RouterLink, NgIcon, HlmAlertImports, HlmButtonImports, HlmCardImports, HlmSpinnerImports, DataGrid, FormErrorAlert, PageHeader, StatusBadge],
  providers: [provideIcons({ lucideCircleAlert, lucideFileSpreadsheet })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Import products" description="Add many products at once from an Excel workbook.">
      <a hlmBtn variant="outline" routerLink="/app/products/items">Back to products</a>
      <button hlmBtn variant="outline" type="button" [disabled]="downloading()" (click)="downloadTemplate()">Download template</button>
      <button hlmBtn type="button" data-testid="import-run" [disabled]="!canImport() || importing()" (click)="runImport()">
        @if (importing()) {
          <hlm-spinner />
        }
        {{ preview()?.ready ? 'Import ' + preview()!.ready + ' product' + (preview()!.ready === 1 ? '' : 's') : 'Import' }}
      </button>
    </app-page-header>

    <div class="flex flex-col gap-4">
      <app-form-error-alert [message]="error()" title="Could not import" />

      <section hlmCard>
        <div hlmCardHeader>
          <h3 hlmCardTitle>Excel file</h3>
          <p hlmCardDescription>
            Fill the template: one product a row on the Products sheet, more units and packings on the Units sheet.
            Rows whose SKU already exists are left alone, so the same file can be uploaded again.
          </p>
        </div>
        <div hlmCardContent class="flex flex-wrap items-center gap-3">
          <input #picker type="file" class="sr-only" data-testid="import-file" aria-label="Excel file"
            accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet" (change)="pick($event)" />
          <button hlmBtn variant="outline" type="button" (click)="picker.click()">
            <ng-icon name="lucideFileSpreadsheet" />Choose Excel file
          </button>
          <span class="text-muted-foreground text-sm">{{ file()?.name ?? 'No file chosen' }}</span>
          @if (checking()) {
            <span class="text-muted-foreground inline-flex items-center gap-2 text-sm"><hlm-spinner />Checking…</span>
          } @else if (file()) {
            <button hlmBtn variant="ghost" size="sm" type="button" (click)="check()">Check again</button>
          }
        </div>
      </section>

      @if (preview(); as p) {
        @if (p.fileErrors.length) {
          <div hlmAlert variant="destructive" aria-live="assertive">
            <ng-icon name="lucideCircleAlert" />
            <h4 hlmAlertTitle>The file needs fixing</h4>
            <div hlmAlertDescription>
              <ul class="list-disc ps-4">
                @for (e of p.fileErrors; track $index) {
                  <li>{{ e }}</li>
                }
              </ul>
            </div>
          </div>
        }

        @if (problemRows().length) {
          <div hlmAlert variant="destructive" data-testid="import-problems">
            <ng-icon name="lucideCircleAlert" />
            <h4 hlmAlertTitle>{{ p.invalid }} row{{ p.invalid === 1 ? '' : 's' }} to fix in the file, then choose it again</h4>
            <div hlmAlertDescription>
              <ul class="flex flex-col gap-1">
                @for (r of problemRows(); track r.row) {
                  <li><span class="font-medium">Row {{ r.row }}{{ r.sku ? ' · ' + r.sku : '' }}:</span> {{ r.errors.join(' · ') }}</li>
                }
              </ul>
              @if (p.invalid > problemRows().length) {
                <p class="mt-1">…and {{ p.invalid - problemRows().length }} more (see the table).</p>
              }
            </div>
          </div>
        }

        @if (p.total) {
          <div class="flex flex-wrap items-center gap-2" data-testid="import-summary">
            <app-status-badge variant="success" [text]="p.ready + ' ready'" />
            @if (p.existing) {
              <app-status-badge variant="neutral" [text]="p.existing + ' already there'" />
            }
            @if (p.invalid) {
              <app-status-badge variant="danger" [text]="p.invalid + ' to fix'" />
            }
            @if (p.newCategories.length) {
              <span class="text-muted-foreground text-sm">New categories: {{ p.newCategories.join(', ') }}</span>
            }
            @if (p.newFamilies.length) {
              <span class="text-muted-foreground text-sm">· New families: {{ p.newFamilies.join(', ') }}</span>
            }
            @if (p.invalid) {
              <div class="ms-auto flex gap-2">
                <button hlmBtn size="sm" type="button" [variant]="onlyProblems() ? 'outline' : 'default'" (click)="onlyProblems.set(false)">All rows</button>
                <button hlmBtn size="sm" type="button" [variant]="onlyProblems() ? 'default' : 'outline'" (click)="onlyProblems.set(true)">Rows to fix</button>
              </div>
            }
          </div>
          <app-data-grid [rows]="rows()" [columns]="columns" [rowId]="rowId" emptyTitle="No rows" />
        }
      }
    </div>
  `,
})
export class ProductImportPage {
  private readonly api = inject(ProductsApi);
  private readonly router = inject(Router);

  protected readonly file = signal<File | null>(null);
  protected readonly preview = signal<ImportPreview | null>(null);
  protected readonly checking = signal(false);
  protected readonly importing = signal(false);
  protected readonly downloading = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly onlyProblems = signal(false);

  protected readonly canImport = computed(() => {
    const p = this.preview();
    return !!p && !this.checking() && p.ready > 0 && p.invalid === 0 && p.fileErrors.length === 0;
  });
  protected readonly rows = computed(() => {
    const rows = this.preview()?.rows ?? [];
    return this.onlyProblems() ? rows.filter((r) => r.status === 'Error') : rows;
  });

  /** The first rows with problems, written out in the alert above the table. */
  protected readonly problemRows = computed(() => (this.preview()?.rows ?? []).filter((r) => r.status === 'Error').slice(0, 20));

  protected readonly rowId = ({ data }: { data: ImportRow }) => String(data.row);
  protected readonly columns: ColDef<ImportRow>[] = [
    { headerName: 'Row', field: 'row', minWidth: 64, maxWidth: 76, type: 'rightAligned', cellClass: 'ag-right-aligned-cell tabular-nums' },
    { headerName: 'Status', colId: 'status', minWidth: 120, maxWidth: 140, cellRenderer: BadgeCell, valueGetter: ({ data }) => (data ? STATUS[data.status] : null),
      comparator: (a: BadgeCellValue, b: BadgeCellValue) => a.text.localeCompare(b.text) },
    { headerName: 'SKU', field: 'sku', minWidth: 100, maxWidth: 150, cellClass: 'bidi-ltr font-medium' },
    { headerName: 'Name', field: 'name', minWidth: 160, flex: 1.4, tooltipField: 'name' },
    { headerName: 'Type', field: 'type', minWidth: 100, maxWidth: 130 },
    { headerName: 'Category', field: 'category', minWidth: 140, flex: 1, tooltipField: 'category' },
    { headerName: 'Family', field: 'family', minWidth: 110, flex: 0.8, tooltipField: 'family' },
    { headerName: 'Units', field: 'units', minWidth: 140, flex: 1, tooltipField: 'units', cellClass: 'bidi-ltr' },
    {
      headerName: 'Retail', field: 'retailPrice', type: 'rightAligned', minWidth: 100, maxWidth: 130, cellClass: 'ag-right-aligned-cell bidi-ltr tabular-nums',
      valueFormatter: ({ value, data }) => (value === null || value === undefined ? '' : `${formatQty(value)} / ${data?.baseUnit}`),
    },
    {
      // One line here; the alert above the table spells every problem out.
      headerName: 'Problems', colId: 'errors', minWidth: 200, flex: 1.4, sortable: false, cellClass: 'text-destructive', tooltipValueGetter: ({ value }) => value,
      valueGetter: ({ data }) => data?.errors.join(' · ') ?? '',
    },
  ];

  protected pick(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0] ?? null;
    input.value = '';   // choosing the same file again (after fixing it) fires change again
    if (!file) return;
    this.file.set(file);
    void this.check();
  }

  protected async check(): Promise<void> {
    const file = this.file();
    if (!file) return;
    this.checking.set(true);
    this.error.set(null);
    this.onlyProblems.set(false);
    try {
      const preview = await firstValueFrom(this.api.previewImport(file));
      this.preview.set(preview);
      if (preview.invalid) this.onlyProblems.set(true);
    } catch (error) {
      this.preview.set(null);
      this.error.set(problemMessage(error));
    } finally {
      this.checking.set(false);
    }
  }

  protected async runImport(): Promise<void> {
    const file = this.file();
    if (!file || !this.canImport()) return;
    this.importing.set(true);
    this.error.set(null);
    try {
      const r = await firstValueFrom(this.api.importProducts(file));
      const extra = [
        r.categoriesCreated ? `${r.categoriesCreated} categor${r.categoriesCreated === 1 ? 'y' : 'ies'}` : '',
        r.familiesCreated ? `${r.familiesCreated} famil${r.familiesCreated === 1 ? 'y' : 'ies'}` : '',
      ].filter(Boolean).join(' and ');
      toast.success(`${r.created} product${r.created === 1 ? '' : 's'} imported${extra ? `, with ${extra}` : ''}`);
      void this.router.navigate(['/app/products/items']);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.importing.set(false);
    }
  }

  protected async downloadTemplate(): Promise<void> {
    this.downloading.set(true);
    try {
      const blob = await firstValueFrom(this.api.importTemplate());
      const url = URL.createObjectURL(blob);
      Object.assign(document.createElement('a'), { href: url, download: 'products-import-template.xlsx' }).click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.downloading.set(false);
    }
  }
}
