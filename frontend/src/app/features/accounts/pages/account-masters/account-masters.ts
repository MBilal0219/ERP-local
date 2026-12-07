import { provideIcons } from '@ng-icons/core';
import { lucideTags } from '@ng-icons/lucide';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTableImports } from '@spartan-ng/helm/table';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHero } from '../../../../shared/components/page-hero/page-hero';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { downloadCsv, printTable } from '../../../../shared/util/export';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountMaster, AccountMasterKind, ChartNode } from '../../data-access/accounts.models';
import { chartPaths, formatSide } from '../../util/accounts.util';

const KINDS: { kind: AccountMasterKind; label: string; noun: string }[] = [
  { kind: 'Classes', label: 'Account types', noun: 'account type' },
  { kind: 'Countries', label: 'Countries', noun: 'country' },
  { kind: 'Currencies', label: 'Currencies', noun: 'currency' },
];

/**
 * /app/accounts/control/masters?kind=… — the lists the sub account form picks from (Account Control form options):
 * account types with their type-wise accounts report, countries, and currencies with the current PKR rate.
 */
@Component({
  selector: 'app-account-masters-page',
  imports: [
    RouterLink, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports,
    HlmTableImports, FormErrorAlert, PageHero, StatusBadge,
  ],
  providers: [provideIcons({ lucideTags })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-hero eyebrow="Account setup" icon="lucideTags" title="Account types, countries & currencies" description="The lists the sub account form picks from, when Account Control switches them on.">
      <a hlmBtn variant="outline" class="border-white/30 bg-white/15 text-white hover:bg-white/25 hover:text-white" routerLink="/app/accounts/control">Account Control</a>
    </app-page-hero>

    <div role="tablist" aria-label="List" class="flex flex-wrap gap-2">
      @for (k of kinds; track k.kind) {
        <button type="button" role="tab" [attr.aria-selected]="kind() === k.kind" class="min-h-10 rounded-xl border px-4 py-2 text-sm font-semibold transition-colors duration-150"
          [class]="kind() === k.kind ? 'bg-primary text-primary-foreground border-primary shadow-primary' : 'bg-card text-foreground hover:bg-primary/5 border-primary/20'"
          (click)="pick(k.kind)">{{ k.label }}</button>
      }
    </div>

    <app-form-error-alert [message]="error()" title="Something went wrong" />

    @if (canManage()) {
      <section hlmCard class="shadow-card border-primary/15 rounded-2xl">
        <div hlmCardHeader>
          <h2 hlmCardTitle>{{ editing() ? 'Edit ' + editing()!.name : 'New ' + meta().noun }}</h2>
        </div>
        <form hlmCardContent class="grid items-end gap-4 md:grid-cols-6" (submit)="$event.preventDefault(); save()">
          <div hlmField class="md:col-span-2">
            <label hlmFieldLabel for="m-name">Name</label>
            <input hlmInput id="m-name" maxlength="100" autocomplete="off" [value]="name()" (input)="name.set($any($event.target).value)" />
          </div>
          @if (kind() === 'Classes') {
            <div hlmField class="md:col-span-2">
              <label hlmFieldLabel for="m-name-ur">Urdu name</label>
              <input hlmInput id="m-name-ur" dir="rtl" lang="ur" maxlength="100" [value]="nameUr()" (input)="nameUr.set($any($event.target).value)" />
            </div>
          } @else {
            <div hlmField>
              <label hlmFieldLabel for="m-code">Code</label>
              <input hlmInput id="m-code" maxlength="3" class="uppercase" [placeholder]="kind() === 'Currencies' ? 'USD' : 'PK'" [value]="code()" (input)="code.set($any($event.target).value)" />
            </div>
          }
          @if (kind() === 'Currencies') {
            <div hlmField>
              <label hlmFieldLabel for="m-rate">Current rate (PKR)</label>
              <input hlmInput id="m-rate" type="number" min="0" step="0.0001" [value]="rate() ?? ''" (input)="rate.set($any($event.target).value === '' ? null : +$any($event.target).value)" />
            </div>
          }
          <label class="flex items-center gap-2 pb-2 text-sm" for="m-active">
            <hlm-checkbox inputId="m-active" [checked]="active()" (checkedChange)="active.set($event)" /> Active
          </label>
          <div class="flex gap-2">
            <button hlmBtn type="submit" [disabled]="pending() || !name().trim()">
              @if (pending()) {
                <hlm-spinner />
              }
              {{ editing() ? 'Save' : 'Add' }}
            </button>
            @if (editing()) {
              <button hlmBtn variant="outline" type="button" (click)="clear()">Cancel</button>
            }
          </div>
        </form>
      </section>
    }

    @if (items(); as list) {
      <section hlmCard class="shadow-card border-primary/15 overflow-hidden rounded-2xl py-0">
        <div hlmTableContainer>
          <table hlmTable>
            <thead hlmTHead class="bg-muted/60">
              <tr hlmTr>
                <th hlmTh>Name</th>
                @if (kind() !== 'Classes') {
                  <th hlmTh>Code</th>
                }
                @if (kind() === 'Currencies') {
                  <th hlmTh class="text-end">Rate (PKR)</th>
                }
                <th hlmTh class="text-end">Accounts</th>
                <th hlmTh>Status</th>
                <th hlmTh class="w-48"><span class="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (m of list; track m.id) {
                <tr hlmTr>
                  <td hlmTd>
                    {{ m.name }}
                    @if (m.nameUr) {
                      <span class="text-muted-foreground ms-2 text-xs" lang="ur" dir="rtl">{{ m.nameUr }}</span>
                    }
                  </td>
                  @if (kind() !== 'Classes') {
                    <td hlmTd>{{ m.code ?? '—' }}</td>
                  }
                  @if (kind() === 'Currencies') {
                    <td hlmTd class="text-end tabular-nums">{{ m.ratePkr }}</td>
                  }
                  <td hlmTd class="text-end tabular-nums">{{ m.accounts }}</td>
                  <td hlmTd><app-status-badge [variant]="m.isActive ? 'success' : 'neutral'" [text]="m.isActive ? 'Active' : 'Inactive'" /></td>
                  <td hlmTd class="text-end whitespace-nowrap">
                    @if (kind() === 'Classes' && m.accounts) {
                      <button hlmBtn variant="ghost" size="sm" type="button" (click)="report.set(report() === m.id ? null : m.id)">Accounts</button>
                    }
                    @if (canManage()) {
                      <button hlmBtn variant="ghost" size="sm" type="button" (click)="edit(m)">Edit</button>
                      @if (!m.accounts) {
                        <button hlmBtn variant="ghost" size="sm" type="button" class="text-destructive" (click)="remove(m)">Delete</button>
                      }
                    }
                  </td>
                </tr>
              } @empty {
                <tr hlmTr><td hlmTd colspan="6" class="text-muted-foreground py-8 text-center">None yet.</td></tr>
              }
            </tbody>
          </table>
        </div>
      </section>
    } @else {
      <div hlmSkeleton class="h-64 w-full" aria-busy="true"></div>
    }

    @if (reportClass(); as cls) {
      <section hlmCard class="shadow-card border-primary/15 overflow-hidden rounded-2xl py-0">
        <div hlmCardHeader class="flex flex-row flex-wrap items-center justify-between gap-2 pt-6">
          <div class="flex flex-col gap-1">
            <h2 hlmCardTitle>{{ cls.name }}: accounts</h2>
            <p hlmCardDescription>Type-wise accounts report.</p>
          </div>
          <div class="flex gap-2">
            <button hlmBtn variant="outline" size="sm" type="button" (click)="printReport()">Print / PDF</button>
            <button hlmBtn variant="outline" size="sm" type="button" (click)="csvReport()">CSV</button>
          </div>
        </div>
        <div hlmTableContainer>
          <table hlmTable>
            <thead hlmTHead class="bg-muted/60">
              <tr hlmTr>
                <th hlmTh>Code</th>
                <th hlmTh>Account</th>
                <th hlmTh class="hidden md:table-cell">Head</th>
                <th hlmTh class="text-end">Balance</th>
              </tr>
            </thead>
            <tbody hlmTBody>
              @for (a of reportRows(); track a.id) {
                <tr hlmTr>
                  <td hlmTd class="tabular-nums">{{ a.code }}</td>
                  <td hlmTd>{{ a.name }}</td>
                  <td hlmTd class="text-muted-foreground hidden md:table-cell">{{ paths().get(a.id) }}</td>
                  <td hlmTd class="text-end tabular-nums">{{ formatSide(a.balance) }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>
    }
  `,
})
export class AccountMastersPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly confirm = inject(ConfirmService);

  /** ?kind= from the URL. */
  readonly kindParam = input<string | undefined>(undefined, { alias: 'kind' });

  protected readonly canManage = inject(PermissionService).can(Permissions.Accounts.Manage);
  protected readonly kinds = KINDS;
  protected readonly formatSide = formatSide;
  protected readonly kind = computed<AccountMasterKind>(() => KINDS.find((k) => k.kind === this.kindParam())?.kind ?? 'Classes');
  protected readonly meta = computed(() => KINDS.find((k) => k.kind === this.kind())!);
  protected readonly items = signal<AccountMaster[] | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);

  protected readonly editing = signal<AccountMaster | null>(null);
  protected readonly name = signal('');
  protected readonly nameUr = signal('');
  protected readonly code = signal('');
  protected readonly rate = signal<number | null>(null);
  protected readonly active = signal(true);

  protected readonly report = signal<string | null>(null);
  private readonly nodes = signal<ChartNode[]>([]);
  protected readonly paths = computed(() => chartPaths(this.nodes()));
  protected readonly reportClass = computed(() => (this.kind() === 'Classes' ? (this.items() ?? []).find((m) => m.id === this.report()) ?? null : null));
  protected readonly reportRows = computed(() => this.nodes().filter((n) => n.isPostable && n.details?.classId === this.report()));

  constructor() {
    effect(() => {
      const kind = this.kind();
      untracked(() => {
        this.clear();
        this.report.set(null);
        void this.load(kind);
      });
    });
    effect(() => {
      if (this.report() && !this.nodes().length) untracked(() => void firstValueFrom(this.api.chart()).then((n) => this.nodes.set(n)));
    });
  }

  protected pick(kind: AccountMasterKind): void {
    void this.router.navigate([], { queryParams: { kind }, replaceUrl: true });
  }

  protected edit(m: AccountMaster): void {
    this.editing.set(m);
    this.name.set(m.name);
    this.nameUr.set(m.nameUr ?? '');
    this.code.set(m.code ?? '');
    this.rate.set(m.ratePkr);
    this.active.set(m.isActive);
  }

  protected clear(): void {
    this.editing.set(null);
    this.name.set('');
    this.nameUr.set('');
    this.code.set('');
    this.rate.set(null);
    this.active.set(true);
  }

  protected async save(): Promise<void> {
    if (!this.name().trim()) return;
    const body = {
      name: this.name().trim(), nameUr: this.nameUr().trim() || null, code: this.code().trim() || null,
      ratePkr: this.kind() === 'Currencies' ? this.rate() : null, isActive: this.active(),
    };
    this.pending.set(true);
    this.error.set(null);
    try {
      const e = this.editing();
      const saved = await firstValueFrom(e ? this.api.updateMaster(this.kind(), e.id, body) : this.api.createMaster(this.kind(), body));
      toast.success(`${saved.name} saved`);
      this.clear();
      await this.load(this.kind());
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected async remove(m: AccountMaster): Promise<void> {
    const deleted = await this.confirm.remove({
      what: `${this.meta().noun} "${m.name}"`,
      description: 'Only one no account uses can be deleted.',
      request: () => this.api.deleteMaster(this.kind(), m.id),
      success: `${m.name} deleted`,
    });
    if (deleted) void this.load(this.kind());
  }

  private reportData() {
    return {
      headers: ['Code', 'Account', 'Head', 'Balance'],
      rows: this.reportRows().map((a) => [a.code, a.name, this.paths().get(a.id) ?? '', formatSide(a.balance)]),
    };
  }

  protected printReport(): void {
    const { headers, rows } = this.reportData();
    printTable(`Accounts: ${this.reportClass()?.name}`, `${rows.length} accounts`, headers, rows, [3]);
  }

  protected csvReport(): void {
    const { headers, rows } = this.reportData();
    downloadCsv(`accounts-${this.reportClass()?.name ?? 'type'}.csv`, headers, rows);
  }

  private async load(kind: AccountMasterKind): Promise<void> {
    this.items.set(null);
    try {
      const list = await firstValueFrom(this.api.masters(kind));
      if (kind === this.kind()) this.items.set(list);
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
