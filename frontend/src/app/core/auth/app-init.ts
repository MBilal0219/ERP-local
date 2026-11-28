import { inject, provideAppInitializer } from '@angular/core';
import { AuthStore } from './data-access/auth.store';

/**
 * Silent restore after a page reload: the access token was only in memory, so ask for a new one
 * with the httpOnly refresh cookie, then load /me. Guards run after this has settled.
 */
export const provideAuthInitializer = () => provideAppInitializer(() => inject(AuthStore).restore());
