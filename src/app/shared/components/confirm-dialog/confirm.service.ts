import { inject, Injectable } from '@angular/core';
import { HlmDialogService } from '@spartan-ng/helm/dialog';
import { firstValueFrom, map, Observable } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { problemMessage } from '../../../core/http/problem';
import { ConfirmDialog, ConfirmOptions } from './confirm-dialog';

export interface DeleteOptions {
  /** What is deleted, e.g. `role "Clerk"` → title `Delete role "Clerk"?`. */
  what: string;
  /** Consequence shown in the popup. */
  description?: string;
  request: () => Observable<unknown>;
  /** Toast after success. */
  success: string;
  confirmLabel?: string;
}

/** `if (await confirm.ask({ title, description, destructive: true })) { … }` */
@Injectable({ providedIn: 'root' })
export class ConfirmService {
  private readonly dialogs = inject(HlmDialogService);

  ask(options: ConfirmOptions): Promise<boolean> {
    const ref = this.dialogs.open<boolean, ConfirmOptions>(ConfirmDialog, { context: options, contentClass: 'sm:max-w-md' });
    return firstValueFrom(ref.closed$.pipe(map((result) => result === true)));
  }

  /**
   * The ONE delete flow for every module: confirm popup → request → success toast, or the API's reason as an
   * error toast (e.g. "still has 2 tenants"). Resolves true only when the record was deleted — refresh or leave then.
   */
  async remove(options: DeleteOptions): Promise<boolean> {
    const confirmed = await this.ask({
      title: `Delete ${options.what}?`,
      description: options.description ?? 'This cannot be undone.',
      confirmLabel: options.confirmLabel ?? 'Delete',
      destructive: true,
    });
    if (!confirmed) return false;
    try {
      await firstValueFrom(options.request());
      toast.success(options.success);
      return true;
    } catch (error) {
      toast.error(problemMessage(error));
      return false;
    }
  }
}
