import { describe, expect, it } from 'vitest';
import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePlus, lucideStore } from '@ng-icons/lucide';

import { AnimateIcon } from './animate-icon';

@Component({
  imports: [NgIcon, AnimateIcon],
  providers: [provideIcons({ lucidePlus, lucideStore })],
  template: `<button type="button"><span>Add</span><ng-icon animate [name]="name()" /></button>`,
})
class Host {
  readonly name = signal('lucidePlus');
}

const pointer = (type: string, pointerType = 'mouse') => {
  const event = new Event(type);
  Object.defineProperty(event, 'pointerType', { value: pointerType });
  return event;
};

async function render() {
  const fixture = TestBed.createComponent(Host);
  await fixture.whenStable();
  const root = fixture.nativeElement as HTMLElement;
  return { fixture, button: root.querySelector('button')!, icon: root.querySelector('ng-icon')! };
}

describe('AnimateIcon', () => {
  it("draws the icon's animated parts and names it", async () => {
    const { icon } = await render();
    expect(icon.getAttribute('data-ai')).toBe('lucidePlus');
    expect(icon.querySelectorAll('svg .ai-plus-1, svg .ai-plus-2')).toHaveLength(2);
  });

  it('plays while the whole button is pointed at or focused, not on touch', async () => {
    const { button, icon } = await render();
    button.dispatchEvent(pointer('pointerenter', 'touch'));
    expect(icon.hasAttribute('data-ai-play')).toBe(false);
    button.dispatchEvent(pointer('pointerenter'));
    expect(icon.hasAttribute('data-ai-play')).toBe(true);
    button.dispatchEvent(pointer('pointerleave'));
    expect(icon.hasAttribute('data-ai-play')).toBe(false);
    button.dispatchEvent(new FocusEvent('focusin'));
    expect(icon.hasAttribute('data-ai-play')).toBe(true);
    button.dispatchEvent(new FocusEvent('focusout'));
    expect(icon.hasAttribute('data-ai-play')).toBe(false);
  });

  it('falls back to the pop for an icon without its own motion, also after the name changes', async () => {
    const { fixture, icon } = await render();
    fixture.componentInstance.name.set('lucideStore');
    await fixture.whenStable();
    await new Promise((r) => setTimeout(r));
    expect(icon.getAttribute('data-ai')).toBe('fallback');
  });
});
