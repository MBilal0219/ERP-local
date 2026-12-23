import { inject, Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { quietErrors } from '../../../core/http/error-toast.interceptor';
import { PaperSize, PrintDocumentKind, PrintedDocument } from '../../../core/print/print.service';
import { LetterheadDesign, PageOrientation, ReportMeta, ReportPack, ReportTemplate, ReportTheme } from './reports.model';

/** The company's letterhead: its details (`companyName` is the company's own name, used when printName is empty) and design. */
export interface Letterhead {
  companyName: string;
  printName: string | null;
  nameUr: string | null;
  tagline: string | null;
  address: string | null;
  phone: string | null;
  email: string | null;
  website: string | null;
  ntn: string | null;
  strn: string | null;
  bankDetails: string | null;
  hasLogo: boolean;
  design: LetterheadDesign;
  /** The sheet list exports print on (portrait). */
  listPaper: 'A4' | 'A5' | 'B5';
}

export type LetterheadDetails = Omit<Letterhead, 'companyName' | 'hasLogo' | 'design' | 'listPaper'>;

export interface SaveLetterhead extends LetterheadDetails {
  design: LetterheadDesign | null;
}

export interface ReportTemplateSummary {
  id: string;
  name: string;
  paper: PaperSize;
  orientation: PageOrientation;
  theme: ReportTheme;
  active: boolean;
  isDefault: boolean;
  isEmpty: boolean;
}

export interface ReportListItem {
  id: string;
  name: string;
  source: string;
  sourceLabel: string;
  moduleLabel: string;
  isSystem: boolean;
  templates: ReportTemplateSummary[];
  updatedAt: string;
  usedBy: string[];
}

export interface ReportItem {
  id: string;
  name: string;
  isSystem: boolean;
  design: ReportPack;
  updatedAt: string;
  usedBy: string[];
}

export type SampleSize = 'Normal' | 'ManyRows';

export interface ReportPreviewRequest {
  design: ReportPack;
  templateId: string | null;
  sample: SampleSize;
  letterhead?: LetterheadDesign | null;
}

export interface LetterheadPreviewRequest {
  design: LetterheadDesign;
  company: SaveLetterhead | null;
  paper: PaperSize;
}

/** Which report a document prints with; reportId null = its default report. */
export interface ReportAssignment {
  kind: PrintDocumentKind;
  source: string;
  label: string;
  reportId: string | null;
}

const BASE = '/api/print';

@Injectable({ providedIn: 'root' })
export class ReportsApi {
  private readonly http = inject(HttpClient);

  letterhead(): Observable<Letterhead> {
    return this.http.get<Letterhead>(`${BASE}/letterhead`);
  }

  saveListPaper(paper: Letterhead['listPaper']): Observable<Letterhead> {
    return this.http.put<Letterhead>(`${BASE}/list-paper`, { paper });
  }

  saveLetterhead(body: SaveLetterhead): Observable<Letterhead> {
    return this.http.put<Letterhead>(`${BASE}/letterhead`, body);
  }

  letterheadPdf(body: LetterheadPreviewRequest): Observable<Blob> {
    return this.http.post(`${BASE}/letterhead/pdf`, body, { responseType: 'blob' });
  }

  reports(): Observable<ReportListItem[]> {
    return this.http.get<ReportListItem[]>(`${BASE}/reports`);
  }

  meta(): Observable<ReportMeta> {
    return this.http.get<ReportMeta>(`${BASE}/reports/meta`);
  }

  /** A template for a new tab: the source's ready design on that paper, or a blank one. */
  starter(source: string, paper: PaperSize, orientation: PageOrientation, blank: boolean): Observable<ReportTemplate> {
    return this.http.get<ReportTemplate>(`${BASE}/reports/starter`, { params: { source, paper, orientation, blank } });
  }

  report(id: string): Observable<ReportItem> {
    return this.http.get<ReportItem>(`${BASE}/reports/${id}`);
  }

  create(name: string, design: ReportPack): Observable<ReportItem> {
    return this.http.post<ReportItem>(`${BASE}/reports`, { name, design });
  }

  save(id: string, name: string, design: ReportPack): Observable<ReportItem> {
    return this.http.put<ReportItem>(`${BASE}/reports/${id}`, { name, design });
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${BASE}/reports/${id}`);
  }

  preview(body: ReportPreviewRequest): Observable<PrintedDocument> {
    return this.http.post<PrintedDocument>(`${BASE}/reports/preview`, body, quietErrors());   // the page shows the reason beside the preview
  }

  previewPdf(body: ReportPreviewRequest): Observable<Blob> {
    return this.http.post(`${BASE}/reports/preview/pdf`, body, { responseType: 'blob' });
  }

  assignments(): Observable<ReportAssignment[]> {
    return this.http.get<ReportAssignment[]>(`${BASE}/assignments`);
  }

  saveAssignment(kind: PrintDocumentKind, reportId: string | null): Observable<ReportAssignment[]> {
    return this.http.put<ReportAssignment[]>(`${BASE}/assignments/${kind}`, { reportId });
  }
}

export function letterheadDetails(l: Letterhead): LetterheadDetails {
  const { companyName: _n, hasLogo: _l, design: _d, listPaper: _p, ...details } = l;
  return details;
}
