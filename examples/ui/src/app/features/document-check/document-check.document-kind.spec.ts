import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { DOCUMENT_KIND_HINT } from '../../core/document-kind';
import { StandardsCatalog, ValidationResult } from '../../core/models';
import { axeViolations } from '../../testing/a11y';
import { provideImmediateFileReader } from '../../testing/immediate-file-reader';
import { DocumentCheck } from './document-check';

// Sekcja „Rodzaj dokumentu” (tylko Word): szablon (domyślnie) albo dokument finalny. Pole documentKind idzie
// w żądaniu tylko dla dokumentu finalnego, wybór zostaje po zmianie typu pliku i po „Zakończ”, a nagłówek raportu
// podaje rodzaj jako fakt.

const STANDARDS = '/api/wcag-documents/standards';
const VALIDATE = '/api/wcag-documents/validate';
const WORKBOOKS_VALIDATE = '/api/wcag-workbooks/validate';

const WCAG = { key: 'wcag/2.1', id: 'wcag', version: '2.1', name: 'WCAG 2.1 AA (dokument Word)', confirmed: true, note: null };
const FINAL_SET = { key: 'dokument-finalny/1.0', id: 'dokument-finalny', version: '1.0', name: 'Dokument finalny: pozostałości szablonu', confirmed: true, note: 'Dołączany samoczynnie.' };

function catalog(): StandardsCatalog {
  return { standards: [WCAG], default: ['wcag/2.1'] };
}

function result(extra: Partial<ValidationResult> = {}): ValidationResult {
  return {
    status: 'Valid',
    summary: 'Dokument spełnia wszystkie automatycznie sprawdzane wymagania.',
    standards: [WCAG],
    document: { fileName: 'pismo.docx', title: 'Pismo', author: 'Jan', language: 'pl-PL', paragraphs: 3, headings: 1, tables: 0, images: 0 },
    counts: { errors: 0, warnings: 0, infos: 0 },
    issues: [],
    outline: [{ level: 1, text: 'Wstęp' }],
    wcag: null,
    reportId: 'r1',
    summaryTable: [],
    findings: [],
    ...extra,
  };
}

// Wynik dokumentu finalnego z pozostałością szablonu (zestaw dołączany przez walidator, zakres znaków w akapicie).
function finalResult(): ValidationResult {
  return result({
    status: 'Invalid',
    summary: '1 błąd.',
    standards: [WCAG, FINAL_SET],
    counts: { errors: 1, warnings: 0, infos: 0 },
    documentKind: 'final',
    summaryTable: [
      {
        standard: FINAL_SET.key,
        standardName: FINAL_SET.name,
        section: 'Dokument finalny',
        rows: [
          {
            id: 'final-variables',
            name: 'Bez niewypełnionych zapisów zmiennych (<…>)',
            status: 'Error',
            details: [{ code: 'FIN-VARIABLE', label: 'Niewypełniony zapis zmienny w dokumencie finalnym', message: 'Dokument finalny zawiera 1 niewypełniony zapis zmienny (<…>).', occurrences: 1, severity: 'Error' }],
            note: null,
          },
          { id: 'final-sample-mark', name: 'Bez napisu WZÓR', status: 'Passed', details: [], note: null },
        ],
      },
    ],
    findings: [
      {
        index: 0,
        code: 'FIN-VARIABLE',
        label: 'Niewypełniony zapis zmienny w dokumencie finalnym',
        severity: 'Error',
        category: 'Text',
        standard: FINAL_SET.key,
        standardName: FINAL_SET.name,
        message: 'Dokument finalny zawiera 1 niewypełniony zapis zmienny (<…>).',
        fixable: false,
        criteria: [],
        location: { key: 'body:Paragraph:2', kind: 'Paragraph', story: 'body', index: 2, subIndex: null, snippet: '<imię i nazwisko>', range: { start: 9, length: 17 } },
        occurrence: 1,
        occurrenceCount: 1,
        status: 'Required',
        statusLabel: 'WYMAGANE',
        fix: '1. Odszukaj wskazany zapis zmienny (<…>). 2. Zastąp go właściwą wartością.',
        scope: 'Range',
      },
    ],
  });
}

