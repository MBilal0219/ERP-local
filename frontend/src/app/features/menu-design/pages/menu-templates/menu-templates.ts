import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { firstValueFrom } from 'rxjs';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { MenuDesignApi } from '../../data-access/menu-design.api';
import { MenuTemplateItem } from '../../data-access/menu-design.models';
import { toastError } from '../../../../core/http/error-toast.interceptor';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
/**
 * EAS Platform → Sidebar templates (ERP module 02b step 5): ready-made sidebars to copy into a company. Opening one shows
 * the same designer the companies use, with every page. Companies keep their copy, so editing a template never changes them.
 */
@Component({
  selector: 'app-menu-templates-page',
  imports: [ShortcutKey, HlmButtonImports, HlmInputImports, HlmSpinnerImports, DataGrid, PageHeader],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './menu-templates.html',
})
export class MenuTemplatesPage implements OnInit {
  private readonly api = inject(MenuDesignApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  protected readonly templates = new ResourceState<MenuTemplateItem[]>();
  protected readonly name = signal('');
  protected readonly creating = signal(false);
  protected readonly rowId = ({ data }: { data: MenuTemplateItem }) => data.id;
  protected readonly gridContext = { actionsFor: (t: MenuTemplateItem) => this.actionsFor(t) };
  protected readonly columns: ColDef<MenuTemplateItem>[] = [
    { headerName: 'Template', field: 'name', minWidth: 220 },
    { headerName: 'Used by', colId: 'usedBy', maxWidth: 160, type: 'numericColumn', valueGetter: ({ data }) => (data ? `${data.usedBy} compan${data.usedBy === 1 ? 'y' : 'ies'}` : '') },
    { headerName: 'Last edited', colId: 'updatedAt', maxWidth: 200, valueGetter: ({ data }) => formatAppDate(data?.updatedAt, true) },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, cellRenderer: ActionsCell },
  ];

  ngOnInit(): void {
    void this.reload();
  }

  protected reload(): Promise<void> {
    return this.templates.load(this.api.templates());
  }

  protected open(t: MenuTemplateItem): void {
    void this.router.navigate(['/platform/sidebar-templates', t.id]);
  }

  protected async create(copyOf: MenuTemplateItem | null = null): Promise<void> {
    const name = copyOf ? `${copyOf.name} copy` : this.name().trim();
    if (!name) return;
    this.creating.set(true);
    try {
      const created = await firstValueFrom(this.api.createTemplate(name, copyOf?.id ?? null));
      this.name.set('');
      toast.success(`Template "${created.name}" created`);
      if (copyOf) void this.reload();
      else this.open(created);
    } catch (error) {
      toastError(error);
    } finally {
      this.creating.set(false);
    }
  }

  private actionsFor(t: MenuTemplateItem): RowAction[] {
    const actions: RowAction[] = [
      { label: 'Open', run: () => this.open(t) },
      { label: 'Duplicate', run: () => void this.create(t) },
    ];
    if (t.usedBy === 0) actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(t) });
    return actions;
  }

  private async remove(t: MenuTemplateItem): Promise<void> {
    // Optimistic: the row leaves at once; a refused delete puts it back (no list re-read).
    await this.confirm.remove({
      what: `template "${t.name}"`,
      description: 'No company uses it, so no sidebar changes.',
      request: () => this.templates.optimistic((rows) => rows.filter((r) => r.id !== t.id), this.api.deleteTemplate(t.id)),
      success: `Template "${t.name}" deleted`,
    });
  }
}
