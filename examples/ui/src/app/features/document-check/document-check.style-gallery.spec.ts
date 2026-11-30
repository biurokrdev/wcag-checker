import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { StandardsCatalog, ValidationResult } from '../../core/models';
import { DEFAULT_PREPARE_SETTINGS, PREPARE_OPTION_IDS, StyleGalleryResult, WORD_ACTION_OPTIONS, loadPrepareSettings, styleGalleryBlob, styleGallerySummary } from '../../core/style-gallery';
import { axeViolations } from '../../testing/a11y';
import { provideImmediateFileReader } from '../../testing/immediate-file-reader';
import { DocumentCheck } from './document-check';

// „Przygotuj dokument” (tylko Word): plik i ustawienia idą do api/wcag-documents/prepare, a po chwili pojawia się panel
// z przyciskiem „Pobierz plik”. Sekcja „Ustawienia”: nazwa firmy (także dla sprawdzania), tytuł, tekst stopki i zakres.

const STANDARDS = '/api/wcag-documents/standards';
const VALIDATE = '/api/wcag-documents/validate';
const PREPARE = '/api/wcag-documents/prepare';

const WCAG = { key: 'wcag/2.1', id: 'wcag', version: '2.1', name: 'WCAG 2.1 AA (dokument Word)', confirmed: true, note: null };

function catalog(): StandardsCatalog {
  return { standards: [WCAG], default: ['wcag/2.1'] };
}

function prepared(extra: Partial<StyleGalleryResult> = {}): StyleGalleryResult {
  return {
    fileName: 'pismo_przygotowany.docx',
    standard: 'Standard pism firmowych 2.0',
    institution: 'SUN Leasing Sp. z o.o.',
    added: 2,
    existing: 1,
    styles: [
      { name: 'SUN Tekst', kind: 'Paragraph', inGallery: true, action: 'Existing' },
      { name: 'SUN Hiperłącze', kind: 'Character', inGallery: true, action: 'Added' },
      { name: 'SUN Tabela', kind: 'Table', inGallery: true, action: 'Added' },
    ],
    changes: ['Dodano style standardu do Galerii stylów (2).', 'Autorem ustawiono „SUN Leasing Sp. z o.o.”.'],
    documentBase64: btoa('PK-plik'),
    ...extra,
  };
}

function validation(): ValidationResult {
  return {
    status: 'Valid',
    summary: 'Dokument spełnia wszystkie automatycznie sprawdzane wymagania.',
    standards: [WCAG],
    document: { fileName: 'pismo_przygotowany.docx', title: 'Pismo', author: 'Jan', language: 'pl-PL', paragraphs: 3, headings: 1, tables: 0, images: 0 },
    counts: { errors: 0, warnings: 0, infos: 0 },
    issues: [],
    outline: [{ level: 1, text: 'Wstęp' }],
    wcag: null,
    reportId: 'r1',
    summaryTable: [],
    findings: [],
  };
}

