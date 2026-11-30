import { HttpErrorResponse } from '@angular/common/http';
import { FILE_SIZE_LIMIT_BYTES, FILE_TYPES, FileRejection, FileTypeConfig, FileTypeId } from './file-types';
import { LocalFileReadError, PackageSignature } from './local-file-reader';
import { ProblemDetails } from './models';

// Katalog komunikatów dla użytkownika. Jedno miejsce, w którym błąd przeglądarki, odrzucenie pliku albo odpowiedź usługi
// zamienia się na tekst: tytuł prostym językiem, przyczyna i następny krok. Kody techniczne (HTTP, nazwa błędu
// przeglądarki, surowa treść odpowiedzi) trafiają wyłącznie do pola „details” – ekran pokazuje je w zwijanych
// „Szczegółach technicznych”. Słowa „API” w komunikatach nie ma: użytkownik widzi „usługę sprawdzania”.

export type MessageSeverity = 'error' | 'warning' | 'info';

export type MessageCode =
  // plik – rozpoznane w przeglądarce
  | 'file-in-use'
  | 'file-changed'
  | 'file-missing'
  | 'lock-file'
  | 'drop-no-file'
  | 'drop-many'
  | 'wrong-type'
  | 'wrong-format'
  | 'empty'
  | 'too-large'
  | 'encrypted'
  | 'legacy-format'
  // plik – odrzucony przez usługę
  | 'not-a-document'
  | 'unsupported-type'
  | 'corrupted'
  | 'rejected'
  // usługa i sieć
  | 'service-unreachable'
  | 'timeout'
  | 'server-error'
  | 'report-expired'
  | 'unexpected';

// Akcje proponowane w komunikacie: ponowienie tej samej operacji i wybór pliku od nowa.
export type MessageActionId = 'retry' | 'pick';

export interface MessageAction {
  id: MessageActionId;
  label: string;
}

export interface UserMessage {
  code: MessageCode;
  severity: MessageSeverity;
  // Tytuł bez kropki na końcu.
  title: string;
  // Co się stało (pełne zdania).
  cause: string;
  // Co zrobić dalej (pełne zdania).
  next: string;
  // Szczegóły techniczne – tylko do zwijanej sekcji.
  details: string | null;
  // Pierwsza akcja jest główna.
  actions: readonly MessageAction[];
}

export const MESSAGE_SEVERITY_LABEL: Record<MessageSeverity, string> = {
  error: 'Błąd',
  warning: 'Ostrzeżenie',
  info: 'Informacja',
};

const RETRY: MessageAction = { id: 'retry', label: 'Spróbuj ponownie' };
const PICK_OTHER: MessageAction = { id: 'pick', label: 'Wybierz inny plik' };
const PICK_AGAIN: MessageAction = { id: 'pick', label: 'Wybierz plik ponownie' };
const PICK_FILE: MessageAction = { id: 'pick', label: 'Wybierz plik' };

// Czego dotyczy komunikat: typ pliku (nazwy programu i dokumentu) i operacja, przy której wystąpił błąd.
export type MessageOperation = 'validate' | 'preview' | 'export' | 'comments' | 'catalog' | 'gallery';

export interface MessageContext {
  kind: FileTypeId;
  fileName?: string;
  operation?: MessageOperation;
}

interface Wording {
  // „Word”, „Excel”
  app: string;
  // „dokument”, „skoroszyt”
  noun: string;
  // „dokumentu”, „skoroszytu”
  nounGenitive: string;
  // „dokumentem Word”, „skoroszytem Excel”
  instrumental: string;
  // „.docx”
  extension: string;
  // „.doc”
  legacyExtension: string;
  // Ścieżka w menu do zdjęcia hasła.
  protectMenu: string;
}

