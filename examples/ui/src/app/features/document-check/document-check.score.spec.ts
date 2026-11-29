import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { Finding, Standard, StandardsCatalog, ValidationResult } from '../../core/models';
import { SCORE_DISCLAIMER } from '../../core/score-models';
import { XlsxValidationResult } from '../../core/xlsx-models';
import { axeViolations } from '../../testing/a11y';
import { noDataScore, wordScore, xlsxScore } from '../../testing/score';
import { finding as xlsxFinding, noFindingsResult, workbookResult } from '../../testing/xlsx-results';
import { provideImmediateFileReader } from '../../testing/immediate-file-reader';
import { DocumentCheck } from './document-check';

const STANDARDS = '/api/wcag-documents/standards';
const VALIDATE = '/api/wcag-documents/validate';
const WORKBOOKS_VALIDATE = '/api/wcag-workbooks/validate';
const AXE_TIMEOUT = 30_000;
const FORBIDDEN = /\bzgodn[yae]\b|\bspełnia\b|zaliczon|dostępny cyfrowo|w pełni dostępn|brak błędów|certyfikat/i;

const WCAG: Standard = { key: 'wcag/2.1', id: 'wcag', version: '2.1', name: 'WCAG 2.1 (dokument Word)', confirmed: true, note: null };
const V19: Standard = { key: 'firmowy/1.9', id: 'firmowy', version: '1.9', name: 'Standard pism firmowych 1.9', confirmed: true, note: null };

function catalog(): StandardsCatalog {
  return { standards: [WCAG, V19], default: ['wcag/2.1', 'firmowy/1.9'] };
}

function wordFinding(index: number, overrides: Partial<Finding> = {}): Finding {
  return {
    index,
    code: 'TITLE_MISSING',
    label: 'Brak tytułu dokumentu',
    severity: 'Error',
    category: 'Metadata',
    standard: 'wcag/2.1',
    standardName: 'WCAG 2.1 (dokument Word)',
    message: 'Dokument nie ma tytułu.',
    fixable: true,
    criteria: ['2.4.2'],
    location: null,
    occurrence: 1,
    occurrenceCount: 1,
    criticality: 'Critical',
    criticalityLabel: 'krytyczny',
    ...overrides,
  };
}

// Odpowiedź API z krytycznością i wskaźnikiem: błąd krytyczny, błąd wysoki (wyjątek), ostrzeżenie i informacja.
function wordResult(overrides: Partial<ValidationResult> = {}): ValidationResult {
  return {
    status: 'Invalid',
    summary: '2 błędy, 1 ostrzeżenie, 1 informacja.',
    standards: [WCAG, V19],
    document: { fileName: 'pismo.docx', title: null, author: 'Jan', language: 'pl-PL', paragraphs: 3, headings: 1, tables: 0, images: 0 },
    counts: { errors: 2, warnings: 1, infos: 1 },
    issues: [],
    outline: [{ level: 1, text: 'Wstęp' }],
    wcag: null,
    reportId: 'r1',
    summaryTable: [
      {
        standard: 'wcag/2.1',
        standardName: 'WCAG 2.1 (dokument Word)',
        section: 'Dokument',
        rows: [
          {
            id: 'title',
            name: 'Tytuł dokumentu w metadanych',
            status: 'Error',
            details: [{ code: 'TITLE_MISSING', label: 'Brak tytułu dokumentu', message: 'Dokument nie ma tytułu.', occurrences: 1, severity: 'Error', criticality: 'Critical', criticalityLabel: 'krytyczny' }],
            note: null,
          },
          { id: 'language', name: 'Język dokumentu', status: 'Passed', details: [], note: null },
        ],
      },
    ],
    findings: [
      wordFinding(0),
      wordFinding(1, { code: 'EMPTY_HEADING', label: 'Pusty nagłówek', category: 'Headings', message: 'Nagłówek jest pusty.', criteria: ['1.3.1'], criticality: 'High', criticalityLabel: 'wysoki' }),
      wordFinding(2, { code: 'INVALID_MARGINS', label: 'Marginesy inne niż wymagane', severity: 'Warning', category: 'Quality', standard: 'firmowy/1.9', standardName: 'Standard pism firmowych 1.9', message: 'Margines górny ma 72 pt.', criteria: [], criticality: 'Medium', criticalityLabel: 'średni' }),
      wordFinding(3, { code: 'MANUAL_CHECK_SUGGESTED', label: 'Zalecane sprawdzenie ręczne', severity: 'Info', category: 'Document', message: 'Sprawdź ręcznie.', criteria: [], criticality: 'Low', criticalityLabel: 'niski' }),
    ],
    criticality: { critical: 1, high: 1, medium: 1, low: 1 },
    score: wordScore(),
    ...overrides,
  };
}

