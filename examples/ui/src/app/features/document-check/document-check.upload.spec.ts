import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, TestRequest, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { LOCAL_FILE_RETRY_DELAY_MS } from '../../core/local-file-reader';
import { StandardsCatalog } from '../../core/models';
import { axeViolations } from '../../testing/a11y';
import { workbookResult } from '../../testing/xlsx-results';
import { DocumentCheck } from './document-check';

const STANDARDS = '/api/wcag-documents/standards';
const VALIDATE = '/api/wcag-documents/validate';
const WORKBOOKS_VALIDATE = '/api/wcag-workbooks/validate';

function catalog(): StandardsCatalog {
  return {
    standards: [{ key: 'wcag/2.1', id: 'wcag', version: '2.1', name: 'WCAG 2.1 AA (dokument Word)', confirmed: true, note: null }],
    default: ['wcag/2.1'],
  };
}

// Błąd odczytu taki, jak zgłasza go przeglądarka (DOMException z nazwą).
function domError(name: string): Error {
  const error = new Error(name);
  error.name = name;
  return error;
}

// Plik „z dysku”: odczyt (File.arrayBuffer) kończy się tak, jak każe bieżący stan – można go zmieniać w trakcie testu,
// tak jak zmienia się blokada prawdziwego pliku.
function diskFile(name: string, content: BlobPart = 'PK-zawartość', size?: number) {
  const file = new File([content], name, { type: 'application/octet-stream' });
  // failure – błąd odczytu; once – błąd tylko przy najbliższej próbie (blokada na chwilę, jak przy zapisie w Wordzie).
  const state = { failure: null as Error | null, once: false, reads: 0 };
  const read = file.arrayBuffer.bind(file);
  Object.defineProperty(file, 'arrayBuffer', {
    value: () => {
      state.reads++;
      const failure = state.failure;
      if (!failure) return read();
      if (state.once) state.failure = null;
      return Promise.reject(failure);
    },
  });
  if (size !== undefined) Object.defineProperty(file, 'size', { value: size });
  return { file, state };
}

const OLE = [0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1];
const utf16 = (text: string) => Array.from(text).flatMap((c) => [c.charCodeAt(0), 0]);