const WORDING: Record<FileTypeId, Wording> = {
  docx: {
    app: 'Word',
    noun: 'dokument',
    nounGenitive: 'dokumentu',
    instrumental: 'dokumentem Word',
    extension: '.docx',
    legacyExtension: '.doc',
    protectMenu: 'Plik → Informacje → Chroń dokument → Szyfruj przy użyciu hasła',
  },
  xlsx: {
    app: 'Excel',
    noun: 'skoroszyt',
    nounGenitive: 'skoroszytu',
    instrumental: 'skoroszytem Excel',
    extension: '.xlsx',
    legacyExtension: '.xls',
    protectMenu: 'Plik → Informacje → Chroń skoroszyt → Szyfruj przy użyciu hasła',
  },
  pdf: {
    app: 'programie do PDF',
    noun: 'dokument',
    nounGenitive: 'dokumentu',
    instrumental: 'dokumentem PDF',
    extension: '.pdf',
    legacyExtension: '.pdf',
    protectMenu: 'ustawienia zabezpieczeń dokumentu',
  },
};

const LIMIT_MB = FILE_SIZE_LIMIT_BYTES / (1024 * 1024);

function named(ctx: MessageContext): string {
  return ctx.fileName ? `Plik „${ctx.fileName}”` : 'Plik';
}

function message(code: MessageCode, title: string, cause: string, next: string, actions: readonly MessageAction[] = [], details: string | null = null, severity: MessageSeverity = 'error'): UserMessage {
  return { code, severity, title, cause, next, details, actions };
}

// Tekst jednym ciągiem – dla miejsc, które pokazują komunikat w jednej linii (np. błąd pobierania w nagłówku raportu).
export function messageText(m: UserMessage): string {
  return [`${m.title}.`, m.cause, m.next].filter(Boolean).join(' ');
}

// ------------------------------------------------------------ plik: odczyt w przeglądarce

// Odczyt pliku z dysku się nie udał. „repeated” = to była ponowna próba na pliku wybranym wcześniej: plik jest nadal
// zablokowany albo został w międzyczasie zapisany – przeglądarka pamięta wersję z chwili wybrania i zmienionego pliku
// nie odczyta, więc trzeba wybrać go od nowa. Obu przyczyn przeglądarka nie rozróżnia (w obu NotReadableError).
export function fileReadMessage(error: LocalFileReadError, ctx: MessageContext, repeated = false): UserMessage {
  const w = WORDING[ctx.kind];
  const details = `Błąd odczytu pliku w przeglądarce: ${error.browserError}.`;
  const subject = named({ ...ctx, fileName: ctx.fileName ?? error.fileName });
  const wayOut = `zamknij plik w programie ${w.app} albo zapisz jego kopię (Plik → Zapisz jako) i wczytaj kopię`;

  if (error.reason === 'missing') {
    return message(
      'file-missing',
      'Nie znaleziono pliku',
      `${subject} został przeniesiony, usunięty albo zmieniono jego nazwę już po wybraniu.`,
      'Wybierz plik ponownie z miejsca, w którym się teraz znajduje.',
      [PICK_AGAIN],
      details,
    );
  }
  if (repeated) {
    return message(
      'file-changed',
      'Plik zmienił się albo nadal jest zablokowany',
      `${subject} nadal nie daje się odczytać. Jeśli w międzyczasie został zapisany, przeglądarka nie odczyta już wersji wybranej wcześniej.`,
      `Wybierz plik ponownie. Jeśli to nie pomoże, ${wayOut}.`,
      [PICK_AGAIN, RETRY],
      details,
    );
  }
  return message(
    'file-in-use',
    'Nie udało się odczytać pliku',
    `${subject} jest teraz używany przez inny program – na przykład zapisuje go ${w.app} – albo zmienił się tuż po wybraniu.`,
    `Poczekaj chwilę i wybierz „Spróbuj ponownie”. Jeśli to nie pomoże, ${wayOut}.`,
    [RETRY, PICK_OTHER],
    details,
  );
}

// Na stronę upuszczono coś, co nie jest plikiem z dysku: tekst, łącze, obraz z innej strony albo dokument przeciągnięty
// wprost z okna programu (Word i Excel nie przekazują wtedy pliku) – albo cały folder.
export function dropWithoutFileMessage(ctx: MessageContext): UserMessage {
  const w = WORDING[ctx.kind];
  return message(
    'drop-no-file',
    'Nie upuszczono pliku',
    `To, co zostało przeciągnięte, nie jest plikiem z dysku. ${w.app} nie przekazuje pliku, gdy przeciągasz ${w.noun} wprost z jego okna, a folderu nie da się sprawdzić w całości.`,
    `Przeciągnij plik ${w.extension} z folderu, w którym jest zapisany (z Eksploratora plików), albo użyj „Wybierz plik”. Plik może być w tym czasie otwarty w programie ${w.app} – wystarczy, że jest zapisany.`,
    [PICK_FILE],
  );
}

