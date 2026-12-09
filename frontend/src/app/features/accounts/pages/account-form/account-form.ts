import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmNativeSelectImports } from '@spartan-ng/helm/native-select';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { problemMessage } from '../../../../core/http/problem';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountType, ChartNode, HEAD_TYPES } from '../../data-access/accounts.models';
import { typeLabel } from '../../util/accounts.util';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { EMPTY_DETAILS } from '../../components/account-options/account-options';
import { BankDetails, BankDetailsSection, EMPTY_BANK } from '../../components/bank-details/bank-details';

const MAX_LEVEL = 8;

/** /app/accounts/chart/new?kind=group|account&parent=… and /app/accounts/chart/:id (rename, move, deactivate, freeze). */
@Component({
  selector: 'app-account-form-page',
  imports: [FormSection, BankDetailsSection, 
    ReactiveFormsModule, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports, HlmNativeSelectImports, HlmSpinnerImports,
    EntitySelect, FormErrorAlert, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './account-form.html',
})
export class AccountFormPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);

  readonly id = input<string | undefined>(undefined);
  readonly kind = input<string | undefined>(undefined);
  readonly parent = input<string | undefined>(undefined);

  protected readonly typeLabel = typeLabel;
  protected readonly nodes = signal<ChartNode[]>([]);
  protected readonly isNew = computed(() => !this.id());
  protected readonly node = computed(() => this.nodes().find((n) => n.id === this.id()) ?? null);
  /** Bank accounts (module 04) also edit where the account is kept. */
  protected readonly isBank = computed(() => !!this.node()?.isPostable && this.node()?.type === 'Bank');
  protected readonly bank = signal<BankDetails>(EMPTY_BANK);
  protected readonly isGroup = computed(() => (this.isNew() ? this.kind() === 'group' : this.node()?.isPostable === false));
  protected readonly parentId = signal<string | null>(null);
  protected readonly parentTouched = signal(false);
  protected readonly parentMissing = computed(() => this.parentTouched() && !this.parentId());
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);

  /** Groups the node may go under: right depth, same category, not itself. */
  protected readonly parents = computed<EntityOption[]>(() => {
    const nodes = this.nodes();
    const current = this.node();
    if (current?.isSystem) return nodes.filter((n) => n.id === current.parentId).map(option);
    const min = this.isGroup() ? 2 : 3;
    return nodes
      .filter((n) => !n.isPostable && n.isActive && n.level >= min && n.level < (this.isGroup() ? MAX_LEVEL - 1 : MAX_LEVEL))
      .filter((n) => !current || (n.nature === current.nature && n.id !== current.id && !n.code.startsWith(`${current.code}-`)))
      .map(option);
  });

  /** The chosen group above: its kind is inherited unless it is General, where a group picks its own (an account head). */
  protected readonly parentNode = computed(() => this.nodes().find((n) => n.id === this.parentId()) ?? null);
  protected readonly kindChoices = computed<AccountType[] | null>(() => {
    const parent = this.parentNode();
    const node = this.node();
    if (!this.isGroup() || !parent || parent.type !== 'General' || node?.isSystem) return null;
    return HEAD_TYPES[parent.nature];
  });
  protected readonly inheritedKind = computed(() => {
    const parent = this.parentNode();
    return parent && parent.type !== 'General' ? parent.type : null;
  });
  protected readonly kind_ = signal<AccountType>('General');

  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(150)] }),
    nameUr: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(150)] }),
    description: new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] }),
    isActive: new FormControl(true, { nonNullable: true }),
    isFrozen: new FormControl(false, { nonNullable: true }),
  });

  constructor() {
    // One place to add an account: a new account (not a group) opens the sub account form, which also hands party heads to the party form.
    effect(() => {
      if (!this.isNew() || this.kind() === 'group') return;
      const head = this.parent();
      untracked(() => void this.router.navigate(['/app/accounts/chart/sub-accounts/new'], { queryParams: head ? { head } : {}, replaceUrl: true }));
    });
    // A new group under another category starts as General (always the first choice).
    effect(() => {
      const kinds = this.kindChoices();
      untracked(() => {
        if (kinds && !kinds.includes(this.kind_())) this.kind_.set('General');
      });
    });
    effect(() => {
      const id = this.id();
      untracked(() => void this.load(id));
    });
  }

  protected async save(): Promise<void> {
    this.parentTouched.set(true);
    const parentId = this.parentId();
    if (this.form.invalid || (!parentId && !(this.node()?.level === 1))) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const clean = (value: string) => value.trim() || null;
    const common = { name: v.name.trim(), nameUr: clean(v.nameUr), description: clean(v.description) };
    this.pending.set(true);
    this.error.set(null);
    try {
      const node = this.node();
      if (node) {
        if (parentId && parentId !== node.parentId) await firstValueFrom(this.api.moveAccount(node.id, parentId));
        const type = this.kindChoices() && this.kind_() !== node.type ? this.kind_() : null;
        // Details are sent whole, so a bank account keeps its other options and gets the new bank details.
        const details = this.isBank() ? { ...(node.details ?? EMPTY_DETAILS), ...this.bank() } : null;
        await firstValueFrom(this.api.updateAccount(node.id, { ...common, isActive: v.isActive, isFrozen: v.isFrozen, type, details }));
      } else {
        await firstValueFrom(this.api.createAccount({ ...common, parentId: parentId!, isPostable: !this.isGroup(), type: this.kindChoices() ? this.kind_() : null }));
      }
      toast.success(`${common.name} saved`);
      await this.back();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/accounts/chart']);
  }

  private async load(id: string | undefined): Promise<void> {
    try {
      this.nodes.set(await firstValueFrom(this.api.chart()));
      const node = this.nodes().find((n) => n.id === id);
      this.parentId.set(node ? node.parentId : (this.parent() ?? null));
      if (node) this.kind_.set(node.type);
      if (node) {
        this.form.reset({ name: node.name, nameUr: node.nameUr ?? '', description: node.description ?? '', isActive: node.isActive, isFrozen: node.isFrozen });
        const d = node.details;
        this.bank.set({ bankBranch: d?.bankBranch ?? null, bankAccountNo: d?.bankAccountNo ?? null, iban: d?.iban ?? null });
        if (node.partyId) this.form.controls.name.disable();
      }
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}

const option = (n: ChartNode): EntityOption => ({ id: n.id, label: n.name, hint: n.code });
