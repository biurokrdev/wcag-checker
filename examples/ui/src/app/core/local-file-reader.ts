import { Injectable, InjectionToken, inject } from '@angular/core';
import { Observable, catchError, defer, from, map, retry, throwError, timer } from 'rxjs';

// Wczytanie wybranego pliku do pamięci zaraz po wybraniu (pole pliku albo upuszczenie na strefę). Do API idzie kopia
// z pamięci, a nie plik z dysku. Co to daje:
//  - dokument otwarty w Wordzie albo Excelu jest sprawdzany normalnie – oba programy pozwalają innym czytać otwarty plik
//    (Windows: dostęp do zapisu + udostępnianie do odczytu), a przeglądarka otwiera pliki z udostępnianiem odczytu i zapisu;
//  - zapis w Wordzie po wybraniu pliku nie przerywa już wysyłki (Chrome kończył ją błędem net::ERR_UPLOAD_FILE_CHANGED,
//    który ekran widział jako „brak połączenia”) – wysyłana jest wersja z chwili wybrania;
//  - nieudany odczyt jest zwykłym, rozpoznawalnym błędem (NotReadableError / NotFoundError), a nie zerwanym żądaniem HTTP.
// Czego przeglądarka nie obejdzie: pliku otwartego przez inny program na wyłączność (bez udostępniania odczytu) nie da się
// odczytać w ogóle – wtedy zostaje komunikat z wyjściem: zamknąć plik w programie albo wczytać jego kopię.
//
// Nieudany odczyt jest ponawiany raz po krótkiej przerwie: Word przy zapisie na chwilę blokuje i podmienia plik.

export type LocalFileFailure =
  // Plik jest zablokowany przez inny program albo zmienił się po wybraniu (NotReadableError i pozostałe błędy odczytu).
  | 'unreadable'
  // Pliku nie ma już w miejscu, z którego go wybrano (NotFoundError).
  | 'missing';

export class LocalFileReadError extends Error {
  constructor(
    readonly reason: LocalFileFailure,
    readonly fileName: string,
    // Nazwa błędu przeglądarki (np. NotReadableError) – tylko do szczegółów technicznych.
    readonly browserError: string,
  ) {
    super(`Nie udało się odczytać pliku „${fileName}” (${browserError}).`);
    this.name = 'LocalFileReadError';
  }
}

// Plik wczytany do pamięci.
export interface LoadedFile {
  file: File;
  signature: PackageSignature;
}

// Przerwa przed ponowieniem odczytu (ms).
export const LOCAL_FILE_RETRY_DELAY_MS = new InjectionToken<number>('LOCAL_FILE_RETRY_DELAY_MS', { providedIn: 'root', factory: () => 400 });

@Injectable({ providedIn: 'root' })
export class LocalFileReader {
  private readonly retryDelay = inject(LOCAL_FILE_RETRY_DELAY_MS);

  // Kopia pliku w pamięci (ta sama nazwa, typ i data modyfikacji) z rozpoznaniem kontenera po pierwszych bajtach.
  // Błąd: LocalFileReadError po jednym ponowieniu.
  read(file: File): Observable<LoadedFile> {
    return defer(() => from(file.arrayBuffer())).pipe(
      retry({ count: 1, delay: () => timer(this.retryDelay) }),
      map((content) => ({
        file: new File([content], file.name, { type: file.type, lastModified: file.lastModified }),
        signature: packageSignature(new Uint8Array(content)),
      })),
      catchError((error: unknown) => throwError(() => LocalFileReader.failure(file, error))),
    );
  }

  private static failure(file: File, error: unknown): LocalFileReadError {
    const browserError = (error as { name?: string } | null)?.name || 'Error';
    return new LocalFileReadError(browserError === 'NotFoundError' ? 'missing' : 'unreadable', file.name, browserError);
  }
}

export type PackageSignature =
  // Kontener OLE z zaszyfrowanym pakietem OOXML (plik chroniony hasłem do otwarcia).
  | 'encrypted'
  // Kontener OLE bez zaszyfrowanego pakietu: stary format binarny (.doc, .xls) pod nowym rozszerzeniem.
  | 'legacy'
  // Wszystko inne – zawartość ocenia serwer.
  | 'other';

// Nazwa pliku blokady pakietu Office („~$nazwa.docx”): ukryty plik pomocniczy tworzony obok otwartego dokumentu.
export function isOfficeLockFileName(fileName: string): boolean {
  return fileName.startsWith('~$');
}

const OLE_SIGNATURE = [0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1];
// „EncryptedPackage” w UTF-16LE: nazwa strumienia w katalogu OLE zaszyfrowanego pliku OOXML.
const ENCRYPTED_PACKAGE = Array.from('EncryptedPackage').flatMap((c) => [c.charCodeAt(0), 0]);

// Rozpoznanie po pierwszych bajtach, czy plik .docx/.xlsx jest w rzeczywistości kontenerem OLE (hasło albo stary format).
// Dzięki temu komunikat pojawia się bez wysyłania pliku i nazywa przyczynę – także dla Worda.
export function packageSignature(content: Uint8Array): PackageSignature {
  if (content.length < OLE_SIGNATURE.length || OLE_SIGNATURE.some((byte, i) => content[i] !== byte)) return 'other';

  const first = ENCRYPTED_PACKAGE[0];
  const last = content.length - ENCRYPTED_PACKAGE.length;
  for (let i = OLE_SIGNATURE.length; i <= last; i++) {
    if (content[i] === first && ENCRYPTED_PACKAGE.every((byte, j) => content[i + j] === byte)) return 'encrypted';
  }
  return 'legacy';
}
