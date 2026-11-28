import { HttpErrorResponse } from '@angular/common/http';
import { fileTypeConfig } from './file-types';
import { LocalFileReadError } from './local-file-reader';
import { MAX_FILE_SIZE_BYTES } from './models';
import {
  MessageActionId,
  MessageCode,
  MessageContext,
  UserMessage,
  errorMessage,
  errorMessageAsync,
  fileReadMessage,
  fileRejectionMessage,
  httpFailure,
  httpFailureAsync,
  httpFailureMessage,
  lockFileMessage,
  messageText,
  packageSignatureMessage,
  unexpectedMessage,
} from './user-messages';

const WORD: MessageContext = { kind: 'docx', fileName: 'pismo.docx', operation: 'validate' };
const EXCEL: MessageContext = { kind: 'xlsx', fileName: 'budzet.xlsx', operation: 'validate' };

const http = (status: number, error: unknown = null, url = '/api/wcag-documents/validate') => new HttpErrorResponse({ status, error, url });
const problem = (title: string, detail?: string) => ({ title, detail, status: 0 });
const unreadable = (name = 'pismo.docx') => new LocalFileReadError('unreadable', name, 'NotReadableError');
const missing = (name = 'pismo.docx') => new LocalFileReadError('missing', name, 'NotFoundError');

interface Case {
  name: string;
  message: UserMessage;
  code: MessageCode;
  title: string;
  // Fragmenty, które muszą być w przyczynie i w następnym kroku.
  cause: string;
  next: string;
  actions: MessageActionId[];
  // Fragment szczegółów technicznych albo null, gdy komunikat ich nie ma.
  details: string | null;
}

