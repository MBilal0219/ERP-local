import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, Router, RouterLink } from '@angular/router';
import { filter, map, startWith } from 'rxjs';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronRight } from '@ng-icons/lucide';
import { HlmBreadcrumbImports } from '@spartan-ng/helm/breadcrumb';

interface Crumb {
  label: string;
  url: string;
}

/** Built from `data: { breadcrumb: '…' }` on the active route chain. */
@Component({
  selector: 'app-breadcrumbs',
  imports: [RouterLink, NgIcon, HlmBreadcrumbImports],
  providers: [provideIcons({ lucideChevronRight })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './breadcrumbs.html',
})
export class Breadcrumbs {
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  protected readonly crumbs = toSignal(
    this.router.events.pipe(
      filter((e) => e instanceof NavigationEnd),
      startWith(null),
      map(() => this.build()),
    ),
    { initialValue: [] as Crumb[] },
  );

  private build(): Crumb[] {
    const crumbs: Crumb[] = [];
    let route: ActivatedRoute | null = this.route.root;
    let url = '';
    while (route) {
      const segment = route.snapshot.url.map((s) => s.path).join('/');
      if (segment) url += `/${segment}`;
      const label = route.snapshot.data['breadcrumb'] as string | undefined;
      if (label && crumbs.at(-1)?.label !== label) crumbs.push({ label, url: url || '/' });
      route = route.firstChild;
    }
    return crumbs;
  }
}
