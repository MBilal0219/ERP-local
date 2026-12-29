import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { BranchStore } from '../../../../core/company/branch.store';
import { problemMessage } from '../../../../core/http/problem';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { StatusBadge } from '../../../../shared/components/status-badge/status-badge';
import { AccountOptions, EMPTY_DETAILS, hasFormOptions } from '../../components/account-options/account-options';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountControl, AccountDetails, ChartNode } from '../../data-access/accounts.models';
import { headRows, PARTY_KIND, today, typeLabel } from '../../util/accounts.util';
import { BankDetails, BankDetailsSection, EMPTY_BANK } from '../../components/bank-details/bank-details';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';

import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
const MAX_LEVEL = 8;

/**
 * /app/accounts/chart/sub-accounts/new?head=… — a new account under a head, with its opening balance. Customers, vendors
 * and other party heads go to the party form (contact details, credit) with the head already chosen. Save and new keeps
 * the head for the next entry, as data entry in eas-accounts does.
 */
@Component({
  selector: 'app-sub-account-form-page',
  imports: [ShortcutKey, AppDatePicker, PageHeader, FormSection, BankDetailsSection, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, SelectImports, HlmSkeletonImports,
    HlmSpinnerImports, AccountOptions, EntitySelect, FormErrorAlert, StatusBadge,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './sub-account-form.html',
})
export class SubAccountFormPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);

  readonly head = input<string | undefined>(undefined);

  private readonly titleInput = viewChild<ElementRef<HTMLInputElement>>('titleInput');
  private readonly urduInput = viewChild<ElementRef<HTMLInputElement>>('urduInput');
  private readonly amountInput = viewChild<ElementRef<HTMLInputElement>>('amountInput');

  protected readonly typeLabel = typeLabel;
  protected readonly branches = inject(BranchStore).branches;
  protected readonly nodes = signal<ChartNode[] | null>(null);
  protected readonly headId = signal<string | null>(null);
  protected readonly headTouched = signal(false);
  protected readonly headMissing = computed(() => this.headTouched() && !this.headId());
  protected readonly headNode = computed(() => this.nodes()?.find((n) => n.id === this.headId()) ?? null);
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal<'save' | 'new' | null>(null);
  protected readonly added = signal(0);
  protected readonly control = signal<AccountControl | null>(null);
  protected readonly details = signal<AccountDetails>(EMPTY_DETAILS);
  protected readonly showOptions = computed(() => hasFormOptions(this.control(), true));
  /** Bank accounts (module 04) also take where the account is kept. */
  protected readonly isBank = computed(() => this.headNode()?.type === 'Bank');
  protected readonly bank = signal<BankDetails>(EMPTY_BANK);

  /** Active heads with room for an account. Employee advance accounts come with the employee, so they are left out. */
  protected readonly heads = computed<EntityOption[]>(() =>
    headRows(this.nodes() ?? [])
      .filter((h) => h.node.isActive && h.node.level < MAX_LEVEL && h.node.type !== 'EmployeeAdvance')
      .filter((h) => !this.control()?.isActive || h.node.role !== 'Category')
      .map((h) => ({ id: h.node.id, label: h.node.name, hint: `${h.node.code} · ${h.node.type === 'General' ? h.path : typeLabel(h.node.type)}` })),
  );

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(150)] }),
    nameUr: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(150)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    opening: new FormControl<number | null>(null, { validators: [Validators.min(0)] }),
    openingSide: new FormControl<'Dr' | 'Cr'>('Dr', { nonNullable: true }),
    openingDate: new FormControl(today(), { nonNullable: true }),
    branchId: new FormControl('', { nonNullable: true }),
  });

  constructor() {
    void this.load();
    // A party head (customers, vendors…) has its own form; take the user there with the head chosen.
    effect(() => {
      const head = this.headNode();
      const party = head ? PARTY_KIND[head.type] : undefined;
      if (head && party) untracked(() => void this.router.navigate(['/app/accounts/chart/parties/new'], { queryParams: { type: party, head: head.id }, replaceUrl: true }));
    });
    // Liabilities, equity and income usually open on the credit side.
    effect(() => {
      const nature = this.headNode()?.nature;
      if (nature) untracked(() => this.form.controls.openingSide.setValue(nature === 'Asset' || nature === 'Expense' ? 'Dr' : 'Cr'));
    });
  }

  protected next(event: Event, to: 'urdu' | 'amount' | 'save'): void {
    event.preventDefault();
    if (to === 'urdu') this.urduInput()?.nativeElement.focus();
    else if (to === 'amount') this.amountInput()?.nativeElement.focus();
    else void this.save(true);
  }

  protected async save(andNew: boolean): Promise<void> {
    this.headTouched.set(true);
    const headId = this.headId();
    if (this.form.invalid || !headId) {
      this.form.markAllAsTouched();
      if (!this.form.controls.name.valid) this.titleInput()?.nativeElement.focus();
      return;
    }
    const v = this.form.getRawValue();
    const clean = (value: string) => value.trim() || null;
    this.pending.set(andNew ? 'new' : 'save');
    this.error.set(null);
    try {
      const saved = await firstValueFrom(this.api.createAccount({
        parentId: headId, name: v.name.trim(), nameUr: clean(v.nameUr), description: clean(v.description), isPostable: true,
        openingBalance: (v.opening ?? 0) * (v.openingSide === 'Dr' ? 1 : -1), openingDate: v.openingDate || null, branchId: v.branchId || null,
        details: this.detailsToSave(),
      }));
      toast.success(`${saved.name} saved under ${this.headNode()?.name}`);
      if (andNew) {
        this.added.update((n) => n + 1);
        this.form.reset({ ...this.form.getRawValue(), name: '', nameUr: '', description: '', opening: null });
        this.details.update((d) => ({ ...EMPTY_DETAILS, classId: d.classId, countryId: d.countryId, currencyId: d.currencyId, salePersonIds: d.salePersonIds }));
        this.bank.set(EMPTY_BANK);
        this.titleInput()?.nativeElement.focus();
      } else {
        await this.back();
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(null);
    }
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/accounts/chart/sub-accounts'], { queryParams: this.headId() ? { head: this.headId() } : {} });
  }

  private async load(): Promise<void> {
    try {
      const [nodes, control] = await Promise.all([firstValueFrom(this.api.chart()), firstValueFrom(this.api.control())]);
      this.control.set(control);
      this.nodes.set(nodes);
      this.headId.set(this.head() ?? null);
      setTimeout(() => (this.headId() ? this.titleInput() : undefined)?.nativeElement.focus());
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  /** Form options when Account Control switches them on; bank details for a bank account either way. */
  private detailsToSave(): AccountDetails | null {
    const bank = this.isBank() ? this.bank() : null;
    if (this.showOptions()) return { ...this.details(), ...(bank ?? {}) };
    return bank ? { ...EMPTY_DETAILS, ...bank } : null;
  }
}
