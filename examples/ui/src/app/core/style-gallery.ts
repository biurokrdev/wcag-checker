// „Plik z Galerią stylów” (tylko Word .docx): kopia wczytanego dokumentu ze stylami Standardu pism firmowych 2.0
// w Galerii stylów. Usługa: POST api/wcag-documents/style-gallery (plik w polu „file”), bez walidacji i bez raportu.

// Co ekran robi z plikiem Word: sprawdza go (domyślnie) albo przygotowuje kopię z Galerią stylów.
export type WordAction = 'check' | 'gallery';

export const DEFAULT_WORD_ACTION: WordAction = 'check';

export interface WordActionOption {
  id: WordAction;
  label: string;
  hint: string;
}

// Kolejność = kolejność pól w sekcji „Co zrobić z plikiem”; pierwsza pozycja jest domyślna.
export const WORD_ACTION_OPTIONS: readonly WordActionOption[] = [
  {
    id: 'check',
    label: 'Sprawdź dokument',
    hint: 'Dokument zostanie sprawdzony z wybranymi standardami, a wynik pojawi się na ekranie.',
  },
  {
    id: 'gallery',
    label: 'Dodaj Galerię stylów',
    hint: 'Otrzymasz kopię dokumentu ze stylami Standardu pism firmowych 2.0 w Galerii stylów. Zmieniają się tylko definicje stylów – treść i formatowanie nadane ręcznie zostają bez zmian.',
  },
];

export type StyleGalleryKind = 'Paragraph' | 'Character' | 'Table';
export type StyleGalleryAction = 'Added' | 'Updated';

export interface StyleGalleryStyle {
  // Nazwa jak w polskim Wordzie („Nagłówek 1”, „Normalny”).
  name: string;
  kind: StyleGalleryKind;
  inGallery: boolean;
  action: StyleGalleryAction;
}

export interface StyleGalleryResult {
  fileName: string;
  standard: string;
  added: number;
  updated: number;
  styles: StyleGalleryStyle[];
  documentBase64: string;
}

export const STYLE_GALLERY_KIND_LABEL: Record<StyleGalleryKind, string> = {
  Paragraph: 'akapitu',
  Character: 'znakowy',
  Table: 'tabeli',
};

export const STYLE_GALLERY_ACTION_LABEL: Record<StyleGalleryAction, string> = {
  Added: 'dodany',
  Updated: 'zaktualizowany',
};

function styles(count: number): string {
  const lastTwo = count % 100;
  const last = count % 10;
  if (count === 1) return '1 styl';
  return last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14) ? `${count} style` : `${count} stylów`;
}

// „Dodano 3 style, zaktualizowano 8 stylów.” – części z zerem są pomijane.
export function styleGallerySummary(result: Pick<StyleGalleryResult, 'added' | 'updated'>): string {
  const parts = [
    ...(result.added > 0 ? [`dodano ${styles(result.added)}`] : []),
    ...(result.updated > 0 ? [`zaktualizowano ${styles(result.updated)}`] : []),
  ];
  const text = parts.length > 0 ? parts.join(', ') : 'style bez zmian';
  return text.charAt(0).toUpperCase() + text.slice(1) + '.';
}

const DOCX_MEDIA_TYPE = 'application/vnd.openxmlformats-officedocument.wordprocessingml.document';

// Plik z odpowiedzi (Base64) jako Blob do zapisania w przeglądarce.
export function styleGalleryBlob(result: Pick<StyleGalleryResult, 'documentBase64'>): Blob {
  const binary = atob(result.documentBase64);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return new Blob([bytes], { type: DOCX_MEDIA_TYPE });
}
