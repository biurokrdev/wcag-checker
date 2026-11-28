// Krytyczność zgłoszeń i wskaźnik automatyczny – pola odpowiedzi API wspólne dla Word (api/wcag-documents)
// i Excel (api/wcag-workbooks). Reguły, tabela wyjątków i wzór: docs/criticality.md.

export type Criticality = 'Critical' | 'High' | 'Medium' | 'Low';

export interface CriticalityCounts {
  critical: number;
  high: number;
  medium: number;
  low: number;
}

export type ScoreOutcome = 'Passed' | 'Warned' | 'Failed' | 'Excluded';

export interface ScoreTotals {
  counted: number;
  passed: number;
  warned: number;
  failed: number;
  excluded: number;
  weightTotal: number;
  weightEarned: number;
}

// Pozycja wskaźnika: kontrola standardu (Word, z krytycznością nominalną) albo kryterium WCAG (Excel, z poziomem).
export interface ScoreItem {
  id: string;
  name: string;
  weight: number;
  outcome: ScoreOutcome;
  outcomeLabel: string;
  credit: number;
  criticality?: Criticality;
  criticalityLabel?: string;
  level?: string;
}

export interface ScorePart {
  key: string;
  name: string;
  // Brak pola = „brak danych” (żadna pozycja nie weszła do wskaźnika).
  value?: number | null;
  valueText: string;
  totals: ScoreTotals;
  items: ScoreItem[];
}

// Wskaźnik automatyczny 0–100. Nie jest stopniem zgodności z WCAG – zawsze pokazywany z „disclaimer”.
export interface Score {
  label: string;
  value?: number | null;
  valueText: string;
  disclaimer: string;
  formula: string;
  totals: ScoreTotals;
  parts: ScorePart[];
}

// Zastrzeżenie przy wskaźniku (to samo zdanie podaje API w score.disclaimer).
export const SCORE_DISCLAIMER =
  'Wskaźnik automatyczny – nie potwierdza zgodności. Zgodność z WCAG wymaga spełnienia wszystkich kryteriów poziomu A i AA oraz oceny ręcznej.';
