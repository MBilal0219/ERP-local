import { TestBed } from '@angular/core/testing';
import { comboOf, Shortcuts } from './shortcuts';

const key = (init: KeyboardEventInit) => new KeyboardEvent('keydown', { bubbles: true, cancelable: true, ...init });

describe('shortcuts', () => {
  it('names the keys the same on every keyboard', () => {
    expect(comboOf(key({ key: 's', code: 'KeyS', ctrlKey: true }))).toBe('mod+s');
    expect(comboOf(key({ key: '®', code: 'KeyR', altKey: true }))).toBe('alt+r');   // Alt+R on a Mac types ®
    expect(comboOf(key({ key: '?', code: 'Slash', shiftKey: true }))).toBe('?');
    expect(comboOf(key({ key: 'Z', code: 'KeyZ', metaKey: true, shiftKey: true }))).toBe('mod+shift+z');
    expect(comboOf(key({ key: 'Enter', code: 'Enter', ctrlKey: true }))).toBe('mod+enter');
  });

  it('runs the newest match; single keys wait while a field is typed in', () => {
    const keys = TestBed.inject(Shortcuts);
    const calls: string[] = [];
    const offOld = keys.add([{ keys: 'alt+n', label: 'old', run: () => void calls.push('old') }]);
    const off = keys.add([{ keys: 'alt+n', label: 'new', run: () => void calls.push('new') }, { keys: '?', label: 'help', run: () => void calls.push('help') }]);
    const input = document.body.appendChild(document.createElement('input'));

    const alt = key({ key: 'n', code: 'KeyN', altKey: true });
    input.dispatchEvent(alt);
    input.dispatchEvent(key({ key: '?', code: 'Slash', shiftKey: true }));
    document.body.dispatchEvent(key({ key: '?', code: 'Slash', shiftKey: true }));
    expect(calls).toEqual(['new', 'help']);
    expect(alt.defaultPrevented).toBe(true);

    off();
    document.body.dispatchEvent(key({ key: 'n', code: 'KeyN', altKey: true }));
    expect(calls.at(-1)).toBe('old');
    offOld();
    input.remove();
  });
});