// Upuszczono kilka plików naraz – sprawdzany jest jeden.
export function dropManyFilesMessage(count: number): UserMessage {
  return message(
    'drop-many',
    'Upuszczono kilka plików',
    `Przeciągnięto ${count} pliki albo więcej, a sprawdzany jest jeden plik naraz.`,
    'Przeciągnij jeden plik albo użyj „Wybierz plik”.',
    [PICK_FILE],
  );
}

// Wybrano plik blokady („~$nazwa.docx”) zamiast dokumentu.
export function lockFileMessage(ctx: MessageContext): UserMessage {
  const w = WORDING[ctx.kind];
  const original = ctx.fileName ? ctx.fileName.replace(/^~\$/, '') : '';
  return message(
    'lock-file',
    'To plik tymczasowy, a nie dokument',
    `${named(ctx)} to ukryty plik pomocniczy, który programy pakietu Office tworzą obok otwartego ${w.nounGenitive}. Nie ma w nim treści do sprawdzenia.`,
    original
      ? `Wybierz właściwy ${w.noun} – jego nazwa kończy się na „${original}” i nie zaczyna się od znaków „~$”.`
      : `Wybierz właściwy ${w.noun} – jego nazwa nie zaczyna się od znaków „~$”.`,
    [PICK_OTHER],
  );
}

// Plik .docx/.xlsx, który jest kontenerem OLE: zaszyfrowany hasłem albo zapisany w starym formacie binarnym.
export function packageSignatureMessage(signature: Exclude<PackageSignature, 'other'>, ctx: MessageContext, details: string | null = null): UserMessage {
  const w = WORDING[ctx.kind];
  if (signature === 'encrypted') {
    return message(
      'encrypted',
      'Plik jest zabezpieczony hasłem',
      `${named(ctx)} jest zaszyfrowany hasłem do otwarcia, więc nie da się sprawdzić jego zawartości.`,
      `Otwórz plik w programie ${w.app}, usuń hasło (${w.protectMenu} – wyczyść pole hasła), zapisz i wczytaj plik ponownie.`,
      [PICK_OTHER],
      details,
    );
  }
  return message(
    'legacy-format',
    'Plik jest zapisany w starym formacie',
    `${named(ctx)} ma rozszerzenie ${w.extension}, ale jest zapisany w starym formacie programu ${w.app} (${w.legacyExtension}).`,
    `Otwórz plik w programie ${w.app}, zapisz go w formacie ${w.extension} (Plik → Zapisz jako) i wczytaj ponownie.`,
    [PICK_OTHER],
    details,
  );
}

// ------------------------------------------------------------ plik: sprawdzenie nazwy i rozmiaru

export interface FileRejectionInfo {
  reason: FileRejection;
  // Wybrany typ pliku (kafelek).
  type: FileTypeConfig;
  fileName: string;
  sizeBytes?: number;
  types?: readonly FileTypeConfig[];
}

function megabytes(bytes: number): string {
  return (bytes / (1024 * 1024)).toLocaleString('pl-PL', { maximumFractionDigits: 1 });
}

