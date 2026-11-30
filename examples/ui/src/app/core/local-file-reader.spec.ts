import { TestBed } from '@angular/core/testing';
import { firstValueFrom } from 'rxjs';
import { LOCAL_FILE_RETRY_DELAY_MS, LocalFileReadError, LocalFileReader, isOfficeLockFileName, packageSignature } from './local-file-reader';

// Błąd odczytu taki, jak zgłasza go przeglądarka (DOMException z nazwą).
function domError(name: string): Error {
  const error = new Error(name);
  error.name = name;
  return error;
}

// Plik, którego odczyt kończy się kolejnymi wynikami z listy (błąd albo treść).
function fileReading(name: string, outcomes: (Error | string)[]): { file: File; reads: () => number } {
  const file = new File(['PK-original'], name, { type: 'application/octet-stream', lastModified: 1_700_000_000_000 });
  let reads = 0;
  Object.defineProperty(file, 'arrayBuffer', {
    value: () => {
      const outcome = outcomes[Math.min(reads++, outcomes.length - 1)];
      return outcome instanceof Error ? Promise.reject(outcome) : Promise.resolve(new TextEncoder().encode(outcome).buffer);
    },
  });
  return { file, reads: () => reads };
}

const OLE = [0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1];
const utf16 = (text: string) => Array.from(text).flatMap((c) => [c.charCodeAt(0), 0]);

describe('LocalFileReader', () => {
  let reader: LocalFileReader;

  beforeEach(() => {
    TestBed.configureTestingModule({ providers: [{ provide: LOCAL_FILE_RETRY_DELAY_MS, useValue: 5 }] });
    reader = TestBed.inject(LocalFileReader);
  });

  it('returns an in-memory copy with the same name, type and modification date', async () => {
    const source = new File(['PK-zawartość'], 'pismo.docx', { type: 'application/x-test', lastModified: 1_700_000_000_000 });

    const loaded = await firstValueFrom(reader.read(source));

    expect(loaded.file).not.toBe(source);
    expect(loaded.file.name).toBe('pismo.docx');
    expect(loaded.file.type).toBe('application/x-test');
    expect(loaded.file.lastModified).toBe(1_700_000_000_000);
    expect(await loaded.file.text()).toBe('PK-zawartość');
    expect(loaded.signature).toBe('other');
  });

  it('does not read the disk file again once the copy exists', async () => {
    const { file, reads } = fileReading('pismo.docx', ['PK-1']);

    const loaded = await firstValueFrom(reader.read(file));
    // Kopia czyta własne bajty z pamięci – plik na dysku może się już zmienić albo zostać zablokowany.
    expect(await loaded.file.text()).toBe('PK-1');
    expect(await loaded.file.text()).toBe('PK-1');
    expect(reads()).toBe(1);
  });

  it('retries once after a short delay when the first read fails (file being saved)', async () => {
    const { file, reads } = fileReading('pismo.docx', [domError('NotReadableError'), 'PK-po-zapisie']);

    const loaded = await firstValueFrom(reader.read(file));

    expect(reads()).toBe(2);
    expect(await loaded.file.text()).toBe('PK-po-zapisie');
  });

  it('waits before the retry', async () => {
    vi.useFakeTimers();
    try {
      TestBed.resetTestingModule();
      TestBed.configureTestingModule({ providers: [{ provide: LOCAL_FILE_RETRY_DELAY_MS, useValue: 400 }] });
      const { file, reads } = fileReading('pismo.docx', [domError('NotReadableError'), 'PK']);
      const result = firstValueFrom(TestBed.inject(LocalFileReader).read(file));

      await vi.advanceTimersByTimeAsync(399);
      expect(reads()).toBe(1);
      await vi.advanceTimersByTimeAsync(1);
      expect(reads()).toBe(2);
      await expect(result).resolves.toBeTruthy();
    } finally {
      vi.useRealTimers();
    }
  });

  it('fails with "unreadable" when the file stays locked (NotReadableError) – after exactly one retry', async () => {
    const { file, reads } = fileReading('otwarty.docx', [domError('NotReadableError')]);

    const error = await firstValueFrom(reader.read(file)).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(LocalFileReadError);
    expect((error as LocalFileReadError).reason).toBe('unreadable');
    expect((error as LocalFileReadError).fileName).toBe('otwarty.docx');
    expect((error as LocalFileReadError).browserError).toBe('NotReadableError');
    expect(reads()).toBe(2);
  });

  it('fails with "missing" when the file is gone (NotFoundError)', async () => {
    const { file } = fileReading('usuniety.docx', [domError('NotFoundError')]);

    const error = (await firstValueFrom(reader.read(file)).catch((e: unknown) => e)) as LocalFileReadError;

    expect(error.reason).toBe('missing');
    expect(error.browserError).toBe('NotFoundError');
  });

  it('treats any other read failure as "unreadable"', async () => {
    const { file } = fileReading('dziwny.docx', [domError('SecurityError')]);

    const error = (await firstValueFrom(reader.read(file)).catch((e: unknown) => e)) as LocalFileReadError;

    expect(error.reason).toBe('unreadable');
    expect(error.browserError).toBe('SecurityError');
  });

  it('does not read anything until subscribed and stops retrying when unsubscribed', async () => {
    const { file, reads } = fileReading('pismo.docx', [domError('NotReadableError')]);
    const read = reader.read(file);
    expect(reads()).toBe(0);

    const subscription = read.subscribe({ error: () => undefined });
    subscription.unsubscribe();
    await new Promise((resolve) => setTimeout(resolve, 30));
    expect(reads()).toBe(1);
  });

  it('reports the package signature of the content', async () => {
    const encrypted = new File([new Uint8Array([...OLE, 1, 2, 3, ...utf16('EncryptedPackage'), 0, 0])], 'tajny.docx');
    const legacy = new File([new Uint8Array([...OLE, ...utf16('WordDocument')])], 'stary.docx');

    expect((await firstValueFrom(reader.read(encrypted))).signature).toBe('encrypted');
    expect((await firstValueFrom(reader.read(legacy))).signature).toBe('legacy');
  });
});

describe('packageSignature', () => {
  it('recognises an encrypted OOXML package, a legacy binary file and everything else', () => {
    expect(packageSignature(new Uint8Array([...OLE, 0, 0, ...utf16('EncryptedPackage')]))).toBe('encrypted');
    expect(packageSignature(new Uint8Array([...OLE, ...utf16('Workbook')]))).toBe('legacy');
    expect(packageSignature(new Uint8Array(OLE))).toBe('legacy');
    expect(packageSignature(new TextEncoder().encode('PK\u0003\u0004 zwykły pakiet'))).toBe('other');
    expect(packageSignature(new Uint8Array([]))).toBe('other');
    expect(packageSignature(new Uint8Array(OLE.slice(0, 7)))).toBe('other');
    // Sama nazwa strumienia bez nagłówka OLE niczego nie znaczy.
    expect(packageSignature(new Uint8Array([0x50, 0x4b, ...utf16('EncryptedPackage')]))).toBe('other');
  });
});

describe('isOfficeLockFileName', () => {
  it('recognises the "~$" lock files Office keeps next to an open document', () => {
    expect(isOfficeLockFileName('~$pismo.docx')).toBe(true);
    expect(isOfficeLockFileName('~$budzet.xlsx')).toBe(true);
    expect(isOfficeLockFileName('pismo.docx')).toBe(false);
    expect(isOfficeLockFileName('pismo~$.docx')).toBe(false);
    expect(isOfficeLockFileName('~pismo.docx')).toBe(false);
  });
});