// Każda pozycja katalogu: skąd się bierze i co mówi.
const CASES: Case[] = [
  {
    name: 'file locked by another program (first attempt)',
    message: fileReadMessage(unreadable(), WORD),
    code: 'file-in-use',
    title: 'Nie udało się odczytać pliku',
    cause: 'Plik „pismo.docx” jest teraz używany przez inny program – na przykład zapisuje go Word',
    next: 'zamknij plik w programie Word albo zapisz jego kopię (Plik → Zapisz jako) i wczytaj kopię',
    actions: ['retry', 'pick'],
    details: 'NotReadableError',
  },
  {
    name: 'workbook locked by another program',
    message: fileReadMessage(unreadable('budzet.xlsx'), EXCEL),
    code: 'file-in-use',
    title: 'Nie udało się odczytać pliku',
    cause: 'na przykład zapisuje go Excel',
    next: 'zamknij plik w programie Excel',
    actions: ['retry', 'pick'],
    details: 'NotReadableError',
  },
  {
    name: 'file still unreadable on a later attempt (changed since it was chosen, or still locked)',
    message: fileReadMessage(unreadable(), WORD, true),
    code: 'file-changed',
    title: 'Plik zmienił się albo nadal jest zablokowany',
    cause: 'Jeśli w międzyczasie został zapisany, przeglądarka nie odczyta już wersji wybranej wcześniej',
    next: 'Wybierz plik ponownie.',
    actions: ['pick', 'retry'],
    details: 'NotReadableError',
  },
  {
    name: 'file moved or deleted after it was chosen',
    message: fileReadMessage(missing(), WORD),
    code: 'file-missing',
    title: 'Nie znaleziono pliku',
    cause: 'Plik „pismo.docx” został przeniesiony, usunięty albo zmieniono jego nazwę już po wybraniu',
    next: 'Wybierz plik ponownie z miejsca, w którym się teraz znajduje.',
    actions: ['pick'],
    details: 'NotFoundError',
  },
  {
    name: 'Word lock file chosen instead of the document',
    message: lockFileMessage({ kind: 'docx', fileName: '~$pismo.docx' }),
    code: 'lock-file',
    title: 'To plik tymczasowy, a nie dokument',
    cause: 'Plik „~$pismo.docx” to ukryty plik pomocniczy, który programy pakietu Office tworzą obok otwartego dokumentu',
    next: 'jego nazwa kończy się na „pismo.docx” i nie zaczyna się od znaków „~$”',
    actions: ['pick'],
    details: null,
  },
  {
    name: 'Excel lock file chosen instead of the workbook',
    message: lockFileMessage({ kind: 'xlsx', fileName: '~$budzet.xlsx' }),
    code: 'lock-file',
    title: 'To plik tymczasowy, a nie dokument',
    cause: 'obok otwartego skoroszytu',
    next: 'Wybierz właściwy skoroszyt',
    actions: ['pick'],
    details: null,
  },
  {
    name: 'file of another known type for the selected tile',
    message: fileRejectionMessage({ reason: 'other-type', type: fileTypeConfig('xlsx'), fileName: 'raport.docx' }),
    code: 'wrong-type',
    title: 'Plik nie pasuje do wybranego typu',
    cause: 'Wybrano typ pliku Excel, a dodany plik to dokument Word (.docx).',
    next: 'Dodaj plik .xlsx albo zmień typ pliku na Word.',
    actions: ['pick'],
    details: null,
  },
  {
    name: 'file of a type that is not available yet (PDF)',
    message: fileRejectionMessage({ reason: 'other-type', type: fileTypeConfig('xlsx'), fileName: 'skan.pdf' }),
    code: 'wrong-type',
    title: 'Plik nie pasuje do wybranego typu',
    cause: 'a dodany plik to dokument PDF (.pdf)',
    next: 'Dodaj plik .xlsx.',
    actions: ['pick'],
    details: null,
  },
  {
    name: 'unknown file format',
    message: fileRejectionMessage({ reason: 'wrong-format', type: fileTypeConfig('xlsx'), fileName: 'dane.csv' }),
    code: 'wrong-format',
    title: 'Nieobsługiwany format pliku',
    cause: '„dane.csv” nie jest plikiem XLSX.',
    next: 'Dodaj plik z rozszerzeniem .xlsx.',
    actions: ['pick'],
    details: null,
  },
  {
    name: 'empty file (browser)',
    message: fileRejectionMessage({ reason: 'empty', type: fileTypeConfig('xlsx'), fileName: 'pusty.xlsx' }),
    code: 'empty',
    title: 'Plik jest pusty',
    cause: 'Plik „pusty.xlsx” ma 0 bajtów',
    next: 'Sprawdź, czy plik zapisał się poprawnie',
    actions: ['pick'],
    details: null,
  },
  {
    name: 'oversized file (browser)',
    message: fileRejectionMessage({ reason: 'too-large', type: fileTypeConfig('xlsx'), fileName: 'duzy.xlsx', sizeBytes: MAX_FILE_SIZE_BYTES * 1.5 }),
    code: 'too-large',
    title: 'Plik jest za duży',
    cause: 'Plik „duzy.xlsx” ma 30 MB. Dopuszczalny rozmiar to 20 MB.',
    next: 'Zmniejsz plik',
    actions: ['pick'],
    details: null,
  },
  {
    name: 'password-protected document recognised in the browser',
    message: packageSignatureMessage('encrypted', WORD),
    code: 'encrypted',
    title: 'Plik jest zabezpieczony hasłem',
    cause: 'Plik „pismo.docx” jest zaszyfrowany hasłem do otwarcia',
    next: 'Plik → Informacje → Chroń dokument → Szyfruj przy użyciu hasła',
    actions: ['pick'],
    details: null,
  },
  {
    name: 'password-protected workbook reported by the service (422)',
    message: httpFailureMessage(httpFailure(http(422, problem('Skoroszytu nie da się odczytać.', 'Plik jest zaszyfrowany hasłem i nie można go przeanalizować.'))), EXCEL),
    code: 'encrypted',
    title: 'Plik jest zabezpieczony hasłem',
    cause: 'Plik „budzet.xlsx” jest zaszyfrowany hasłem do otwarcia',
    next: 'Plik → Informacje → Chroń skoroszyt → Szyfruj przy użyciu hasła',
    actions: ['pick'],
    details: 'Kod odpowiedzi HTTP 422',
  },
  {
    name: 'old binary format under a new extension',
    message: packageSignatureMessage('legacy', EXCEL),
    code: 'legacy-format',
    title: 'Plik jest zapisany w starym formacie',
    cause: 'ma rozszerzenie .xlsx, ale jest zapisany w starym formacie programu Excel (.xls)',
    next: 'zapisz go w formacie .xlsx (Plik → Zapisz jako)',
    actions: ['pick'],
    details: null,
  },
  {
    name: 'content is not a Word document (400)',
    message: httpFailureMessage(httpFailure(http(400, problem('Nie można przyjąć pliku.', 'Plik nie jest dokumentem Word (DOCX); rozpoznanie po zawartości, nie po nazwie.'))), WORD),
    code: 'not-a-document',
    title: 'Plik nie jest dokumentem Word',
    cause: 'Plik „pismo.docx” ma rozszerzenie .docx, ale jego zawartość nie jest dokumentem Word',
    next: 'zapisz go w formacie .docx',
    actions: ['pick'],
    details: 'rozpoznanie po zawartości',
  },
  {
    name: 'content is not a workbook (400, unsupported format)',
    message: httpFailureMessage(httpFailure(http(400, problem('Nie można przyjąć pliku.', 'Format nieobsługiwany: plik tekstowy. Dodaj skoroszyt programu Excel (.xlsx).'))), EXCEL),
    code: 'not-a-document',
    title: 'Plik nie jest skoroszytem Excel',
    cause: 'jego zawartość nie jest skoroszytem Excel',
    next: 'Otwórz plik w programie Excel',
    actions: ['pick'],
    details: 'Format nieobsługiwany',
  },
  {
    name: 'Word document sent as a workbook (400)',
    message: httpFailureMessage(
      httpFailure(http(400, problem('Nie można przyjąć pliku.', 'Wybrano typ pliku Excel, a przesłany plik to dokument Word (.docx). Dodaj plik .xlsx albo zmień typ pliku na Word.'))),
      EXCEL,
    ),
    code: 'wrong-type',
    title: 'Plik nie pasuje do wybranego typu',
    cause: 'ma rozszerzenie .xlsx, ale jego zawartość to dokument Word',
    next: 'zmień typ pliku na Word',
    actions: ['pick'],
    details: 'Kod odpowiedzi HTTP 400',
  },
  {
    name: 'media type not supported (415)',
    message: httpFailureMessage(httpFailure(http(415)), WORD),
    code: 'unsupported-type',
    title: 'Plik nie jest dokumentem Word',
    cause: 'jego zawartość nie jest dokumentem Word',
    next: 'Otwórz plik w programie Word',
    actions: ['pick'],
    details: 'Kod odpowiedzi HTTP 415',
  },
  {
    name: 'request body too large (413)',
    message: httpFailureMessage(httpFailure(http(413)), WORD),
    code: 'too-large',
    title: 'Plik jest za duży',
    cause: 'Plik „pismo.docx” przekracza rozmiar, który przyjmuje usługa sprawdzania (20 MB)',
    next: 'Zmniejsz plik',
    actions: ['pick'],
    details: 'Kod odpowiedzi HTTP 413',
  },
  {
    name: 'file too large according to the service (400)',
    message: httpFailureMessage(httpFailure(http(400, problem('Nie można przyjąć pliku.', 'Plik jest za duży. Dopuszczalny rozmiar to 20 MB.'))), EXCEL),
    code: 'too-large',
    title: 'Plik jest za duży',
    cause: 'Plik „budzet.xlsx” przekracza rozmiar',
    next: 'Zmniejsz plik',
    actions: ['pick'],
    details: 'Kod odpowiedzi HTTP 400',
  },
  {
    name: 'empty file according to the service (400)',
    message: httpFailureMessage(httpFailure(http(400, problem('Nie można przyjąć pliku.', 'Plik jest pusty.'))), EXCEL),
    code: 'empty',
    title: 'Plik jest pusty',
    cause: 'Plik „budzet.xlsx” nie ma zawartości',
    next: 'Sprawdź, czy plik zapisał się poprawnie',
    actions: ['pick'],
    details: 'Kod odpowiedzi HTTP 400',
  },
  {
    name: 'corrupted document (422 with ProblemDetails)',
    message: httpFailureMessage(httpFailure(http(422, problem('Dokumentu nie da się odczytać.', 'Brak części word/document.xml.'))), WORD),
    code: 'corrupted',
    title: 'Nie udało się otworzyć dokumentu',
    cause: 'Plik „pismo.docx” jest uszkodzony albo ma nietypową budowę',
    next: 'zapisz go jako nowy plik .docx',
    actions: ['pick'],
    details: 'Odpowiedź usługi: Dokumentu nie da się odczytać. Brak części word/document.xml.',
  },
  {
    name: 'corrupted workbook (422)',
    message: httpFailureMessage(httpFailure(http(422, problem('Skoroszytu nie da się odczytać.', 'Plik jest uszkodzony: nie udało się odczytać archiwum ZIP.'))), EXCEL),
    code: 'corrupted',
    title: 'Nie udało się otworzyć skoroszytu',
    cause: 'Plik „budzet.xlsx” jest uszkodzony',
    next: 'Otwórz plik w programie Excel',
    actions: ['pick'],
    details: 'archiwum ZIP',
  },
  {
    name: 'other rejection with a reason from the service (400)',
    message: httpFailureMessage(httpFailure(http(400, problem('Nieznany standard.', 'Nie ma standardu „firmowy/9.9”.'))), WORD),
    code: 'rejected',
    title: 'Nie udało się rozpocząć sprawdzania',
    cause: 'Nie ma standardu „firmowy/9.9”.',
    next: 'Odśwież stronę i spróbuj ponownie albo wybierz inny plik.',
    actions: ['pick'],
    details: 'Kod odpowiedzi HTTP 400',
  },
  {
    name: 'model validation errors (400 with errors)',
    message: httpFailureMessage(httpFailure(http(400, { title: 'x', errors: { File: ['Nie przesłano pliku.'] } })), WORD),
    code: 'rejected',
    title: 'Nie udało się rozpocząć sprawdzania',
    cause: 'Nie przesłano pliku.',
    next: 'Odśwież stronę',
    actions: ['pick'],
    details: 'Kod odpowiedzi HTTP 400',
  },
  {
    name: 'copy with comments refused (422 on export)',
    message: httpFailureMessage(httpFailure(http(422, problem('Nie można przygotować kopii z komentarzami.', 'Plik jest dokumentem z makrami (.docm).'))), { kind: 'docx', operation: 'comments' }),
    code: 'rejected',
    title: 'Nie można przygotować kopii z komentarzami',
    cause: 'Plik jest dokumentem z makrami (.docm).',
    next: '',
    actions: [],
    details: 'Kod odpowiedzi HTTP 422',
  },
  {
    name: 'service unreachable (status 0)',
    message: httpFailureMessage(httpFailure(http(0)), WORD),
    code: 'service-unreachable',
    title: 'Nie udało się połączyć z usługą sprawdzania',
    cause: 'Usługa sprawdzania dokumentów nie odpowiada',
    next: 'Plik nie został sprawdzony.',
    actions: ['retry'],
    details: 'Brak odpowiedzi',
  },
  {
    name: 'service unreachable behind a proxy (502)',
    message: httpFailureMessage(httpFailure(http(502, 'Bad Gateway')), EXCEL),
    code: 'service-unreachable',
    title: 'Nie udało się połączyć z usługą sprawdzania',
    cause: 'Może być chwilowo niedostępna',
    next: 'spróbuj ponownie za chwilę',
    actions: ['retry'],
    details: 'Kod odpowiedzi HTTP 502',
  },
  {
    name: 'service unavailable (503)',
    message: httpFailureMessage(httpFailure(http(503)), WORD),
    code: 'service-unreachable',
    title: 'Nie udało się połączyć z usługą sprawdzania',
    cause: 'nie odpowiada',
    next: 'Sprawdź połączenie',
    actions: ['retry'],
    details: 'Kod odpowiedzi HTTP 503',
  },
  {
    name: 'gateway timeout (504)',
    message: httpFailureMessage(httpFailure(http(504)), WORD),
    code: 'timeout',
    title: 'Usługa sprawdzania nie odpowiedziała na czas',
    cause: 'Sprawdzanie dokumentu trwało zbyt długo',
    next: 'Spróbuj ponownie.',
    actions: ['retry'],
    details: 'Kod odpowiedzi HTTP 504',
  },
  {
    name: 'request timeout (408)',
    message: httpFailureMessage(httpFailure(http(408)), EXCEL),
    code: 'timeout',
    title: 'Usługa sprawdzania nie odpowiedziała na czas',
    cause: 'Sprawdzanie skoroszytu trwało zbyt długo',
    next: 'sprawdź mniejszy plik',
    actions: ['retry'],
    details: 'Kod odpowiedzi HTTP 408',
  },
  {
    name: 'server error with ProblemDetails (500)',
    message: httpFailureMessage(httpFailure(http(500, problem('Błąd serwera.'))), WORD),
    code: 'server-error',
    title: 'Usługa sprawdzania napotkała błąd',
    cause: 'nieoczekiwany błąd po stronie usługi',
    next: 'przekaż administratorowi szczegóły techniczne',
    actions: ['retry'],
    details: 'Kod odpowiedzi HTTP 500, adres /api/wcag-documents/validate. Odpowiedź usługi: Błąd serwera.',
  },
  {
    name: 'server error without a body (500)',
    message: httpFailureMessage(httpFailure(http(500)), WORD),
    code: 'server-error',
    title: 'Usługa sprawdzania napotkała błąd',
    cause: 'Operacja została przerwana',
    next: 'Spróbuj ponownie za chwilę.',
    actions: ['retry'],
    details: 'Kod odpowiedzi HTTP 500',
  },
  {
    name: 'report expired when a preview is requested (404)',
    message: httpFailureMessage(httpFailure(http(404, problem('Raport wygasł.'))), { kind: 'docx', operation: 'preview' }),
    code: 'report-expired',
    title: 'Raport wygasł',
    cause: 'Wynik sprawdzania jest przechowywany tylko przez pewien czas',
    next: 'Wczytaj dokument ponownie, żeby zobaczyć podgląd.',
    actions: [],
    details: 'Kod odpowiedzi HTTP 404',
  },
  {
    name: 'report expired when a workbook report is exported (404)',
    message: httpFailureMessage(httpFailure(http(404)), { kind: 'xlsx', operation: 'export' }),
    code: 'report-expired',
    title: 'Raport wygasł',
    cause: 'nie jest już dostępny',
    next: 'Wczytaj skoroszyt ponownie, żeby pobrać plik.',
    actions: [],
    details: 'Kod odpowiedzi HTTP 404',
  },
  {
    name: 'anything that is not an HTTP response',
    message: errorMessage(new TypeError('x is undefined'), WORD),
    code: 'unexpected',
    title: 'Coś poszło nie tak',
    cause: 'W aplikacji wystąpił nieoczekiwany błąd.',
    next: 'Odśwież stronę i spróbuj ponownie.',
    actions: [],
    details: 'x is undefined',
  },
];

