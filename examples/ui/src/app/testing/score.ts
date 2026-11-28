import { SCORE_DISCLAIMER, Score, ScoreItem, ScoreTotals } from '../core/score-models';

// Dane testowe wskaźnika automatycznego budowane w kodzie: kształt jak pole „score” odpowiedzi API (Word i Excel).

export function scoreItem(overrides: Partial<ScoreItem> & Pick<ScoreItem, 'id'>): ScoreItem {
  return {
    name: `Kontrola ${overrides.id}`,
    weight: 4,
    outcome: 'Passed',
    outcomeLabel: 'bez wykrytych problemów',
    credit: 1,
    criticality: 'Critical',
    criticalityLabel: 'krytyczny',
    ...overrides,
  };
}

export function totals(overrides: Partial<ScoreTotals> = {}): ScoreTotals {
  return { counted: 0, passed: 0, warned: 0, failed: 0, excluded: 0, weightTotal: 0, weightEarned: 0, ...overrides };
}

// Word, dwa standardy: WCAG (4·1 + 3·0,5 + 4·0 = 5,5 z 11 → 50) i firmowy (2·1 z 2 → 100); łącznie 7,5 z 13 → 58.
export function wordScore(overrides: Partial<Score> = {}): Score {
  return {
    label: 'Wskaźnik zgodności z wybranymi standardami (automatyczny)',
    value: 58,
    valueText: '58 na 100',
    disclaimer: SCORE_DISCLAIMER,
    formula:
      'Wskaźnik = 100 × (suma wag kontroli pomnożonych przez wynik) / (suma wag kontroli). Waga kontroli wynika z jej krytyczności: krytyczny 4, wysoki 3, średni 2, niski 1.',
    totals: totals({ counted: 4, passed: 2, warned: 1, failed: 1, excluded: 1, weightTotal: 13, weightEarned: 7.5 }),
    parts: [
      {
        key: 'wcag/2.1',
        name: 'WCAG 2.1 (dokument Word)',
        value: 50,
        valueText: '50 na 100',
        totals: totals({ counted: 3, passed: 1, warned: 1, failed: 1, excluded: 1, weightTotal: 11, weightEarned: 5.5 }),
        items: [
          scoreItem({ id: 'language', name: 'Język dokumentu' }),
          scoreItem({ id: 'links', name: 'Opisowe łącza', weight: 3, outcome: 'Warned', outcomeLabel: 'ostrzeżenie', credit: 0.5, criticality: 'High', criticalityLabel: 'wysoki' }),
          scoreItem({ id: 'title', name: 'Tytuł dokumentu w metadanych', outcome: 'Failed', outcomeLabel: 'błąd', credit: 0 }),
          scoreItem({ id: 'manual-1.4.1', name: '1.4.1 Użycie koloru', weight: 0, outcome: 'Excluded', outcomeLabel: 'poza wskaźnikiem', credit: 0, criticality: undefined, criticalityLabel: undefined }),
        ],
      },
      {
        key: 'firmowy/1.9',
        name: 'Standard pism firmowych 1.9',
        value: 100,
        valueText: '100 na 100',
        totals: totals({ counted: 1, passed: 1, weightTotal: 2, weightEarned: 2 }),
        items: [scoreItem({ id: 'margins', name: 'Marginesy 36 pt', weight: 2, criticality: 'Medium', criticalityLabel: 'średni' })],
      },
    ],
    ...overrides,
  };
}

// Excel, jeden profil: 1.1.1 (A) niespełnione, 1.4.3 (AA) bez problemów, 2.4.6 (AA) z ostrzeżeniem → 4,5 z 10 → 45.
export function xlsxScore(overrides: Partial<Score> = {}): Score {
  const level = (id: string, name: string, lvl: 'A' | 'AA', rest: Partial<ScoreItem>): ScoreItem =>
    scoreItem({ id, name: `${id} ${name}`, weight: lvl === 'A' ? 4 : 3, level: lvl, criticality: undefined, criticalityLabel: undefined, ...rest });
  return {
    label: 'Wskaźnik automatyczny',
    value: 45,
    valueText: '45 na 100',
    disclaimer: SCORE_DISCLAIMER,
    formula:
      'Wskaźnik = 100 × (suma wag kryteriów pomnożonych przez wynik) / (suma wag kryteriów). Waga kryterium: poziom A – 4, poziom AA – 3.',
    totals: totals({ counted: 3, passed: 1, warned: 1, failed: 1, excluded: 2, weightTotal: 10, weightEarned: 4.5 }),
    parts: [
      {
        key: 'wcag/2.2',
        name: 'WCAG 2.2 A+AA',
        value: 45,
        valueText: '45 na 100',
        totals: totals({ counted: 3, passed: 1, warned: 1, failed: 1, excluded: 2, weightTotal: 10, weightEarned: 4.5 }),
        items: [
          level('1.1.1', 'Treść nietekstowa', 'A', { outcome: 'Failed', outcomeLabel: 'błąd', credit: 0 }),
          level('1.3.1', 'Informacje i relacje', 'A', { outcome: 'Excluded', outcomeLabel: 'poza wskaźnikiem', credit: 0 }),
          level('1.4.3', 'Kontrast (minimum)', 'AA', {}),
          level('2.4.1', 'Możliwość pominięcia bloków', 'A', { outcome: 'Excluded', outcomeLabel: 'poza wskaźnikiem', credit: 0 }),
          level('2.4.6', 'Nagłówki i etykiety', 'AA', { outcome: 'Warned', outcomeLabel: 'ostrzeżenie', credit: 0.5 }),
        ],
      },
    ],
    ...overrides,
  };
}

// Brak pozycji policzonych: API pomija pole „value”, tekst to „brak danych”.
export function noDataScore(): Score {
  const base = xlsxScore();
  const excluded = totals({ excluded: 2 });
  return {
    ...base,
    value: undefined,
    valueText: 'brak danych',
    totals: excluded,
    parts: [{ ...base.parts[0], value: undefined, valueText: 'brak danych', totals: excluded, items: base.parts[0].items.filter((i) => i.outcome === 'Excluded') }],
  };
}
