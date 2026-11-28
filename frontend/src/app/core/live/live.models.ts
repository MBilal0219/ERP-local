/** One change notification from /api/hubs/live. Ids only — pages re-fetch through the normal API. */
export interface LiveEvent {
  topic: string;
  ids: string[];
  at: string;
}

/** idle = no tenant session (logged out or platform admin); offline = gave up for now, still retrying in the background. */
export type LiveState = 'idle' | 'connecting' | 'live' | 'reconnecting' | 'offline';

export const LiveTopics = {
  users: 'users.changed',
  roles: 'roles.changed',
  plazas: 'plazas.changed',
  dashboard: 'dashboard.changed',
  anyChange: '*.changed',
  /** Raised locally after a reconnect: events may have been missed, so every subscriber re-fetches. */
  reconnected: 'live.reconnected',
} as const;

/** `*` matches any run of characters ("*.changed", "users.*"). */
export function topicMatches(pattern: string, topic: string): boolean {
  if (!pattern.includes('*')) return pattern === topic;
  const escape = (part: string) => part.replace(/[.+?^${}()|[\]\\]/g, '\\$&');
  return new RegExp(`^${pattern.split('*').map(escape).join('.*')}$`).test(topic);
}

/** Seconds until the JWT expires (0 when unreadable). Reads only the public payload; the server validates. */
export function tokenSecondsLeft(token: string): number {
  try {
    const payload = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    const exp = JSON.parse(atob(payload)).exp as number;
    return Math.max(0, exp - Date.now() / 1000);
  } catch {
    return 0;
  }
}
