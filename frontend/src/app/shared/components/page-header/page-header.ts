import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** Page title + optional description; actions are projected (`<app-page-header ...><button hlmBtn>…</button></app-page-header>`). */
@Component({
  selector: 'app-page-header',
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './page-header.html',
})
export class PageHeader {
  readonly title = input.required<string>();
  readonly description = input<string | null>(null);
}