// Odrzucenie pliku w przeglądarce (checkFile): typ niezgodny z kafelkiem, zły format, pusty, za duży.
export function fileRejectionMessage(info: FileRejectionInfo): UserMessage {
  const { type, fileName } = info;
  const extension = type.extensions[0];
  const lower = fileName.toLowerCase();

  switch (info.reason) {
    case 'other-type': {
      const other = (info.types ?? FILE_TYPES).find((t) => t.id !== type.id && t.extensions.some((ext) => lower.endsWith(ext)));
      return message(
        'wrong-type',
        'Plik nie pasuje do wybranego typu',
        other
          ? `Wybrano typ pliku ${type.label}, a dodany plik to ${other.documentName} (${other.extensions[0]}).`
          : `Wybrano typ pliku ${type.label}, a plik „${fileName}” ma inny format.`,
        other?.enabled ? `Dodaj plik ${extension} albo zmień typ pliku na ${other.label}.` : `Dodaj plik ${extension}.`,
        [PICK_OTHER],
      );
    }
    case 'wrong-format':
      return message('wrong-format', 'Nieobsługiwany format pliku', `„${fileName}” nie jest plikiem ${type.formatName}.`, `Dodaj plik z rozszerzeniem ${extension}.`, [PICK_OTHER]);
    case 'empty':
      return message(
        'empty',
        'Plik jest pusty',
        `Plik „${fileName}” ma 0 bajtów, więc nie ma w nim nic do sprawdzenia.`,
        'Sprawdź, czy plik zapisał się poprawnie, i wczytaj go ponownie albo wybierz inny.',
        [PICK_OTHER],
      );
    case 'too-large':
      return message(
        'too-large',
        'Plik jest za duży',
        info.sizeBytes ? `Plik „${fileName}” ma ${megabytes(info.sizeBytes)} MB. Dopuszczalny rozmiar to ${LIMIT_MB} MB.` : `Plik „${fileName}” przekracza dopuszczalny rozmiar ${LIMIT_MB} MB.`,
        'Zmniejsz plik (na przykład skompresuj obrazy) albo wybierz inny.',
        [PICK_OTHER],
      );
  }
}

// ------------------------------------------------------------ usługa: odpowiedzi HTTP

// Odpowiedź błędu w postaci niezależnej od tego, jak przyszła treść (obiekt, tekst JSON albo Blob przy pobieraniu pliku).
export interface HttpFailure {
  status: number;
  problem: ProblemDetails | null;
  url: string | null;
}

function parseProblem(body: unknown): ProblemDetails | null {
  if (typeof body === 'string') {
    try {
      return parseProblem(JSON.parse(body));
    } catch {
      return null;
    }
  }
  if (!body || typeof body !== 'object' || body instanceof Blob || body instanceof ArrayBuffer) return null;
  const problem = body as ProblemDetails;
  return problem.title || problem.detail || problem.errors || problem.status ? problem : null;
}

export function httpFailure(error: HttpErrorResponse): HttpFailure {
  return { status: error.status, problem: parseProblem(error.error), url: error.url };
}

// Jak httpFailure, ale czyta też treść przysłaną jako Blob (żądania pobierania pliku: eksport raportu, kopia z komentarzami).
export async function httpFailureAsync(error: HttpErrorResponse): Promise<HttpFailure> {
  if (!(error.error instanceof Blob)) return httpFailure(error);
  let text = '';
  try {
    text = await error.error.text();
  } catch {
    // Treści nie da się odczytać: zostaje sam kod odpowiedzi.
  }
  return { status: error.status, problem: parseProblem(text), url: error.url };
}

function problemText(problem: ProblemDetails | null): string {
  if (!problem) return '';
  if (problem.errors) return Object.values(problem.errors).flat().join(' ');
  return problem.detail || '';
}

function technicalDetails(failure: HttpFailure): string {
  const parts = [failure.status === 0 ? 'Brak odpowiedzi (żądanie nie dotarło do usługi albo zostało przerwane)' : `Kod odpowiedzi HTTP ${failure.status}`];
  if (failure.url) {
    try {
      parts.push(`adres ${new URL(failure.url, 'http://localhost').pathname}`);
    } catch {
      // Nietypowy adres: pomijamy.
    }
  }
  const title = failure.problem?.title;
  const text = problemText(failure.problem);
  const body = [title, text].filter(Boolean).join(' ');
  return `${parts.join(', ')}.${body ? ` Odpowiedź usługi: ${body}` : ''}`;
}

const AGAIN: Record<MessageOperation, string> = {
  validate: 'Spróbuj ponownie za chwilę.',
  preview: 'Spróbuj ponownie za chwilę.',
  export: 'Spróbuj pobrać raport ponownie za chwilę.',
  comments: 'Spróbuj pobrać plik ponownie za chwilę.',
  catalog: 'Spróbuj ponownie za chwilę albo odśwież stronę.',
  gallery: 'Spróbuj ponownie za chwilę.',
};

