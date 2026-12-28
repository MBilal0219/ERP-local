import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCopy, lucideEllipsis, lucidePencil, lucidePlus, lucideStar, lucideTrash2 } from '@ng-icons/lucide';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { HlmTabsImports } from '@spartan-ng/helm/tabs';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { PaperSize } from '../../../../core/print/print.service';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { LivePulse } from '../../../../shared/components/live-pulse/live-pulse';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { SelectImports } from '../../../../shared/components/select/select';
import { LetterheadEditor } from '../letterhead/letterhead-editor';
import { ListPaperPicker } from '../list-paper-picker';
import { ReportPicker } from '../report-picker';
import { ReportListItem, ReportsApi } from '../reports.api';
import { PAPERS, paperLabel } from '../reports.model';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
type Tab = 'reports' | 'letterhead';

/**
 * Administration → Reports & print (module 01d): every report (the default ones — sale invoice, voucher, party ledger —
 * and the company's own), searchable and filtered by module, paper and kind; which report each document prints with;
 * and the company letterhead. New report opens the designer straight away.
 */
@Component({
  selector: 'app-reports-library-page',
  imports: [ShortcutKey, 
    DatePipe, NgIcon, RouterLink, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmDropdownMenuImports, HlmInputImports, HlmSkeletonImports,
    HlmTableImports, HlmTabsImports, EmptyState, FormErrorAlert, LivePulse, PageHeader, SelectImports, LetterheadEditor, ListPaperPicker, ReportPicker,
  ],
  providers: [provideIcons({ lucideCopy, lucideEllipsis, lucidePencil, lucidePlus, lucideStar, lucideTrash2 })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './reports-library.html',
})
export class ReportsLibraryPage {
  private readonly api = inject(ReportsApi);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly confirm = inject(ConfirmService);

  protected readonly papers = PAPERS;
  protected readonly paperLabel = paperLabel;
  protected readonly tab = signal<Tab>(this.route.snapshot.queryParamMap.get('tab') === 'letterhead' ? 'letterhead' : 'reports');

  protected readonly reports = signal<ReportListItem[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly search = signal('');
  protected readonly module = signal('');
  protected readonly paper = signal<PaperSize | ''>('');
  protected readonly kind = signal<'' | 'default' | 'custom'>('');

  protected readonly modules = computed(() => [...new Set((this.reports() ?? []).map((r) => r.moduleLabel))].sort());

  protected readonly shown = computed(() => {
    const q = this.search().trim().toLowerCase();
    return (this.reports() ?? []).filter((r) =>
      (!q || r.name.toLowerCase().includes(q) || r.sourceLabel.toLowerCase().includes(q)) &&
      (!this.module() || r.moduleLabel === this.module()) &&
      (!this.paper() || r.templates.some((t) => t.paper === this.paper() && t.active)) &&
      (!this.kind() || (this.kind() === 'default') === r.isSystem));
  });

  protected readonly filtered = computed(() => !!(this.search().trim() || this.module() || this.paper() || this.kind()));

  protected readonly updatedAt = liveRefresh([LiveTopics.print], () => this.load());

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    try {
      this.reports.set(await firstValueFrom(this.api.reports()));
      this.error.set(null);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  protected go(tab: unknown): void {
    if (tab !== 'reports' && tab !== 'letterhead') return;
    this.tab.set(tab);
    void this.router.navigate([], { queryParams: { tab: tab === 'reports' ? null : tab }, replaceUrl: true });
  }

  protected pick(which: 'module' | 'paper' | 'kind', value: unknown): void {
    const v = typeof value === 'string' ? value : '';
    if (which === 'module') this.module.set(v);
    else if (which === 'paper') this.paper.set(v as PaperSize | '');
    else this.kind.set(v as '' | 'default' | 'custom');
  }

  protected clearFilters(): void {
    this.search.set('');
    this.module.set('');
    this.paper.set('');
    this.kind.set('');
  }

  protected open(r: ReportListItem): void {
    void this.router.navigate(['/app/settings/print/reports', r.id]);
  }

  /** A copy beside the original, named "… copy" (a number added when that is taken). */
  protected async duplicate(r: ReportListItem): Promise<void> {
    const taken = new Set((this.reports() ?? []).map((x) => x.name.toLowerCase()));
    let name = `${r.name} copy`.slice(0, 60);
    for (let i = 2; taken.has(name.toLowerCase()); i++) name = `${r.name} copy ${i}`.slice(0, 60);
    try {
      const full = await firstValueFrom(this.api.report(r.id));
      const created = await firstValueFrom(this.api.create(name, full.design));
      await this.load();
      toast.success(`Report "${created.name}" created`, { description: `A copy of "${r.name}".` });
    } catch (error) {
      toastError(error);
    }
  }

  protected async remove(r: ReportListItem): Promise<void> {
    if (r.isSystem) {
      toast.error(`"${r.name}" is a default report`, { description: 'It cannot be deleted. Switch its templates off, or make your own copy.' });
      return;
    }
    if (r.usedBy.length) {
      toast.error(`"${r.name}" is in use`, { description: `${r.usedBy.join(' and ')} print with it. Choose another report there first.` });
      return;
    }
    const ok = await this.confirm.ask({
      title: `Delete the report "${r.name}"?`, description: 'Its templates are removed. No document prints with it.', confirmLabel: 'Delete', destructive: true,
    });
    if (!ok) return;
    try {
      await firstValueFrom(this.api.delete(r.id));
      this.reports.update((all) => (all ?? []).filter((x) => x.id !== r.id));
      toast.success(`Report "${r.name}" deleted`);
    } catch (error) {
      toastError(error);
    }
  }
}
