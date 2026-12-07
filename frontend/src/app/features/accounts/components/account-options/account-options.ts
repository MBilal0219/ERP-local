import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideX } from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, model, signal, untracked } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { problemMessage } from '../../../../core/http/problem';
import { EntityOption, EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { AccountsApi } from '../../data-access/accounts.api';
import { AccountControl, AccountDetails, AccountMaster, AccountMasterKind, ChartNode } from '../../data-access/accounts.models';

export const EMPTY_DETAILS: AccountDetails = {
  classId: null, countryId: null, currencyId: null, contactPerson: null, phone: null, ntn: null, strn: null, address: null,
  creditLimit: null, salePercent: null, salePersonIds: [],
};

/** True when Account Control switches on any option this card shows. */
export const hasFormOptions = (c: AccountControl | null, withContact: boolean) =>
  !!c && (c.useAccountClass || c.useCountry || c.useCurrency || c.salePersonControlIds.length > 0 || (withContact && c.showExtraDetails));

/**
 * The sub account form options of Account Control (as in eas-accounts' sub account form): account type, country and
 * currency with quick add, extra details, and sale persons taken from the chosen controls (first = default).
 * Shows only the fields the company switched on.
 */
@Component({
  selector: 'app-account-options',
  imports: [NgIcon, HlmBadgeImports, HlmButtonImports, HlmCardImports, HlmFieldImports, HlmInputImports, EntitySelect],
  providers: [provideIcons({ lucideX })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (control(); as c) {
      <section hlmCard>
        <div hlmCardHeader>
          <h2 hlmCardTitle>More details</h2>
          <p hlmCardDescription>Fields your company switched on in Account Control.</p>
        </div>
        <div hlmCardContent class="grid gap-x-4 gap-y-3 md:grid-cols-4">
          @if (c.useAccountClass) {
            <div hlmField class="md:col-span-2">
              <label hlmFieldLabel for="opt-class">Account type</label>
              <app-entity-select inputId="opt-class" noun="account type" placeholder="None" searchPlaceholder="Search or add…" [creatable]="true"
                [creating]="creating() === 'Classes'" [options]="options().Classes" [value]="value().classId"
                (valueChange)="patch({ classId: $event })" (create)="quickAdd('Classes', $event)" />
              <p hlmFieldDescription>e.g. Knitting, Weaving. Report accounts type-wise in Account types.</p>
            </div>
          }
          @if (c.useCountry) {
            <div hlmField>
              <label hlmFieldLabel for="opt-country">Country</label>
              <app-entity-select inputId="opt-country" noun="country" placeholder="None" searchPlaceholder="Search or add…" [creatable]="true"
                [creating]="creating() === 'Countries'" [options]="options().Countries" [value]="value().countryId"
                (valueChange)="patch({ countryId: $event })" (create)="quickAdd('Countries', $event)" />
            </div>
          }
          @if (c.useCurrency) {
            <div hlmField>
              <label hlmFieldLabel for="opt-currency">Currency</label>
              <app-entity-select inputId="opt-currency" noun="currency" placeholder="PKR" searchPlaceholder="Search or add (USD)…" [creatable]="true"
                [creating]="creating() === 'Currencies'" [options]="options().Currencies" [value]="value().currencyId"
                (valueChange)="patch({ currencyId: $event })" (create)="quickAdd('Currencies', $event)" />
              @if (currency(); as cur) {
                <p hlmFieldDescription>Current rate: PKR {{ cur.ratePkr }}</p>
              }
            </div>
          }

          @if (withContact() && c.showExtraDetails) {
            <div hlmField>
              <label hlmFieldLabel for="opt-ntn">NTN</label>
              <input hlmInput id="opt-ntn" [value]="value().ntn ?? ''" (input)="text('ntn', $event)" autocomplete="off" />
            </div>
            <div hlmField>
              <label hlmFieldLabel for="opt-strn">STRN</label>
              <input hlmInput id="opt-strn" [value]="value().strn ?? ''" (input)="text('strn', $event)" autocomplete="off" />
            </div>
            <div hlmField>
              <label hlmFieldLabel for="opt-contact">Contact person</label>
              <input hlmInput id="opt-contact" [value]="value().contactPerson ?? ''" (input)="text('contactPerson', $event)" autocomplete="off" />
            </div>
            <div hlmField>
              <label hlmFieldLabel for="opt-phone">Phone</label>
              <input hlmInput id="opt-phone" [value]="value().phone ?? ''" (input)="text('phone', $event)" autocomplete="off" />
            </div>
            <div hlmField>
              <label hlmFieldLabel for="opt-credit">Credit limit</label>
              <input hlmInput id="opt-credit" type="number" min="0" [value]="value().creditLimit ?? ''" (input)="number('creditLimit', $event)" />
            </div>
            <div hlmField class="md:col-span-3">
              <label hlmFieldLabel for="opt-address">Address</label>
              <input hlmInput id="opt-address" [value]="value().address ?? ''" (input)="text('address', $event)" autocomplete="off" />
            </div>
          }

          @if (c.salePersonControlIds.length) {
            <div hlmField class="md:col-span-3">
              <label hlmFieldLabel for="opt-sale-person">{{ c.salePersonLabel }}{{ c.multiSalePerson ? 's' : '' }}</label>
              @if (c.multiSalePerson) {
                <div class="flex flex-wrap items-center gap-2">
                  @for (id of value().salePersonIds; track id; let first = $first) {
                    <span hlmBadge variant="secondary">
                      {{ salePersonName(id) }}
                      @if (first) {
                        <span class="text-muted-foreground">(default)</span>
                      } @else {
                        <button hlmBtn variant="link" size="xs" type="button" (click)="makeDefault(id)">make default</button>
                      }
                      <button hlmBtn variant="ghost" size="icon-xs" type="button" [attr.aria-label]="'Remove ' + salePersonName(id)" (click)="removeSalePerson(id)">
                        <ng-icon name="lucideX" />
                      </button>
                    </span>
                  }
                </div>
                <app-entity-select inputId="opt-sale-person" [noun]="c.salePersonLabel" [placeholder]="'Add a ' + c.salePersonLabel.toLowerCase()"
                  [options]="salePersonOptions()" [value]="null" (valueChange)="addSalePerson($event)" />
                <p hlmFieldDescription>The first one is the default.</p>
              } @else {
                <app-entity-select inputId="opt-sale-person" [noun]="c.salePersonLabel" placeholder="None" [options]="salePersonOptions()"
                  [value]="value().salePersonIds[0] ?? null" (valueChange)="patch({ salePersonIds: $event ? [$event] : [] })" />
              }
            </div>
            <div hlmField>
              <label hlmFieldLabel for="opt-sale-percent">{{ c.salePersonLabel }} %</label>
              <input hlmInput id="opt-sale-percent" type="number" min="0" max="100" step="0.01" [value]="value().salePercent ?? ''" (input)="number('salePercent', $event)" />
            </div>
          }
        </div>
      </section>
    }
  `,
})
export class AccountOptions {
  private readonly api = inject(AccountsApi);

  readonly control = input.required<AccountControl | null>();
  /** The chart, for the sale person picker. */
  readonly nodes = input<ChartNode[]>([]);
  /** The account being edited, left out of the sale persons. */
  readonly accountId = input<string | null>(null);
  /** False on the party form: contact details are on its profile. */
  readonly withContact = input(true);
  readonly value = model<AccountDetails>(EMPTY_DETAILS);

  protected readonly masters = signal<Record<AccountMasterKind, AccountMaster[]>>({ Classes: [], Countries: [], Currencies: [] });
  protected readonly creating = signal<AccountMasterKind | null>(null);

  protected readonly options = computed(() => {
    const m = this.masters();
    const v = this.value();
    const opt = (list: AccountMaster[], selected: string | null): EntityOption[] =>
      list.filter((x) => x.isActive || x.id === selected).map((x) => ({ id: x.id, label: x.name, hint: x.code ?? x.nameUr ?? undefined }));
    return { Classes: opt(m.Classes, v.classId), Countries: opt(m.Countries, v.countryId), Currencies: opt(m.Currencies, v.currencyId) };
  });

  protected readonly currency = computed(() => this.masters().Currencies.find((x) => x.id === this.value().currencyId) ?? null);

  /** Accounts under the sale person controls (and below them). */
  private readonly salePersons = computed(() => {
    const controls = new Set(this.control()?.salePersonControlIds ?? []);
    const nodes = this.nodes();
    const byId = new Map(nodes.map((n) => [n.id, n]));
    const under = (n: ChartNode) => {
      for (let p = n.parentId; p; p = byId.get(p)?.parentId ?? null) if (controls.has(p)) return true;
      return false;
    };
    return nodes.filter((n) => n.isPostable && n.isActive && n.id !== this.accountId() && under(n));
  });

  protected readonly salePersonOptions = computed<EntityOption[]>(() => {
    const chosen = new Set(this.value().salePersonIds);
    return this.salePersons().filter((n) => !chosen.has(n.id) || !this.control()?.multiSalePerson).map((n) => ({ id: n.id, label: n.name, hint: n.code }));
  });

  constructor() {
    effect(() => {
      const c = this.control();
      if (c) untracked(() => void this.load(c));
    });
  }

  protected patch(change: Partial<AccountDetails>): void {
    this.value.update((v) => ({ ...v, ...change }));
  }

  protected text(key: 'ntn' | 'strn' | 'contactPerson' | 'phone' | 'address', event: Event): void {
    this.patch({ [key]: (inputValue(event) || null) });
  }

  protected number(key: 'creditLimit' | 'salePercent', event: Event): void {
    const raw = inputValue(event);
    this.patch({ [key]: raw === '' ? null : Number(raw) });
  }

  protected salePersonName(id: string): string {
    return this.nodes().find((n) => n.id === id)?.name ?? '…';
  }

  protected addSalePerson(id: string | null): void {
    if (id && !this.value().salePersonIds.includes(id)) this.patch({ salePersonIds: [...this.value().salePersonIds, id] });
  }

  protected removeSalePerson(id: string): void {
    this.patch({ salePersonIds: this.value().salePersonIds.filter((x) => x !== id) });
  }

  protected makeDefault(id: string): void {
    this.patch({ salePersonIds: [id, ...this.value().salePersonIds.filter((x) => x !== id)] });
  }

  /** Quick add from the picker: the new entry is created and chosen. A currency gets its code from the name; set its rate in Account types. */
  protected async quickAdd(kind: AccountMasterKind, name: string): Promise<void> {
    this.creating.set(kind);
    try {
      const body = kind === 'Currencies'
        ? { name, code: name.replace(/[^A-Za-z]/g, '').slice(0, 3).toUpperCase() || 'CUR', ratePkr: 1, isActive: true }
        : { name, isActive: true };
      const created = await firstValueFrom(this.api.createMaster(kind, body));
      this.masters.update((m) => ({ ...m, [kind]: [...m[kind], created] }));
      this.patch(kind === 'Classes' ? { classId: created.id } : kind === 'Countries' ? { countryId: created.id } : { currencyId: created.id });
      toast.success(`${created.name} added`);
    } catch (error) {
      toast.error(problemMessage(error));
    } finally {
      this.creating.set(null);
    }
  }

  private async load(c: AccountControl): Promise<void> {
    const kinds: AccountMasterKind[] = [];
    if (c.useAccountClass) kinds.push('Classes');
    if (c.useCountry) kinds.push('Countries');
    if (c.useCurrency) kinds.push('Currencies');
    const lists = await Promise.all(kinds.map((k) => firstValueFrom(this.api.masters(k)).catch(() => [] as AccountMaster[])));
    this.masters.update((m) => ({ ...m, ...Object.fromEntries(kinds.map((k, i) => [k, lists[i]])) }));
  }
}

const inputValue = (event: Event) => (event.target as HTMLInputElement).value;
