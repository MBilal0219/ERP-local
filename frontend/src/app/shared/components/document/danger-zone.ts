import { booleanAttribute, ChangeDetectionStrategy, Component, ElementRef, effect, inject, input, model, output, signal, viewChild } from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideBan, lucideTriangleAlert } from '@ng-icons/lucide';
import { HlmAlertImports } from '@spartan-ng/helm/alert';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmCardImports } from '@spartan-ng/helm/card';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { today } from '../../../features/accounts/util/accounts.util';
import { AppDatePipe } from '../../pipes/app-date.pipe';
import { AppDatePicker } from '../date-picker/date-picker';

/**
 * The bottom section of a document's detail page that holds what cannot be undone (cancel, reverse, delete a draft).
 * `<app-danger-zone><app-danger-action …>What it does.</app-danger-action></app-danger-zone>`; the page shows only the
 * actions the server allows and the user may do.
 */
@Component({
  selector: 'app-danger-zone',
  imports: [NgIcon, HlmCardImports],
  providers: [provideIcons({ lucideTriangleAlert })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <section hlmCard class="ring-destructive/30! gap-0! py-0!" aria-labelledby="danger-zone-title" data-testid="danger-zone">
      <header class="bg-destructive/5 border-destructive/20 flex items-start gap-3 border-b px-6 py-4">
        <ng-icon name="lucideTriangleAlert" class="text-destructive mt-0.5 shrink-0 text-base" aria-hidden="true" />
        <div class="flex flex-col gap-0.5">
          <h2 id="danger-zone-title" class="text-destructive font-semibold">Danger zone</h2>
          <p class="text-muted-foreground text-sm">These change stock or accounts. They are kept in the history and cannot be undone from here.</p>
        </div>
      </header>
      <div class="divide-destructive/15 flex flex-col divide-y"><ng-content /></div>
    </section>
  `,
})
export class DangerZone {}

export interface DangerConfirm {
  date: string;
  reason: string;
}

/** One action of the danger zone: a row that opens, in place, to a date and a reason, and runs only on the second click. */
@Component({
  selector: 'app-danger-action',
  imports: [AppDatePicker, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSpinnerImports],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { class: 'flex flex-col gap-4 px-6 py-4' },
  template: `
    <div class="flex flex-wrap items-center justify-between gap-3">
      <div class="flex min-w-0 flex-col gap-0.5">
        <h3 class="font-medium">{{ title() }}</h3>
        <p class="text-muted-foreground text-sm"><ng-content /></p>
        @if (blocked(); as why) {
          <p class="text-warning text-sm" [attr.data-testid]="testId() + '-blocked'">{{ why }}</p>
        }
      </div>
      @if (!blocked() && !open()) {
        <button hlmBtn variant="outline" type="button" class="text-destructive hover:text-destructive border-destructive/40 shrink-0"
          (click)="open.set(true)" [attr.data-testid]="testId() + '-open'">{{ actionLabel() }}…</button>
      }
    </div>
    @if (open() && !blocked()) {
      <div class="bg-destructive/5 grid items-end gap-3 rounded-lg p-4 md:grid-cols-12">
        @if (withDate()) {
          <div hlmField class="md:col-span-3">
            <label hlmFieldLabel [for]="testId() + '-date'">Date</label>
            <app-date-picker [inputId]="testId() + '-date'" [value]="date()" [min]="minDate()" (valueChange)="date.set($event)" />
          </div>
        }
        @if (withReason()) {
          <div hlmField [class]="withDate() ? 'md:col-span-5' : 'md:col-span-8'">
            <label hlmFieldLabel [for]="testId() + '-reason'">Reason</label>
            <input #reasonBox hlmInput [id]="testId() + '-reason'" [attr.maxlength]="maxReason()" autocomplete="off" [value]="reason()"
              (input)="reason.set($any($event.target).value)" (keydown.enter)="confirm()" />
          </div>
        }
        <div class="flex gap-2 md:col-span-4" [class.md:col-span-12]="!withDate() && !withReason()">
          <button hlmBtn variant="outline" type="button" class="flex-1" [disabled]="busy()" (click)="open.set(false)">Keep it</button>
          <button hlmBtn variant="destructive" type="button" class="flex-1" [disabled]="!ready()" (click)="confirm()" [attr.data-testid]="testId()">
            @if (busy()) {
              <hlm-spinner />
            }
            {{ actionLabel() }}
          </button>
        </div>
      </div>
    }
  `,
})
export class DangerAction {
  readonly title = input.required<string>();
  readonly actionLabel = input.required<string>();
  /** Why it cannot be done now (shown instead of the button), or null. */
  readonly blocked = input<string | null>(null);
  readonly withDate = input(true, { transform: booleanAttribute });
  readonly withReason = input(true, { transform: booleanAttribute });
  readonly minDate = input<string | null>(null);
  readonly maxReason = input(300);
  readonly busy = input(false, { transform: booleanAttribute });
  readonly testId = input.required<string>();
  /** Opened by the user, or by the page (the list's "Cancel…" lands with #cancel). */
  readonly open = model(false);
  readonly confirmed = output<DangerConfirm>();

  protected readonly date = signal(today());
  protected readonly reason = signal('');
  private readonly reasonBox = viewChild<ElementRef<HTMLInputElement>>('reasonBox');

  protected ready(): boolean {
    return !this.busy() && (!this.withDate() || !!this.date()) && (!this.withReason() || !!this.reason().trim());
  }

  constructor() {
    const host = inject(ElementRef<HTMLElement>);
    effect(() => {
      const box = this.reasonBox();
      if (!box) return;
      box.nativeElement.focus();
      host.nativeElement.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
    });
  }

  protected confirm(): void {
    if (this.ready()) this.confirmed.emit({ date: this.date(), reason: this.reason().trim() });
  }
}


/** The note at the top of a cancelled or reversed document: when and why. */
@Component({
  selector: 'app-doc-cancelled',
  imports: [NgIcon, HlmAlertImports, AppDatePipe],
  providers: [provideIcons({ lucideBan })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div hlmAlert variant="destructive" data-testid="doc-cancelled">
      <ng-icon name="lucideBan" />
      <h2 hlmAlertTitle>{{ label() }}{{ date() ? ' on ' + (date() | appDate) : '' }}</h2>
      @if (reason()) {
        <div hlmAlertDescription>{{ reason() }}</div>
      }
      <ng-content />
    </div>
  `,
})
export class DocCancelled {
  readonly label = input('Cancelled');
  readonly date = input<string | null>(null);
  readonly reason = input<string | null>(null);
}

export const DangerZoneImports = [DangerZone, DangerAction, DocCancelled] as const;