const REJECTED_TITLE: Record<MessageOperation, string> = {
  validate: 'Nie udało się rozpocząć sprawdzania',
  preview: 'Nie można pokazać podglądu',
  export: 'Nie można przygotować raportu',
  comments: 'Nie można przygotować kopii z komentarzami',
  catalog: 'Nie udało się pobrać listy standardów',
  gallery: 'Nie można przygotować dokumentu',
};

// Odpowiedź usługi (albo jej brak) → komunikat. Rozpoznanie po kodzie HTTP, a dla odrzuceń pliku (400, 422) także po
// treści ProblemDetails z API tego repozytorium (teksty z examples/api: „Plik jest pusty.”, „…za duży…”, „…zaszyfrowany…”).
export function httpFailureMessage(failure: HttpFailure, ctx: MessageContext): UserMessage {
  const w = WORDING[ctx.kind];
  const operation = ctx.operation ?? 'validate';
  const details = technicalDetails(failure);
  const text = problemText(failure.problem);
  const status = failure.status;
  // „gallery” (plik z Galerią stylów) wysyła plik tak jak sprawdzanie: można ponowić próbę albo wybrać inny plik.
  const retry = operation === 'validate' || operation === 'catalog' || operation === 'gallery' ? [RETRY] : [];
  const fileActions = operation === 'validate' || operation === 'gallery' ? [PICK_OTHER] : [];

  // 502 i 503 odsyła serwer pośredniczący (także serwer deweloperski Angulara), gdy usługa nie działa.
  if (status === 0 || status === 502 || status === 503) {
    return message(
      'service-unreachable',
      'Nie udało się połączyć z usługą sprawdzania',
      'Usługa sprawdzania dokumentów nie odpowiada. Może być chwilowo niedostępna albo nie działa połączenie sieciowe.',
      operation === 'validate' ? `Sprawdź połączenie i spróbuj ponownie za chwilę. Plik nie został sprawdzony.` : `Sprawdź połączenie. ${AGAIN[operation]}`,
      retry,
      details,
    );
  }
  if (status === 408 || status === 504) {
    return message(
      'timeout',
      'Usługa sprawdzania nie odpowiedziała na czas',
      operation === 'validate' ? `Sprawdzanie ${w.nounGenitive} trwało zbyt długo i zostało przerwane. Duże albo rozbudowane pliki wymagają więcej czasu.` : 'Operacja trwała zbyt długo i została przerwana.',
      operation === 'validate' ? 'Spróbuj ponownie. Jeśli to się powtarza, sprawdź mniejszy plik albo podziel go na części.' : AGAIN[operation],
      retry,
      details,
    );
  }
  if (status === 404 && operation !== 'validate' && operation !== 'catalog' && operation !== 'gallery') {
    return message(
      'report-expired',
      'Raport wygasł',
      'Wynik sprawdzania jest przechowywany tylko przez pewien czas i nie jest już dostępny.',
      `Wczytaj ${w.noun} ponownie, żeby ${operation === 'preview' ? 'zobaczyć podgląd' : 'pobrać plik'}.`,
      [],
      details,
    );
  }
  if (status === 413 || (status === 400 && /za duży/i.test(text))) {
    return message(
      'too-large',
      'Plik jest za duży',
      `${named(ctx)} przekracza rozmiar, który przyjmuje usługa sprawdzania (${LIMIT_MB} MB).`,
      'Zmniejsz plik (na przykład skompresuj obrazy) albo wybierz inny.',
      fileActions,
      details,
    );
  }
  if (status === 400 && /jest pusty/i.test(text)) {
    return message('empty', 'Plik jest pusty', `${named(ctx)} nie ma zawartości, więc nie ma w nim nic do sprawdzenia.`, 'Sprawdź, czy plik zapisał się poprawnie, i wczytaj go ponownie albo wybierz inny.', fileActions, details);
  }
  if ((status === 400 || status === 422) && /zaszyfrowan|hasł/i.test(text)) {
    return packageSignatureMessage('encrypted', ctx, details);
  }
  if (status === 400 && operation === 'validate' && /dokument Word \(\.docx\)/i.test(text) && ctx.kind === 'xlsx') {
    return message(
      'wrong-type',
      'Plik nie pasuje do wybranego typu',
      `${named(ctx)} ma rozszerzenie .xlsx, ale jego zawartość to dokument Word.`,
      'Dodaj plik .xlsx albo zmień typ pliku na Word i wczytaj ten plik z rozszerzeniem .docx.',
      fileActions,
      details,
    );
  }
  if (status === 415 || (status === 400 && operation === 'validate' && /nie jest dokumentem|format nieobsługiwany/i.test(text))) {
    return message(
      status === 415 ? 'unsupported-type' : 'not-a-document',
      `Plik nie jest ${w.instrumental}`,
      `${named(ctx)} ma rozszerzenie ${w.extension}, ale jego zawartość nie jest ${w.instrumental}.`,
      `Otwórz plik w programie ${w.app}, zapisz go w formacie ${w.extension} (Plik → Zapisz jako) i wczytaj ponownie.`,
      fileActions,
      details,
    );
  }
  if (status === 422 && operation === 'validate') {
    return message(
      'corrupted',
      `Nie udało się otworzyć ${w.nounGenitive}`,
      `${named(ctx)} jest uszkodzony albo ma nietypową budowę, której nie da się przeanalizować.`,
      `Otwórz plik w programie ${w.app}, zapisz go jako nowy plik ${w.extension} i wczytaj ponownie.`,
      fileActions,
      details,
    );
  }
  if (status >= 400 && status < 500) {
    // Pozostałe odrzucenia: treść z API jest zdaniem po polsku (np. „Nieznany standard…”, odmowa przygotowania kopii),
    // więc to ona jest przyczyną; podpowiedź „odśwież stronę” tylko wtedy, gdy usługa nie podała powodu.
    const cause = text || failure.problem?.title || '';
    const next = operation === 'validate' ? 'Odśwież stronę i spróbuj ponownie albo wybierz inny plik.' : cause ? '' : 'Odśwież stronę i spróbuj ponownie.';
    return message('rejected', REJECTED_TITLE[operation], cause || 'Usługa sprawdzania odrzuciła to żądanie.', next, fileActions, details);
  }
  if (status >= 500) {
    return message(
      'server-error',
      'Usługa sprawdzania napotkała błąd',
      'Operacja została przerwana przez nieoczekiwany błąd po stronie usługi.',
      `${AGAIN[operation]} Jeśli błąd się powtarza, przekaż administratorowi szczegóły techniczne.`,
      retry,
      details,
    );
  }
  return unexpectedMessage(details);
}