function xlsxResult(overrides: Partial<XlsxValidationResult> = {}): XlsxValidationResult {
  return workbookResult({
    findings: [
      xlsxFinding({ index: 0, code: 'XL-ALT-MISSING', title: 'Obiekt bez tekstu alternatywnego', criticality: 'Critical', criticalityLabel: 'krytyczny' }),
      xlsxFinding({ index: 1, code: 'XL-CONTRAST', title: 'Za niski kontrast tekstu', wcag: [{ sc: '1.4.3', level: 'AA', name: 'Kontrast (minimum)' }], criticality: 'High', criticalityLabel: 'wysoki' }),
      xlsxFinding({ index: 2, code: 'XL-SHEET-NAME', title: 'Nazwa arkusza nie opisuje zawartości', severity: 'Warning', severityLabel: 'Ostrzeżenie', checkType: 'Heuristic', checkTypeLabel: 'heurystyka – wymaga potwierdzenia przez człowieka', criticality: 'Medium', criticalityLabel: 'średni' }),
      xlsxFinding({ index: 3, code: 'XL-SENSORY', title: 'Tekst odwołuje się do koloru', severity: 'NeedsReview', severityLabel: 'Do weryfikacji', checkType: 'Heuristic', checkTypeLabel: 'heurystyka – wymaga potwierdzenia przez człowieka', criticality: 'Low', criticalityLabel: 'niski' }),
    ],
    counts: { errors: 2, warnings: 1, needsReview: 1, info: 0, manualChecks: 2 },
    criticality: { critical: 1, high: 1, medium: 1, low: 1 },
    score: xlsxScore(),
    ...overrides,
  });
}

