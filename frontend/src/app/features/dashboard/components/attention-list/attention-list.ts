import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronRight, lucideCircleCheck, lucideFileWarning, lucideReceiptText, lucideScale, lucideTrendingDown, lucideUserX, lucideBell } from '@ng-icons/lucide';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmItemImports } from '@spartan-ng/helm/item';
import { AccountsDashboard } from '../../../accounts/data-access/accounts.models';
import { attentionItems } from '../../util/dashboard.util';

/**
 * "Needs attention": each problem rule from the books as a row that opens its fix (dashboard-design: monitor →
 * act). Calm when nothing is wrong: one "All clear" row.
 */
@Component({
  selector: 'app-attention-list',
  imports: [RouterLink, NgIcon, HlmCardImports, HlmItemImports],
  providers: [provideIcons({ lucideChevronRight, lucideCircleCheck, lucideFileWarning, lucideReceiptText, lucideScale, lucideTrendingDown, lucideUserX, lucideBell })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'block' },
  template: `
    <section hlmCard class="h-full">
      <div hlmCardHeader>
        <h3 hlmCardTitle class="flex items-center gap-2"><ng-icon name="lucideBell" size="1.125rem" class="text-primary shrink-0" aria-hidden="true" />Needs attention
          <span class="bg-muted text-muted-foreground rounded-full px-2 text-xs font-medium tabular-nums">{{ items().length }}</span>
        </h3>
      </div>
      <div hlmCardContent>
        @if (items().length === 0) {
          <div hlmItem variant="muted">
            <div hlmItemMedia variant="icon" class="text-success"><ng-icon name="lucideCircleCheck" /></div>
            <div hlmItemContent>
              <div hlmItemTitle>All clear</div>
              <p hlmItemDescription>No cheques waiting, no party over its limit.</p>
            </div>
          </div>
        } @else {
          <div hlmItemGroup class="divide-y">
            @for (a of items(); track a.title) {
              <a hlmItem [routerLink]="a.link" class="rounded-none py-2.5 first:pt-0 last:pb-0">
                <div hlmItemMedia variant="icon" [class]="a.urgent ? 'bg-warning-soft text-warning' : 'text-muted-foreground'"><ng-icon [name]="a.icon" /></div>
                <div hlmItemContent>
                  <div hlmItemTitle>{{ a.title }} <span class="text-muted-foreground font-normal tabular-nums">· {{ a.fact }}</span></div>
                </div>
                <div hlmItemActions class="text-muted-foreground text-sm">{{ a.action }}<ng-icon name="lucideChevronRight" /></div>
              </a>
            }
          </div>
        }
      </div>
    </section>
  `,
})
export class AttentionList {
  readonly data = input.required<AccountsDashboard>();
  readonly period = input('this month');
  readonly canPost = input(false);

  protected readonly items = computed(() => attentionItems(this.data(), this.canPost(), this.period()));
}
