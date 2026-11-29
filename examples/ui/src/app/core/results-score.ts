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

// Od najbardziej do najmniej krytycznego (filtr listy zgłoszeń).
export const RESULT_CRITICALITY_ORDER: readonly ResultCriticality[] = ['critical', 'high', 'medium', 'low'];

// Skrót na odznace (lista zgłoszeń, kontrole standardów); pełna nazwa jest w podpowiedzi po najechaniu.
export const RESULT_CRITICALITY_SHORT: Record<ResultCriticality, string> = {
  critical: 'C',
  high: 'H',
  medium: 'M',
  low: 'L',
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
  // Pokrycie wskaźnika, zawsze widoczne pod wartością: „Policzono 47 z 61 kontroli; 14 wymaga sprawdzenia przez człowieka.”
  coverage: string;
}

export interface ResultScoreLabels {
  partHeader: string;
  itemHeader: string;
  basisHeader: string;
  // Dopełniacz liczby mnogiej: „kontroli” / „kryteriów”.
  itemsGenitive: string;
  // Powód wyłączenia pozycji: „weryfikacja ręczna” / „ocena ręczna, nie dotyczy albo zależy od programu”.
  excludedReason: string;
  // Dopełniacz liczby pojedynczej („z 1 kontroli” / „z 1 kryterium”).
  itemGenitive: string;
  // Orzeczenie o pozycjach pominiętych w zdaniu pokrycia, w odmianie dla 1, 2–4 i 5+ pozycji
  // („wymaga sprawdzenia przez człowieka”, „wymagają …”, „wymaga …”).
  excludedClause: readonly [string, string, string];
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

function pluralForm(n: number): 0 | 1 | 2 {
  const mod10 = n % 10;
  const mod100 = n % 100;
  return n === 1 ? 0 : mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14) ? 1 : 2;
}

// Zdanie pokrycia – to samo co w raporcie do pobrania (ScoreLabels.Coverage w API):
// „Policzono 2 z 55 kryteriów; 53 wymagają oceny ręcznej, nie dotyczą tego pliku albo zależą od programu.”
export function scoreCoverage(totals: ScoreTotals, labels: ResultScoreLabels): string {
  const all = totals.counted + totals.excluded;
  const counted = `Policzono ${totals.counted} z ${all} ${all === 1 ? labels.itemGenitive : labels.itemsGenitive}`;
  return totals.excluded === 0 ? `${counted}.` : `${counted}; ${totals.excluded} ${labels.excludedClause[pluralForm(totals.excluded)]}.`;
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
    coverage: scoreCoverage(score.totals, labels),
  };
}
