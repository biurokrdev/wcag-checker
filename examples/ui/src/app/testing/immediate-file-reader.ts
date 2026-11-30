import { Provider } from '@angular/core';
import { Observable, of } from 'rxjs';
import { LoadedFile, LocalFileReader } from '../core/local-file-reader';

// Zamiennik LocalFileReader dla testów ekranu: oddaje plik od razu (synchronicznie), bez czytania z dysku.
// Prawdziwy odczyt jest asynchroniczny (File.arrayBuffer), więc bez zamiennika każde żądanie po wyborze pliku
// trzeba by poprzedzać czekaniem. Przebieg z prawdziwym odczytem, ponowieniem i błędami pokrywają
// local-file-reader.spec.ts i document-check.upload.spec.ts.
class ImmediateFileReader {
  read(file: File): Observable<LoadedFile> {
    return of({ file, signature: 'other' });
  }
}

export function provideImmediateFileReader(): Provider {
  return { provide: LocalFileReader, useClass: ImmediateFileReader };
}