const ALL_CODES: MessageCode[] = [
  'file-in-use',
  'file-changed',
  'file-missing',
  'lock-file',
  'wrong-type',
  'wrong-format',
  'empty',
  'too-large',
  'encrypted',
  'legacy-format',
  'not-a-document',
  'unsupported-type',
  'corrupted',
  'rejected',
  'service-unreachable',
  'timeout',
  'server-error',
  'report-expired',
  'unexpected',
];

describe('user message catalogue', () => {
  it.each(CASES.map((c) => [c.name, c] as const))('%s', (_name, c) => {
    expect(c.message.code).toBe(c.code);
    expect(c.message.severity).toBe('error');
    expect(c.message.title).toBe(c.title);
    expect(c.message.cause).toContain(c.cause);
    if (c.next) expect(c.message.next).toContain(c.next);
    else expect(c.message.next).toBe('');
    expect(c.message.actions.map((a) => a.id)).toEqual(c.actions);
    if (c.details === null) expect(c.message.details).toBeNull();
    else expect(c.message.details).toContain(c.details);
  });

  it('has a case for every message code', () => {
    expect([...new Set(CASES.map((c) => c.code))].sort()).toEqual([...ALL_CODES].sort());
  });

  it.each(CASES.map((c) => [c.name, c.message] as const))('keeps technical vocabulary out of the visible text: %s', (_name, m) => {
    const visible = `${m.title} ${m.cause} ${m.next}`;
    // Żadnego „API”, kodów HTTP ani nazw błędów przeglądarki poza szczegółami technicznymi.
    expect(visible).not.toMatch(/\bAPI\b|HTTP|ProblemDetails|NotReadableError|NotFoundError|\b[45]\d\d\b|status/i);
    // Tytuł bez kropki, przyczyna i następny krok to pełne zdania.
    expect(m.title).not.toMatch(/[.!]$/);
    expect(m.cause).toMatch(/[.”]$/);
    if (m.next) expect(m.next).toMatch(/\.$/);
    for (const action of m.actions) expect(action.label.length).toBeGreaterThan(3);
  });

  it('offers a way out for a file in use: close it in the program or load a copy', () => {
    for (const repeated of [false, true]) {
      const m = fileReadMessage(unreadable(), WORD, repeated);
      expect(m.next).toContain('zamknij plik w programie Word');
      expect(m.next).toContain('zapisz jego kopię');
    }
  });

  it('names the actions', () => {
    const labels = (m: UserMessage) => m.actions.map((a) => a.label);
    expect(labels(fileReadMessage(unreadable(), WORD))).toEqual(['Spróbuj ponownie', 'Wybierz inny plik']);
    expect(labels(fileReadMessage(unreadable(), WORD, true))).toEqual(['Wybierz plik ponownie', 'Spróbuj ponownie']);
    expect(labels(fileReadMessage(missing(), WORD))).toEqual(['Wybierz plik ponownie']);
    expect(labels(httpFailureMessage(httpFailure(http(0)), WORD))).toEqual(['Spróbuj ponownie']);
  });

  it('uses the file name of the read error when the context has none', () => {
    expect(fileReadMessage(unreadable('inny.docx'), { kind: 'docx' }).cause).toContain('Plik „inny.docx”');
    expect(lockFileMessage({ kind: 'docx' }).next).toBe('Wybierz właściwy dokument – jego nazwa nie zaczyna się od znaków „~$”.');
  });

  it('titles a failed standards download after what was being loaded and keeps "Spróbuj ponownie"', () => {
    const catalog: MessageContext = { kind: 'docx', operation: 'catalog' };
    for (const status of [0, 502, 500, 504]) {
      const m = errorMessage(http(status, null, '/api/wcag-documents/standards'), catalog);
      expect(m.title).toBe('Nie udało się pobrać listy standardów');
      expect(m.actions.map((a) => a.id)).toEqual(['retry']);
      expect(m.details).toContain('/api/wcag-documents/standards');
    }
  });

  it('does not offer file actions outside the upload (preview, export)', () => {
    for (const operation of ['preview', 'export', 'comments'] as const) {
      for (const status of [0, 404, 413, 500, 504]) {
        expect(httpFailureMessage(httpFailure(http(status)), { kind: 'docx', operation }).actions).toEqual([]);
      }
    }
  });

  it('treats a 404 on validation as a service problem, not an expired report', () => {
    expect(httpFailureMessage(httpFailure(http(404)), WORD).code).toBe('rejected');
  });

  it('joins a message into one line for places without a notice', () => {
    expect(messageText(httpFailureMessage(httpFailure(http(404)), { kind: 'docx', operation: 'preview' }))).toBe(
      'Raport wygasł. Wynik sprawdzania jest przechowywany tylko przez pewien czas i nie jest już dostępny. Wczytaj dokument ponownie, żeby zobaczyć podgląd.',
    );
    expect(messageText(unexpectedMessage())).toBe('Coś poszło nie tak. W aplikacji wystąpił nieoczekiwany błąd. Odśwież stronę i spróbuj ponownie.');
  });
});

