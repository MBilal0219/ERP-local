/** One change notification from /api/hubs/live. Ids only — pages re-fetch through the normal API. */
export interface LiveEvent {
  topic: string;
  ids: string[];
  at: string;
}

/** idle = no session (logged out); offline = gave up for now, still retrying in the background. */
export type LiveState = 'idle' | 'connecting' | 'live' | 'reconnecting' | 'offline';

export const LiveTopics = {
  // tenant sessions
  users: 'users.changed',
  roles: 'roles.changed',
  branches: 'branches.changed',
  accounts: 'accounts.changed',
  parties: 'parties.changed',
  vouchers: 'vouchers.changed',
  cheques: 'cheques.changed',
  series: 'series.changed',
  units: 'units.changed',
  products: 'products.changed',
  /** A code, the barcode rules or the company logo changed (module 06b). */
  barcodes: 'barcodes.changed',
  /** The letterhead, the logo or a document's print settings changed (module 01d). */
  print: 'print.changed',
  stores: 'stores.changed',
  /** Stock moved: a stock document, batch or ledger row was written. */
  stock: 'stock.changed',
  /** A purchase was saved, posted or cancelled. */
  purchases: 'purchases.changed',
  /** A sale invoice was saved, posted or cancelled, or the sales rules changed. */
  sales: 'sales.changed',
  /** A production order was planned, issued, finished or cancelled. */
  production: 'production.changed',
  fiscal: 'fiscal.changed',
  audit: 'audit.changed',
  /** A role's permissions changed: every member re-reads its own permissions (menu, buttons, guards). */
  permissions: 'permissions.changed',
  /** A sidebar layout (company or role) was saved, published or removed. */
  menu: 'menu.changed',
  /** The tenant itself changed (name, status): re-read the session; a suspension signs members out. */
  tenant: 'tenant.changed',
  dashboard: 'dashboard.changed',
  /** My bell: a notification arrived for me or was read (ids = notification ids). */
  notifications: 'notifications.changed',
  // the signed-in user's own account (any session type)
  /** Account, membership or roles changed: re-read /me; a deactivation signs the user out. */
  me: 'me.changed',
  /** A sign-in session of this user started, refreshed or ended (ids = session ids). */
  sessions: 'sessions.changed',
  // platform sessions
  organizations: 'organizations.changed',
  tenants: 'tenants.changed',
  /** A database backup started, finished or failed, or one was deleted. */
  backups: 'backups.changed',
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