// Wybrany plik jest wczytywany do pamięci prawdziwym LocalFileReader (bez zamiennika z testing/): otwarty dokument,
// plik zablokowany, zmieniony, usunięty, plik blokady Office, hasło – i co ekran wtedy pokazuje. Pozostałe testy ekranu
// używają zamiennika, który oddaje plik od razu.
describe('DocumentCheck – reading the chosen file and upload problems', () => {
  let http: HttpTestingController;

  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [DocumentCheck],
      providers: [provideHttpClient(), provideHttpClientTesting(), { provide: LOCAL_FILE_RETRY_DELAY_MS, useValue: 5 }],
    }).compileComponents();
    http = TestBed.inject(HttpTestingController);
    localStorage.clear();
  });

  afterEach(() => {
    http.verify();
    document.body.replaceChildren();
    vi.restoreAllMocks();
  });

  function render() {
    const fixture = TestBed.createComponent(DocumentCheck);
    document.body.appendChild(fixture.nativeElement);
    fixture.detectChanges();
    http.expectOne(STANDARDS).flush(catalog());
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const q = <T extends HTMLElement = HTMLElement>(testId: string) => el.querySelector<T>(`[data-testid="${testId}"]`);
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
    const dropFile = (file: File) => {
      const drop = new Event('drop') as Event & { dataTransfer?: unknown };
      drop.dataTransfer = { files: [file] };
      q('dropzone')!.dispatchEvent(drop);
      fixture.detectChanges();
    };
    // Czeka na skutek asynchronicznego odczytu pliku.
    const until = (check: () => void) =>
      vi.waitFor(() => {
        fixture.detectChanges();
        check();
      });
    const code = () => q('upload-notice')?.getAttribute('data-code') ?? null;
    const lines = () => Array.from(q('file-error')?.querySelectorAll('p') ?? []).map((p) => (p.textContent ?? '').trim());
    const live = () => q('live-region')!.textContent;
    // Żądania sprawdzenia wysłane do tej pory (http.match zdejmuje je z kolejki, więc są tu zapamiętywane).
    const sent: TestRequest[] = [];
    const requests = (url: string) => {
      sent.push(...http.match(url));
      return sent;
    };
    return { fixture, el, q, chooseType, selectFile, dropFile, until, code, lines, live, sent, requests };
  }

  // ------------------------------------------------------------ kopia w pamięci

  it('uploads an in-memory copy of the picked document, not the disk file', async () => {
    const { q, selectFile, until, sent, requests } = render();
    const { file, state } = diskFile('pismo.docx', 'PK-wersja-z-chwili-wyboru');
    selectFile(file);

    // Na czas wczytywania i analizy formularz znika, a ekran pokazuje postęp.
    expect(q('stage')!.textContent).toBe('Analiza dokumentu…');
    http.expectNone(VALIDATE);

    await until(() => expect(requests(VALIDATE).length).toBe(1));
    const body = sent[0].request.body as FormData;
    const uploaded = body.get('file') as File;
    expect(uploaded).not.toBe(file);
    expect(uploaded.name).toBe('pismo.docx');
    expect(await uploaded.text()).toBe('PK-wersja-z-chwili-wyboru');
    expect(body.getAll('standards')).toEqual(['wcag/2.1']);
    expect(state.reads).toBe(1);

    // Zapis albo blokada pliku po wczytaniu nie ma już znaczenia: kopia czyta się z pamięci.
    state.failure = domError('NotReadableError');
    expect(await uploaded.text()).toBe('PK-wersja-z-chwili-wyboru');
  });

  it('reads a dropped file the same way', async () => {
    const { dropFile, until, sent, requests } = render();
    const { file } = diskFile('upuszczony.docx');
    dropFile(file);

    await until(() => expect(requests(VALIDATE).length).toBe(1));
    expect(((sent[0].request.body as FormData).get('file') as File).name).toBe('upuszczony.docx');
  });

  it('retries the read once by itself – a file that is being saved for a moment needs no message', async () => {
    const { q, selectFile, until, requests } = render();
    const { file, state } = diskFile('zapisywany.docx');
    state.failure = domError('NotReadableError');
    state.once = true;
    selectFile(file);

    await until(() => expect(requests(VALIDATE).length).toBe(1));
    expect(state.reads).toBe(2);
    expect(q('upload-notice')).toBeNull();
  });

  // ------------------------------------------------------------ plik zablokowany

  it('Word: explains a locked file next to the file field, keeps the form and lets the user retry', async () => {
    const { el, q, selectFile, until, code, lines, sent, requests } = render();
    const { file, state } = diskFile('otwarty.docx');
    state.failure = domError('NotReadableError');
    selectFile(file);

    await until(() => expect(code()).toBe('file-in-use'));
    http.expectNone(VALIDATE);
    expect(state.reads).toBe(2);

    // Formularz jest od razu dostępny – bez ekranu „Nie udało się przetworzyć dokumentu.” i przycisku „Wróć”.
    expect(el.querySelector('form.setup')).toBeTruthy();
    expect(q('error')).toBeNull();
    expect(q('back-button')).toBeNull();
    expect(q('stage')).toBeNull();
    expect(q<HTMLInputElement>('standard-wcag/2.1')!.checked).toBe(true);

    expect(lines()).toEqual([
      'Błąd: Nie udało się odczytać pliku',
      'Plik „otwarty.docx” jest teraz używany przez inny program – na przykład zapisuje go Word – albo zmienił się tuż po wybraniu.',
      'Poczekaj chwilę i wybierz „Spróbuj ponownie”. Jeśli to nie pomoże, zamknij plik w programie Word albo zapisz jego kopię (Plik → Zapisz jako) i wczytaj kopię.',
    ]);
    expect(q('file-error')!.getAttribute('role')).toBe('alert');
    expect(q('file-error')!.textContent).not.toMatch(/API|HTTP|NotReadableError/);
    expect(q('notice-details')!.textContent).toContain('NotReadableError');
    expect(q('upload-notice')!.closest('.panel-soft')).toBe(q('file-input')!.closest('.panel-soft'));

    // Fokus wraca na „Wybierz plik”, a przycisk jest opisany komunikatem.
    await until(() => expect(document.activeElement).toBe(q('pick-button')));
    expect(q('pick-button')!.getAttribute('aria-describedby')).toBe('file-error');

    // Plik nadal zablokowany: druga wersja komunikatu radzi wybrać plik od nowa.
    q('notice-action-retry')!.click();
    await until(() => expect(code()).toBe('file-changed'));
    expect(lines()[0]).toBe('Błąd: Plik zmienił się albo nadal jest zablokowany');
    expect(Array.from(q('upload-notice')!.querySelectorAll('.notice-actions button')).map((b) => b.textContent)).toEqual(['Wybierz plik ponownie', 'Spróbuj ponownie']);
    http.expectNone(VALIDATE);

    // Blokada zwolniona: „Spróbuj ponownie” czyta ten sam plik i wysyła go do sprawdzenia.
    state.failure = null;
    q('notice-action-retry')!.click();
    await until(() => expect(requests(VALIDATE).length).toBe(1));
    expect(q('upload-notice')).toBeNull();
    expect(q('stage')!.textContent).toBe('Analiza dokumentu…');
    expect(((sent[0].request.body as FormData).get('file') as File).name).toBe('otwarty.docx');
  });

  it('Excel: explains a locked workbook the same way and shows the report after a successful retry', async () => {
    const { el, q, chooseType, selectFile, until, code, lines, live, sent, requests } = render();
    chooseType('xlsx');
    const { file, state } = diskFile('budzet.xlsx');
    state.failure = domError('NotReadableError');
    selectFile(file);
    expect(live()).toBe('Analiza skoroszytu budzet.xlsx…');

    await until(() => expect(code()).toBe('file-in-use'));
    expect(lines()[1]).toContain('na przykład zapisuje go Excel');
    expect(lines()[2]).toContain('zamknij plik w programie Excel');
    expect(el.querySelector('form.setup')).toBeTruthy();
    expect(q<HTMLInputElement>('file-type-xlsx')!.checked).toBe(true);
    expect(q('file-input')!.getAttribute('aria-invalid')).toBe('true');
    expect(q('pick-button')!.getAttribute('aria-describedby')).toBe('upload-hint file-error');
    expect(live()).toBe('');
    await until(() => expect(document.activeElement).toBe(q('pick-button')));

    state.failure = null;
    q('notice-action-retry')!.click();
    await until(() => expect(requests(WORKBOOKS_VALIDATE).length).toBe(1));
    sent[0].flush(workbookResult());
    await until(() => expect(q('result')).toBeTruthy());
    expect(q('upload-notice')).toBeNull();
  });

  // ------------------------------------------------------------ plik usunięty albo przeniesiony

  it('explains a file that is gone and offers to pick it again', async () => {
    const { q, selectFile, until, code, lines } = render();
    const { file, state } = diskFile('przeniesiony.docx');
    state.failure = domError('NotFoundError');
    selectFile(file);

    await until(() => expect(code()).toBe('file-missing'));
    expect(lines()[0]).toBe('Błąd: Nie znaleziono pliku');
    expect(q('notice-action-retry')).toBeNull();

    // „Wybierz plik ponownie” otwiera okno wyboru pliku.
    const open = vi.spyOn(q<HTMLInputElement>('file-input')!, 'click').mockImplementation(() => undefined);
    q('notice-action-pick')!.click();
    expect(open).toHaveBeenCalledTimes(1);
    http.expectNone(VALIDATE);
  });

  it('Word: a deleted file reported as empty by the browser ends with "not found" and the form, not with "Plik jest pusty."', async () => {
    const { el, q, selectFile, until, code } = render();
    const { file, state } = diskFile('usuniety.docx', '', 0);
    state.failure = domError('NotFoundError');
    selectFile(file);

    // Najpierw – jak dotąd – panel odrzucenia pustego pliku…
    expect(q('error')!.textContent).toBe('Nie udało się przetworzyć dokumentu. Plik jest pusty.');
    // …a po nieudanej próbie odczytu właściwy komunikat przy polu pliku.
    await until(() => expect(code()).toBe('file-missing'));
    expect(q('error')).toBeNull();
    expect(el.querySelector('form.setup')).toBeTruthy();
  });

  it('Excel: a deleted file reported as empty ends with "not found"; a really empty file stays "empty"', async () => {
    const { chooseType, selectFile, until, code } = render();
    chooseType('xlsx');
    const gone = diskFile('usuniety.xlsx', '', 0);
    gone.state.failure = domError('NotFoundError');
    selectFile(gone.file);
    expect(code()).toBe('empty');
    await until(() => expect(code()).toBe('file-missing'));

    const empty = diskFile('pusty.xlsx', '', 0);
    selectFile(empty.file);
    expect(code()).toBe('empty');
    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(code()).toBe('empty');
    http.expectNone(WORKBOOKS_VALIDATE);
  });

  // ------------------------------------------------------------ plik blokady, hasło, stary format

  it.each([
    ['docx', '~$pismo.docx', 'otwartego dokumentu'],
    ['xlsx', '~$budzet.xlsx', 'otwartego skoroszytu'],
  ] as const)('%s: recognises an Office lock file by its name without reading or sending it', async (type, name, phrase) => {
    const { el, q, chooseType, selectFile, code, lines } = render();
    chooseType(type);
    const { file, state } = diskFile(name);
    state.failure = domError('NotReadableError');
    selectFile(file);

    expect(code()).toBe('lock-file');
    expect(lines()[0]).toBe('Błąd: To plik tymczasowy, a nie dokument');
    expect(lines()[1]).toContain(phrase);
    expect(state.reads).toBe(0);
    expect(el.querySelector('form.setup')).toBeTruthy();
    expect(q('error')).toBeNull();
    expect(q('notice-details')).toBeNull();
    http.expectNone(VALIDATE);
    http.expectNone(WORKBOOKS_VALIDATE);
  });

  it('Word: recognises a password-protected document in the browser and does not send it', async () => {
    const { q, selectFile, until, code, lines } = render();
    const { file } = diskFile('tajny.docx', new Uint8Array([...OLE, 0, 0, ...utf16('EncryptedPackage'), 0, 0]));
    selectFile(file);

    await until(() => expect(code()).toBe('encrypted'));
    expect(lines()[0]).toBe('Błąd: Plik jest zabezpieczony hasłem');
    expect(lines()[2]).toContain('Plik → Informacje → Chroń dokument → Szyfruj przy użyciu hasła');
    expect(q('notice-action-retry')).toBeNull();
    http.expectNone(VALIDATE);
  });

  it('Excel: recognises an old binary workbook saved under the .xlsx extension', async () => {
    const { chooseType, selectFile, until, code, lines } = render();
    chooseType('xlsx');
    selectFile(diskFile('stary.xlsx', new Uint8Array([...OLE, ...utf16('Workbook')])).file);

    await until(() => expect(code()).toBe('legacy-format'));
    expect(lines()[1]).toContain('zapisany w starym formacie programu Excel (.xls)');
    http.expectNone(WORKBOOKS_VALIDATE);
  });

  // ------------------------------------------------------------ usługa niedostępna

  it('explains an unreachable service without the word "API" and re-sends the copy on retry without reading the disk again', async () => {
    const { el, q, selectFile, until, code, lines, sent, requests } = render();
    const { file, state } = diskFile('pismo.docx');
    selectFile(file);
    await until(() => expect(requests(VALIDATE).length).toBe(1));
    sent[0].error(new ProgressEvent('error'));

    await until(() => expect(code()).toBe('service-unreachable'));
    expect(lines()[0]).toBe('Błąd: Nie udało się połączyć z usługą sprawdzania');
    expect(q('upload-notice')!.textContent).not.toMatch(/\bAPI\b/);
    expect(q('notice-details')!.textContent).toContain('Brak odpowiedzi');
    expect(el.querySelector('form.setup')).toBeTruthy();
    expect(Array.from(q('upload-notice')!.querySelectorAll('.notice-actions button')).map((b) => b.textContent)).toEqual(['Spróbuj ponownie']);

    // Plik na dysku jest już zablokowany – nie szkodzi, ponowienie wysyła kopię z pamięci.
    state.failure = domError('NotReadableError');
    q('notice-action-retry')!.click();
    await until(() => expect(requests(VALIDATE).length).toBe(2));
    expect(state.reads).toBe(1);
    expect(((sent[1].request.body as FormData).get('file') as File).name).toBe('pismo.docx');
    expect(q('upload-notice')).toBeNull();
  });

  // ------------------------------------------------------------ zamknięcie komunikatu, klawiatura, axe

  it('closes the message with its close button or Escape and returns the focus to the pick button', async () => {
    const { q, selectFile, until, code } = render();
    const { file, state } = diskFile('otwarty.docx');
    state.failure = domError('NotReadableError');

    selectFile(file);
    await until(() => expect(code()).toBe('file-in-use'));
    q('notice-close')!.focus();
    q('notice-close')!.click();
    await until(() => expect(q('upload-notice')).toBeNull());
    expect(document.activeElement).toBe(q('pick-button'));
    expect(q('pick-button')!.hasAttribute('aria-describedby')).toBe(false);

    selectFile(file);
    await until(() => expect(code()).toBe('file-in-use'));
    q('notice-action-retry')!.focus();
    q('notice-action-retry')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true }));
    await until(() => expect(q('upload-notice')).toBeNull());
    expect(document.activeElement).toBe(q('pick-button'));
    http.expectNone(VALIDATE);
  });

  it('closes the message with Escape also when the focus is on the pick button, where the app puts it after an error', async () => {
    const { q, selectFile, until, code } = render();
    const { file, state } = diskFile('otwarty.docx');
    state.failure = domError('NotReadableError');
    const escape = () => new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true });

    selectFile(file);
    await until(() => expect(code()).toBe('file-in-use'));
    const pick = q('pick-button')!;
    pick.focus();
    const event = escape();
    pick.dispatchEvent(event);
    await until(() => expect(q('upload-notice')).toBeNull());
    expect(event.defaultPrevented).toBe(true);
    // Fokus zostaje na „Wybierz plik”; przycisk nie jest już opisany komunikatem.
    expect(document.activeElement).toBe(pick);
    expect(pick.hasAttribute('aria-describedby')).toBe(false);

    // Bez komunikatu Escape na przycisku nic nie robi i nie jest zatrzymywany.
    const idle = escape();
    pick.dispatchEvent(idle);
    expect(idle.defaultPrevented).toBe(false);
    expect(q('upload-notice')).toBeNull();
    expect(q('pick-button')).not.toBeNull();
    http.expectNone(VALIDATE);
  });

  it('replaces the message when another file is picked and clears it for a good one', async () => {
    const { q, selectFile, until, code, requests } = render();
    const locked = diskFile('otwarty.docx');
    locked.state.failure = domError('NotReadableError');
    selectFile(locked.file);
    await until(() => expect(code()).toBe('file-in-use'));

    selectFile(diskFile('~$otwarty.docx').file);
    expect(code()).toBe('lock-file');

    selectFile(diskFile('kopia.docx').file);
    expect(q('upload-notice')).toBeNull();
    await until(() => expect(requests(VALIDATE).length).toBe(1));
  });

  // Excel: cały ekran. Word: sam komunikat – formularz Word ma znane, niezmieniane tu braki (pole pliku bez etykiety,
  // lista standardów), pilnowane bramką regresji jako „Word dokładnie jak dotąd”.
  it.each(['docx', 'xlsx'] as const)('has no axe violations (WCAG 2.x A and AA) with the message in the %s form', async (type) => {
    const { el, q, chooseType, selectFile, until, code } = render();
    chooseType(type);
    const { file, state } = diskFile(`otwarty.${type}`);
    state.failure = domError('NotReadableError');
    selectFile(file);
    await until(() => expect(code()).toBe('file-in-use'));

    const scope = type === 'xlsx' ? el : q('upload-notice')!;
    expect(await axeViolations(scope)).toEqual([]);
    q<HTMLDetailsElement>('notice-details')!.open = true;
    expect(await axeViolations(scope)).toEqual([]);
  });
});
