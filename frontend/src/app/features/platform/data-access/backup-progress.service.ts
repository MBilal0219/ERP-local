import { DestroyRef, inject, Injectable, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { LiveService } from '../../../core/live/live.service';
import { LiveTopics } from '../../../core/live/live.models';
import { BackupProgress, BackupRun, BackupsApi } from './backups.api';

const POLL_MS = 1000;

/**
 * The backup the progress window shows, on every platform screen. The server runs the backup; this polls its status
 * once a second while one runs (a live "backups.changed" event, or "Backup now", starts the polling), so the window
 * survives page changes and reloads.
 */
@Injectable({ providedIn: 'root' })
export class BackupProgressService {
  private readonly api = inject(BackupsApi);
  private timer: ReturnType<typeof setTimeout> | null = null;
  private watching = false;
  private seq = 0;

  readonly progress = signal<BackupProgress | null>(null);
  /** The backup that just ended while this tab watched it: the window shows it until closed. */
  readonly finished = signal<BackupRun | null>(null);
  readonly minimized = signal(false);
  /** Bumps when a backup ends or the list changed elsewhere: the Backups page re-reads its list. */
  readonly changed = signal(0);

  constructor() {
    inject(LiveService).on(LiveTopics.backups).pipe(takeUntilDestroyed(inject(DestroyRef))).subscribe(() => {
      this.changed.update((n) => n + 1);
      void this.poll();
    });
  }

  /** The platform shell calls this once: a backup already running (started elsewhere, or before a reload) shows up. */
  watch(): void {
    void this.poll();
  }

  async start(): Promise<void> {
    await firstValueFrom(this.api.start());
    this.finished.set(null);
    this.minimized.set(false);
    toast.info('Backup started', { description: 'You can keep working. Progress shows at the bottom left.' });
    void this.poll();
  }

  dismiss(): void {
    this.finished.set(null);
  }

  private async poll(): Promise<void> {
    if (this.timer) clearTimeout(this.timer);
    this.timer = null;
    const seq = ++this.seq;
    let status;
    try {
      status = await firstValueFrom(this.api.status());
    } catch {
      if (seq !== this.seq) return;
      if (this.watching) this.timer = setTimeout(() => void this.poll(), POLL_MS * 3);   // server restarting: try again
      return;
    }
    if (seq !== this.seq) return;   // a newer poll answers
    if (status.progress.running) {
      if (!this.watching) this.minimized.set(false);
      this.watching = true;
      this.progress.set(status.progress);
      this.timer = setTimeout(() => void this.poll(), POLL_MS);
      return;
    }
    this.progress.set(null);
    if (!this.watching) return;
    this.watching = false;
    this.changed.update((n) => n + 1);
    const run = status.lastRun;
    if (!run) return;
    this.finished.set(run);
    if (run.status === 'failed') toast.error('Backup failed', { description: run.error ?? undefined });
    else if (run.driveError) toast.warning('Backup saved, but not in Google Drive', { description: run.driveError });
    else if (run.trigger === 'manual') toast.success('Backup finished', { description: run.fileName ?? undefined });
  }
}
