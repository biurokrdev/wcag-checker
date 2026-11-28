import { Finding } from './models';
import { formatWeight, resultCriticality, resultCriticalityCounts, resultScore, scoreBreakdown, scoreCoverage } from './results-score';
import { SCORE_DISCLAIMER } from './score-models';
import { WORD_SCORE_LABELS, wordFinding } from '../features/results/word-results.adapter';
import { XLSX_SCORE_LABELS, xlsxResultsViewModel } from '../features/results/xlsx-results.adapter';
import { noDataScore, totals, wordScore, xlsxScore } from '../testing/score';
import { finding, workbookResult } from '../testing/xlsx-results';

const FORBIDDEN = /\bzgodn[yae]\b|\bspełnia\b|zaliczon|dostępny cyfrowo|w pełni dostępn|brak błędów|certyfikat/i;

describe('results-score (criticality and automatic score in the shared view model)', () => {
  it('maps API criticality to the view model and tolerates an older API without it', () => {
    expect(resultCriticality('Critical')).toBe('critical');
    expect(resultCriticality('High')).toBe('high');
    expect(resultCriticality('Medium')).toBe('medium');
    expect(resultCriticality('Low')).toBe('low');
    expect(resultCriticality(undefined)).toBeNull();
    expect(resultCriticality(null)).toBeNull();
    expect(resultCriticalityCounts({ critical: 1, high: 2, medium: 3, low: 4 })).toEqual({ critical: 1, high: 2, medium: 3, low: 4 });
    expect(resultCriticalityCounts(undefined)).toBeNull();
  });

  it('formats weights the Polish way and keeps integers plain', () => {
    expect(formatWeight(36)).toBe('36');
    expect(formatWeight(7.5)).toBe('7,5');
    expect(formatWeight(0)).toBe('0');
  });

  it('builds the Word score: parts per standard, counted items only, breakdown sentence', () => {
    const score = resultScore(wordScore(), WORD_SCORE_LABELS)!;

    expect(score.label).toBe('Wskaźnik zgodności z wybranymi standardami (automatyczny)');
    expect(score.value).toBe(58);
    expect(score.valueText).toBe('58 na 100');
    expect(score.disclaimer).toBe(SCORE_DISCLAIMER);
    expect(score.parts.map((p) => [p.key, p.value])).toEqual([
      ['wcag/2.1', 50],
      ['firmowy/1.9', 100],
    ]);
    // Kontrola ręczna (Excluded) nie trafia do tabeli pozycji – jest w liczniku „pominięto”.
    expect(score.parts[0].items.map((i) => i.id)).toEqual(['language', 'links', 'title']);
    expect(score.parts[0].items.map((i) => [i.basis, i.weight, i.outcome, i.credit])).toEqual([
      ['krytyczny', 4, 'passed', 1],
      ['wysoki', 3, 'warned', 0.5],
      ['krytyczny', 4, 'failed', 0],
    ]);
    expect([score.partHeader, score.itemHeader, score.basisHeader]).toEqual(['Standard', 'Kontrola', 'Krytyczność']);
    expect(score.breakdown).toBe(
      'Policzono kontroli: 4 (bez wykrytych problemów: 2, z ostrzeżeniem: 1, z błędem: 1); pominięto: 1 (weryfikacja ręczna). Suma wag: 7,5 z 13.',
    );
  });

  it('builds the Excel score from criteria with the level as the weight basis and never suggests conformance', () => {
    const score = resultScore(xlsxScore(), XLSX_SCORE_LABELS)!;

    expect(score.label).toBe('Wskaźnik automatyczny');
    expect(score.parts).toHaveLength(1);
    expect(score.parts[0].items.map((i) => [i.id, i.basis, i.weight])).toEqual([
      ['1.1.1', 'poziom A', 4],
      ['1.4.3', 'poziom AA', 3],
      ['2.4.6', 'poziom AA', 3],
    ]);
    expect(score.breakdown).toBe(
      'Policzono kryteriów: 3 (bez wykrytych problemów: 1, z ostrzeżeniem: 1, z błędem: 1); pominięto: 2 (ocena ręczna, nie dotyczy albo zależy od programu). Suma wag: 4,5 z 10.',
    );
    const texts = [score.label, score.valueText, score.formula, score.breakdown, ...score.parts[0].items.map((i) => i.outcomeLabel)].join(' ');
    expect(texts).not.toMatch(FORBIDDEN);
    expect(score.disclaimer.replaceAll('nie potwierdza zgodności', '')).not.toMatch(FORBIDDEN);
    expect(texts).not.toContain('%');
  });

  it('states the coverage in one plain sentence with Polish number agreement', () => {
    const word = (counted: number, excluded: number) => scoreCoverage(totals({ counted, excluded }), WORD_SCORE_LABELS);
    const excel = (counted: number, excluded: number) => scoreCoverage(totals({ counted, excluded }), XLSX_SCORE_LABELS);

    expect(resultScore(wordScore(), WORD_SCORE_LABELS)!.coverage).toBe('Policzono 4 z 5 kontroli; 1 wymaga sprawdzenia przez człowieka.');
    expect(word(47, 14)).toBe('Policzono 47 z 61 kontroli; 14 wymaga sprawdzenia przez człowieka.');
    expect(word(47, 3)).toBe('Policzono 47 z 50 kontroli; 3 wymagają sprawdzenia przez człowieka.');
    expect(word(61, 0)).toBe('Policzono 61 z 61 kontroli.');
    expect(excel(2, 53)).toBe('Policzono 2 z 55 kryteriów; 53 wymagają oceny ręcznej, nie dotyczą tego pliku albo zależą od programu.');
    expect(excel(30, 25)).toBe('Policzono 30 z 55 kryteriów; 25 wymaga oceny ręcznej, nie dotyczy tego pliku albo zależy od programu.');
    expect(excel(0, 1)).toBe('Policzono 0 z 1 kryterium; 1 wymaga oceny ręcznej, nie dotyczy tego pliku albo zależy od programu.');
    expect(excel(0, 12)).toBe('Policzono 0 z 12 kryteriów; 12 wymaga oceny ręcznej, nie dotyczy tego pliku albo zależy od programu.');
    // Excel: zdanie pokrycia nie sugeruje zgodności.
    expect(excel(2, 53)).not.toMatch(FORBIDDEN);
  });

  it('keeps "brak danych" as null (never 100) and returns null when the API sent no score', () => {
    const score = resultScore(noDataScore(), XLSX_SCORE_LABELS)!;

    expect(score.value).toBeNull();
    expect(score.valueText).toBe('brak danych');
    expect(score.parts[0].value).toBeNull();
    expect(score.parts[0].items).toEqual([]);
    expect(resultScore(undefined, XLSX_SCORE_LABELS)).toBeNull();
    expect(resultScore(null, WORD_SCORE_LABELS)).toBeNull();
  });

  it('scoreBreakdown uses the labels of the format', () => {
    const t = { counted: 9, passed: 0, warned: 6, failed: 3, excluded: 46, weightTotal: 33, weightEarned: 10.5 };
    expect(scoreBreakdown(t, XLSX_SCORE_LABELS)).toContain('Policzono kryteriów: 9');
    expect(scoreBreakdown(t, XLSX_SCORE_LABELS)).toContain('Suma wag: 10,5 z 33.');
    expect(scoreBreakdown(t, WORD_SCORE_LABELS)).toContain('pominięto: 46 (weryfikacja ręczna)');
  });

  // ------------------------------------------------------------ adaptery

  it('Excel adapter: criticality on findings, counts and score in the summary; nulls for an older API', () => {
    const vm = xlsxResultsViewModel(
      workbookResult({
        findings: [finding({ index: 0, criticality: 'Critical', criticalityLabel: 'krytyczny' }), finding({ index: 1, severity: 'Warning', severityLabel: 'Ostrzeżenie', criticality: 'Medium' })],
        criticality: { critical: 1, high: 0, medium: 1, low: 0 },
        score: xlsxScore(),
      }),
    );

    expect(vm.findings.map((f) => f.criticality)).toEqual(['critical', 'medium']);
    expect(vm.summary.criticalityCounts).toEqual({ critical: 1, high: 0, medium: 1, low: 0 });
    expect(vm.summary.score!.value).toBe(45);
    expect(vm.summary.score!.itemHeader).toBe('Kryterium');
    // Kolejność listy jak w odpowiedzi API (adapter niczego nie sortuje).
    expect(vm.findings.map((f) => f.index)).toEqual([0, 1]);

    const old = xlsxResultsViewModel(workbookResult());
    expect(old.summary.score).toBeNull();
    expect(old.summary.criticalityCounts).toBeNull();
    expect(old.findings.every((f) => f.criticality === null)).toBe(true);
  });

  it('Word adapter: criticality on a finding, null for an older API', () => {
    const base: Finding = {
      index: 0,
      code: 'IMAGE_MISSING_ALT_TEXT',
      label: 'Obraz bez tekstu alternatywnego',
      severity: 'Error',
      category: 'Images',
      standard: 'wcag/2.1',
      standardName: 'WCAG 2.1',
      message: 'Obraz nie ma opisu.',
      fixable: true,
      criteria: ['1.1.1'],
      location: null,
      occurrence: 1,
      occurrenceCount: 1,
    };

    expect(wordFinding({ ...base, criticality: 'Critical', criticalityLabel: 'krytyczny' }).criticality).toBe('critical');
    expect(wordFinding({ ...base, severity: 'Warning', criticality: 'Medium' }).criticality).toBe('medium');
    expect(wordFinding(base).criticality).toBeNull();
  });
});
