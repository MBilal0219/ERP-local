import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { AppDatePipe } from '../../../../shared/pipes/app-date.pipe';
import { OrganizationDetails } from '../../data-access/platform.models';

/** Organization detail cards: company identification and contact details. */
@Component({
  selector: 'app-organization-facts',
  imports: [HlmCardImports, AppDatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4' },
  templateUrl: './organization-facts.html',
})
export class OrganizationFacts {
  readonly organization = input.required<OrganizationDetails>();

  protected readonly company = computed(() => {
    const o = this.organization();
    return [
      { label: 'Legal name', value: o.legalName },
      { label: 'Tax number (NTN)', value: o.taxNumber },
      { label: 'Address', value: [o.address, o.city, o.country].filter(Boolean).join(', ') || null },
    ];
  });
  protected readonly contact = computed(() => {
    const o = this.organization();
    return [
      { label: 'Contact person', value: o.contactName, ltr: false },
      { label: 'Email', value: o.email, ltr: true },
      { label: 'Phone', value: o.phone, ltr: true },
    ];
  });
}
