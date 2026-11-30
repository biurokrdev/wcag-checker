import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { DEFAULT_DOCUMENT_KIND, DocumentKind } from './document-kind';
import { ExportRequest, FindingPreview, FixRequest, FixResult, ReportFormat, StandardsCatalog, ValidationResult } from './models';
import { PREPARE_OPTION_IDS, PrepareSettings, StyleGalleryResult } from './style-gallery';
import { MessageOperation, errorMessage, messageText } from './user-messages';

// Klient REST dla api/wcag-documents. Wywołania idą przez proxy (/api).
// Odpowiedź reports/{id}/score: wskaźnik i liczniki po odliczeniu zweryfikowanych wystąpień.
export interface AdjustedScore {
  verified: number;
  criticality: ValidationResult['criticality'];
  score?: ValidationResult['score'];
}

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
  // expected: ustawienia dla standardu pism 2.0 – nazwa firmy (tytuł, autor), oczekiwany tytuł i tekst stopki; pola idą
  // tylko wtedy, gdy je wypełniono.
  validate(
    file: File,
    standards: string[],
    documentKind: DocumentKind = DEFAULT_DOCUMENT_KIND,
    expected: { institution?: string; title?: string; footerText?: string } = {},
  ): Observable<ValidationResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    for (const key of standards) form.append('standards', key);
    if (documentKind !== DEFAULT_DOCUMENT_KIND) form.append('documentKind', documentKind);
    for (const key of ['institution', 'title', 'footerText'] as const) {
      const value = expected[key]?.trim();
      if (value) form.append(key, value);
    }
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

  // Kopia dokumentu .docx przygotowana według ustawień: Galeria stylów zawsze, reszta według pól (plik w Base64,
  // lista stylów i lista zmian). Puste teksty i niezaznaczone opcje nie idą w żądaniu.
  prepare(file: File, settings: PrepareSettings): Observable<StyleGalleryResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    if (settings.institution.trim()) form.append('institution', settings.institution.trim());
    if (settings.title.trim()) form.append('title', settings.title.trim());
    if (settings.footerText.trim()) form.append('footerText', settings.footerText.trim());
    for (const option of PREPARE_OPTION_IDS) {
      if (settings[option]) form.append(option, 'true');
    }
    return this.http.post<StyleGalleryResult>(`${WcagDocumentsService.BASE}/prepare`, form);
  }

  // Podgląd jednego wystąpienia z raportu trzymanego w pamięci API (obrazy jako data URI).
  preview(reportId: string, findingIndex: number): Observable<FindingPreview> {
    return this.http.get<FindingPreview>(`${WcagDocumentsService.BASE}/reports/${encodeURIComponent(reportId)}/findings/${findingIndex}/preview`);
  }

  // Podgląd dowolnego miejsca dokumentu po kluczu (np. body:Paragraph:12), także bez zgłoszenia.
  previewLocation(reportId: string, key: string): Observable<FindingPreview> {
    return this.http.get<FindingPreview>(`${WcagDocumentsService.BASE}/reports/${encodeURIComponent(reportId)}/locations/preview`, { params: { key } });
  }

  // Wskaźnik i liczniki krytyczności bez wystąpień oznaczonych jako zweryfikowane (nie liczą się już jako błąd ani
  // ostrzeżenie).
  score(reportId: string, verified: number[]): Observable<AdjustedScore> {
    return this.http.post<AdjustedScore>(`${WcagDocumentsService.BASE}/reports/${encodeURIComponent(reportId)}/score`, { verified });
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
