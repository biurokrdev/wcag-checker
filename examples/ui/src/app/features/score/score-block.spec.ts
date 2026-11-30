import { ComponentFixture, TestBed } from '@angular/core/testing';
import { ResultCriticality, ResultScore, resultScore } from '../../core/results-score';
import { SCORE_DISCLAIMER } from '../../core/score-models';
import { axeViolations } from '../../testing/a11y';
import { noDataScore, wordScore, xlsxScore } from '../../testing/score';
import { WORD_SCORE_LABELS } from '../results/word-results.adapter';
import { XLSX_SCORE_LABELS } from '../results/xlsx-results.adapter';
import { CriticalityBadge } from './criticality-badge';
import { ScoreBlock } from './score-block';
import { SCORE_COLORS, scoreCssName } from './score.colors';

const AXE_TIMEOUT = 30_000;
const FORBIDDEN = /\bzgodn[yae]\b|\bspełnia\b|zaliczon|dostępny cyfrowo|w pełni dostępn|brak błędów|certyfikat/i;
const COUNTS: Record<ResultCriticality, number> = { critical: 5, high: 42, medium: 31, low: 5 };

// Blok wskaźnika automatycznego (Word i Excel) i odznaka krytyczności.
describe('ScoreBlock', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [ScoreBlock, CriticalityBadge] }).compileComponents();
  });

  afterEach(() => document.body.replaceChildren());

  function render(score: ResultScore | null, counts: Record<ResultCriticality, number> | null = COUNTS) {
    const fixture: ComponentFixture<ScoreBlock> = TestBed.createComponent(ScoreBlock);
    document.body.appendChild(fixture.nativeElement);
    fixture.componentRef.setInput('score', score);
    fixture.componentRef.setInput('counts', counts);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const q = <T extends HTMLElement = HTMLElement>(testId: string) => el.querySelector<T>(`[data-testid="${testId}"]`);
    const text = (node: Element | null) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
    // Wiersz tabeli jako teksty komórek złączone „ | ”.
    const cells = (row: Element) => Array.from(row.children).map((cell) => text(cell)).join(' | ');
    return { fixture, el, q, text, cells };
  }

  const word = () => resultScore(wordScore(), WORD_SCORE_LABELS)!;
  const excel = () => resultScore(xlsxScore(), XLSX_SCORE_LABELS)!;

  it('shows the number as text, the label and the disclaimer right below the value', () => {
    const { el, q, text } = render(word());

    expect(text(q('score-label'))).toBe('Wskaźnik zgodności z wybranymi standardami (automatyczny)');
    expect(text(q('score-value'))).toBe('58 na 100');
    expect(text(q('score-disclaimer'))).toBe(SCORE_DISCLAIMER);
    // Zastrzeżenie stoi w dokumencie tuż za wartością i paskiem, przed licznikami i tabelami.
    const order = Array.from(el.querySelectorAll('[data-testid]')).map((n) => n.getAttribute('data-testid'));
    expect(order.slice(order.indexOf('score-meter'), order.indexOf('score-meter') + 3)).toEqual(['score-meter', 'score-coverage', 'score-disclaimer']);
    expect(order.indexOf('score-disclaimer')).toBeLessThan(order.indexOf('criticality-counts'));
    // Bez znaku procentu: to nie jest „zgodność w X%”.
    expect(text(q('score-block'))).not.toContain('%');
  });

  it('exposes the value as an accessible meter with a text value and a name', () => {
    const { el, q } = render(word());
    const meter = q('score-meter')!;

    expect(meter.getAttribute('role')).toBe('meter');
    expect(meter.getAttribute('aria-valuemin')).toBe('0');
    expect(meter.getAttribute('aria-valuemax')).toBe('100');
    expect(meter.getAttribute('aria-valuenow')).toBe('58');
    expect(meter.getAttribute('aria-valuetext')).toBe('58 na 100');
    const heading = el.querySelector('h3.score-title')!;
    expect(meter.getAttribute('aria-labelledby')).toBe(heading.id);
    expect(q('score-block')!.getAttribute('aria-labelledby')).toBe(heading.id);
    expect(meter.querySelector<HTMLElement>('.fill')!.style.width).toBe('58%');
    // Pokrycie jest opisem paska: czytnik ekranu odczyta je razem z wartością.
    expect(meter.getAttribute('aria-describedby')).toBe(q('score-coverage')!.id);
  });

  it('always shows the coverage right under the value: how many items were counted and how many were left out', () => {
    const wordBlock = render(word());
    expect(wordBlock.text(wordBlock.q('score-coverage'))).toBe('Policzono 4 z 5 kontroli; 1 wymaga sprawdzenia przez człowieka.');
    // Widoczne bez rozwijania „Jak to policzono”.
    expect(wordBlock.q('score-coverage')!.closest('details')).toBeNull();
    expect(wordBlock.q<HTMLDetailsElement>('score-how')!.open).toBe(false);

    const excelBlock = render(excel());
    expect(excelBlock.text(excelBlock.q('score-coverage'))).toBe(
      'Policzono 3 z 5 kryteriów; 2 wymagają oceny ręcznej, nie dotyczą tego pliku albo zależą od programu.',
    );
  });

  it('lists the criticality counts with text labels, from the most to the least critical', () => {
    const { q, text } = render(word());
    const items = Array.from(q('criticality-counts')!.querySelectorAll('li'));

    expect(items.map((li) => li.getAttribute('data-criticality'))).toEqual(['critical', 'high', 'medium', 'low']);
    expect(items.map((li) => text(li))).toEqual(['krytyczność: krytyczny 5', 'krytyczność: wysoki 42', 'krytyczność: średni 31', 'krytyczność: niski 5']);
    expect(text(q('criticality-counts'))).toContain('Zgłoszenia według krytyczności:');
  });

  it('shows one row per standard and the breakdown under "Jak to policzono"', () => {
    const { q, text, cells } = render(word());

    const rows = Array.from(q('score-parts')!.querySelectorAll('tbody tr'));
    expect(rows.map((r) => r.getAttribute('data-part'))).toEqual(['wcag/2.1', 'firmowy/1.9']);
    expect(cells(q('score-parts')!.querySelector('thead tr')!)).toBe('Standard | Wskaźnik | Policzone | Pominięte');
    expect(cells(rows[0])).toBe('WCAG 2.1 (dokument Word) | 50 na 100 | 3 | 1');
    expect(cells(rows[1])).toBe('Standard pism firmowych 1.9 | 100 na 100 | 1 | 0');

    const how = q<HTMLDetailsElement>('score-how')!;
    expect(how.tagName).toBe('DETAILS');
    expect(how.open).toBe(false);
    expect(text(how.querySelector('summary'))).toBe('Jak to policzono');
    expect(text(q('score-formula'))).toContain('krytyczny 4, wysoki 3, średni 2, niski 1');
    expect(text(q('score-breakdown'))).toBe(
      'Policzono kontroli: 4 (bez wykrytych problemów: 2, z ostrzeżeniem: 1, z błędem: 1); pominięto: 1 (weryfikacja ręczna). Suma wag: 7,5 z 13.',
    );
    const tables = Array.from(how.querySelectorAll('table.score-items'));
    expect(tables).toHaveLength(2);
    expect(text(tables[0].querySelector('caption'))).toBe('WCAG 2.1 (dokument Word): 50 na 100 (suma wag 5,5 z 11)');
    expect(Array.from(tables[0].querySelectorAll('thead th')).map((th) => text(th))).toEqual(['Kontrola', 'Krytyczność', 'Waga', 'Wynik', 'Punkty']);
    expect(Array.from(tables[0].querySelectorAll('tbody tr')).map(cells)).toEqual([
      'Język dokumentu | krytyczny | 4 | bez wykrytych problemów | 4',
      'Opisowe łącza | wysoki | 3 | ostrzeżenie | 1,5',
      'Tytuł dokumentu w metadanych | krytyczny | 4 | błąd | 0',
    ]);
  });

  it('Excel: one profile (no per-standard table), criteria with levels, and no wording that suggests conformance', () => {
    const { q, text, cells } = render(excel(), { critical: 1, high: 0, medium: 1, low: 2 });

    expect(text(q('score-label'))).toBe('Wskaźnik automatyczny');
    expect(text(q('score-value'))).toBe('45 na 100');
    expect(q('score-parts')).toBeNull();
    const table = q('score-how')!.querySelector('table.score-items')!;
    expect(Array.from(table.querySelectorAll('thead th')).map((th) => text(th))).toEqual(['Kryterium', 'Poziom', 'Waga', 'Wynik', 'Punkty']);
    expect(Array.from(table.querySelectorAll('tbody tr')).map(cells)).toEqual([
      '1.1.1 Treść nietekstowa | poziom A | 4 | błąd | 0',
      '1.4.3 Kontrast (minimum) | poziom AA | 3 | bez wykrytych problemów | 3',
      '2.4.6 Nagłówki i etykiety | poziom AA | 3 | ostrzeżenie | 1,5',
    ]);
    expect(text(q('score-block')).replaceAll('nie potwierdza zgodności', '')).not.toMatch(FORBIDDEN);
  });

  it('shows "brak danych" without a meter when nothing was counted – never 100', () => {
    const { q, text } = render(resultScore(noDataScore(), XLSX_SCORE_LABELS), null);

    expect(text(q('score-value'))).toBe('brak danych');
    expect(q('score-meter')).toBeNull();
    expect(text(q('score-no-data'))).toContain('wskaźnika nie policzono');
    expect(text(q('score-coverage'))).toBe('Policzono 0 z 2 kryteriów; 2 wymagają oceny ręcznej, nie dotyczą tego pliku albo zależą od programu.');
    expect(text(q('score-disclaimer'))).toBe(SCORE_DISCLAIMER);
    expect(q('criticality-counts')).toBeNull();
    expect(text(q('score-block'))).not.toContain('100 na 100');
  });

  it('renders nothing when the API sent no score', () => {
    const { el, q } = render(null);

    expect(q('score-block')).toBeNull();
    expect(el.textContent!.trim()).toBe('');
  });

  it('takes every colour from score.colors.ts (CSS variables on the block)', () => {
    const { q } = render(word());
    const block = q('score-block')!;

    for (const [key, value] of Object.entries(SCORE_COLORS)) expect(block.style.getPropertyValue(scoreCssName(key))).toBe(value);
  });

  it(
    'has no axe violations (WCAG 2.x A and AA): Word score, Excel score, no data, details open',
    async () => {
      for (const score of [word(), excel(), resultScore(noDataScore(), XLSX_SCORE_LABELS)]) {
        const { fixture, el, q } = render(score);
        expect(await axeViolations(el)).toEqual([]);
        q<HTMLDetailsElement>('score-how')!.open = true;
        fixture.detectChanges();
        expect(await axeViolations(el)).toEqual([]);
        fixture.destroy();
      }
    },
    AXE_TIMEOUT,
  );
});

