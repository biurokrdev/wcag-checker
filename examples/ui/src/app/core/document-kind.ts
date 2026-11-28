// Rodzaj dokumentu Word: szablon (może zawierać warianty i zmienne) albo dokument finalny (z danymi).
// Pole formularza API: documentKind = template | final; pominięte = szablon.

export type DocumentKind = 'template' | 'final';

export const DEFAULT_DOCUMENT_KIND: DocumentKind = 'template';

// Nazwa rodzaju w nagłówku raportu („Rodzaj dokumentu: …”), jak w raporcie eksportowanym z API.
export const DOCUMENT_KIND_LABEL: Record<DocumentKind, string> = {
  template: 'szablon',
  final: 'dokument finalny',
};

export interface DocumentKindOption {
  id: DocumentKind;
  label: string;
}

// Kolejność = kolejność pól w sekcji „Rodzaj dokumentu”; pierwsza pozycja jest domyślna.
export const DOCUMENT_KIND_OPTIONS: readonly DocumentKindOption[] = [
  { id: 'template', label: 'Szablon (może zawierać warianty i zmienne)' },
  { id: 'final', label: 'Dokument finalny (z danymi)' },
];

export const DOCUMENT_KIND_HINT =
  'W dokumencie finalnym pozostawione znaczniki wariantów, zapisy zmienne (<…>) i napis WZÓR są błędami; w szablonie są dozwolone, a sprawdzany jest ich zapis.';

// Rodzaj z odpowiedzi API: pole jest pomijane, gdy żądanie go nie podało (szablon).
export function documentKindOf(value: DocumentKind | null | undefined): DocumentKind {
  return value === 'final' ? 'final' : DEFAULT_DOCUMENT_KIND;
}
