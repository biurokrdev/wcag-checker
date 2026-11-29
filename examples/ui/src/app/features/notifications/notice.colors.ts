import { MessageSeverity } from '../../core/user-messages';

// Kolory komunikatu (app-notice). Jedyne miejsce, w którym są zapisane: komponent wystawia je jako zmienne CSS (--nt-*)
// na swoim elemencie, arkusz stylów korzysta wyłącznie z tych zmiennych, a test kontrastu (notice.colors.spec.ts)
// liczy współczynniki z tych samych wartości. Wartości panel, text i button powtarzają globalne --surface-2, --ink
// i --indigo (src/styles.scss).
export const NOTICE_COLORS = {
  // Tła, na których komunikat może leżeć: szary panel formularza i biała karta raportu.
  panel: '#efefef',
  card: '#ffffff',
  // Tekst przyczyny i następnego kroku, znak zamknięcia.
  text: '#000000',
  // Tekst szczegółów technicznych.
  detail: '#4d4d4d',
  // Błąd: tło, a na nim akcent (krawędź, ikona, tytuł).
  errorBg: '#fdeeec',
  errorAccent: '#b3261e',
  // Ostrzeżenie.
  warningBg: '#fff4d6',
  warningAccent: '#7a4d00',
  // Informacja.
  infoBg: '#e8f1fb',
  infoAccent: '#1f5a99',
  // Przycisk główny, tekst przycisków drugorzędnych i „Szczegóły techniczne”, wskaźnik fokusu.
  button: '#7724ff',
  onButton: '#ffffff',
  // Tło przycisku drugorzędnego.
  buttonSecondary: '#ffffff',
} as const;

export type NoticeColor = keyof typeof NOTICE_COLORS;

export const NOTICE_SEVERITY_COLORS: Record<MessageSeverity, { bg: NoticeColor; accent: NoticeColor }> = {
  error: { bg: 'errorBg', accent: 'errorAccent' },
  warning: { bg: 'warningBg', accent: 'warningAccent' },
  info: { bg: 'infoBg', accent: 'infoAccent' },
};

export interface NoticeContrastPair {
  what: string;
  fg: NoticeColor;
  bg: NoticeColor;
  min: 4.5 | 3;
}

// Pary pierwszy plan / tło faktycznie użyte w arkuszu stylów, z progiem WCAG:
// 4,5 – tekst (SC 1.4.3), 3 – ikona, krawędź i wskaźnik fokusu (SC 1.4.11, 2.4.7/2.4.11).
export const NOTICE_CONTRAST_PAIRS: readonly NoticeContrastPair[] = [
  ...(Object.keys(NOTICE_SEVERITY_COLORS) as MessageSeverity[]).flatMap((severity): NoticeContrastPair[] => {
    const { bg, accent } = NOTICE_SEVERITY_COLORS[severity];
    return [
      { what: `${severity}: tytuł na tle komunikatu`, fg: accent, bg, min: 4.5 },
      { what: `${severity}: tekst na tle komunikatu`, fg: 'text', bg, min: 4.5 },
      { what: `${severity}: szczegóły techniczne na tle komunikatu`, fg: 'detail', bg, min: 4.5 },
      { what: `${severity}: ikona na tle komunikatu`, fg: accent, bg, min: 3 },
      { what: `${severity}: krawędź względem szarego panelu`, fg: accent, bg: 'panel', min: 3 },
      { what: `${severity}: krawędź względem białej karty`, fg: accent, bg: 'card', min: 3 },
      { what: `${severity}: wskaźnik fokusu i krawędź przycisku na tle komunikatu`, fg: 'button', bg, min: 3 },
      { what: `${severity}: „Szczegóły techniczne” na tle komunikatu`, fg: 'button', bg, min: 4.5 },
    ];
  }),
  { what: 'tekst przycisku głównego', fg: 'onButton', bg: 'button', min: 4.5 },
  { what: 'tekst przycisku drugorzędnego', fg: 'button', bg: 'buttonSecondary', min: 4.5 },
];
