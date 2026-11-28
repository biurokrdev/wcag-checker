import { Criticality, CriticalityCounts, Score, ScoreItem, ScoreOutcome, ScoreTotals } from './score-models';

// Krytyczność i wskaźnik automatyczny we wspólnym modelu widoku wyników (ResultsViewModel). Ten sam kształt dla Word
// i Excel; różnice (kontrole i krytyczność kontra kryteria i poziom) niosą etykiety ustawiane przez adapter formatu.

export type ResultCriticality = 'critical' | 'high' | 'medium' | 'low';

// Od najwyższej do najniższej – kolejność liczników.
export const RESULT_CRITICALITIES: readonly ResultCriticality[] = ['critical', 'high', 'medium', 'low'];

export const RESULT_CRITICALITY_LABEL: Record<ResultCriticality, string> = {
  critical: 'krytyczny',
  high: 'wysoki',
  medium: 'średni',
  low: 'niski',
};

const CRITICALITY: Record<Criticality, ResultCriticality> = { Critical: 'critical', High: 'high', Medium: 'medium', Low: 'low' };

// Starsze API nie podaje krytyczności – wtedy null i odznaka nie jest rysowana.
export function resultCriticality(value: Criticality | null | undefined): ResultCriticality | null {
  return value ? (CRITICALITY[value] ?? null) : null;
}

export function resultCriticalityCounts(counts: CriticalityCounts | null | undefined): Record<ResultCriticality, number> | null {
  return counts ? { critical: counts.critical, high: counts.high, medium: counts.medium, low: counts.low } : null;
}

export type ResultScoreOutcome = 'passed' | 'warned' | 'failed' | 'excluded';

const OUTCOME: Record<ScoreOutcome, ResultScoreOutcome> = { Passed: 'passed', Warned: 'warned', Failed: 'failed', Excluded: 'excluded' };

export interface ResultScoreItem {
  id: string;
  name: string;
  // Z czego wynika waga: krytyczność nominalna kontroli (Word) albo poziom kryterium (Excel).
  basis: string;
  weight: number;
  outcome: ResultScoreOutcome;
  outcomeLabel: string;
  // Mnożnik 1 / 0,5 / 0.
  credit: number;
}

export interface ResultScorePart {
  key: string;
  name: string;
  value: number | null;
  valueText: string;
  totals: ScoreTotals;
  // Tylko pozycje policzone (bez wyłączonych: ocena ręczna, nie dotyczy).
  items: ResultScoreItem[];
}

export interface ResultScore {
  // Word: „Wskaźnik zgodności z wybranymi standardami (automatyczny)”; Excel: „Wskaźnik automatyczny”.
  label: string;
  // 0–100 albo null („brak danych”).
  value: number | null;
  // „72 na 100” albo „brak danych”.
  valueText: string;
  disclaimer: string;
  formula: string;
  totals: ScoreTotals;
  parts: ResultScorePart[];
  // Nagłówki zależne od formatu: „Standard” / „Profil”, „Kontrola” / „Kryterium”, „Krytyczność” / „Poziom”.
  partHeader: string;
  itemHeader: string;
  basisHeader: string;
  // „Policzono kontroli: 47 (…); pominięto: 14 (weryfikacja ręczna). Suma wag: 36 z 133.”
  breakdown: string;
}

export interface ResultScoreLabels {
  partHeader: string;
  itemHeader: string;
  basisHeader: string;
  // Dopełniacz liczby mnogiej: „kontroli” / „kryteriów”.
  itemsGenitive: string;
  // Powód wyłączenia pozycji: „weryfikacja ręczna” / „ocena ręczna, nie dotyczy albo zależy od programu”.
  excludedReason: string;
}

export function formatWeight(value: number): string {
  return Number.isInteger(value) ? String(value) : value.toLocaleString('pl-PL', { maximumFractionDigits: 1 });
}

export function scoreBreakdown(totals: ScoreTotals, labels: ResultScoreLabels): string {
  return (
    `Policzono ${labels.itemsGenitive}: ${totals.counted} (bez wykrytych problemów: ${totals.passed}, z ostrzeżeniem: ${totals.warned}, ` +
    `z błędem: ${totals.failed}); pominięto: ${totals.excluded} (${labels.excludedReason}). ` +
    `Suma wag: ${formatWeight(totals.weightEarned)} z ${totals.weightTotal}.`
  );
}

function scoreItem(item: ScoreItem): ResultScoreItem {
  return {
    id: item.id,
    name: item.name,
    basis: item.criticalityLabel ?? (item.level ? `poziom ${item.level}` : '–'),
    weight: item.weight,
    outcome: OUTCOME[item.outcome] ?? 'excluded',
    outcomeLabel: item.outcomeLabel,
    credit: item.credit,
  };
}

// Starsze API nie podaje wskaźnika – wtedy null i blok wskaźnika nie jest rysowany.
export function resultScore(score: Score | null | undefined, labels: ResultScoreLabels): ResultScore | null {
  if (!score) return null;
  return {
    label: score.label,
    value: score.value ?? null,
    valueText: score.valueText,
    disclaimer: score.disclaimer,
    formula: score.formula,
    totals: score.totals,
    parts: score.parts.map((part) => ({
      key: part.key,
      name: part.name,
      value: part.value ?? null,
      valueText: part.valueText,
      totals: part.totals,
      items: part.items.filter((item) => item.outcome !== 'Excluded').map(scoreItem),
    })),
    partHeader: labels.partHeader,
    itemHeader: labels.itemHeader,
    basisHeader: labels.basisHeader,
    breakdown: scoreBreakdown(score.totals, labels),
  };
}