describe('HTTP failure parsing', () => {
  it('reads ProblemDetails given as an object or as JSON text and ignores anything else', () => {
    expect(httpFailure(http(400, { title: 'T', detail: 'D' })).problem).toEqual({ title: 'T', detail: 'D' });
    expect(httpFailure(http(400, '{"title":"T"}')).problem).toEqual({ title: 'T' });
    expect(httpFailure(http(502, 'Bad Gateway')).problem).toBeNull();
    expect(httpFailure(http(500, new Blob(['{"title":"T"}']))).problem).toBeNull();
    expect(httpFailure(http(500, {})).problem).toBeNull();
    expect(httpFailure(http(500, null)).problem).toBeNull();
  });

  it('reads ProblemDetails from a Blob body (file download requests)', async () => {
    const body = new Blob([JSON.stringify({ title: 'Raport wygasł.', detail: 'Raport „r1” nie istnieje.' })]);
    expect((await httpFailureAsync(http(404, body))).problem).toEqual({ title: 'Raport wygasł.', detail: 'Raport „r1” nie istnieje.' });
    expect((await httpFailureAsync(http(500, new Blob(['<html>'])))).problem).toBeNull();
    expect((await httpFailureAsync(http(400, { title: 'T' }))).problem).toEqual({ title: 'T' });
  });

  it('maps a Blob error body through the same catalogue', async () => {
    const body = new Blob([JSON.stringify({ title: 'Nie można przygotować kopii z komentarzami.', detail: 'Plik jest szablonem (.dotx).' })]);
    const m = await errorMessageAsync(http(422, body, '/api/wcag-documents/reports/r1/commented-document'), { kind: 'docx', operation: 'comments' });
    expect(m.code).toBe('rejected');
    expect(m.cause).toBe('Plik jest szablonem (.dotx).');
    expect((await errorMessageAsync(new Error('boom'), { kind: 'docx' })).code).toBe('unexpected');
  });
});