describe('DocumentCheck – prepare document', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    localStorage.clear();
    await TestBed.configureTestingModule({
      imports: [DocumentCheck],
      providers: [provideHttpClient(), provideHttpClientTesting(), provideImmediateFileReader()],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    http.verify();
    localStorage.clear();
  });

  function render() {
    const fixture = TestBed.createComponent(DocumentCheck);
    fixture.detectChanges();
    http.expectOne(STANDARDS).flush(catalog());
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const q = <T extends HTMLElement = HTMLElement>(testId: string) => el.querySelector<T>(`[data-testid="${testId}"]`);
    const click = (testId: string) => {
      q(testId)!.click();
      fixture.detectChanges();
    };
    const type = (testId: string, value: string) => {
      const input = q<HTMLInputElement>(testId)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
      fixture.detectChanges();
    };
    const selectFile = (file: File) => {
      const input = q<HTMLInputElement>('file-input')!;
      Object.defineProperty(input, 'files', { value: [file], configurable: true });
      input.dispatchEvent(new Event('change'));
      fixture.detectChanges();
    };
    const headings = () => Array.from(el.querySelectorAll('form.setup > h2.field-label')).map((h) => h.textContent);
    // Ustawienia są schowane pod przyciskiem – testy pól najpierw je otwierają.
    const openSettings = () => {
      if (!q('settings')) click('settings-toggle');
    };
    const fields = (form: FormData) => Object.fromEntries(Array.from(form.entries()).filter(([key]) => key !== 'file'));
    return { fixture, el, q, click, type, selectFile, headings, fields, openSettings };
  }

  const file = (name = 'pismo.docx') => new File(['PK'], name, { type: 'application/octet-stream' });

  it('offers the choice only for Word, with checking selected by default', () => {
    const { q, click, headings } = render();

    const group = q('word-actions')!;
    expect(group.tagName).toBe('FIELDSET');
    expect(group.querySelector('legend')!.textContent).toBe('Co zrobić z plikiem');
    expect(Array.from(group.querySelectorAll('label')).map((l) => l.textContent!.trim())).toEqual(['Sprawdź dokument', 'Przygotuj dokument']);
    expect(q<HTMLInputElement>('word-action-check')!.checked).toBe(true);
    expect(q('word-action-hint')!.textContent).toBe(WORD_ACTION_OPTIONS[0].hint);

    click('file-type-xlsx');
    expect(q('word-actions')).toBeNull();
    expect(q('settings-toggle')).toBeNull();
    expect(headings()).toEqual(['Standardy', 'Plik arkusza (*.xlsx)']);
  });

  it('keeps the settings hidden behind a button next to the section heading', () => {
    const { q, click, headings } = render();

    expect(headings()).toEqual(['Co zrobić z plikiem', 'Standardy', 'Rodzaj dokumentu', 'Plik szablonu (*.docx)']);
    const toggle = q<HTMLButtonElement>('settings-toggle')!;
    expect(toggle.textContent!.trim()).toBe('Ustawienia…');
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    expect(q('settings')).toBeNull();
    // Przycisk stoi zaraz po nagłówku sekcji (w tym samym wierszu, po prawej) i nie ma przy nim opisu.
    expect(toggle.previousElementSibling!.textContent).toBe('Co zrobić z plikiem');
    expect(q('settings-summary')).toBeNull();

    click('settings-toggle');
    TestBed.tick();
    // Otwarty panel ma nagłówek „Ustawienia” i przycisk „Ukryj” po prawej; przycisk przy nagłówku sekcji znika.
    expect(q('settings-toggle')).toBeNull();
    const panel = q('settings')!;
    expect(panel.id).toBe('settings-panel');
    // Nagłówek stoi nad panelem i wygląda jak nagłówki pozostałych sekcji (.field-label).
    const head = panel.previousElementSibling!;
    expect(head.querySelector('h3')!.textContent).toBe('Ustawienia');
    expect(head.querySelector('h3')!.classList.contains('field-label')).toBe(true);
    expect(document.activeElement).toBe(head.querySelector('h3'));
    const hide = q<HTMLButtonElement>('settings-hide')!;
    expect(hide.textContent!.trim()).toBe('Ukryj');
    expect(hide.getAttribute('aria-expanded')).toBe('true');
    expect(hide.getAttribute('aria-controls')).toBe('settings-panel');
    expect(head.lastElementChild).toBe(hide);
    expect(q<HTMLButtonElement>('settings-reset')!.disabled).toBe(true);

    click('settings-hide');
    TestBed.tick();
    expect(q('settings')).toBeNull();
    expect(document.activeElement).toBe(q('settings-toggle'));
  });

  it('restores the default settings', () => {
    const { q, click, type, openSettings } = render();
    click('word-action-gallery');
    openSettings();
    type('setting-institution', 'SUN Leasing Sp. z o.o.');
    click('setting-lists');
    click('setting-gallery');
    expect(q<HTMLButtonElement>('settings-reset')!.disabled).toBe(false);

    click('settings-reset');
    expect(q<HTMLInputElement>('setting-institution')!.value).toBe('');
    expect(q<HTMLInputElement>('setting-lists')!.checked).toBe(false);
    expect(q<HTMLInputElement>('setting-gallery')!.checked).toBe(true);
    expect(q<HTMLButtonElement>('settings-reset')!.disabled).toBe(true);
    expect(loadPrepareSettings()).toEqual(DEFAULT_PREPARE_SETTINGS);
  });

  it('shows the same three fields in both modes and the scope options only in the prepare mode', () => {
    const { q, click, headings, openSettings } = render();
    openSettings();

    // Sprawdzanie: pola są wartościami oczekiwanymi (podpowiedzi mówią o zgłoszeniach), bez wyboru zakresu.
    expect(q('setting-institution')).not.toBeNull();
    expect(q('setting-title')).not.toBeNull();
    expect(q('setting-footer-text')).not.toBeNull();
    expect(q('settings')!.querySelector('#setting-title-hint')!.textContent).toBe('Inny tytuł w pliku będzie zgłoszony jako błąd. Puste pole = bez tej kontroli.');
    expect(q('settings')!.querySelector('#setting-footer-hint')!.textContent).toBe('Brak tego tekstu w stopce będzie zgłoszony jako ostrzeżenie. Puste pole = bez tej kontroli.');
    expect(q('setting-options')).toBeNull();

    click('word-action-gallery');
    expect(headings()).toEqual(['Co zrobić z plikiem', 'Plik szablonu (*.docx)']);
    expect(q('document-kinds')).toBeNull();
    expect(q('setting-title')).not.toBeNull();
    expect(q('setting-footer-text')).not.toBeNull();
    expect(q('settings')!.querySelector('#setting-title-hint')!.textContent).toBe('Puste pole = tytuł z pliku, a gdy go nie ma – z nazwy pliku.');
    const options = q('setting-options')!;
    expect(options.querySelector('legend')!.textContent).toBe('Co zrobić w dokumencie');
    expect(Array.from(options.querySelectorAll('.setting-option .setting-name')).map((n) => n.textContent)).toEqual([
      'Style standardu w Galerii stylów',
      'Tytuł, autor i język dokumentu',
      'Stopka z numerem strony',
      'Marginesy ze standardu',
      'Wyrównanie do lewej zamiast wyjustowania',
      'Wiersz nagłówkowy tabel',
      'Niepodzielne wiersze tabel',
      'Puste nagłówki',
      'Listy robione ręcznie',
      'Tymczasowy tekst alternatywny obrazów',
    ]);
    // Nic nie jest robione na siłę: Galeria też jest polem wyboru, a w panelu nie ma zdania „zawsze”.
    expect(options.textContent).not.toContain('zawsze');
    // Domyślnie dokładane jest to, czego brakuje; zmiany wyglądu i treści – po zaznaczeniu, każda osobno.
    expect(PREPARE_OPTION_IDS.map((id) => q<HTMLInputElement>(`setting-${id}`)!.checked)).toEqual([true, true, true, false, false, false, false, false, false, false]);
    expect(q<HTMLButtonElement>('pick-button')!.disabled).toBe(false);
  });

  it('sends the file with the settings to the prepare service and shows the download button with the changes', () => {
    const { q, click, type, selectFile, el, fields, openSettings } = render();
    click('word-action-gallery');
    openSettings();
    type('setting-institution', ' SUN Leasing Sp. z o.o. ');
    type('setting-title', 'Regulamin promocji');
    type('setting-footer-text', 'SUN Leasing, Warszawa');
    click('setting-footer');
    click('setting-justification');
    click('setting-altText');

    selectFile(file());
    expect(q('stage')!.textContent).toBe('Przygotowanie dokumentu…');
    expect(q('gallery-download')).toBeNull();

    const request = http.expectOne(PREPARE);
    expect(request.request.method).toBe('POST');
    const form = request.request.body as FormData;
    expect((form.get('file') as File).name).toBe('pismo.docx');
    expect(fields(form)).toEqual({ institution: 'SUN Leasing Sp. z o.o.', title: 'Regulamin promocji', footerText: 'SUN Leasing, Warszawa', gallery: 'true', metadata: 'true', justification: 'true', altText: 'true' });
    http.expectNone(VALIDATE);
    request.flush(prepared());
    TestBed.tick();

    expect(q('gallery-result')!.querySelector('h2')!.textContent).toBe('Dokument jest przygotowany');
    expect(q('gallery-download')!.textContent!.trim()).toBe('Pobierz plik');
    expect(q('gallery-summary')!.textContent!.trim()).toBe('Dodano 2 style do Galerii; 1 było już w pliku.');
    expect(q('gallery-file')!.textContent).toBe('pismo_przygotowany.docx');
    expect(q('gallery-institution')!.textContent).toBe('SUN Leasing Sp. z o.o.');
    expect(Array.from(q('gallery-changes')!.querySelectorAll('li')).map((li) => li.textContent)).toEqual(prepared().changes);
    const rows = Array.from(q('gallery-styles')!.querySelectorAll('tbody tr')).map((r) => Array.from(r.querySelectorAll('td')).map((c) => c.textContent!.trim()));
    expect(rows).toEqual([
      ['SUN Tekst', 'akapitu', 'tak', 'był już w pliku'],
      ['SUN Hiperłącze', 'znakowy', 'tak', 'dodany'],
      ['SUN Tabela', 'tabeli', 'tak', 'dodany'],
    ]);
    expect(el.querySelector('form.setup')).toBeNull();
    expect(q('result')).toBeNull();
  });

  it('sends only the file when nothing is filled in and everything is unchecked, and says when nothing changed', () => {
    const { q, click, selectFile, fields, openSettings } = render();
    click('word-action-gallery');
    openSettings();
    click('setting-metadata');
    click('setting-footer');

    selectFile(file());
    const request = http.expectOne(PREPARE);
    expect(fields(request.request.body as FormData)).toEqual({ gallery: 'true' });
    request.flush(prepared({ added: 0, existing: 3, changes: [] }));
    TestBed.tick();

    expect(q('gallery-summary')!.textContent!.trim()).toBe('Style standardu były już w pliku.');
    expect(q('gallery-changes')).toBeNull();
    expect(q('gallery-no-changes')).not.toBeNull();
  });

  it('leaves the style gallery out when it is unchecked: no field in the request and no style table in the result', () => {
    const { q, click, selectFile, fields, openSettings } = render();
    click('word-action-gallery');
    openSettings();
    click('setting-gallery');
    click('setting-footer');

    selectFile(file());
    const request = http.expectOne(PREPARE);
    expect(fields(request.request.body as FormData)).toEqual({ metadata: 'true' });
    request.flush(prepared({ added: 0, existing: 0, styles: [], changes: ['Autorem ustawiono „Example Company S. A.”.'] }));
    TestBed.tick();

    expect(q('gallery-summary')!.textContent!.trim()).toBe('Stylów standardu nie dokładano – nie były zaznaczone w ustawieniach.');
    expect(q('gallery-styles')).toBeNull();
    expect(q('gallery-result')!.querySelector('.facts')!.textContent).not.toContain('Style');
    expect(q('gallery-download')).not.toBeNull();
  });

  it('remembers the settings in the browser, except the title', () => {
    const first = render();
    first.click('word-action-gallery');
    first.openSettings();
    first.type('setting-institution', 'SUN Leasing Sp. z o.o.');
    first.type('setting-title', 'Regulamin promocji');
    first.click('setting-margins');

    expect(loadPrepareSettings()).toEqual({ ...DEFAULT_PREPARE_SETTINGS, institution: 'SUN Leasing Sp. z o.o.', margins: true });

    const second = render();
    second.click('word-action-gallery');
    second.openSettings();
    expect(second.q<HTMLInputElement>('setting-institution')!.value).toBe('SUN Leasing Sp. z o.o.');
    expect(second.q<HTMLInputElement>('setting-title')!.value).toBe('');
    expect(second.q<HTMLInputElement>('setting-margins')!.checked).toBe(true);
  });

  it('checks a document against the company name, title and footer text from the settings', () => {
    const { type, selectFile, openSettings, fields } = render();
    openSettings();
    type('setting-institution', 'SUN Leasing Sp. z o.o.');
    type('setting-title', ' Regulamin promocji ');
    type('setting-footer-text', 'SUN Leasing, Warszawa');

    selectFile(file());
    const request = http.expectOne(VALIDATE);
    expect(fields(request.request.body as FormData)).toEqual({
      standards: 'wcag/2.1',
      institution: 'SUN Leasing Sp. z o.o.',
      title: 'Regulamin promocji',
      footerText: 'SUN Leasing, Warszawa',
    });
    request.flush(validation());
  });

  it('sends no settings fields when checking with the defaults', () => {
    const { selectFile, fields } = render();

    selectFile(file());
    const request = http.expectOne(VALIDATE);
    expect(fields(request.request.body as FormData)).toEqual({ standards: 'wcag/2.1' });
    request.flush(validation());
  });

  it('checks the prepared file with the same company name and shows the usual report', () => {
    const { q, click, type, selectFile, openSettings } = render();
    click('word-action-gallery');
    openSettings();
    type('setting-institution', 'SUN Leasing Sp. z o.o.');
    selectFile(file());
    http.expectOne(PREPARE).flush(prepared());
    TestBed.tick();

    click('gallery-check');
    const request = http.expectOne(VALIDATE);
    const form = request.request.body as FormData;
    expect((form.get('file') as File).name).toBe('pismo_przygotowany.docx');
    expect(form.getAll('standards')).toEqual(['wcag/2.1']);
    expect(form.get('institution')).toBe('SUN Leasing Sp. z o.o.');
    request.flush(validation());
    TestBed.tick();

    expect(q('gallery-result')).toBeNull();
    expect(q('result')).not.toBeNull();
  });

  it('saves the prepared file under the name from the service and returns to the form on "Zakończ"', () => {
    const { q, click, selectFile, el } = render();
    click('word-action-gallery');
    selectFile(file());
    http.expectOne(PREPARE).flush(prepared());
    TestBed.tick();

    const saved: { name: string; type: string }[] = [];
    const createObjectURL = vi.fn((blob: Blob) => {
      saved.push({ name: '', type: blob.type });
      return 'blob:x';
    });
    const original = { create: URL.createObjectURL, revoke: URL.revokeObjectURL };
    URL.createObjectURL = createObjectURL as unknown as typeof URL.createObjectURL;
    URL.revokeObjectURL = vi.fn();
    const clickSpy = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(function (this: HTMLAnchorElement) {
      saved[saved.length - 1].name = this.download;
    });
    try {
      click('gallery-download');
    } finally {
      clickSpy.mockRestore();
      URL.createObjectURL = original.create;
      URL.revokeObjectURL = original.revoke;
    }
    expect(saved).toEqual([{ name: 'pismo_przygotowany.docx', type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' }]);

    click('next-button');
    expect(q('gallery-result')).toBeNull();
    expect(el.querySelector('form.setup')).not.toBeNull();
    // Wybór trybu zostaje – kolejny plik idzie tą samą drogą.
    expect(q<HTMLInputElement>('word-action-gallery')!.checked).toBe(true);
  });

  it('shows the refusal next to the file field and keeps the form', () => {
    const { q, click, selectFile } = render();
    click('word-action-gallery');

    selectFile(file('szablon.docx'));
    http.expectOne(PREPARE).flush(
      { title: 'Nie można przygotować pliku z Galerią stylów.', detail: 'Galerię stylów można dodać tylko do dokumentu Word (*.docx) – nie do szablonu ani pliku z makrami.', status: 422 },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    TestBed.tick();

    const notice = q('file-error')!;
    expect(notice.textContent).toContain('Nie można przygotować dokumentu');
    expect(notice.textContent).toContain('Galerię stylów można dodać tylko do dokumentu Word (*.docx)');
    expect(q('gallery-result')).toBeNull();
    expect(q('pick-button')).not.toBeNull();
  });

  it('has no axe violations in the settings and on the result panel', async () => {
    const { el, q, click, selectFile, openSettings } = render();
    click('word-action-gallery');
    openSettings();
    // Same nowe sekcje: pole pliku ścieżki Word (bez etykiety) jest częścią DOM chronionego bramką regresji.
    expect(await axeViolations(q('word-actions')!.parentElement!)).toEqual([]);
    expect(await axeViolations(q('settings')!.parentElement!)).toEqual([]);

    selectFile(file());
    http.expectOne(PREPARE).flush(prepared());
    TestBed.tick();
    expect(await axeViolations(el)).toEqual([]);
  });
});

describe('style gallery helpers', () => {
  it('builds the gallery summary with Polish plural forms', () => {
    expect(styleGallerySummary({ added: 1, existing: 0 })).toBe('Dodano 1 styl do Galerii.');
    expect(styleGallerySummary({ added: 3, existing: 15 })).toBe('Dodano 3 style do Galerii; 15 było już w pliku.');
    expect(styleGallerySummary({ added: 18, existing: 0 })).toBe('Dodano 18 stylów do Galerii.');
    expect(styleGallerySummary({ added: 22, existing: 0 })).toBe('Dodano 22 style do Galerii.');
    expect(styleGallerySummary({ added: 0, existing: 18 })).toBe('Style standardu były już w pliku.');
    expect(styleGallerySummary({ added: 0, existing: 0 })).toBe('Stylów standardu nie dokładano – nie były zaznaczone w ustawieniach.');
  });

  it('turns the Base64 document into a docx blob', () => {
    const blob = styleGalleryBlob({ documentBase64: btoa('PK-plik') });

    expect(blob.type).toBe('application/vnd.openxmlformats-officedocument.wordprocessingml.document');
    expect(blob.size).toBe(7);
  });
});
