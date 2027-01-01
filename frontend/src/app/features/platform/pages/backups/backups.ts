import { ChangeDetectionStrategy, Component, effect, inject, signal, untracked } from '@angular/core';
import { ActivatedRoute, Router } from '@angular/router';
import { FormControl } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { toast } from '@spartan-ng/brain/sonner';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideCloud, lucideDatabaseBackup } from '@ng-icons/lucide';
import { HlmButtonImports } from '@spartan-ng/helm/button';
import { HlmFieldImports } from '@spartan-ng/helm/field';
import { HlmInputImports } from '@spartan-ng/helm/input';
import { HlmSkeletonImports } from '@spartan-ng/helm/skeleton';
import { HlmSpinnerImports } from '@spartan-ng/helm/spinner';
import { HlmSwitchImports } from '@spartan-ng/helm/switch';
import { problemMessage } from '../../../../core/http/problem';
import { toastError } from '../../../../core/http/error-toast.interceptor';
import { saveBlob } from '../../../../core/print/print.service';
import { ShortcutKey } from '../../../../core/shortcuts/shortcuts';
import { ConfirmService } from '../../../../shared/components/confirm-dialog/confirm.service';
import { ActionsCell, RowAction } from '../../../../shared/components/data-grid/cells/actions-cell';
import { BadgeCell, BadgeCellValue } from '../../../../shared/components/data-grid/cells/badge-cell';
import { DataGrid } from '../../../../shared/components/data-grid/data-grid';
import { ColDef } from '../../../../shared/components/data-grid/grid-column';
import { FormErrorAlert } from '../../../../shared/components/form-error-alert/form-error-alert';
import { FormSection } from '../../../../shared/components/form-section/form-section';
import { PageHeader } from '../../../../shared/components/page-header/page-header';
import { PasswordField } from '../../../../shared/components/password-field/password-field';
import { SelectImports } from '../../../../shared/components/select/select';
import { formatAppDate } from '../../../../shared/pipes/app-date.pipe';
import { ResourceState } from '../../../../shared/util/resource-state';
import { BackupProgressService } from '../../data-access/backup-progress.service';
import { BackupRun, BackupsApi, BackupSettings, formatBytes } from '../../data-access/backups.api';

/** Every half hour of the day: value "HH:mm", label "06:30 PM". */
const TIMES = Array.from({ length: 48 }, (_, i) => {
  const h = Math.floor(i / 2);
  const m = i % 2 ? 30 : 0;
  const value = `${String(h).padStart(2, '0')}:${m ? '30' : '00'}`;
  return { value, label: `${String(h % 12 || 12).padStart(2, '0')}:${m ? '30' : '00'} ${h < 12 ? 'AM' : 'PM'}` };
});

/**
 * /platform/backups — the whole database, zipped with a password: daily at a set time, or now. Point the folder at a
 * Google Drive folder and the Drive app copies every backup online. Old backups go by themselves (7 daily, 4 weekly,
 * 12 monthly); a kept one stays forever.
 */