describe('CriticalityBadge', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({ imports: [CriticalityBadge] }).compileComponents();
  });

  function render(level: ResultCriticality, long = false) {
    const fixture = TestBed.createComponent(CriticalityBadge);
    fixture.componentRef.setInput('level', level);
    fixture.componentRef.setInput('long', long);
    fixture.detectChanges();
    return (fixture.nativeElement as HTMLElement).querySelector<HTMLElement>('.crit')!;
  }

  it.each([
    ['critical', 'krytyczny'],
    ['high', 'wysoki'],
    ['medium', 'średni'],
    ['low', 'niski'],
  ] as const)('%s: says the level in text, not by colour only', (level, label) => {
    const badge = render(level);

    expect(badge.getAttribute('data-criticality')).toBe(level);
    // Widać skrót (pierwsza litera angielskiej nazwy poziomu); pełny tekst słyszy czytnik ekranu, a podpowiedź
    // po najechaniu podaje pełną nazwę.
    const letter = level[0].toUpperCase();
    expect(badge.textContent).toBe(`${letter} krytyczność: ${label}`);
    expect(badge.querySelector('[aria-hidden="true"]')!.textContent).toBe(letter);
    expect(badge.querySelector('.visually-hidden')!.textContent).toBe(` krytyczność: ${label}`);
    expect(badge.classList).toContain('short');
    expect(badge.getAttribute('title')).toBe(`Krytyczność: ${label}`);
  });

  it('long variant shows the prefix visibly', () => {
    const badge = render('high', true);

    expect(badge.textContent).toBe('krytyczność: wysoki');
    expect(badge.querySelector('span')!.classList).not.toContain('visually-hidden');
    expect(badge.getAttribute('title')).toBeNull();
  });

  it('takes its colours from score.colors.ts', () => {
    const badge = render('critical');

    expect(badge.style.getPropertyValue('--sc-critical-bg')).toBe(SCORE_COLORS.criticalBg);
    expect(badge.style.getPropertyValue('--sc-critical-text')).toBe(SCORE_COLORS.criticalText);
  });
});
