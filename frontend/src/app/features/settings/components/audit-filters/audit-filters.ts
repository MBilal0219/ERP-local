import { ChangeDetectionStrategy, Component, effect, input, output } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { SelectImports } from '../../../../shared/components/select/select';
import { UserRow } from '../../data-access/settings.models';
import { AppDatePicker } from '../../../../shared/components/date-picker/date-picker';

export interface AuditFilterValue {
  userId: string | null;
  action: string | null;
  from: string | null;
  to: string | null;
}

/** Audit log filters: user, action prefix, date range (dates are local days; the page converts to UTC instants). */
@Component({
  selector: 'app-audit-filters',
  imports: [AppDatePicker, ReactiveFormsModule, HlmButtonImports, HlmFieldImports, SelectImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './audit-filters.html',
})
export class AuditFilters {
  readonly users = input<UserRow[]>([]);
  readonly value = input<AuditFilterValue>({ userId: null, action: null, from: null, to: null });
  readonly applied = output<AuditFilterValue>();

  protected readonly actions = [
    { value: '', label: 'All actions' },
    { value: 'auth.', label: 'Sign-in & sessions' },
    { value: 'user.', label: 'User management' },
    { value: 'role.', label: 'Roles' },
  ];
  protected readonly form = new FormGroup({
    userId: new FormControl('', { nonNullable: true }),
    action: new FormControl('', { nonNullable: true }),
    from: new FormControl('', { nonNullable: true }),
    to: new FormControl('', { nonNullable: true }),
  });

  constructor() {
    effect(() => {
      const v = this.value();
      this.form.setValue({ userId: v.userId ?? '', action: v.action ?? '', from: v.from ?? '', to: v.to ?? '' }, { emitEvent: false });
    });
  }

  protected apply(): void {
    const v = this.form.getRawValue();
    this.applied.emit({ userId: v.userId || null, action: v.action || null, from: v.from || null, to: v.to || null });
  }

  protected clear(): void {
    this.form.reset();
    this.apply();
  }
}
