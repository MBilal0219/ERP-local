import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, ValidatorFn, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmCheckboxImports } from '@spartan-ng/helm/checkbox';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { SelectImports } from '../../../../shared/components/select/select';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmTextareaImports } from '@spartan-ng/helm/textarea';
import { BranchStore } from '../../../../core/company/branch.store';
import { problemMessage } from '../../../../core/http/problem';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { Permissions } from '../../../../core/permissions/permissions';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { AccountOptions, EMPTY_DETAILS, hasFormOptions } from '../../components/account-options/account-options';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountControl, AccountDetails, AccountHeadOption, ChartNode, Party, PartyProfile, PartyType } from '../../data-access/accounts.models';
import { formatSide, PARTY_TYPES, today } from '../../util/accounts.util';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';

const text = (max: number, ...more: ValidatorFn[]) => new FormControl('', { nonNullable: true, validators: [Validators.maxLength(max), ...more] });

/** /app/accounts/chart/parties/new?type=… and /app/accounts/chart/parties/:id. */
@Component({
  selector: 'app-party-form-page',
  imports: [AppDatePicker, FormSection, 
    ReactiveFormsModule, RouterLink, HlmButtonImports, HlmCardImports, HlmCheckboxImports, HlmFieldImports, HlmInputImports,
    SelectImports, HlmSkeletonImports, HlmSpinnerImports, HlmTextareaImports, AccountOptions, FormErrorAlert, PageHeader,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './party-form.html',
})
export class PartyFormPage {
  private readonly api = inject(AccountsApi);
  private readonly router = inject(Router);
  private readonly permissions = inject(PermissionService);

  readonly id = input<string | undefined>(undefined);
  readonly type = input<string | undefined>(undefined);
  /** ?head= from the sub accounts screen: the head to file a new party under. */
  readonly head = input<string | undefined>(undefined);

  protected readonly types = PARTY_TYPES;
  protected readonly formatSide = formatSide;
  protected readonly branches = inject(BranchStore).branches;
  protected readonly canManage = this.permissions.can(Permissions.Parties.Manage);
  protected readonly canLedger = this.permissions.can(Permissions.AccountReports.View);
  protected readonly isNew = computed(() => !this.id());
  protected readonly party = signal<Party | null>(null);
  protected readonly roles = signal<ReadonlySet<PartyType>>(new Set());
  protected readonly error = signal<string | null>(null);
  protected readonly pending = signal(false);
  protected readonly control = signal<AccountControl | null>(null);
  protected readonly chartNodes = signal<ChartNode[]>([]);
  protected readonly details = signal<AccountDetails>(EMPTY_DETAILS);
  protected readonly showOptions = computed(() => hasFormOptions(this.control(), false));
  protected readonly form = new FormGroup({
    name: text(150, Validators.required),
    nameUr: text(150),
    type: new FormControl<PartyType>('Customer', { nonNullable: true }),
    headId: new FormControl('', { nonNullable: true }),
    branchId: new FormControl('', { nonNullable: true }),
    contactPerson: text(150),
    phone: text(50),
    whatsApp: text(50),
    email: text(256, Validators.email),
    cnic: text(20, Validators.pattern(/^\d{5}-?\d{7}-?\d$/)),
    ntn: text(20),
    strn: text(30),
    address: text(500),
    city: text(100),
    creditLimit: new FormControl<number | null>(null, { validators: [Validators.min(0)] }),
    creditDays: new FormControl<number | null>(null, { validators: [Validators.min(0)] }),
    notes: text(2000),
    isActive: new FormControl(true, { nonNullable: true }),
    opening: new FormControl<number | null>(null, { validators: [Validators.min(0)] }),
    openingSide: new FormControl<'Dr' | 'Cr'>('Dr', { nonNullable: true }),
    openingDate: new FormControl(today(), { nonNullable: true }),
  });
  protected readonly mainType = toSignal(this.form.controls.type.valueChanges, { initialValue: 'Customer' as PartyType });
  /** Heads of the main type's kind (chart groups); the party's current head stays listed even if it was deactivated. */
  protected readonly heads = signal<AccountHeadOption[]>([]);
  protected readonly headOptions = computed(() => {
    const p = this.party();
    const list = this.heads();
    return p && !list.some((h) => h.id === p.headId)
      ? [{ id: p.headId, code: '', name: p.headName, path: '', isDefault: false }, ...list]
      : list;
  });

  constructor() {
    this.form.controls.type.valueChanges.subscribe((t) => {
      if (this.isNew()) this.form.controls.openingSide.setValue(t === 'Customer' || t === 'ScrapBuyer' || t === 'Other' ? 'Dr' : 'Cr');
    });
    effect(() => {
      const type = this.mainType();
      untracked(() => void this.loadHeads(type));
    });
    effect(() => {
      const id = this.id();
      const type = this.type();
      untracked(() => {
        if (id) void this.load(id);
        else {
          void this.loadOptions(null);
          if (PARTY_TYPES.some((t) => t.type === type)) this.form.controls.type.setValue(type as PartyType);
        }
      });
    });
  }

  protected toggleRole(type: PartyType, checked: boolean): void {
    this.roles.update((set) => {
      const next = new Set(set);
      if (checked) next.add(type);
      else next.delete(type);
      return next;
    });
  }

  protected async save(): Promise<void> {
    if (this.form.invalid) return this.form.markAllAsTouched();
    const v = this.form.getRawValue();
    const clean = (value: string) => value.trim() || null;
    const profile: PartyProfile = {
      name: v.name.trim(), nameUr: clean(v.nameUr), contactPerson: clean(v.contactPerson), phone: clean(v.phone), whatsApp: clean(v.whatsApp),
      email: clean(v.email), cnic: clean(v.cnic), ntn: clean(v.ntn), strn: clean(v.strn), address: clean(v.address), city: clean(v.city),
      creditLimit: v.creditLimit, creditDays: v.creditDays, notes: clean(v.notes), branchId: v.branchId || null,
    };
    const roles = [...this.roles()];
    this.pending.set(true);
    this.error.set(null);
    try {
      const id = this.id();
      const saved = await firstValueFrom(
        id
          ? this.api.updateParty(id, {
              roles, profile, isActive: v.isActive, headId: v.headId && v.headId !== this.party()?.headId ? v.headId : null,
              details: this.showOptions() ? this.details() : null,
            })
          : this.api.createParty({
              type: v.type, roles, profile, openingBalance: (v.opening ?? 0) * (v.openingSide === 'Dr' ? 1 : -1), openingDate: v.openingDate || null,
              headId: v.headId || null, details: this.showOptions() ? this.details() : null,
            }),
      );
      toast.success(`${saved.name} saved`);
      await this.back();
    } catch (error) {
      this.error.set(problemMessage(error));
    } finally {
      this.pending.set(false);
    }
  }

  protected back(): Promise<boolean> {
    return this.router.navigate(['/app/accounts/chart/parties']);
  }

  /** Account Control form options, the chart for sale persons, and an existing party's options from its ledger account. */
  private async loadOptions(ledgerAccountId: string | null): Promise<void> {
    try {
      const control = await firstValueFrom(this.api.control());
      if (!hasFormOptions(control, false)) return;
      const nodes = await firstValueFrom(this.api.chart());
      this.chartNodes.set(nodes);
      const ledger = nodes.find((n) => n.id === ledgerAccountId);
      if (ledger?.details) this.details.set(ledger.details);
      this.control.set(control);
    } catch {
      // The options are extras: the party form works without them.
    }
  }

  private async loadHeads(type: PartyType): Promise<void> {
    this.heads.set([]);
    try {
      const heads = await firstValueFrom(this.api.partyHeads(type));
      if (this.form.controls.type.getRawValue() !== type) return;
      this.heads.set(heads);
      // A new party starts under the default head; an existing one keeps its own.
      const wanted = heads.find((h) => h.id === this.head());
      if (this.isNew()) this.form.controls.headId.setValue(wanted?.id ?? heads.find((h) => h.isDefault)?.id ?? heads[0]?.id ?? '');
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private async load(id: string): Promise<void> {
    try {
      const p = await firstValueFrom(this.api.party(id));
      this.party.set(p);
      void this.loadOptions(p.ledgerAccountId);
      this.roles.set(new Set(p.roles.filter((r) => r !== p.type)));
      this.form.reset({
        name: p.name, nameUr: p.nameUr ?? '', type: p.type, headId: p.headId, branchId: p.branchId ?? '', contactPerson: p.contactPerson ?? '', phone: p.phone ?? '',
        whatsApp: p.whatsApp ?? '', email: p.email ?? '', cnic: p.cnic ?? '', ntn: p.ntn ?? '', strn: p.strn ?? '', address: p.address ?? '',
        city: p.city ?? '', creditLimit: p.creditLimit, creditDays: p.creditDays, notes: p.notes ?? '', isActive: p.isActive,
      });
      if (this.canManage()) this.form.controls.type.disable();
      else this.form.disable();
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }
}
