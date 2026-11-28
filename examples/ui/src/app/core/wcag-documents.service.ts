import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { DEFAULT_DOCUMENT_KIND, DocumentKind } from './document-kind';
import { ExportRequest, FindingPreview, FixRequest, FixResult, ReportFormat, StandardsCatalog, ValidationResult } from './models';
import { StyleGalleryResult } from './style-gallery';
import { MessageOperation, errorMessage, messageText } from './user-messages';

// Klient REST dla api/wcag-documents. Wywołania idą przez proxy (/api).
@Injectable({ providedIn: 'root' })
export class WcagDocumentsService {
  private static readonly BASE = '/api/wcag-documents';

  private readonly http = inject(HttpClient);

  standards(): Observable<StandardsCatalog> {
    return this.http.get<StandardsCatalog>(`${WcagDocumentsService.BASE}/standards`);
  }

  // standards: klucze „id/wersja”; pusta lista = domyślne z konfiguracji API.
  // documentKind: pole documentKind idzie w żądaniu tylko dla wartości innej niż domyślna (szablon) – żądanie
  // szablonu ma dokładnie te same pola co przed wprowadzeniem rodzaju dokumentu.
  validate(file: File, standards: string[], documentKind: DocumentKind = DEFAULT_DOCUMENT_KIND): Observable<ValidationResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    for (const key of standards) form.append('standards', key);
    if (documentKind !== DEFAULT_DOCUMENT_KIND) form.append('documentKind', documentKind);
    return this.http.post<ValidationResult>(`${WcagDocumentsService.BASE}/validate`, form);
  }

  fix(file: File, standards: string[], request: FixRequest, documentKind: DocumentKind = DEFAULT_DOCUMENT_KIND): Observable<FixResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    for (const key of standards) form.append('standards', key);
    if (documentKind !== DEFAULT_DOCUMENT_KIND) form.append('documentKind', documentKind);
    if (request.title) form.append('title', request.title);
    if (request.author) form.append('author', request.author);
    if (request.language) form.append('language', request.language);
    return this.http.post<FixResult>(`${WcagDocumentsService.BASE}/fix`, form);
  }

  // Kopia dokumentu .docx ze stylami Standardu pism firmowych 2.0 w Galerii stylów (plik w Base64 i lista stylów).
  styleGallery(file: File): Observable<StyleGalleryResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.http.post<StyleGalleryResult>(`${WcagDocumentsService.BASE}/style-gallery`, form);
  }

  // Podgląd jednego wystąpienia z raportu trzymanego w pamięci API (obrazy jako data URI).
  preview(reportId: string, findingIndex: number): Observable<FindingPreview> {
    return this.http.get<FindingPreview>(`${WcagDocumentsService.BASE}/reports/${encodeURIComponent(reportId)}/findings/${findingIndex}/preview`);
  }

  // Podgląd dowolnego miejsca dokumentu po kluczu (np. body:Paragraph:12), także bez zgłoszenia.
  previewLocation(reportId: string, key: string): Observable<FindingPreview> {
    return this.http.get<FindingPreview>(`${WcagDocumentsService.BASE}/reports/${encodeURIComponent(reportId)}/locations/preview`, { params: { key } });
  }

  // Raport do pobrania (docx albo pdf) z raportu w pamięci API, ze stanem weryfikacji ręcznej.
  export(reportId: string, request: ExportRequest, format: ReportFormat): Observable<Blob> {
    return this.http.post(`${WcagDocumentsService.BASE}/reports/${encodeURIComponent(reportId)}/export?format=${format}`, request, { responseType: 'blob' });
  }

  // Komunikat jednym zdaniem z katalogu core/user-messages.ts (tytuł, przyczyna, następny krok).
  static errorMessage(err: unknown, operation: MessageOperation = 'validate'): string {
    return messageText(errorMessage(err, { kind: 'docx', operation }));
  }
}
