import { CdkMenuTrigger } from '@angular/cdk/menu';
import { DOCUMENT } from '@angular/common';
import { DestroyRef, Directive, ElementRef, inject, Injectable } from '@angular/core';

/** Grace period for the pointer to cross the gap between the rail and the menu (or a menu and its sub-menu). */
const CLOSE_DELAY_MS = 250;

/**
 * Hover state shared by the icon-rail triggers and their menus. The menu stays open while the pointer is on its
 * trigger or on any of its menus (sub-menus included); it closes a moment after the pointer leaves all of them.
 */
@Injectable()
export class FlyoutHover {
  private current: CdkMenuTrigger | null = null;
  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    // A menu opened by hover holds no focus, so the CDK menu never sees Esc: close it from the document.
    const doc = inject(DOCUMENT);
    const onKey = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && this.current?.isOpen()) {
        this.stay();
        this.current.close();
        this.current = null;
      }
    };
    doc.addEventListener('keydown', onKey);
    inject(DestroyRef).onDestroy(() => doc.removeEventListener('keydown', onKey));
  }

  enter(trigger: CdkMenuTrigger): void {
    this.stay();
    this.current = trigger;
    trigger.open(); // the CDK menu tracker closes any other open root menu
  }

  stay(): void {
    clearTimeout(this.timer);
  }

  leave(): void {
    this.stay();
    this.timer = setTimeout(() => {
      this.current?.close();
      this.current = null;
    }, CLOSE_DELAY_MS);
  }
}

/**
 * Put beside `hlmDropdownMenuTrigger` on an icon-rail parent: hover opens its menu, and a click on a menu that is
 * already open (opened by hover) keeps it open instead of toggling it shut. Esc and an outside click still close it.
 */
@Directive({
  selector: '[appFlyoutHover]',
  host: {
    '(mouseenter)': 'hover.enter(trigger)',
    '(mouseleave)': 'hover.leave()',
  },
})
export class FlyoutHoverTrigger {
  protected readonly hover = inject(FlyoutHover);
  protected readonly trigger = inject(CdkMenuTrigger);

  constructor() {
    const el = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    // Capture runs before the CDK trigger's own click listener, so an open menu is not toggled closed.
    const keepOpen = (event: MouseEvent) => {
      if (this.trigger.isOpen()) event.stopImmediatePropagation();
    };
    el.addEventListener('click', keepOpen, true);
    inject(DestroyRef).onDestroy(() => el.removeEventListener('click', keepOpen, true));
  }
}
