import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

export interface BackupSettings {
  enabled: boolean;
  folder: string;
  /** "HH:mm", Pakistan time. */
  dailyAt: string;
  passwordSet: boolean;
  updatedAt: string | null;
  /** The server has a Google OAuth client (GoogleDrive:ClientId / ClientSecret). */
  driveConfigured: boolean;
  /** The connected Google account, or null. */
  driveEmail: string | null;
}

export interface SaveBackupSettings {
  enabled: boolean;
  folder: string;
  dailyAt: string;
  /** Empty keeps the saved password. */
  password: string;
}

export interface BackupRun {
  id: string;
  trigger: 'auto' | 'manual';
  status: 'running' | 'done' | 'failed';
  startedAt: string;
  finishedAt: string | null;
  fileName: string | null;
  sizeBytes: number | null;
  dataBytes: number | null;
  error: string | null;
  keep: boolean;
  fileExists: boolean;
  inDrive: boolean;
  /** The Google Drive upload failed (the local zip is fine). */
  driveError: string | null;
}

export interface BackupProgress {
  running: boolean;
  runId: string | null;
  step: number;
  steps: number;
  stepName: string;
  /** Whole backup, 0–100. */
  percent: number;
  stepTotalBytes: number;
  stepDoneBytes: number;
  etaSeconds: number | null;
  startedAt: string | null;
}

export interface BackupStatus {
  progress: BackupProgress;
  lastRun: BackupRun | null;
}

const BASE = '/api/platform/backups';

/** Whole-database backups (EAS platform admins only). */
@Injectable({ providedIn: 'root' })
export class BackupsApi {
  private readonly http = inject(HttpClient);

  settings(): Observable<BackupSettings> {
    return this.http.get<BackupSettings>(`${BASE}/settings`);
  }

  saveSettings(body: SaveBackupSettings): Observable<BackupSettings> {
    return this.http.put<BackupSettings>(`${BASE}/settings`, body);
  }

  status(): Observable<BackupStatus> {
    return this.http.get<BackupStatus>(`${BASE}/status`);
  }

  list(): Observable<BackupRun[]> {
    return this.http.get<BackupRun[]>(BASE);
  }

  start(): Observable<unknown> {
    return this.http.post(BASE, {});
  }

  keep(id: string, keep: boolean): Observable<BackupRun> {
    return this.http.put<BackupRun>(`${BASE}/${id}/keep`, { keep });
  }

  remove(id: string): Observable<unknown> {
    return this.http.delete(`${BASE}/${id}`);
  }

  /** The Google sign-in address to send the browser to. */
  connectDrive(): Observable<{ url: string }> {
    return this.http.post<{ url: string }>(`${BASE}/google/connect`, {});
  }

  disconnectDrive(): Observable<BackupSettings> {
    return this.http.post<BackupSettings>(`${BASE}/google/disconnect`, {});
  }

  file(id: string): Observable<Blob> {
    return this.http.get(`${BASE}/${id}/file`, { responseType: 'blob' });
  }
}

/** 1536 → "1.5 KB", 0 → "0 B". */
export function formatBytes(bytes: number | null | undefined): string {
  if (bytes == null) return '—';
  const units = ['B', 'KB', 'MB', 'GB', 'TB'];
  let value = bytes;
  let unit = 0;
  while (value >= 1024 && unit < units.length - 1) {
    value /= 1024;
    unit++;
  }
  return `${unit === 0 ? value : value.toFixed(value < 10 ? 1 : 0)} ${units[unit]}`;
}

/** 75 → "1 min 15 s", 8 → "8 s". */
export function formatSeconds(seconds: number): string {
  if (seconds < 60) return `${seconds} s`;
  const m = Math.floor(seconds / 60);
  const s = seconds % 60;
  return m < 60 ? `${m} min${s ? ` ${s} s` : ''}` : `${Math.floor(m / 60)} h ${m % 60} min`;
}
