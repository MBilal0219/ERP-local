import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { RouterLink } from '@angular/router';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideChevronUp, lucideCircleAlert, lucideCircleCheck, lucideDatabaseBackup, lucideDownload, lucideMinus, lucideX } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmProgressImports } from '@spartan-ng/helm/progress';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { saveBlob } from '../../../../core/print/print.service';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { BackupProgressService } from '../../data-access/backup-progress.service';
import { BackupsApi, formatBytes, formatSeconds } from '../../data-access/backups.api';

/**
 * The backup window at the bottom (inline-start) corner of every platform screen: steps, bytes, time left; then the
 * result with a download. Notification toasts own the other corner.
 */
@Component({
  selector: 'app-backup-progress',
  imports: [DecimalPipe, RouterLink, NgIcon, HlmButtonImports, HlmProgressImports, HlmSpinnerImports],
  providers: [provideIcons({ lucideChevronUp, lucideCircleAlert, lucideCircleCheck, lucideDatabaseBackup, lucideDownload, lucideMinus, lucideX })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (p(); as p) {
      @if (svc.minimized()) {
        <button hlmBtn variant="outline" type="button" class="bg-card fixed start-4 bottom-4 z-40 shadow-lg" (click)="svc.minimized.set(false)"
          aria-label="Show backup progress" data-testid="backup-progress-pill">
          <hlm-spinner />
          Backup {{ p.percent | number: '1.0-0' }}%
          <ng-icon name="lucideChevronUp" />
        </button>
      } @else {
        <section class="bg-card text-card-foreground fixed start-4 bottom-4 z-40 flex w-80 flex-col gap-3 rounded-lg border p-4 shadow-lg"
          role="status" aria-live="polite" data-testid="backup-progress">
          <header class="flex items-center gap-2">
            <ng-icon name="lucideDatabaseBackup" class="text-primary" />
            <h2 class="flex-1 text-sm font-medium">Backing up the database</h2>
            <button hlmBtn variant="ghost" size="icon-sm" type="button" aria-label="Minimize" (click)="svc.minimized.set(true)">
              <ng-icon name="lucideMinus" />
            </button>
          </header>
          <div class="flex items-center gap-3">
            <hlm-progress class="flex-1" [value]="p.step === 0 ? null : p.percent" aria-label="Backup progress">
              <hlm-progress-indicator />
            </hlm-progress>
            <span class="w-10 text-end text-sm font-medium tabular-nums">{{ p.percent | number: '1.0-0' }}%</span>
          </div>
          <dl class="text-muted-foreground grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-xs">
            <dt>Step</dt>
            <dd class="text-foreground text-end">{{ p.step === 0 ? 'Starting…' : p.step + ' of ' + p.steps + ' · ' + p.stepName }}</dd>
            @if (p.stepTotalBytes > 0) {
              <dt>Done</dt>
              <dd class="text-foreground text-end tabular-nums" data-testid="backup-progress-bytes">
                {{ bytes(p.stepDoneBytes) }} of {{ bytes(p.stepTotalBytes) }} · {{ bytes(p.stepTotalBytes - p.stepDoneBytes) }} left
              </dd>
            }
            <dt>Time left</dt>
            <dd class="text-foreground text-end tabular-nums">{{ p.etaSeconds == null ? 'Estimating…' : 'About ' + seconds(p.etaSeconds) }}</dd>
          </dl>
        </section>
      }
    } @else if (svc.finished(); as run) {
      <section class="bg-card text-card-foreground fixed start-4 bottom-4 z-40 flex w-80 flex-col gap-3 rounded-lg border p-4 shadow-lg"
        role="status" aria-live="polite" data-testid="backup-result">
        <header class="flex items-center gap-2">
          @if (run.status === 'done') {
            <ng-icon name="lucideCircleCheck" class="text-success" />
            <h2 class="flex-1 text-sm font-medium">Backup finished</h2>
          } @else {
            <ng-icon name="lucideCircleAlert" class="text-destructive" />
            <h2 class="flex-1 text-sm font-medium">Backup failed</h2>
          }
          <button hlmBtn variant="ghost" size="icon-sm" type="button" aria-label="Close" (click)="svc.dismiss()">
            <ng-icon name="lucideX" />
          </button>
        </header>
        @if (run.status === 'done') {
          <p class="text-muted-foreground text-xs break-all">{{ run.fileName }} · {{ bytes(run.sizeBytes) }}</p>
          @if (run.inDrive) {
            <p class="text-success text-xs">Copied to Google Drive</p>
          } @else if (run.driveError) {
            <p class="text-warning text-xs">Not in Google Drive: {{ run.driveError }}</p>
          }
          <div class="flex gap-2">
            <button hlmBtn size="sm" type="button" [disabled]="downloading()" (click)="download(run.id, run.fileName!)">
              <ng-icon name="lucideDownload" />
              Download
            </button>
            <a hlmBtn size="sm" variant="outline" routerLink="/platform/backups" (click)="svc.dismiss()">All backups</a>
          </div>
        } @else {
          <p class="text-destructive text-xs">{{ run.error }}</p>
          <a hlmBtn size="sm" variant="outline" routerLink="/platform/backups" (click)="svc.dismiss()">Open backups</a>
        }
      </section>
    }
  `,
})
export class BackupProgressWindow {
  protected readonly svc = inject(BackupProgressService);
  private readonly api = inject(BackupsApi);

  protected readonly p = computed(() => this.svc.progress());
  protected readonly downloading = signal(false);
  protected readonly bytes = formatBytes;
  protected readonly seconds = formatSeconds;

  constructor() {
    this.svc.watch();
  }

  protected async download(id: string, fileName: string): Promise<void> {
    this.downloading.set(true);
    try {
      saveBlob(await firstValueFrom(this.api.file(id)), fileName);
    } catch (error) {
      toastError(error);
    } finally {
      this.downloading.set(false);
    }
  }
}
