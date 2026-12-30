import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';

/** Info: someone else did something. Success: you did it. Warning: cancelled, removed or reversed. Error: it failed. */
export type NotificationKind = 'Info' | 'Success' | 'Warning' | 'Error';

/** One line in my bell (GET /api/notifications). */
export interface NotificationItem {
  id: string;
  kind: NotificationKind;
  /** The audit action ("sale.posted"), or "request.failed". */
  action: string;
  title: string;
  body: string | null;
  /** App route of the record, e.g. /app/sales/invoices/{id}; null when there is nothing to open. */
  link: string | null;
  actorUserId: string | null;
  actorName: string | null;
  entityType: string | null;
  entityId: string | null;
  createdAt: string;
  readAt: string | null;
}

export interface NotificationPage {
  items: NotificationItem[];
  total: number;
  page: number;
  pageSize: number;
  unread: number;
  /** Unread lines that came after the bell was last opened: the badge. */
  unseen: number;
  seenAt: string | null;
}

/** My own notifications in the current company; no permission needed. */
@Injectable({ providedIn: 'root' })
export class NotificationsApi {
  private readonly http = inject(HttpClient);

  list(options: { unread?: boolean; page?: number; pageSize?: number } = {}): Observable<NotificationPage> {
    let params = new HttpParams().set('page', options.page ?? 1).set('pageSize', options.pageSize ?? 20);
    if (options.unread) params = params.set('unread', true);
    return this.http.get<NotificationPage>('/api/notifications', { params });
  }

  read(id: string): Observable<void> {
    return this.http.post<void>(`/api/notifications/${id}/read`, {});
  }

  /** The bell was opened: the badge clears, the lines stay unread. */
  seen(): Observable<void> {
    return this.http.post<void>('/api/notifications/seen', {});
  }

  readAll(): Observable<{ count: number }> {
    return this.http.post<{ count: number }>('/api/notifications/read-all', {});
  }
}
