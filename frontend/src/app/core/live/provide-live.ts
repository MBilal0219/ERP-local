import { inject, provideEnvironmentInitializer } from '@angular/core';
import { LiveService } from './live.service';
import { LiveSessionSync } from './live-session-sync';

/**
 * Creates LiveService at startup so it follows the auth session (connect after login, stop on logout / tenant switch),
 * and LiveSessionSync so the session's own permissions and status update live.
 */
export const provideLive = () =>
  provideEnvironmentInitializer(() => {
    inject(LiveService);
    inject(LiveSessionSync);
  });
