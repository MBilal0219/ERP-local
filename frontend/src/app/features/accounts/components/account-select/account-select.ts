import { ChangeDetectionStrategy, Component, computed, input, model, output } from '@angular/core';
import { EntitySelect } from '../../../../shared/components/entity-select/entity-select';
import { AccountOption } from '../../data-access/accounts.models';

/** Searchable account picker: "Main cash" with its place in the chart under it. */
@Component({
  selector: 'app-account-select',
  imports: [EntitySelect],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-entity-select [inputId]="inputId()" [placeholder]="placeholder()" searchPlaceholder="Search accounts…" noun="account"
      [options]="entities()" [value]="value()" [invalid]="invalid()" (valueChange)="value.set($event)" (touched)="touched.emit()" />
  `,
})
export class AccountSelect {
  readonly options = input.required<AccountOption[]>();
  readonly value = model<string | null>(null);
  readonly inputId = input.required<string>();
  readonly placeholder = input('Select an account');
  readonly invalid = input(false);
  readonly touched = output<void>();

  protected readonly entities = computed(() => this.options().map((o) => ({ id: o.id, label: o.name, hint: `${o.code} · ${o.path}` })));
}
