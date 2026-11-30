// „Przygotuj dokument” (tylko Word .docx): kopia wczytanego dokumentu z tym, czego wymaga każdy plik. Każda zmiana jest
// osobną decyzją w ustawieniach: style Standardu pism firmowych 2.0 w Galerii stylów (style z pliku zostają bez zmian),
// tytuł, autor i język, stopka z numerem strony i tekstem, marginesy oraz pojedyncze poprawki.
// Usługa: POST api/wcag-documents/prepare (plik w polu „file” i ustawienia), bez walidacji i bez raportu.

// Co ekran robi z plikiem Word: sprawdza go (domyślnie) albo przygotowuje kopię (Galeria stylów i ustawienia).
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
    label: 'Przygotuj dokument',
    hint: 'Otrzymasz kopię dokumentu z tym, co jest zaznaczone w ustawieniach – domyślnie ze stylami Standardu pism firmowych 2.0 (nazwy zaczynają się od „SUN”) w Galerii stylów, tytułem, autorem i stopką. Style, które są w pliku, zostają bez zmian – wytycznych nie trzeba przepisywać w każdym dokumencie.',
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
  // Nazwa firmy użyta przy przygotowaniu (z ustawień albo z konfiguracji usługi).
  institution: string;
  added: number;
  existing: number;
  styles: StyleGalleryStyle[];
  // Co zmieniono w dokumencie – jedno zdanie na zmianę (pusto = plik miał już wszystko).
  changes: string[];
  documentBase64: string;
}

// Ustawienia przygotowania dokumentu. Nazwa firmy bierze też udział w sprawdzaniu (standard pism 2.0 porównuje z nią
// tytuł i autora); przy wielu spółkach różni się między dokumentami.
export const PREPARE_OPTION_IDS = [
  'gallery',
  'metadata',
  'footer',
  'margins',
  'justification',
  'tableHeaders',
  'tableRows',
  'emptyHeadings',
  'lists',
  'altText',
] as const;

export type PrepareOptionId = (typeof PREPARE_OPTION_IDS)[number];

export type PrepareSettings = { institution: string; title: string; footerText: string } & Record<PrepareOptionId, boolean>;

// Domyślnie: dokładane jest to, czego w pliku brakuje (style standardu, metadane, stopka); zmiany wyglądu i treści –
// po zaznaczeniu, każda osobno.
export const DEFAULT_PREPARE_SETTINGS: PrepareSettings = {
  institution: '',
  title: '',
  footerText: '',
  gallery: true,
  metadata: true,
  footer: true,
  margins: false,
  justification: false,
  tableHeaders: false,
  tableRows: false,
  emptyHeadings: false,
  lists: false,
  altText: false,
};

export interface PrepareOption {
  id: PrepareOptionId;
  label: string;
  hint: string;
}

// Kolejność = kolejność pól wyboru w ustawieniach; każda pozycja to osobna decyzja (i osobne pole żądania).
export const PREPARE_OPTIONS: readonly PrepareOption[] = [
  {
    id: 'gallery',
    label: 'Style standardu w Galerii stylów',
    hint: 'Dokłada style Standardu pism firmowych 2.0 (nazwy od „SUN”). Style, które są w pliku, zostają bez zmian.',
  },
  { id: 'metadata', label: 'Tytuł, autor i język dokumentu', hint: 'Tytuł z dopiskiem nazwy firmy, autor = nazwa firmy, język polski, gdy go brakuje.' },
  { id: 'footer', label: 'Stopka z numerem strony', hint: 'Dodaje stopkę albo numer strony, gdy ich brakuje, oraz tekst stopki z pola powyżej.' },
  { id: 'margins', label: 'Marginesy ze standardu', hint: 'Ustawia marginesy strony – tekst może się inaczej przełamać.' },
  { id: 'justification', label: 'Wyrównanie do lewej zamiast wyjustowania', hint: 'Wyjustowane akapity dostają wyrównanie do lewej.' },
  { id: 'tableHeaders', label: 'Wiersz nagłówkowy tabel', hint: 'Pierwszy wiersz tabeli bez nagłówka zostaje oznaczony jako nagłówkowy.' },
  { id: 'tableRows', label: 'Niepodzielne wiersze tabel', hint: 'Wiersze tabel nie będą dzielone między strony.' },
  { id: 'emptyHeadings', label: 'Puste nagłówki', hint: 'Puste akapity tracą styl nagłówka.' },
  { id: 'lists', label: 'Listy robione ręcznie', hint: 'Akapity z ręcznie wpisanymi znakami wypunktowania albo numerami stają się listą; znaki znikają z tekstu.' },
  { id: 'altText', label: 'Tymczasowy tekst alternatywny obrazów', hint: 'Obrazy bez opisu dostają tekst „Obraz N” – właściwy opis trzeba potem wpisać ręcznie.' },
];

const SETTINGS_KEY = 'wcag.prepare-settings';

// Ustawienia pamiętane w przeglądarce (bez tytułu – ten jest inny dla każdego dokumentu).
export function loadPrepareSettings(): PrepareSettings {
  try {
    const saved = JSON.parse(localStorage.getItem(SETTINGS_KEY) ?? '{}') as Partial<PrepareSettings>;
    const settings: PrepareSettings = {
      ...DEFAULT_PREPARE_SETTINGS,
      institution: typeof saved.institution === 'string' ? saved.institution : '',
      footerText: typeof saved.footerText === 'string' ? saved.footerText : '',
    };
    for (const id of PREPARE_OPTION_IDS) {
      if (typeof saved[id] === 'boolean') settings[id] = saved[id];
    }
    return settings;
  } catch {
    return { ...DEFAULT_PREPARE_SETTINGS };
  }
}

export function savePrepareSettings(settings: PrepareSettings): void {
  try {
    const { title: _title, ...kept } = settings;
    localStorage.setItem(SETTINGS_KEY, JSON.stringify(kept));
  } catch {
    // Brak dostępu do pamięci przeglądarki: ustawienia działają do zamknięcia strony.
  }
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

// Galeria: „Dodano 18 stylów do Galerii.”, „Dodano 3 style do Galerii; 15 było już w pliku.”, „Style standardu były już w pliku.”;
// gdy Galerii nie zaznaczono w ustawieniach (odpowiedź bez stylów): „Stylów standardu nie dokładano…”.
export function styleGallerySummary(result: Pick<StyleGalleryResult, 'added' | 'existing'>): string {
  if (result.added === 0 && result.existing === 0) return 'Stylów standardu nie dokładano – nie były zaznaczone w ustawieniach.';
  if (result.added === 0) return 'Style standardu były już w pliku.';
  const added = `Dodano ${styles(result.added)} do Galerii`;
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
