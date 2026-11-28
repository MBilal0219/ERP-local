import { inject, provideEnvironmentInitializer } from '@angular/core';
import { LiveService } from './live.service';

/** Creates LiveService at startup so it follows the auth session (connect after login, stop on logout / tenant switch). */
export const provideLive = () => provideEnvironmentInitializer(() => void inject(LiveService));
