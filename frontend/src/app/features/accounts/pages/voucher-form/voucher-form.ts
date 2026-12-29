import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCheck, lucideEllipsis, lucidePlus } from '@ng-icons/lucide';
import { HlmDropdownMenuImports } from '@spartan-ng/helm/dropdown-menu';
import { HlmScrollAreaImports } from '@spartan-ng/helm/scroll-area';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { NgScrollbar } from 'ngx-scrollbar';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { BranchStore } from '../../../../core/company/branch.store';
import { problemMessage } from '../../../../core/http/problem';
import { liveRefresh } from '../../../../core/live/live-refresh';
import { LiveTopics } from '../../../../core/live/live.models';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { MoneyPipe } from '../../../../shared/pipes/money.pipe';
import { AccountSelect } from '../../components/account-select/account-select';
import { SeriesApi } from '../../../company/series/data-access/series.api';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountOption } from '../../data-access/accounts.models';
import { today, VOUCHER_KINDS } from '../../util/accounts.util';
import { buildLines, DraftLine, newLine, sumLines } from './voucher-lines';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { AnimateIcon } from '../../../../shared/components/animated-icon/animate-icon';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';

/** /app/accounts/transactions/vouchers/new/:kind — one form for receipts, payments, transfers, journals and opening balances. */
@Component({
  selector: 'app-voucher-form-page',
  imports: [AppDatePicker, AnimateIcon, FormSection, 
    ReactiveFormsModule, NgIcon, HlmButtonImports, HlmDropdownMenuImports, HlmScrollAreaImports, HlmTableImports, NgScrollbar, HlmCardImports, HlmFieldImports, HlmInputImports, SelectImports, HlmSpinnerImports,
    AccountSelect, EmptyState, RouterLink, FormErrorAlert, MoneyPipe, PageHeader,
  ],
  providers: [provideIcons({ lucideCheck, lucideEllipsis, lucidePlus })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './voucher-form.html',
})
export class VoucherFormPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly branchStore = inject(BranchStore);
  private readonly seriesApi = inject(SeriesApi);

  readonly kindSlug = input.required<string>({ alias: 'kind' });

  protected readonly kind = computed(() => VOUCHER_KINDS.find((k) => k.slug === this.kindSlug()) ?? null);
  protected readonly branches = this.branchStore.branches;
  private readonly options = signal<AccountOption[]>([]);
  protected readonly loaded = signal(false);
  protected readonly money = signal<string | null>(null);
  private readonly firstDraft = newLine();
  /** Every line; the draft is typed in the entry bar, the rest show in the table. */
  protected readonly lines = signal<DraftLine[]>([this.firstDraft]);
  protected readonly draftKey = signal(this.firstDraft.key);
  /** The line the entry bar edits: the draft, or a table row taken back for a change. */
  protected readonly editKey = signal(this.firstDraft.key);
  protected readonly entryTried = signal(false);
  protected readonly entry = computed(() => this.lines().find((l) => l.key === this.editKey()) ?? this.lines()[this.lines().length - 1]);
  protected readonly rows = computed(() => this.lines().filter((l) => l.key !== this.draftKey()));
  protected readonly submitted = signal(false);
  protected readonly pending = signal(false);
  protected readonly error = signal<string | null>(null);
  /** The number this voucher will most likely get (the series engine takes the real one on posting). */
  protected readonly nextNo = signal<{ text?: string; error?: string } | null>(null);
  protected readonly abs = Math.abs;

  protected readonly moneyOptions = computed(() => {
    const k = this.kind();
    return this.options().filter((o) => (k?.form === 'transfer' ? o.type === 'Cash' || o.type === 'Bank' : o.type === k?.money));
  });
  protected readonly lineOptions = computed(() => {
    const k = this.kind();
    const other = this.options().filter((o) => o.id !== this.money());
    return k?.form === 'transfer' ? other.filter((o) => o.type === 'Cash' || o.type === 'Bank') : k?.form === 'journal' ? this.options() : other;
  });
  protected readonly moneyMissing = computed(() => this.submitted() && this.kind()?.form !== 'journal' && !this.money());
  protected readonly totals = computed(() => sumLines(this.lines()));
  protected readonly difference = computed(() => Math.round((this.totals().debit - this.totals().credit) * 100) / 100);

  protected readonly form = new FormGroup({
    date: new FormControl(today(), { nonNullable: true, validators: [Validators.required] }),
    branchId: new FormControl('', { nonNullable: true }),
    reference: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(100)] }),
    narration: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
  });

  constructor() {
    effect(() => {
      this.kind();
      untracked(() => this.reset());
    });
    effect(() => {
      const branch = this.branchStore.forNewRecords();
      if (branch) this.form.controls.branchId.setValue(branch.id);
    });
    // Another branch: its own default cash account, unless the user picked one by hand.
    this.form.controls.branchId.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      if (this.autoMoney) this.money.set(null);
      this.pickDefaultMoney();
    });
    this.form.controls.date.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => void this.loadNextNo());
    this.form.controls.branchId.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => void this.loadNextNo());
    liveRefresh([LiveTopics.vouchers, LiveTopics.series], () => this.loadNextNo());
    liveRefresh([LiveTopics.accounts, LiveTopics.parties], () => this.loadOptions());
    void this.loadOptions();
  }

  protected patch(key: number, change: Partial<DraftLine>): void {
    this.lines.update((list) => list.map((l) => (l.key === key ? { ...l, ...change } : l)));
  }

  protected num(event: Event): number | null {
    const value = (event.target as HTMLInputElement).valueAsNumber;
    return Number.isFinite(value) && value >= 0 ? value : null;
  }

  protected accountName(id: string | null): string {
    const a = this.options().find((o) => o.id === id);
    return a ? `${a.code} · ${a.name}` : '—';
  }

  protected lineProblem(line: DraftLine): string | null {
    if (!line.accountId) return 'Choose an account.';
    if (!(line.debit || line.credit)) return 'Enter an amount.';
    return null;
  }

  /** Enter or Add: the entry bar's line joins the table (or an edited row is put back), and a fresh draft takes its place. */
  protected addLine(): void {
    const line = this.entry();
    this.entryTried.set(true);
    if (this.lineProblem(line)) return;
    this.entryTried.set(false);
    if (line.key !== this.draftKey()) return this.editKey.set(this.draftKey());
    this.newDraft();
    setTimeout(() => document.getElementById('line-account-' + this.draftKey())?.focus());
  }

  protected editLine(key: number): void {
    this.entryTried.set(false);
    this.editKey.set(key);
  }

  protected remove(key: number): void {
    if (key === this.draftKey()) return;
    this.lines.update((list) => list.filter((l) => l.key !== key));
    if (this.editKey() === key) this.editKey.set(this.draftKey());
  }

  private newDraft(): void {
    const draft = newLine();
    this.lines.update((list) => [...list, draft]);
    this.draftKey.set(draft.key);
    this.editKey.set(draft.key);
  }

  protected async save(): Promise<void> {
    const k = this.kind();
    if (!k || this.pending()) return;
    this.submitted.set(true);
    this.error.set(null);
    const result = buildLines(k, this.money(), this.lines());
    if (this.form.invalid) return this.form.markAllAsTouched();
    if ('problem' in result) return this.error.set(result.problem);
    const v = this.form.getRawValue();
    this.pending.set(true);
    try {
      const saved = await firstValueFrom(this.api.postVoucher({
        voucherType: k.type, branchId: v.branchId || null, date: v.date, narration: v.narration.trim() || null, reference: v.reference.trim() || null,
        lines: result.lines,
      }));
      toast.success(`${saved.voucherNo} posted`);
      await this.router.navigate(['/app/accounts/transactions/vouchers', saved.id]);
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected cancel(): void {
    void this.router.navigate(['/app/accounts/transactions/vouchers']);
  }

  private async loadNextNo(): Promise<void> {
    const type = untracked(this.kind)?.type;
    const { date, branchId } = this.form.getRawValue();
    if (!type || !date) return this.nextNo.set(null);
    try {
      const preview = await firstValueFrom(this.seriesApi.next(type, branchId || null, date));
      this.nextNo.set({ text: preview.text });
    } catch (error) {
      this.nextNo.set({ error: problemMessage(error) });
    }
  }

  private reset(): void {
    void this.loadNextNo();
    const draft = newLine();
    this.lines.set([draft]);
    this.draftKey.set(draft.key);
    this.editKey.set(draft.key);
    this.entryTried.set(false);
    this.money.set(null);
    this.submitted.set(false);
    this.error.set(null);
    this.pickDefaultMoney();
  }

  private async loadOptions(): Promise<void> {
    try {
      this.options.set(await firstValueFrom(this.api.options()));
      this.loaded.set(true);
      this.pickDefaultMoney();
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  /** Whether the money account was filled in for the user (so a branch change may replace it). */
  private autoMoney = false;

  protected chooseMoney(id: string | null): void {
    this.money.set(id);
    this.autoMoney = false;
  }

  /** Cash vouchers start with the branch's default cash account (module 04); a single cash box or bank needs no choice. */
  private pickDefaultMoney(): void {
    if (this.money() || this.kind()?.form !== 'simple') return;
    const options = this.moneyOptions();
    const branch = this.branches().find((b) => b.id === this.form.controls.branchId.value);
    const preferred = this.kind()?.money === 'Cash' ? options.find((o) => o.id === branch?.defaultCashAccountId) : undefined;
    const pick = preferred ?? (options.length === 1 ? options[0] : undefined);
    if (pick) {
      this.money.set(pick.id);
      this.autoMoney = true;
    }
  }
}
