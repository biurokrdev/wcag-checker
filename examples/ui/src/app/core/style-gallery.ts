// „Plik z Galerią stylów” (tylko Word .docx): kopia wczytanego dokumentu z dołożonymi stylami Standardu pism firmowych 2.0
// w Galerii stylów (style, które są w pliku, zostają bez zmian). Usługa: POST api/wcag-documents/style-gallery (plik w polu „file”), bez walidacji i bez raportu.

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
    hint: 'Otrzymasz kopię dokumentu z dołożonymi stylami Standardu pism firmowych 2.0 (nazwy zaczynają się od „SUN”) w Galerii stylów. Style, które są w pliku, treść i formatowanie zostają bez zmian – wytycznych nie trzeba przepisywać w każdym dokumencie.',
  },
];

export type StyleGalleryKind = 'Paragraph' | 'Character' | 'Table';
export type StyleGalleryAction = 'Added' | 'Existing';

export interface StyleGalleryStyle {
  // Nazwa stylu w Galerii („SUN Nagłówek 1”, „SUN Tekst”).
  name: string;
  kind: StyleGalleryKind;
  inGallery: boolean;
  action: StyleGalleryAction;
}

export interface StyleGalleryResult {
  fileName: string;
  standard: string;
  added: number;
  existing: number;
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
  Existing: 'był już w pliku',
};

function styles(count: number): string {
  const lastTwo = count % 100;
  const last = count % 10;
  if (count === 1) return '1 styl';
  return last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14) ? `${count} style` : `${count} stylów`;
}

// „Dodano 18 stylów.”, „Dodano 3 style; 15 było już w pliku.”, „Wszystkie style były już w pliku – nic nie dodano.”
export function styleGallerySummary(result: Pick<StyleGalleryResult, 'added' | 'existing'>): string {
  if (result.added === 0) return 'Wszystkie style były już w pliku – nic nie dodano.';
  const added = `Dodano ${styles(result.added)}`;
  return result.existing > 0 ? `${added}; ${result.existing} było już w pliku.` : `${added}.`;
}

const DOCX_MEDIA_TYPE = 'application/vnd.openxmlformats-officedocument.wordprocessingml.document';

// Plik z odpowiedzi (Base64) jako Blob do zapisania w przeglądarce.
export function styleGalleryBlob(result: Pick<StyleGalleryResult, 'documentBase64'>): Blob {
  const binary = atob(result.documentBase64);
  const bytes = new Uint8Array(binary.length);
  for (let i = 0; i < binary.length; i++) bytes[i] = binary.charCodeAt(i);
  return new Blob([bytes], { type: DOCX_MEDIA_TYPE });
}
