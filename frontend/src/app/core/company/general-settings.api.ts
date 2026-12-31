import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { DateSettings } from '../../shared/pipes/app-date.pipe';

/** GET/PUT /api/settings/general — the company's General settings. Anyone signed in reads; Settings.Manage saves. */
@Injectable({ providedIn: 'root' })
export class GeneralSettingsApi {
  private readonly http = inject(HttpClient);

  get(): Observable<DateSettings> {
    return this.http.get<DateSettings>('/api/settings/general');
  }

  save(body: DateSettings): Observable<DateSettings> {
    return this.http.put<DateSettings>('/api/settings/general', body);
  }
}
