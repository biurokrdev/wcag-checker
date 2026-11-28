import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { StandardsCatalog } from '../../core/models';
import { StyleGalleryResult, WORD_ACTION_OPTIONS, styleGalleryBlob, styleGallerySummary } from '../../core/style-gallery';
import { axeViolations } from '../../testing/a11y';
import { provideImmediateFileReader } from '../../testing/immediate-file-reader';
import { DocumentCheck } from './document-check';

// „Dodaj Galerię stylów” (tylko Word): plik idzie do api/wcag-documents/style-gallery, a po chwili pojawia się panel
// z przyciskiem „Pobierz plik”. Standardy i rodzaj dokumentu nie biorą w tym udziału.

const STANDARDS = '/api/wcag-documents/standards';
const VALIDATE = '/api/wcag-documents/validate';
const GALLERY = '/api/wcag-documents/style-gallery';

function catalog(): StandardsCatalog {
  return {
    standards: [{ key: 'wcag/2.1', id: 'wcag', version: '2.1', name: 'WCAG 2.1 AA (dokument Word)', confirmed: true, note: null }],
    default: ['wcag/2.1'],
  };
}

function galleryResult(): StyleGalleryResult {
  return {
    fileName: 'pismo_galeria_stylow.docx',
    standard: 'Standard pism firmowych 2.0',
    added: 2,
    existing: 1,
    styles: [
      { name: 'SUN Tekst', kind: 'Paragraph', inGallery: true, action: 'Existing' },
      { name: 'SUN Hiperłącze', kind: 'Character', inGallery: true, action: 'Added' },
      { name: 'SUN Tabela', kind: 'Table', inGallery: true, action: 'Added' },
    ],
    documentBase64: btoa('PK-plik'),
  };
}

