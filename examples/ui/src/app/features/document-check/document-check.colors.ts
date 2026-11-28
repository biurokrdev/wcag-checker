// Kolory strefy pliku. Stan Excel (i inne typy niż Word) bierze je ze zmiennych CSS (--dc-*), które szablon wystawia na
// panelu pliku tylko poza ścieżką Word; ścieżka Word ma te same wartości wpisane w arkuszu stylów (jej DOM zostaje bez
// zmian – bramka document-check.word-gate.spec.ts), więc oba stany wyglądają tak samo. Test kontrastu
// (document-check.colors.spec.ts) liczy współczynniki z tych wartości.
export const DOCUMENT_CHECK_UPLOAD_COLORS = {
  // Biała karta pod strefą (powtarza globalne --surface ze src/styles.scss).
  panel: '#ffffff',
  // Tekst strefy upuszczania (powtarza globalne --ink).
  dropText: '#333333',
  // Przerywane obramowanie strefy (w stanie aktywnym ciągłe, w kolorze fokusu).
  dropBorder: '#6b6b6b',
  // Tło strefy, gdy plik jest nad nią przeciągany.
  dropActiveBg: '#efeef8',
  // Obwódka fokusu przycisku „Wybierz plik” (indygo jak akcent sekcji „Typ pliku”).
  focus: '#524fb7',
} as const;

export type DocumentCheckUploadColor = keyof typeof DOCUMENT_CHECK_UPLOAD_COLORS;

// Pary pierwszy plan / tło faktycznie użyte w arkuszu stylów, z progiem WCAG:
// 4,5 – tekst (SC 1.4.3), 3 – obramowanie strefy i wskaźnik fokusu (SC 1.4.11, 2.4.7/2.4.11).
export const DOCUMENT_CHECK_UPLOAD_CONTRAST_PAIRS: readonly { what: string; fg: DocumentCheckUploadColor; bg: DocumentCheckUploadColor; min: 4.5 | 3 }[] = [
  { what: 'tekst strefy upuszczania na panelu', fg: 'dropText', bg: 'panel', min: 4.5 },
  { what: 'tekst strefy upuszczania w stanie aktywnym', fg: 'dropText', bg: 'dropActiveBg', min: 4.5 },
  { what: 'obramowanie strefy względem panelu', fg: 'dropBorder', bg: 'panel', min: 3 },
  { what: 'obramowanie strefy względem tła stanu aktywnego', fg: 'dropBorder', bg: 'dropActiveBg', min: 3 },
  { what: 'obwódka fokusu „Wybierz plik” względem panelu', fg: 'focus', bg: 'panel', min: 3 },
];
