// Kolory bloku wskaźnika automatycznego (app-score-block) i odznaki krytyczności (app-criticality-badge). Jedyne
// miejsce, w którym są zapisane: komponenty wystawiają je jako zmienne CSS (--sc-*) na własnym elemencie, arkusze stylów
// korzystają wyłącznie z nich, a test kontrastu (score.colors.spec.ts) liczy współczynniki z tych samych wartości.
// surface, page, selected, text i meterFill powtarzają globalne --surface, --page, --select-bg, --ink i --indigo
// (src/styles.scss). Wypełnienie paska jest celowo neutralne (indygo, nie zieleń ani czerwień): wskaźnik nie ma progu
// „zaliczenia”, więc kolor nie może sugerować oceny.
export const SCORE_COLORS = {
  // Tło bloku wskaźnika, listy zgłoszeń i panelu szczegółów.
  surface: '#ffffff',
  // Tło wiersza listy pod kursorem.
  page: '#f6f6f6',
  // Tło zaznaczonego wiersza listy.
  selected: '#f4eeff',
  text: '#000000',
  // Tekst pomocniczy („na 100”, podpisy tabel, rozbicie).
  textSoft: '#4d4d4d',
  // Pasek wskaźnika: tor, wypełnienie i obramowanie toru.
  meterTrack: '#e6e6e6',
  meterFill: '#7724ff',
  meterBorder: '#696969',
  // Zastrzeżenie przy wskaźniku.
  disclaimerBg: '#f4eeff',
  disclaimerBorder: '#7724ff',
  // Odznaki krytyczności: „krytyczny” wypełniony, pozostałe jasne z obramowaniem w kolorze tekstu.
  criticalBg: '#9b1c14',
  criticalText: '#ffffff',
  highBg: '#fde3d0',
  highText: '#7a3200',
  mediumBg: '#fbf1c7',
  mediumText: '#5f4700',
  lowBg: '#e8ecf1',
  lowText: '#3d4a57',
} as const;

export type ScoreColor = keyof typeof SCORE_COLORS;

// Nazwa zmiennej CSS koloru: meterFill → --sc-meter-fill.
export function scoreCssName(key: string): string {
  return `--sc-${key.replace(/[A-Z]/g, (c) => `-${c.toLowerCase()}`)}`;
}

// Zmienne CSS wystawiane przez komponenty na własnym elemencie (wiązanie [style]).
export const SCORE_CSS_VARS: Readonly<Record<string, string>> = Object.fromEntries(
  Object.entries(SCORE_COLORS).map(([key, value]) => [scoreCssName(key), value]),
);

// Pary pierwszy plan / tło faktycznie użyte w arkuszach stylów, z progiem WCAG:
// 4,5 – tekst (SC 1.4.3), 3 – pasek wskaźnika i obramowania (SC 1.4.11).
export const SCORE_CONTRAST_PAIRS: readonly { what: string; fg: ScoreColor; bg: ScoreColor; min: 4.5 | 3 }[] = [
  { what: 'tekst bloku wskaźnika', fg: 'text', bg: 'surface', min: 4.5 },
  { what: 'tekst pomocniczy bloku wskaźnika', fg: 'textSoft', bg: 'surface', min: 4.5 },
  { what: 'wypełnienie paska względem toru', fg: 'meterFill', bg: 'meterTrack', min: 3 },
  { what: 'wypełnienie paska względem tła bloku', fg: 'meterFill', bg: 'surface', min: 3 },
  { what: 'obramowanie toru paska względem tła bloku', fg: 'meterBorder', bg: 'surface', min: 3 },
  { what: 'obramowanie toru paska względem toru', fg: 'meterBorder', bg: 'meterTrack', min: 3 },
  { what: 'tekst zastrzeżenia', fg: 'text', bg: 'disclaimerBg', min: 4.5 },
  { what: 'obramowanie zastrzeżenia względem tła bloku', fg: 'disclaimerBorder', bg: 'surface', min: 3 },
  { what: 'obramowanie zastrzeżenia względem jego tła', fg: 'disclaimerBorder', bg: 'disclaimerBg', min: 3 },
  { what: 'odznaka „krytyczny”: tekst', fg: 'criticalText', bg: 'criticalBg', min: 4.5 },
  { what: 'odznaka „krytyczny” względem tła listy', fg: 'criticalBg', bg: 'surface', min: 3 },
  { what: 'odznaka „krytyczny” względem wiersza pod kursorem', fg: 'criticalBg', bg: 'page', min: 3 },
  { what: 'odznaka „krytyczny” względem zaznaczonego wiersza', fg: 'criticalBg', bg: 'selected', min: 3 },
  { what: 'odznaka „wysoki”: tekst', fg: 'highText', bg: 'highBg', min: 4.5 },
  { what: 'odznaka „wysoki”: obramowanie względem tła listy', fg: 'highText', bg: 'surface', min: 3 },
  { what: 'odznaka „wysoki”: obramowanie względem wiersza pod kursorem', fg: 'highText', bg: 'page', min: 3 },
  { what: 'odznaka „wysoki”: obramowanie względem zaznaczonego wiersza', fg: 'highText', bg: 'selected', min: 3 },
  { what: 'odznaka „średni”: tekst', fg: 'mediumText', bg: 'mediumBg', min: 4.5 },
  { what: 'odznaka „średni”: obramowanie względem tła listy', fg: 'mediumText', bg: 'surface', min: 3 },
  { what: 'odznaka „średni”: obramowanie względem wiersza pod kursorem', fg: 'mediumText', bg: 'page', min: 3 },
  { what: 'odznaka „średni”: obramowanie względem zaznaczonego wiersza', fg: 'mediumText', bg: 'selected', min: 3 },
  { what: 'odznaka „niski”: tekst', fg: 'lowText', bg: 'lowBg', min: 4.5 },
  { what: 'odznaka „niski”: obramowanie względem tła listy', fg: 'lowText', bg: 'surface', min: 3 },
  { what: 'odznaka „niski”: obramowanie względem wiersza pod kursorem', fg: 'lowText', bg: 'page', min: 3 },
  { what: 'odznaka „niski”: obramowanie względem zaznaczonego wiersza', fg: 'lowText', bg: 'selected', min: 3 },
];
