import { DestroyRef, Directive, ElementRef, afterNextRender, inject } from '@angular/core';
import { NgIcon } from '@ng-icons/core';

import { ANIMATED_ICONS } from './animated-icons';

/** The item an icon belongs to: pointing at or focusing any of it plays the icon (nexa-bee's useHoverAnimation). */
const ITEM = 'a, button, [role^="menuitem"], [role="option"], label, summary';

/**
 * `<ng-icon name="lucidePlus" animate />`: the icon plays its Animate UI motion while its whole item (the
 * button, link or menu item around it) is pointed at or focused. Spartan's sizes keep working, as it is
 * still an `ng-icon`. A touch does not count as pointing, and nothing moves under reduced motion (CSS).
 *
 * Use it on controls a person points at: navigation, menus, action buttons. Status, legend and empty-state
 * icons stay still.
 */
@Directive({ selector: 'ng-icon[animate]' })
export class AnimateIcon {
  constructor() {
    const host = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
    const icon = inject(NgIcon);

    // ng-icons draws a fresh <svg> whenever the name changes; give each one its animated drawing.
    const draw = () => {
      const svg = host.querySelector(':scope > svg');
      if (!svg || svg.hasAttribute('data-ai-drawn')) return;
      const name = String(icon.name() ?? '');
      const body = ANIMATED_ICONS[name];
      host.setAttribute('data-ai', body ? name : 'fallback');
      // A constant from animated-icons.ts, never user input.
      if (body) svg.innerHTML = body;
      svg.setAttribute('data-ai-drawn', '');
    };
    const observer = new MutationObserver(draw);

    const play = (event: Event) => {
      if ((event as PointerEvent).pointerType === 'touch') return;
      host.setAttribute('data-ai-play', '');
    };
    const stop = () => host.removeAttribute('data-ai-play');
    let item: Element = host;

    afterNextRender(() => {
      draw();
      observer.observe(host, { childList: true });
      item = host.closest(ITEM) ?? host;
      item.addEventListener('pointerenter', play);
      item.addEventListener('pointerleave', stop);
      item.addEventListener('focusin', play);
      item.addEventListener('focusout', stop);
    });

    inject(DestroyRef).onDestroy(() => {
      observer.disconnect();
      item.removeEventListener('pointerenter', play);
      item.removeEventListener('pointerleave', stop);
      item.removeEventListener('focusin', play);
      item.removeEventListener('focusout', stop);
    });
  }
}
