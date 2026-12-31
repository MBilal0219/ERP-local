import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBarcode, lucideBoxes, lucideBuilding2, lucideCalendarClock, lucideCalendarRange, lucideHash, lucideLaptop, lucideLayers, lucideListChecks, lucideLock,
  lucideMapPinned, lucideNetwork, lucidePalette, lucidePanelLeft, lucidePercent, lucidePrinter, lucideRuler, lucideShapes,
  lucideHandshake, lucideShieldCheck, lucideTags, lucideUsers, lucideWarehouse, lucideWaypoints,
} from '@ng-icons/lucide';
import { HlmBadgeImports } from '@spartan-ng/helm/badge';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmItemImports } from '@spartan-ng/helm/item';
import { PermissionService } from '../../../../core/permissions/permission.service';
import { PermissionCode, Permissions } from '../../../../core/permissions/permissions';
import { EmptyState } from '../../../../shared/components/empty-state/empty-state';
import { PageHeader } from '../../../../shared/components/page-header/page-header';

/** Where a setting applies, said the way an owner thinks about it. */
type Scope = 'company' | 'branch' | 'store' | 'you';

interface SettingLink {
  title: string;
  /** What it controls, in one line. */
  what: string;
  scope: Scope;
  route: string;
  icon: string;
  /** null = every signed-in user. */
  permission: PermissionCode | null;
  /** Extra words the search finds it by. */
  keywords?: string;
}

interface SettingGroup {
  title: string;
  description: string;
  items: SettingLink[];
}

const SCOPES: Record<Scope, { label: string; who: string }> = {
  company: { label: 'Whole company', who: 'Everyone in this company' },
  branch: { label: 'Each branch', who: 'People working in that branch' },
  store: { label: 'Each store', who: 'Stock in that store' },
  you: { label: 'Only you', who: 'Nobody else' },
};

/**
 * Every setting of the company in one place. It does not hold settings of its own: each card opens the page that already
 * owns that setting, and says what it controls and whom a change reaches. Settings live where the data does (company,
 * branch, store or user, all inside this company), so nothing here can change another company.
 */
