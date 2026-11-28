import { describe, expect, it } from 'vitest';
import { tokenSecondsLeft, topicMatches } from './live.models';

describe('topicMatches', () => {
  it('matches exact topics', () => {
    expect(topicMatches('users.changed', 'users.changed')).toBe(true);
    expect(topicMatches('users.changed', 'roles.changed')).toBe(false);
  });

  it('supports * wildcards without treating dots as regex', () => {
    expect(topicMatches('*.changed', 'plazas.changed')).toBe(true);
    expect(topicMatches('*.changed', 'dashboard.changed')).toBe(true);
    expect(topicMatches('*.changed', 'live.reconnected')).toBe(false);
    expect(topicMatches('users.*', 'usersXchanged')).toBe(false);
  });
});

describe('tokenSecondsLeft', () => {
  const token = (exp: number) => `x.${btoa(JSON.stringify({ exp })).replace(/=+$/, '')}.y`;

  it('reads exp from the payload', () => {
    const left = tokenSecondsLeft(token(Date.now() / 1000 + 600));
    expect(left).toBeGreaterThan(590);
    expect(left).toBeLessThanOrEqual(600);
  });

  it('returns 0 for expired or unreadable tokens', () => {
    expect(tokenSecondsLeft(token(1))).toBe(0);
    expect(tokenSecondsLeft('garbage')).toBe(0);
  });
});