describe('DocumentCheck – document kind (template / final)', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [DocumentCheck],
      // Plik jest wczytywany do pamięci przed wysyłką (LocalFileReader, asynchronicznie); zamiennik oddaje go od razu,
      // więc żądanie jest dostępne zaraz po wyborze pliku.
      providers: [provideHttpClient(), provideHttpClientTesting(), provideImmediateFileReader()],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  function render() {
    const fixture = TestBed.createComponent(DocumentCheck);
    fixture.detectChanges();
    http.expectOne(STANDARDS).flush(catalog());
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const q = <T extends HTMLElement = HTMLElement>(testId: string) => el.querySelector<T>(`[data-testid="${testId}"]`);
    const radio = (kind: 'template' | 'final') => q<HTMLInputElement>(`document-kind-${kind}`)!;
    const choose = (kind: 'template' | 'final') => {
      radio(kind).click();
      fixture.detectChanges();
    };
    const chooseType = (id: 'docx' | 'xlsx') => {
      q<HTMLInputElement>(`file-type-${id}`)!.click();
      fixture.detectChanges();
    };
    const selectFile = (file: File) => {
      const input = q<HTMLInputElement>('file-input')!;
      Object.defineProperty(input, 'files', { value: [file], configurable: true });
      input.dispatchEvent(new Event('change'));
      fixture.detectChanges();
    };
    const headings = () => Array.from(el.querySelectorAll('form.setup > h2.field-label')).map((h) => h.textContent);
    return { fixture, el, q, radio, choose, chooseType, selectFile, headings };
  }

  const file = (name: string) => new File(['PK'], name, { type: 'application/octet-stream' });

  // ------------------------------------------------------------ sekcja formularza

  it('shows the "Rodzaj dokumentu" section between the standards and the file, with the template selected', () => {
    const { q, radio, headings } = render();

    expect(headings()).toEqual(['Co zrobić z plikiem', 'Standardy', 'Rodzaj dokumentu', 'Plik szablonu (*.docx)']);
    expect(radio('template').checked).toBe(true);
    expect(radio('final').checked).toBe(false);
    expect(radio('template').closest('label')!.textContent!.trim()).toBe('Szablon (może zawierać warianty i zmienne)');
    expect(radio('final').closest('label')!.textContent!.trim()).toBe('Dokument finalny (z danymi)');
    expect(q('document-kind-hint')!.textContent).toBe(DOCUMENT_KIND_HINT);
  });

  it('groups the radios in a fieldset with a legend and the hint as its description', () => {
    const { q, radio } = render();
    const group = q('document-kinds')!;

    expect(group.tagName).toBe('FIELDSET');
    expect(group.querySelector('legend')!.textContent).toBe('Rodzaj dokumentu');
    expect(group.getAttribute('aria-describedby')).toBe('document-kind-hint');
    expect(q('document-kind-hint')!.id).toBe('document-kind-hint');
    // Jedna grupa pól wyboru: strzałki przełączają wybór, Tab wchodzi do grupy raz (zachowanie natywne przeglądarki).
    expect(radio('template').type).toBe('radio');
    expect(radio('template').name).toBe('document-kind');
    expect(radio('final').name).toBe('document-kind');
    expect(group.querySelectorAll('[tabindex]').length).toBe(0);
    // Każde pole ma nazwę z otaczającej etykiety.
    expect(group.querySelectorAll('label input[type="radio"]').length).toBe(2);
  });

  it('switches the selection and keeps exactly one radio checked', () => {
    const { radio, choose } = render();

    choose('final');
    expect([radio('template').checked, radio('final').checked]).toEqual([false, true]);

    choose('template');
    expect([radio('template').checked, radio('final').checked]).toEqual([true, false]);
  });

  it('is not shown for Excel', () => {
    const { q, chooseType, headings } = render();
    chooseType('xlsx');

    expect(q('document-kinds')).toBeNull();
    expect(q('document-kind-hint')).toBeNull();
    expect(headings()).not.toContain('Rodzaj dokumentu');
  });

  // ------------------------------------------------------------ żądanie

  it('sends no documentKind field for a template (the request is the same as before the option existed)', () => {
    const { selectFile } = render();
    selectFile(file('pismo.docx'));

    const body = http.expectOne(VALIDATE).request.body as FormData;
    expect(Array.from(body.keys())).toEqual(['file', 'standards']);
    expect(body.has('documentKind')).toBe(false);
  });

  it('sends documentKind=final for a final document', () => {
    const { choose, selectFile } = render();
    choose('final');
    selectFile(file('pismo.docx'));

    const body = http.expectOne(VALIDATE).request.body as FormData;
    expect(Array.from(body.keys())).toEqual(['file', 'standards', 'documentKind']);
    expect(body.getAll('documentKind')).toEqual(['final']);
    expect(body.getAll('standards')).toEqual(['wcag/2.1']);
  });

  it('sends no documentKind after switching back to the template', () => {
    const { choose, selectFile } = render();
    choose('final');
    choose('template');
    selectFile(file('pismo.docx'));

    expect((http.expectOne(VALIDATE).request.body as FormData).has('documentKind')).toBe(false);
  });

  // Błąd usługi: formularz wraca z komunikatem przy polu pliku; sekcja „Rodzaj dokumentu” zostaje z tym samym wyborem,
  // a „Spróbuj ponownie” wysyła plik jeszcze raz z tym samym rodzajem.
  it('keeps the section next to the upload notice and re-sends documentKind=final on "Spróbuj ponownie"', () => {
    const { q, radio, choose, selectFile, fixture, headings } = render();
    choose('final');
    selectFile(file('pismo.docx'));
    http.expectOne(VALIDATE).error(new ProgressEvent('error'));
    fixture.detectChanges();

    expect(q('upload-notice')).toBeTruthy();
    expect(headings()).toEqual(['Co zrobić z plikiem', 'Standardy', 'Rodzaj dokumentu', 'Plik szablonu (*.docx)']);
    expect(radio('final').checked).toBe(true);

    q('notice-action-retry')!.click();
    fixture.detectChanges();

    const body = http.expectOne(VALIDATE).request.body as FormData;
    expect(Array.from(body.keys())).toEqual(['file', 'standards', 'documentKind']);
    expect(body.getAll('documentKind')).toEqual(['final']);
    expect((body.get('file') as File).name).toBe('pismo.docx');
  });

  // Formularz jest widoczny razem z komunikatem, więc rodzaj można jeszcze poprawić – ponowienie bierze bieżący wybór.
  it('uses the kind chosen while the notice is shown when the upload is retried', () => {
    const { q, choose, selectFile, fixture } = render();
    selectFile(file('pismo.docx'));
    http.expectOne(VALIDATE).error(new ProgressEvent('error'));
    fixture.detectChanges();

    choose('final');
    q('notice-action-retry')!.click();
    fixture.detectChanges();

    expect((http.expectOne(VALIDATE).request.body as FormData).getAll('documentKind')).toEqual(['final']);
  });

  it('does not send the Word document kind with an Excel workbook', () => {
    const { choose, chooseType, selectFile } = render();
    choose('final');
    chooseType('xlsx');
    selectFile(file('budzet.xlsx'));

    const body = http.expectOne(WORKBOOKS_VALIDATE).request.body as FormData;
    expect(body.has('documentKind')).toBe(false);
  });

  // ------------------------------------------------------------ pamiętanie wyboru

  it('remembers the choice when the file type is switched to Excel and back', () => {
    const { radio, choose, chooseType } = render();
    choose('final');

    chooseType('xlsx');
    chooseType('docx');

    expect([radio('template').checked, radio('final').checked]).toEqual([false, true]);
  });

  it('remembers the choice after "Zakończ" and uses it for the next file', () => {
    const { fixture, q, radio, choose, selectFile } = render();
    choose('final');
    selectFile(file('pismo.docx'));
    http.expectOne(VALIDATE).flush(finalResult());
    fixture.detectChanges();

    q('next-button')!.click();
    fixture.detectChanges();

    expect([radio('template').checked, radio('final').checked]).toEqual([false, true]);
    selectFile(file('drugie.docx'));
    expect((http.expectOne(VALIDATE).request.body as FormData).getAll('documentKind')).toEqual(['final']);
  });

  // ------------------------------------------------------------ nagłówek raportu

  it('shows the kind as a fact in the report header: template', () => {
    const { fixture, q, el, selectFile } = render();
    selectFile(file('pismo.docx'));
    http.expectOne(VALIDATE).flush(result());
    fixture.detectChanges();

    expect(q('document-kind-line')!.textContent).toBe('szablon');
    expect(q('document-kind-line')!.tagName).toBe('DD');
    expect(q('document-kind-line')!.previousElementSibling!.textContent).toBe('Rodzaj dokumentu');
    expect(Array.from(el.querySelectorAll('dl.facts')[0].querySelectorAll('dt')).map((dt) => dt.textContent)).toEqual(['Standardy', 'Dokument', 'Rodzaj dokumentu']);
  });

  it('shows the kind as a fact in the report header: final document, with the leftover finding and the added set', () => {
    const { fixture, el, q, choose, selectFile } = render();
    choose('final');
    selectFile(file('pismo.docx'));
    http.expectOne(VALIDATE).flush(finalResult());
    fixture.detectChanges();

    expect(q('document-kind-line')!.textContent).toBe('dokument finalny');
    expect(q('standards-line')!.textContent).toBe('WCAG 2.1 AA (dokument Word); Dokument finalny: pozostałości szablonu');
    expect(q('summary')!.textContent).toContain('Wynik: niepoprawny. 1 błąd.');

    // Panele zakładek są w DOM od razu (nieaktywne mają atrybut hidden): lista wyników zawiera pozostałość szablonu.
    expect(el.querySelector('#report-panel-findings')!.textContent).toContain('Niewypełniony zapis zmienny w dokumencie finalnym');
    // Kontrole standardów są w zakładce „Standardy”, każdy standard osobno.
    el.querySelector<HTMLElement>('[data-standard-tab="dokument-finalny/1.0"]')!.click();
    fixture.detectChanges();
    expect(el.querySelector('#report-panel-standards')!.textContent).toContain('Bez napisu WZÓR');
    expect(el.querySelector('#report-panel-summary')!.textContent).not.toContain('Bez napisu WZÓR');
  });

  // ------------------------------------------------------------ axe

  // Zakres: panel sekcji „Rodzaj dokumentu”. Sekcje „Standardy” i „Plik szablonu” ścieżki Word mają DOM zamrożony
  // bramką regresji (document-check.word-gate.spec.ts) i nie są przedmiotem tego testu.
  it('has no axe violations (WCAG 2.x A and AA) in the "Rodzaj dokumentu" section for both choices', async () => {
    const { q, choose } = render();
    const panel = q('document-kinds')!.parentElement!;
    expect(panel.previousElementSibling!.textContent).toBe('Rodzaj dokumentu');
    expect(await axeViolations(panel)).toEqual([]);

    choose('final');
    expect(await axeViolations(panel)).toEqual([]);
  });

  it('has no axe violations (WCAG 2.x A and AA) in the report of a final document', async () => {
    const { fixture, el, choose, selectFile } = render();
    choose('final');
    selectFile(file('pismo.docx'));
    http.expectOne(VALIDATE).flush(finalResult());
    fixture.detectChanges();

    expect(await axeViolations(el)).toEqual([]);
  });
});