const GROUPS: SettingGroup[] = [
  {
    title: 'Company', description: 'Who you are and how the company is organised.',
    items: [
      { title: 'General', what: 'Date format, time zone and 12- or 24-hour time on every screen.', scope: 'company', route: '/app/settings/general', icon: 'lucideCalendarClock', permission: Permissions.Settings.Manage, keywords: 'date time format timezone clock 12 24 hour am pm' },
      { title: 'Company profile & prints', what: 'Name, logo and address on the letterhead, print templates, and the paper list exports print on.', scope: 'company', route: '/app/settings/print', icon: 'lucidePrinter', permission: Permissions.Settings.Manage, keywords: 'letterhead logo invoice template paper a4 a5 b5' },
      { title: 'Branches', what: 'Your branches, which one is the default, and each branch’s own cash account.', scope: 'branch', route: '/app/settings/branches', icon: 'lucideMapPinned', permission: Permissions.Branches.View, keywords: 'location shop factory cash' },
      { title: 'Document numbers', what: 'How invoices, purchases and vouchers are numbered: one series for all branches or one per branch. New numbers only.', scope: 'branch', route: '/app/settings/numbering', icon: 'lucideHash', permission: Permissions.Settings.Manage, keywords: 'series numbering prefix invoice no' },
      { title: 'Users', what: 'Who can sign in, their roles and which branches they work in.', scope: 'company', route: '/app/settings/users', icon: 'lucideUsers', permission: Permissions.Users.View, keywords: 'staff invite password' },
      { title: 'Roles', what: 'What each role may see and do, page by page.', scope: 'company', route: '/app/settings/roles', icon: 'lucideShieldCheck', permission: Permissions.Roles.View, keywords: 'permissions access rights' },
      { title: 'Sidebar design', what: 'Which pages the menu shows and in what order.', scope: 'company', route: '/app/settings/sidebar', icon: 'lucidePanelLeft', permission: Permissions.Menu.Design, keywords: 'menu navigation' },
    ],
  },
  {
    title: 'Sales & tax', description: 'How invoices are priced, checked and taxed.',
    items: [
      { title: 'Sales rules', what: 'Going past a customer’s credit limit or selling below cost: warn or block. The price list new invoices start on.', scope: 'company', route: '/app/sales/settings', icon: 'lucideListChecks', permission: Permissions.Sales.View, keywords: 'credit limit below cost price list retail wholesale dealer' },
      { title: 'Price policy', what: 'Agreed item rates per customer, in dated versions; the one in force fills the invoice rates.', scope: 'company', route: '/app/sales/price-policy', icon: 'lucideHandshake', permission: Permissions.Sales.View, keywords: 'customer rate agreement contract price version' },
      { title: 'Sales tax', what: 'Whether tax is charged, its rates and from which date each applies.', scope: 'company', route: '/app/accounts/setup/tax', icon: 'lucidePercent', permission: Permissions.Accounts.View, keywords: 'gst vat rate' },
    ],
  },
  {
    title: 'Stock & products', description: 'Where goods are kept and how products are described.',
    items: [
      { title: 'Stores (godowns)', what: 'The stores of each branch that goods are received into and sold from.', scope: 'store', route: '/app/stock/stores', icon: 'lucideWarehouse', permission: Permissions.Stock.View, keywords: 'godown warehouse raw finished' },
      { title: 'Inventory control', what: 'Which parts the item form shows (colours & sizes, picture, alternate barcodes) and whether a new batch needs its expiry.', scope: 'company', route: '/app/products/settings', icon: 'lucideBoxes', permission: Permissions.Products.View, keywords: 'item master variants picture image barcode batch expiry switches company control' },
      { title: 'Form designer', what: 'Rename, hide, require or lock the fields of the item form, and set their order.', scope: 'company', route: '/app/products/form-designer', icon: 'lucideListChecks', permission: Permissions.Products.View, keywords: 'field caption required readonly visible layout custom form' },
      { title: 'Measurement designer', what: 'Single, dual (than × gaz) and structured (carton → box → piece) templates for item units.', scope: 'company', route: '/app/products/measurements', icon: 'lucideRuler', permission: Permissions.Products.View, keywords: 'than gaz carton dual structured packing' },
      { title: 'Units of measure', what: 'Kg, pieces, dozens and how they convert.', scope: 'company', route: '/app/products/units', icon: 'lucideRuler', permission: Permissions.Products.View, keywords: 'uom kg pcs packing' },
      { title: 'Categories & families', what: 'How products are grouped.', scope: 'company', route: '/app/products/catalog', icon: 'lucideShapes', permission: Permissions.Products.View, keywords: 'group category family' },
      { title: 'Colours & sizes', what: 'The variant attributes products can have.', scope: 'company', route: '/app/products/variants', icon: 'lucidePalette', permission: Permissions.Products.View, keywords: 'variant attribute colour size' },
      { title: 'Barcode settings', what: 'Barcode format, label templates and label printers.', scope: 'company', route: '/app/products/barcodes', icon: 'lucideBarcode', permission: Permissions.Barcodes.View, keywords: 'label printer sticker' },
    ],
  },
  {
    title: 'Accounts', description: 'The books: years, the account tree and which accounts each document posts to.',
    items: [
      { title: 'Financial years', what: 'Year start and end, and which periods are closed for posting.', scope: 'company', route: '/app/accounts/setup/financial-years', icon: 'lucideCalendarRange', permission: Permissions.Accounts.View, keywords: 'fiscal year period close lock' },
      { title: 'Account control', what: 'Which levels, classes, countries and currencies the account tree uses, and balances on voucher prints.', scope: 'company', route: '/app/accounts/setup/control', icon: 'lucideLock', permission: Permissions.Accounts.View, keywords: 'voucher balance rules' },
      { title: 'Account mappings', what: 'Which account sales, purchases, stock and tax post to.', scope: 'company', route: '/app/accounts/setup/mappings', icon: 'lucideWaypoints', permission: Permissions.Accounts.View, keywords: 'posting ledger default accounts' },
      { title: 'Types & currencies', what: 'Account types, countries and currencies.', scope: 'company', route: '/app/accounts/setup/types-currencies', icon: 'lucideTags', permission: Permissions.Accounts.View, keywords: 'currency country type' },
      { title: 'Hierarchy levels', what: 'How many levels the account tree has and their names.', scope: 'company', route: '/app/accounts/setup/levels', icon: 'lucideLayers', permission: Permissions.Accounts.View, keywords: 'chart levels' },
      { title: 'Structure designer', what: 'Draw the account tree in one place.', scope: 'company', route: '/app/accounts/setup/designer', icon: 'lucideNetwork', permission: Permissions.Accounts.View, keywords: 'chart tree' },
    ],
  },
  {
    title: 'Your own', description: 'Only for you; nobody else’s screen changes.',
    items: [
      { title: 'Signed-in devices', what: 'Where you are signed in, and sign out of the others.', scope: 'you', route: '/app/account/sessions', icon: 'lucideLaptop', permission: null, keywords: 'sessions security logout' },
    ],
  },
];

