import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideMonitorSmartphone } from '@ng-icons/lucide';

/** The sections of "My account". Each one is a child route of /app/account and /platform/account. */
const SECTIONS = [{ path: 'sessions', label: 'Sessions', icon: 'lucideMonitorSmartphone' }];

/**
 * "My account": the signed-in person's own settings, separate from the organization's Settings. A column of
 * sections beside the page (a row above it on phones), as in nexa-bee's account area.
 */
@Component({
  selector: 'app-account-layout',
  imports: [RouterLink, RouterLinkActive, RouterOutlet, NgIcon],
  providers: [provideIcons({ lucideMonitorSmartphone })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="flex flex-col gap-6 md:flex-row md:items-start">
      <nav aria-label="My account" class="md:w-52 md:shrink-0">
        <p class="text-muted-foreground mb-2 hidden px-3 text-xs font-medium md:block">My account</p>
        <ul class="flex flex-wrap gap-1 md:flex-col">
          @for (s of sections; track s.path) {
            <li>
              <a [routerLink]="s.path" routerLinkActive="bg-card text-foreground font-medium shadow-xs ring-1 ring-foreground/10"
                class="text-muted-foreground hover:bg-card hover:text-foreground focus-visible:ring-ring flex items-center gap-2 rounded-md px-3 py-2 text-sm outline-none transition-colors focus-visible:ring-2">
                <ng-icon [name]="s.icon" />
                {{ s.label }}
              </a>
            </li>
          }
        </ul>
      </nav>
      <!-- page-content: the routed page gets the same column spacing as top-level pages (styles.css). -->
      <div data-slot="page-content" class="min-w-0 flex-1">
        <router-outlet />
      </div>
    </div>
  `,
})
export class AccountLayout {
  protected readonly sections = SECTIONS;
}