// Krytyczność i wskaźnik automatyczny na ekranie raportu – te same bloki dla Word i Excel.
describe('DocumentCheck – criticality badges and the automatic score', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [DocumentCheck],
      // Plik jest wczytywany do pamięci przed wysyłką (LocalFileReader, asynchronicznie); zamiennik oddaje go od razu,
      // więc żądanie jest dostępne zaraz po wyborze pliku.
      providers: [provideHttpClient(), provideHttpClientTesting(), provideImmediateFileReader()],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    localStorage.clear();
  });

  afterEach(() => {
    http.verify();
    document.body.replaceChildren();
    localStorage.clear();
  });

  function render() {
    const fixture = TestBed.createComponent(DocumentCheck);
    document.body.appendChild(fixture.nativeElement);
    fixture.detectChanges();
    http.expectOne(STANDARDS).flush(catalog());
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const q = <T extends HTMLElement = HTMLElement>(testId: string) => el.querySelector<T>(`[data-testid="${testId}"]`);
    const all = <T extends HTMLElement = HTMLElement>(testId: string) => Array.from(el.querySelectorAll<T>(`[data-testid="${testId}"]`));
    const text = (node: Element | null) => (node?.textContent ?? '').replace(/\s+/g, ' ').trim();
    const selectFile = (file: File) => {
      const input = q<HTMLInputElement>('file-input')!;
      Object.defineProperty(input, 'files', { value: [file], configurable: true });
      input.dispatchEvent(new Event('change'));
      fixture.detectChanges();
    };
    const word = (result: ValidationResult = wordResult()) => {
      selectFile(new File(['PK'], 'pismo.docx', { type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' }));
      http.expectOne(VALIDATE).flush(result);
      fixture.detectChanges();
    };
    const excel = (result: XlsxValidationResult = xlsxResult()) => {
      q<HTMLInputElement>('file-type-xlsx')!.click();
      fixture.detectChanges();
      selectFile(new File(['PK'], 'budzet.xlsx', { type: 'application/octet-stream' }));
      http.expectOne(WORKBOOKS_VALIDATE).flush(result);
      fixture.detectChanges();
    };
    // Podgląd strony (Word) dociąga się po zaznaczeniu pozycji – w tych testach nieistotny, żądania są zdejmowane.
    const drain = () => {
      http.match(() => true);
      fixture.detectChanges();
    };
    const showTab = (tab: 'summary' | 'findings' | 'hierarchy') => {
      q(`tab-${tab}`)!.click();
      fixture.detectChanges();
      drain();
    };
    const pick = (index: number) => {
      q(`finding-${index}`)!.click();
      fixture.detectChanges();
      drain();
    };
    return { fixture, el, q, all, text, word, excel, showTab, pick };
  }

  // ------------------------------------------------------------ Word

  it('Word: shows the score block at the top of the summary tab, with the disclaimer and per-standard rows', () => {
    const { q, text, word, showTab } = render();
    word();
    showTab('summary');

    const panel = q('panel-summary')!;
    const block = q('score-block')!;
    // Blok jest pierwszym elementem zakładki „Podsumowanie”; kontrole standardów są w zakładce „Standardy”.
    expect(panel.firstElementChild!.tagName.toLowerCase()).toBe('app-score-block');
    expect(panel.contains(block)).toBe(true);
    expect(text(q('score-label'))).toBe('Wskaźnik zgodności z wybranymi standardami (automatyczny)');
    expect(text(q('score-value'))).toBe('58 na 100');
    expect(q('score-meter')!.getAttribute('aria-valuetext')).toBe('58 na 100');
    expect(text(q('score-disclaimer'))).toBe(SCORE_DISCLAIMER);
    expect(Array.from(q('score-parts')!.querySelectorAll('tbody tr')).map((r) => r.getAttribute('data-part'))).toEqual(['wcag/2.1', 'firmowy/1.9']);
    expect(text(q('criticality-counts'))).toContain('Zgłoszenia według krytyczności: ');
    expect(Array.from(q('criticality-counts')!.querySelectorAll('li')).map((li) => text(li))).toEqual([
      'krytyczność: krytyczny 1',
      'krytyczność: wysoki 1',
      'krytyczność: średni 1',
      'krytyczność: niski 1',
    ]);
    // Werdykt i tabela kontroli zostają bez zmian (tabela – w zakładce „Standardy”).
    expect(text(q('summary'))).toBe('Wynik: niepoprawny. 2 błędy, 1 ostrzeżenie, 1 informacja.');
    expect(panel.querySelector('.standard-block')).toBeNull();
    expect(q('panel-standards')!.querySelector('[data-check="title"]')!.getAttribute('data-status')).toBe('Error');
  });

  it('Word: criticality badge in the summary details, in every list row and in the detail panel – always as text', () => {
    const { q, all, text, word, showTab, pick } = render();
    word();

    // Odznaka pokazuje skrót (C, H, M, L); pełna nazwa jest w podpowiedzi i w tekście dla czytnika ekranu.
    const detail = q('panel-standards')!.querySelector('[data-code="TITLE_MISSING"]')!;
    expect(text(detail)).toBe('C krytyczność: krytyczny Brak tytułu dokumentu – Dokument nie ma tytułu.');

    showTab('findings');
    const badges = all('finding-criticality');
    expect(badges.map((b) => text(b))).toEqual(['C krytyczność: krytyczny', 'H krytyczność: wysoki', 'M krytyczność: średni', 'L krytyczność: niski']);
    expect(badges.map((b) => b.querySelector('.crit')!.getAttribute('title'))).toEqual(['Krytyczność: krytyczny', 'Krytyczność: wysoki', 'Krytyczność: średni', 'Krytyczność: niski']);
    expect(badges.map((b) => b.querySelector('.crit > [aria-hidden="true"]')!.textContent)).toEqual(['C', 'H', 'M', 'L']);
    expect(badges.map((b) => b.querySelector('.crit')!.getAttribute('data-criticality'))).toEqual(['critical', 'high', 'medium', 'low']);
    // Odznaka stoi obok wagi; kolejność listy jak w odpowiedzi API.
    expect(text(q('finding-0'))).toContain('błąd C krytyczność: krytyczny Brak tytułu dokumentu');
    expect(text(q('finding-1'))).toContain('błąd H krytyczność: wysoki Pusty nagłówek');
    expect(all('finding-criticality').length).toBe(4);
    expect(all('finding-criticality').map((b) => b.closest('button')!.getAttribute('data-testid'))).toEqual(['finding-0', 'finding-1', 'finding-2', 'finding-3']);

    pick(1);
    expect(text(q('finding-detail-criticality'))).toBe('krytyczność: wysoki');
    // W szczegółach widać samą nazwę poziomu; przedrostek „krytyczność:” słyszy tylko czytnik ekranu.
    expect(q('finding-detail-criticality')!.querySelector('.visually-hidden')!.textContent).toBe('krytyczność: ');
  });

  it('Word: an older API without criticality and score renders the report as before (no block, no badges)', () => {
    const { q, all, word, showTab } = render();
    const result = wordResult({ score: undefined, criticality: undefined });
    result.findings = result.findings.map((f) => ({ ...f, criticality: undefined, criticalityLabel: undefined }));
    result.summaryTable[0].rows[0].details[0].criticality = undefined;
    word(result);

    expect(q('score-block')).toBeNull();
    expect(q('panel-summary')!.querySelector('app-criticality-badge')).toBeNull();
    expect(q('panel-standards')!.querySelector('app-criticality-badge')).toBeNull();
    showTab('findings');
    expect(all('finding-criticality')).toEqual([]);
    expect(q('finding-0')).not.toBeNull();
  });

  // ------------------------------------------------------------ Excel

  it('Excel: the same score block and badges; the label and texts never suggest conformance', () => {
    const { q, all, text, excel, showTab, pick } = render();
    excel();
    showTab('summary');

    expect(q('panel-summary')!.firstElementChild!.tagName.toLowerCase()).toBe('app-score-block');
    expect(text(q('score-label'))).toBe('Wskaźnik automatyczny');
    expect(text(q('score-value'))).toBe('45 na 100');
    expect(text(q('score-disclaimer'))).toBe(SCORE_DISCLAIMER);
    expect(q('score-parts')).toBeNull();
    expect(text(q('score-breakdown'))).toContain('Policzono kryteriów: 3');
    // Zdanie podsumowania i dotychczasowe zastrzeżenie Excela bez zmian.
    expect(text(q('disclaimer-line'))).toBe('Wynik automatyczny nie potwierdza zgodności z WCAG');
    expect(text(q('xlsx-disclaimer'))).toContain('Wynik automatyczny nie potwierdza zgodności z WCAG.');

    showTab('findings');
    expect(all('finding-criticality').map((b) => text(b))).toEqual(['C krytyczność: krytyczny', 'H krytyczność: wysoki', 'M krytyczność: średni', 'L krytyczność: niski']);
    pick(0);
    expect(text(q('finding-detail-criticality'))).toBe('krytyczność: krytyczny');

    for (const tab of ['summary', 'findings'] as const) {
      showTab(tab);
      expect(text(q('result')).replaceAll('nie potwierdza zgodności', '')).not.toMatch(FORBIDDEN);
    }
    expect(text(q('result'))).not.toMatch(/\d+\s*%/);
  });

  it('Word: a verified finding no longer counts – the score and the criticality counts come back recalculated', () => {
    const { fixture, q, all, text, word, showTab, pick } = render();
    const result = wordResult();
    word(result);
    expect(text(q('score-value'))).toBe('58 na 100');

    showTab('findings');
    pick(0);
    q('verify-button')!.click();
    fixture.detectChanges();
    const request = http.expectOne((r) => r.url.endsWith('/score'));
    expect(request.request.body).toEqual({ verified: [0] });
    request.flush({
      verified: 1,
      criticality: { critical: 0, high: 1, medium: 1, low: 1 },
      score: { ...result.score!, value: 73, valueText: '73 na 100' },
    });
    fixture.detectChanges();

    expect(text(q('score-value'))).toBe('73 na 100');
    expect(Array.from(q('criticality-counts')!.querySelectorAll('li')).map((li) => text(li))).toEqual([
      'krytyczność: krytyczny 0',
      'krytyczność: wysoki 1',
      'krytyczność: średni 1',
      'krytyczność: niski 1',
    ]);
    // Lista zgłoszeń zostaje pełna – zmienia się tylko to, co liczy się do wskaźnika.
    expect(all('finding-criticality').length).toBe(4);

    // Cofnięcie weryfikacji: wraca wskaźnik z wyniku sprawdzania.
    q('verify-button')!.click();
    fixture.detectChanges();
    http.expectNone((r) => r.url.endsWith('/score'));
    expect(text(q('score-value'))).toBe('58 na 100');
  });

  // ------------------------------------------------------------ filtrowanie listy zgłoszeń

  it('filters the findings list by text, criticality and verification state', () => {
    const { fixture, q, all, text, word, showTab, pick } = render();
    word();
    showTab('findings');
    const shown = () => all('findings-list')[0].querySelectorAll('button.finding').length ? Array.from(q('findings-list')!.querySelectorAll('button.finding')).map((b) => b.getAttribute('data-code')) : [];
    const set = (testId: string, value: string, event: 'input' | 'change') => {
      const field = q<HTMLInputElement | HTMLSelectElement>(testId)!;
      field.value = value;
      field.dispatchEvent(new Event(event));
      fixture.detectChanges();
      http.match(() => true);
    };

    // Pod nagłówkiem „Lista zgłoszeń” zawsze widać wyszukiwarkę; listy filtrów pokazuje ikona filtra obok niej.
    const toggle = q<HTMLButtonElement>('filter-toggle')!;
    expect(q('filter-text')!.nextElementSibling).toBe(toggle);
    expect(toggle.getAttribute('aria-label')).toBe('Pokaż filtry');
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(toggle.getAttribute('aria-controls')).toBe('filter-more');
    expect(toggle.querySelector('svg')!.getAttribute('aria-hidden')).toBe('true');
    expect(q('filter-more')).toBeNull();
    expect(q('filter-kind')).toBeNull();
    toggle.click();
    fixture.detectChanges();
    expect(toggle.getAttribute('aria-label')).toBe('Ukryj filtry');
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(q('filter-more')!.id).toBe('filter-more');
    expect(text(q('findings-list-title'))).toBe('Lista zgłoszeń');
    expect(q('findings-list-title')!.tagName).toBe('H3');
    expect(q('findings-list-title')!.parentElement!.nextElementSibling).toBe(q('findings-filter'));
    expect(q('findings-filter')!.getAttribute('role')).toBe('search');
    expect(q('findings-filter')!.nextElementSibling).toBe(q('findings-list'));
    // Bez filtrów nie ma wiersza „Pokazano…”, a paska postępu nie ma wcale.
    expect(q('filter-status')).toBeNull();
    expect(q('review-progress')).toBeNull();
    expect(Array.from(q('filter-criticality')!.querySelectorAll('option')).map((o) => text(o))).toEqual([
      'Krytyczność: wszystkie',
      'C – krytyczny',
      'H – wysoki',
      'M – średni',
      'L – niski',
    ]);
    expect(Array.from(q('filter-state')!.querySelectorAll('option')).map((o) => text(o))).toEqual(['Weryfikacja: wszystkie', 'Do przejrzenia', 'Zweryfikowane']);
    expect(shown()).toEqual(['TITLE_MISSING', 'EMPTY_HEADING', 'INVALID_MARGINS', 'MANUAL_CHECK_SUGGESTED']);

    // Tekst: tytuł, komunikat albo kod; wielkość liter bez znaczenia, każde słowo musi pasować.
    set('filter-text', 'NAGŁÓWEK pusty', 'input');
    expect(shown()).toEqual(['EMPTY_HEADING']);
    expect(text(q('filter-status'))).toBe('Pokazano 1 z 4. Wyczyść filtry');
    set('filter-text', 'invalid_margins', 'input');
    expect(shown()).toEqual(['INVALID_MARGINS']);
    set('filter-text', 'czegoś takiego nie ma', 'input');
    expect(shown()).toEqual([]);
    expect(text(q('filter-empty'))).toBe('Żadne zgłoszenie nie pasuje do filtrów.');

    q('filter-clear')!.click();
    fixture.detectChanges();
    expect(q<HTMLInputElement>('filter-text')!.value).toBe('');
    expect(shown().length).toBe(4);

    // Rodzaj zgłoszenia: lista rodzajów z wyniku, alfabetycznie, z liczbą wystąpień.
    expect(Array.from(q('filter-kind')!.querySelectorAll('option')).map((o) => text(o))).toEqual([
      'Rodzaj: wszystkie',
      'Brak tytułu dokumentu (1)',
      'Marginesy inne niż wymagane (1)',
      'Pusty nagłówek (1)',
      'Zalecane sprawdzenie ręczne (1)',
    ]);
    set('filter-kind', 'INVALID_MARGINS', 'change');
    expect(shown()).toEqual(['INVALID_MARGINS']);
    expect(text(q('filter-status'))).toBe('Pokazano 1 z 4. Wyczyść filtry');
    q('filter-clear')!.click();
    fixture.detectChanges();
    expect(q<HTMLSelectElement>('filter-kind')!.value).toBe('');
    expect(shown().length).toBe(4);

    // Krytyczność.
    set('filter-criticality', 'high', 'change');
    expect(shown()).toEqual(['EMPTY_HEADING']);
    set('filter-criticality', '', 'change');

    // Stan weryfikacji: zweryfikowane zgłoszenie znika z „Do przejrzenia”, a licznik zakładki maleje.
    pick(0);
    // Sekcje szczegółów mają proste etykiety („Jak naprawić” i „Podgląd” dochodzą, gdy zgłoszenie je ma).
    expect(Array.from(q('finding-detail')!.querySelectorAll('h5')).map((h) => text(h))).toEqual(['Opis', 'Informacje']);
    q('verify-button')!.click();
    fixture.detectChanges();
    expect(text(q('tab-findings'))).toBe('Zgłoszenia (3 z 4)');
    set('filter-state', 'open', 'change');
    expect(shown()).toEqual(['EMPTY_HEADING', 'INVALID_MARGINS', 'MANUAL_CHECK_SUGGESTED']);
    // „Następny” idzie po przefiltrowanej liście, licząc od miejsca zaznaczonego zgłoszenia.
    expect(q<HTMLButtonElement>('finding-prev')!.disabled).toBe(true);
    q('finding-next')!.click();
    fixture.detectChanges();
    http.match(() => true);
    expect(q('finding-1')!.classList).toContain('selected');
    set('filter-state', 'verified', 'change');
    expect(shown()).toEqual(['TITLE_MISSING']);
    // Filtry łączą się ze sobą.
    set('filter-criticality', 'low', 'change');
    expect(shown()).toEqual([]);
    expect(text(q('filter-status'))).toBe('Pokazano 0 z 4. Wyczyść filtry');

    // Schowanie list ich nie wyłącza: ikona jest wyróżniona, stan „Pokazano…” zostaje, a wybór wraca po otwarciu.
    toggle.click();
    fixture.detectChanges();
    expect(q('filter-more')).toBeNull();
    expect(toggle.classList).toContain('active');
    expect(shown()).toEqual([]);
    expect(text(q('filter-status'))).toBe('Pokazano 0 z 4. Wyczyść filtry');
    toggle.click();
    fixture.detectChanges();
    expect(q<HTMLSelectElement>('filter-criticality')!.value).toBe('low');
    expect(q<HTMLSelectElement>('filter-state')!.value).toBe('verified');
    q('filter-clear')!.click();
    fixture.detectChanges();
    expect(q('filter-status')).toBeNull();
    expect(shown().length).toBe(4);
  });

  it('Excel: no automatically evaluated criteria → "brak danych", and the verdict stays the library sentence', () => {
    const { q, text, excel } = render();
    const result = noFindingsResult();
    excel({ ...result, criticality: { critical: 0, high: 0, medium: 0, low: 0 }, score: noDataScore() });

    expect(text(q('score-value'))).toBe('brak danych');
    expect(q('score-meter')).toBeNull();
    expect(text(q('summary'))).toBe('Nie wykryto automatycznie niezgodności. 3 kryteria wymagają oceny ręcznej.');
    expect(q('summary')!.classList).not.toContain('status-ok');
    expect(text(q('result')).replaceAll('nie potwierdza zgodności', '')).not.toMatch(FORBIDDEN);
  });

  // ------------------------------------------------------------ dostępność

  it.each([
    ['Word', 'summary'],
    ['Word', 'findings'],
    ['Excel', 'summary'],
    ['Excel', 'findings'],
  ] as const)(
    'has no axe violations (WCAG 2.x A and AA): %s report with the score and badges, %s tab',
    async (format, tab) => {
      const { fixture, el, q, word, excel, showTab, pick } = render();
      if (format === 'Word') word();
      else excel();
      showTab(tab);
      if (tab === 'summary') {
        q<HTMLDetailsElement>('score-how')!.open = true;
      } else {
        pick(0);
      }
      fixture.detectChanges();

      expect(await axeViolations(el)).toEqual([]);
    },
    AXE_TIMEOUT,
  );
});