describe('DocumentCheck – style gallery file', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [DocumentCheck],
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
    const click = (testId: string) => {
      q(testId)!.click();
      fixture.detectChanges();
    };
    const selectFile = (file: File) => {
      const input = q<HTMLInputElement>('file-input')!;
      Object.defineProperty(input, 'files', { value: [file], configurable: true });
      input.dispatchEvent(new Event('change'));
      fixture.detectChanges();
    };
    const headings = () => Array.from(el.querySelectorAll('form.setup > h2.field-label')).map((h) => h.textContent);
    return { fixture, el, q, click, selectFile, headings };
  }

  const file = (name = 'pismo.docx') => new File(['PK'], name, { type: 'application/octet-stream' });

  it('offers the choice only for Word, with checking selected by default', () => {
    const { q, click, headings } = render();

    const group = q('word-actions')!;
    expect(group.tagName).toBe('FIELDSET');
    expect(group.querySelector('legend')!.textContent).toBe('Co zrobić z plikiem');
    expect(Array.from(group.querySelectorAll('label')).map((l) => l.textContent!.trim())).toEqual(['Sprawdź dokument', 'Dodaj Galerię stylów']);
    expect(q<HTMLInputElement>('word-action-check')!.checked).toBe(true);
    expect(q('word-action-hint')!.textContent).toBe(WORD_ACTION_OPTIONS[0].hint);

    click('file-type-xlsx');
    expect(q('word-actions')).toBeNull();
    expect(headings()).toEqual(['Standardy', 'Plik arkusza (*.xlsx)']);
  });

  it('hides the standards and the document kind in the gallery mode and brings them back', () => {
    const { q, click, headings } = render();

    click('word-action-gallery');
    expect(headings()).toEqual(['Co zrobić z plikiem', 'Plik szablonu (*.docx)']);
    expect(q('document-kinds')).toBeNull();
    expect(q('word-action-hint')!.textContent).toBe(WORD_ACTION_OPTIONS[1].hint);
    expect(q<HTMLButtonElement>('pick-button')!.disabled).toBe(false);

    click('word-action-check');
    expect(headings()).toEqual(['Co zrobić z plikiem', 'Standardy', 'Rodzaj dokumentu', 'Plik szablonu (*.docx)']);
  });

  it('sends the file to the style gallery service and shows the download button with a summary', () => {
    const { q, click, selectFile, el } = render();
    click('word-action-gallery');

    selectFile(file());
    expect(q('stage')!.textContent).toBe('Przygotowanie pliku z Galerią stylów…');
    expect(q('gallery-download')).toBeNull();

    const request = http.expectOne(GALLERY);
    expect(request.request.method).toBe('POST');
    const form = request.request.body as FormData;
    expect((form.get('file') as File).name).toBe('pismo.docx');
    expect(Array.from(form.keys())).toEqual(['file']);
    http.expectNone(VALIDATE);
    request.flush(galleryResult());
    TestBed.tick();

    expect(q('gallery-download')!.textContent!.trim()).toBe('Pobierz plik');
    expect(q('gallery-summary')!.textContent!.trim()).toBe('Dodano 2 style; 1 było już w pliku.');
    expect(q('gallery-file')!.textContent).toBe('pismo_galeria_stylow.docx');
    const rows = Array.from(q('gallery-styles')!.querySelectorAll('tbody tr')).map((r) => Array.from(r.querySelectorAll('td')).map((c) => c.textContent!.trim()));
    expect(rows).toEqual([
      ['SUN Tekst', 'akapitu', 'tak', 'był już w pliku'],
      ['SUN Hiperłącze', 'znakowy', 'tak', 'dodany'],
      ['SUN Tabela', 'tabeli', 'tak', 'dodany'],
    ]);
    expect(el.querySelector('form.setup')).toBeNull();
    expect(q('result')).toBeNull();
    // Fokus na nagłówku panelu: ogłasza, że plik jest gotowy.
    expect(document.activeElement?.id ?? q('gallery-result')!.querySelector('h2')!.id).toBe('gallery-title');
  });

  it('saves the prepared file under the name from the service and returns to the form on "Zakończ"', () => {
    const { q, click, selectFile, el } = render();
    click('word-action-gallery');
    selectFile(file());
    http.expectOne(GALLERY).flush(galleryResult());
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
    expect(saved).toEqual([{ name: 'pismo_galeria_stylow.docx', type: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' }]);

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
    http.expectOne(GALLERY).flush(
      { title: 'Nie można przygotować pliku z Galerią stylów.', detail: 'Galerię stylów można dodać tylko do dokumentu Word (*.docx) – nie do szablonu ani pliku z makrami.', status: 422 },
      { status: 422, statusText: 'Unprocessable Entity' },
    );
    TestBed.tick();

    const notice = q('file-error')!;
    expect(notice.textContent).toContain('Nie można przygotować pliku z Galerią stylów');
    expect(notice.textContent).toContain('Galerię stylów można dodać tylko do dokumentu Word (*.docx)');
    expect(q('gallery-result')).toBeNull();
    expect(q('pick-button')).not.toBeNull();
  });

  it('has no axe violations in the gallery mode and on the result panel', async () => {
    const { el, q, click, selectFile } = render();
    click('word-action-gallery');
    // Sama nowa sekcja: pole pliku ścieżki Word (bez etykiety) jest częścią DOM chronionego bramką regresji.
    expect(await axeViolations(q('word-actions')!.parentElement!)).toEqual([]);

    selectFile(file());
    http.expectOne(GALLERY).flush(galleryResult());
    TestBed.tick();
    expect(await axeViolations(el)).toEqual([]);
  });
});

describe('style gallery helpers', () => {
  it('builds the summary with Polish plural forms', () => {
    expect(styleGallerySummary({ added: 1, existing: 0 })).toBe('Dodano 1 styl.');
    expect(styleGallerySummary({ added: 3, existing: 15 })).toBe('Dodano 3 style; 15 było już w pliku.');
    expect(styleGallerySummary({ added: 18, existing: 0 })).toBe('Dodano 18 stylów.');
    expect(styleGallerySummary({ added: 22, existing: 0 })).toBe('Dodano 22 style.');
    expect(styleGallerySummary({ added: 0, existing: 18 })).toBe('Wszystkie style były już w pliku – nic nie dodano.');
  });

  it('turns the Base64 document into a docx blob', async () => {
    const blob = styleGalleryBlob({ documentBase64: btoa('PK-plik') });

    expect(blob.type).toBe('application/vnd.openxmlformats-officedocument.wordprocessingml.document');
    expect(blob.size).toBe(7);
  });
});