/** /app/settings — the Settings center: every setting grouped by what it is about, with whom a change reaches. */
@Component({
  selector: 'app-settings-center-page',
  imports: [RouterLink, NgIcon, HlmBadgeImports, HlmInputImports, HlmItemImports, EmptyState, PageHeader],
  providers: [
    provideIcons({
      lucideBarcode, lucideBoxes, lucideBuilding2, lucideCalendarClock, lucideCalendarRange, lucideHash, lucideLaptop, lucideLayers, lucideListChecks, lucideLock,
      lucideMapPinned, lucideNetwork, lucidePalette, lucidePanelLeft, lucidePercent, lucidePrinter, lucideRuler, lucideShapes,
      lucideHandshake, lucideShieldCheck, lucideTags, lucideUsers, lucideWarehouse, lucideWaypoints,
    }),
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Settings" description="Everything you can set up, in one place. Each card says what it controls and who a change affects.">
      <input hlmInput type="search" class="w-full sm:w-72" placeholder="Search settings, e.g. credit limit" aria-label="Search settings"
        [value]="search()" (input)="search.set($any($event.target).value)" />
    </app-page-header>

    @for (g of groups(); track g.title) {
      <section class="flex flex-col gap-3" [attr.aria-labelledby]="'settings-' + $index">
        <div>
          <h2 class="text-base font-semibold" [id]="'settings-' + $index">{{ g.title }}</h2>
          <p class="text-muted-foreground text-sm">{{ g.description }}</p>
        </div>
        <div class="grid gap-3 md:grid-cols-2 2xl:grid-cols-3">
          @for (s of g.items; track s.route) {
            <a hlmItem variant="outline" class="bg-card items-start" [routerLink]="s.route" [attr.data-testid]="'setting-' + s.route">
              <div hlmItemMedia class="bg-accent text-primary size-9 rounded-lg"><ng-icon [name]="s.icon" /></div>
              <div hlmItemContent>
                <div hlmItemTitle>{{ s.title }}</div>
                <p hlmItemDescription>{{ s.what }}</p>
                <p class="text-muted-foreground mt-1 flex flex-wrap items-center gap-2 text-xs">
                  <span hlmBadge variant="secondary">{{ scopes[s.scope].label }}</span>
                  <span>Affects: {{ scopes[s.scope].who }}</span>
                </p>
              </div>
            </a>
          }
        </div>
      </section>
    } @empty {
      <app-empty-state icon="lucideSearchX" title="No setting matches" [description]="'Nothing found for “' + search() + '”. Try another word.'" />
    }
  `,
})
export class SettingsCenterPage {
  private readonly permissions = inject(PermissionService);
  protected readonly scopes = SCOPES;
  protected readonly search = signal('');

  /** Only the settings this user may open; the search matches title, description and keywords. */
  protected readonly groups = computed(() => {
    const term = this.search().trim().toLowerCase();
    return GROUPS.map((g) => ({
      ...g,
      items: g.items.filter((s) => (!s.permission || this.permissions.can(s.permission)())
        && (!term || `${s.title} ${s.what} ${s.keywords ?? ''}`.toLowerCase().includes(term))),
    })).filter((g) => g.items.length > 0);
  });
}