@Component({
  selector: 'app-backups-page',
  imports: [
    NgIcon, ShortcutKey, HlmButtonImports, HlmFieldImports, HlmInputImports, HlmSkeletonImports, HlmSpinnerImports, HlmSwitchImports,
    DataGrid, FormErrorAlert, FormSection, PageHeader, PasswordField, SelectImports,
  ],
  providers: [provideIcons({ lucideCloud, lucideDatabaseBackup })],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-page-header title="Backups" description="The whole database in a password zip: every company, every record.">
      <button hlmBtn variant="outline" type="button" [disabled]="starting() || running() || !settings()?.passwordSet" (click)="backupNow()"
        data-testid="backup-now">
        @if (starting() || running()) {
          <hlm-spinner />
        } @else {
          <ng-icon name="lucideDatabaseBackup" />
        }
        Backup now
      </button>
      <button appShortcut="mod+s" hlmBtn type="button" [disabled]="saving() || !settings()" (click)="save()" data-testid="backup-save">
        @if (saving()) {
          <hlm-spinner />
        }
        Save
      </button>
    </app-page-header>

    <div class="flex flex-col gap-4">
      <app-form-error-alert [message]="error()" title="Could not save the backup settings" />
      @if (settings(); as s) {
        <app-form-section title="Settings" description="Where backups go, when the daily one runs, and the zip password." [cols]="2">
          <div hlmField class="md:col-span-2">
            <label hlmFieldLabel for="bk-folder">Backup folder</label>
            <input hlmInput id="bk-folder" [value]="folder()" (input)="folder.set($any($event.target).value)" autocomplete="off"
              spellcheck="false" class="bidi-ltr" data-testid="bk-folder" />
            <p hlmFieldDescription>
              A full path on the server computer. With the Google Drive app installed, a folder inside it (for example
              <span class="bidi-ltr">G:\\My Drive\\EAS Backups</span>) puts every backup online too.
            </p>
          </div>
          <div hlmField>
            <span hlmFieldLabel id="bk-enabled">Daily backup</span>
            <div class="flex h-9 items-center gap-3">
              <hlm-switch aria-labelledby="bk-enabled" [checked]="enabled()" (checkedChange)="enabled.set($event)" data-testid="bk-enabled" />
              <span class="text-sm">{{ enabled() ? 'On' : 'Off' }}</span>
            </div>
          </div>
          <div hlmField>
            <label hlmFieldLabel for="bk-time">Time</label>
            <app-select selectId="bk-time" [value]="dailyAt()" (valueChange)="setTime($event)" [disabled]="!enabled()">
              @for (t of times; track t.value) {
                <app-option [value]="t.value">{{ t.label }}</app-option>
              }
            </app-select>
            <p hlmFieldDescription>Pakistan time. If the computer is off then, it runs when the app starts.</p>
          </div>
          <app-password-field [control]="password" fieldId="bk-password" autocomplete="new-password" [errors]="{}"
            [label]="s.passwordSet ? 'New password' : 'Zip password'"
            [hint]="s.passwordSet ? 'Leave empty to keep the saved password.' : '8 characters or more. Write it down: a lost password means the backups can\\'t be opened.'" />
          <app-password-field [control]="confirm" fieldId="bk-confirm" autocomplete="new-password" [errors]="{}" label="Confirm password" />
        </app-form-section>

        <app-form-section title="Google Drive" description="Upload every backup to your Google Drive, without the Drive app." [cols]="1">
          @if (!s.driveConfigured) {
            <p class="text-muted-foreground text-sm" data-testid="drive-not-configured">
              The server has no Google sign-in set up yet. Add GoogleDrive:ClientId and GoogleDrive:ClientSecret to the
              server settings (steps in docs/BACKUPS.md), restart the app, then connect here.
            </p>
          } @else if (s.driveEmail) {
            <div class="flex flex-wrap items-center gap-3" data-testid="drive-connected">
              <ng-icon name="lucideCloud" class="text-success" />
              <span class="text-sm">Connected as <span class="font-medium">{{ s.driveEmail }}</span>. Backups go to its "EAS Backups" folder.</span>
              <button hlmBtn variant="outline" size="sm" type="button" class="ms-auto" [disabled]="driveBusy()" (click)="disconnectDrive()">Disconnect</button>
            </div>
          } @else {
            <div class="flex flex-wrap items-center gap-3">
              <span class="text-muted-foreground text-sm">Not connected. Sign in with the Google account whose Drive should keep the backups.</span>
              <button hlmBtn size="sm" type="button" class="ms-auto" [disabled]="driveBusy()" (click)="connectDrive()" data-testid="drive-connect">
                @if (driveBusy()) {
                  <hlm-spinner />
                } @else {
                  <ng-icon name="lucideCloud" />
                }
                Connect Google Drive
              </button>
            </div>
          }
        </app-form-section>
      } @else {
        <hlm-skeleton class="h-64 w-full" />
      }

      <app-data-grid [search]="false" [exportable]="false"
        [rows]="runs.data()"
        [columns]="columns"
        [context]="gridContext"
        [loading]="runs.loading()"
        [error]="runs.error()"
        emptyTitle="No backups yet"
        emptyDescription="Save the settings, then press Backup now."
        (retry)="reload()"
      />
    </div>
  `,
})
export class BackupsPage {
  private readonly api = inject(BackupsApi);
  private readonly progress = inject(BackupProgressService);
  private readonly confirmService = inject(ConfirmService);

  protected readonly times = TIMES;
  protected readonly settings = signal<BackupSettings | null>(null);
  protected readonly folder = signal('');
  protected readonly enabled = signal(false);
  protected readonly dailyAt = signal('18:00');
  protected readonly password = new FormControl('', { nonNullable: true });
  protected readonly confirm = new FormControl('', { nonNullable: true });
  protected readonly saving = signal(false);
  protected readonly starting = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly driveBusy = signal(false);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);
  protected readonly running = () => this.progress.progress() !== null;
  protected readonly runs = new ResourceState<BackupRun[]>();

  protected readonly gridContext = { actionsFor: (row: BackupRun) => this.actionsFor(row) };
  protected readonly columns: ColDef<BackupRun>[] = [
    { headerName: 'When', colId: 'at', minWidth: 190, cellClass: 'bidi-ltr', valueGetter: ({ data }) => formatAppDate(data?.startedAt, true) },
    {
      headerName: 'Status', colId: 'status', minWidth: 220, sortable: false, cellRenderer: BadgeCell,
      valueGetter: ({ data }) => (data ? this.badges(data) : null),
    },
    { headerName: 'Type', colId: 'trigger', maxWidth: 120, valueGetter: ({ data }) => (data?.trigger === 'manual' ? 'Manual' : 'Daily') },
    { headerName: 'Size', colId: 'size', maxWidth: 120, type: 'rightAligned', valueGetter: ({ data }) => formatBytes(data?.sizeBytes) },
    {
      headerName: 'File', colId: 'file', minWidth: 260, tooltipValueGetter: ({ data }) => data?.error ?? data?.driveError ?? data?.fileName ?? '',
      valueGetter: ({ data }) => (data?.status === 'failed' ? data.error : data?.fileExists === false && data.status === 'done' ? 'File no longer in the folder' : data?.fileName) ?? '—',
    },
    { headerName: '', colId: 'actions', maxWidth: 70, sortable: false, cellRenderer: ActionsCell },
  ];

  constructor() {
    this.driveResult();
    void this.load();
    effect(() => {
      this.progress.changed();
      untracked(() => void this.reload(true));
    });
  }

  protected setTime(picked: unknown): void {
    if (typeof picked === 'string' && picked) this.dailyAt.set(picked);
  }

  protected reload(quiet = false): Promise<void> {
    return this.runs[quiet ? 'refresh' : 'load'](this.api.list());
  }

  protected async save(): Promise<void> {
    if (this.saving()) return;
    const typed = this.password.value;
    if (typed !== this.confirm.value) {
      this.error.set('The two passwords are not the same.');
      toast.error('Could not save the backup settings', { description: 'The two passwords are not the same.' });
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    try {
      const saved = await firstValueFrom(this.api.saveSettings({ enabled: this.enabled(), folder: this.folder(), dailyAt: this.dailyAt(), password: typed }));
      this.apply(saved);
      toast.success('Backup settings saved', { description: saved.enabled ? `Daily backup at ${this.label(saved.dailyAt)}.` : 'Daily backup is off.' });
    } catch (error) {
      this.error.set(problemMessage(error));
      toast.error('Could not save the backup settings', { description: problemMessage(error) });
    } finally {
      this.saving.set(false);
    }
  }

  protected async backupNow(): Promise<void> {
    this.starting.set(true);
    try {
      await this.progress.start();
    } catch (error) {
      toastError(error);
    } finally {
      this.starting.set(false);
    }
  }

  protected async connectDrive(): Promise<void> {
    this.driveBusy.set(true);
    try {
      location.href = (await firstValueFrom(this.api.connectDrive())).url;   // Google's page, then back here
    } catch (error) {
      toastError(error);
      this.driveBusy.set(false);
    }
  }

  protected async disconnectDrive(): Promise<void> {
    const ok = await this.confirmService.ask({
      title: 'Disconnect Google Drive?',
      description: 'New backups stay on this computer only. Backups already in Drive stay there.',
      confirmLabel: 'Disconnect',
    });
    if (!ok) return;
    this.driveBusy.set(true);
    try {
      this.settings.set(await firstValueFrom(this.api.disconnectDrive()));
      toast.success('Google Drive disconnected');
    } catch (error) {
      toastError(error);
    } finally {
      this.driveBusy.set(false);
    }
  }

  /** Back from Google: ?drive=connected|error&detail=… → a toast, then a clean address. */
  private driveResult(): void {
    const q = this.route.snapshot.queryParamMap;
    const result = q.get('drive');
    if (!result) return;
    const detail = q.get('detail') ?? undefined;
    if (result === 'connected') toast.success('Google Drive connected', { description: detail });
    else toast.error('Could not connect Google Drive', { description: detail });
    void this.router.navigate([], { queryParams: {}, replaceUrl: true });
  }

  private actionsFor(row: BackupRun): RowAction[] {
    if (row.status === 'running') return [];
    const actions: RowAction[] = [];
    if (row.status === 'done' && row.fileExists) actions.push({ label: 'Download', run: () => void this.download(row) });
    if (row.status === 'done') actions.push({ label: row.keep ? 'Stop keeping forever' : 'Keep forever', run: () => void this.toggleKeep(row) });
    actions.push({ label: 'Delete', destructive: true, run: () => void this.remove(row) });
    return actions;
  }

  private badges(row: BackupRun): BadgeCellValue[] {
    const main: BadgeCellValue =
      row.status === 'done' ? { text: 'Done', variant: 'success' }
      : row.status === 'failed' ? { text: 'Failed', variant: 'danger' }
      : { text: 'Running', variant: 'info' };
    const badges = [main];
    if (row.inDrive) badges.push({ text: 'In Drive', variant: 'info' });
    else if (row.driveError) badges.push({ text: 'Drive failed', variant: 'warning' });
    if (row.keep) badges.push({ text: 'Kept', variant: 'neutral' });
    return badges;
  }

  private async download(row: BackupRun): Promise<void> {
    try {
      saveBlob(await firstValueFrom(this.api.file(row.id)), row.fileName!);
      toast.success('Backup downloaded', { description: row.fileName ?? undefined });
    } catch (error) {
      toastError(error);
    }
  }

  private async toggleKeep(row: BackupRun): Promise<void> {
    try {
      await firstValueFrom(this.api.keep(row.id, !row.keep));
      toast.success(row.keep ? 'Backup will be deleted by the usual rules' : 'Backup kept forever');
      void this.reload(true);
    } catch (error) {
      toastError(error);
    }
  }

  private async remove(row: BackupRun): Promise<void> {
    const deleted = await this.confirmService.remove({
      what: row.fileName ? `backup "${row.fileName}"` : 'this backup record',
      description: 'The zip is deleted from the backup folder. If the folder syncs to Google Drive, Drive moves its copy to its trash.',
      request: () => this.api.remove(row.id),
      success: 'Backup deleted',
    });
    if (deleted) void this.reload(true);
  }

  private async load(): Promise<void> {
    void this.reload();
    try {
      this.apply(await firstValueFrom(this.api.settings()));
    } catch (error) {
      this.error.set(problemMessage(error));
    }
  }

  private apply(s: BackupSettings): void {
    this.settings.set(s);
    this.folder.set(s.folder);
    this.enabled.set(s.enabled);
    this.dailyAt.set(s.dailyAt);
    this.password.setValue('');
    this.confirm.setValue('');
  }

  private label(value: string): string {
    return TIMES.find((t) => t.value === value)?.label ?? value;
  }
}
