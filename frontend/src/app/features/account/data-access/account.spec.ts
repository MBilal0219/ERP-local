import { describe, expect, it } from 'vitest';
import { timeAgo } from '../../../shared/pipes/time-ago';
import { deviceTitle } from './account.api';

describe('deviceTitle', () => {
  it('names browser and system, or whichever is known', () => {
    expect(deviceTitle({ browser: 'Chrome', os: 'Windows' })).toBe('Chrome on Windows');
    expect(deviceTitle({ browser: 'Safari', os: null })).toBe('Safari');
    expect(deviceTitle({ browser: null, os: null })).toBe('Unknown device');
  });
});

describe('timeAgo', () => {
  const now = Date.parse('2026-11-28T12:00:00Z');
  const ago = (ms: number) => new Date(now - ms).toISOString();
  it('reads naturally for recent moments', () => {
    expect(timeAgo(ago(20_000), now)).toBe('just now');
    expect(timeAgo(ago(60_000), now)).toBe('1 minute ago');
    expect(timeAgo(ago(5 * 60_000), now)).toBe('5 minutes ago');
    expect(timeAgo(ago(3 * 3_600_000), now)).toBe('3 hours ago');
    expect(timeAgo(ago(30 * 3_600_000), now)).toBe('yesterday');
    expect(timeAgo(ago(4 * 86_400_000), now)).toBe('4 days ago');
  });
  it('shows the date after a week', () => {
    expect(timeAgo('2026-11-01T09:00:00Z', now)).toBe('01-Nov-2026');
  });
});