export function unexpectedMessage(details: string | null = null): UserMessage {
  return message('unexpected', 'Coś poszło nie tak', 'W aplikacji wystąpił nieoczekiwany błąd.', 'Odśwież stronę i spróbuj ponownie.', [], details);
}

function withOperationTitle(m: UserMessage, operation: MessageOperation | undefined): UserMessage {
  // Lista standardów: tytuł mówi, czego nie udało się pobrać (komunikat stoi w sekcji „Standardy”, nie przy pliku).
  return operation === 'catalog' && m.code !== 'rejected' ? { ...m, title: 'Nie udało się pobrać listy standardów' } : m;
}

// Dowolny błąd strumienia HTTP → komunikat (treść błędu jako obiekt albo tekst).
export function errorMessage(error: unknown, ctx: MessageContext): UserMessage {
  if (error instanceof HttpErrorResponse) return withOperationTitle(httpFailureMessage(httpFailure(error), ctx), ctx.operation);
  return unexpectedMessage(error instanceof Error ? error.message : null);
}

// Jak errorMessage, dla żądań pobierania pliku (treść błędu przychodzi jako Blob).
export async function errorMessageAsync(error: unknown, ctx: MessageContext): Promise<UserMessage> {
  if (error instanceof HttpErrorResponse) return withOperationTitle(httpFailureMessage(await httpFailureAsync(error), ctx), ctx.operation);
  return unexpectedMessage(error instanceof Error ? error.message : null);
}
