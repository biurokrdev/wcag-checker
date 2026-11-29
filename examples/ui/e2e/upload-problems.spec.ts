import { ChildProcessWithoutNullStreams, spawn } from 'node:child_process';
import { copyFileSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { Page, expect, test } from '@playwright/test';
import { EXCEL_FILE_OK, SAMPLES_DIR, WORD_FILE_OK } from './helpers';

// Problemy z plikiem i z usługą na prawdziwej przeglądarce i prawdziwych blokadach plików Windows:
//  - plik otwarty na wyłączność przez inny proces → komunikat przy polu pliku, formularz zostaje, po zwolnieniu blokady
//    „Spróbuj ponownie” kończy się raportem;
//  - plik trzymany tak, jak trzyma go Word albo Excel (zapis + udostępniony odczyt) → sprawdzany normalnie;
//  - plik blokady Office („~$…”), usługa niedostępna, klawiatura, axe z kontrastem, prefers-reduced-motion.
// Blokady trzyma proces pomocniczy PowerShell (e2e/file-lock.ps1), więc testy działają tylko w Windows.

test.skip(process.platform !== 'win32', 'Blokady plików (FileShare) są testowane w Windows.');

type LockMode = 'Exclusive' | 'Office';

interface FileLock {
  release(): Promise<void>;
}

// Uruchamia pomocnika i czeka, aż potwierdzi otwarcie pliku.
function lockFile(path: string, mode: LockMode): Promise<FileLock> {
  return new Promise((resolveLock, reject) => {
    const helper: ChildProcessWithoutNullStreams = spawn('powershell', ['-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', resolve(__dirname, 'file-lock.ps1'), '-Path', path, '-Mode', mode]);
    let out = '';
    let err = '';
    let released = false;
    const release = () =>
      new Promise<void>((done) => {
        if (released) return done();
        released = true;
        helper.once('exit', () => done());
        helper.stdin.write('release\n');
      });
    helper.stderr.on('data', (d) => (err += d));
    helper.stdout.on('data', (d) => {
      out += d;
      if (out.includes('LOCKED')) resolveLock({ release });
    });
    helper.once('error', reject);
    helper.once('exit', (code) => {
      if (!out.includes('LOCKED')) reject(new Error(`file-lock.ps1 zakończył się kodem ${code}: ${err}`));
    });
  });
}

let dir: string;
const locks: FileLock[] = [];

test.beforeEach(() => {
  dir = mkdtempSync(join(tmpdir(), 'wcag-e2e-upload-'));
});

test.afterEach(async () => {
  for (const lock of locks.splice(0)) await lock.release();
  rmSync(dir, { recursive: true, force: true });
});

function copyOf(sample: string, name: string): string {
  const target = join(dir, name);
  copyFileSync(resolve(SAMPLES_DIR, sample), target);
  return target;
}

async function hold(path: string, mode: LockMode): Promise<FileLock> {
  const lock = await lockFile(path, mode);
  locks.push(lock);
  return lock;
}

async function openForm(page: Page, type: 'docx' | 'xlsx'): Promise<void> {
  await page.goto('/');
  await page.getByTestId(`file-type-tile-${type}`).locator('label').click();
  await expect(page.getByTestId(`file-type-${type}`)).toBeChecked();
  // Formularz typu musi być już wyrenderowany: pole pliku Worda i Excela to dwa różne elementy (podmiana po zmianie typu).
  if (type === 'docx') await expect(page.locator('ul.standards input[type="checkbox"]').first()).toBeVisible();
  else await expect(page.getByTestId('file-input')).toHaveAttribute('aria-describedby', 'upload-hint');
}

const notice = (page: Page) => page.getByTestId('upload-notice');
const validateRequests = (page: Page) => {
  const seen: string[] = [];
  page.on('request', (r) => {
    if (r.method() === 'POST' && /\/api\/wcag-(documents|workbooks)\/validate/.test(r.url())) seen.push(r.url());
  });
  return seen;
};

for (const f of [
  { name: 'Word', type: 'docx' as const, sample: WORD_FILE_OK, app: 'Word' },
  { name: 'Excel', type: 'xlsx' as const, sample: EXCEL_FILE_OK, app: 'Excel' },
]) {
  test.describe(`${f.name}`, () => {
    test('plik otwarty na wyłączność: komunikat przy polu, formularz zostaje, po zwolnieniu blokady „Spróbuj ponownie” daje raport', async ({ page }) => {
      const path = copyOf(f.sample, `zablokowany.${f.type}`);
      const lock = await hold(path, 'Exclusive');
      const requests = validateRequests(page);
      await openForm(page, f.type);

      await page.getByTestId('file-input').setInputFiles(path);

      await expect(notice(page)).toBeVisible();
      await expect(notice(page)).toHaveAttribute('data-code', 'file-in-use');
      await expect(notice(page)).toHaveAttribute('data-severity', 'error');
      const message = page.getByTestId('file-error');
      await expect(message).toHaveAttribute('role', 'alert');
      await expect(message).toContainText('Nie udało się odczytać pliku');
      await expect(message).toContainText(`Plik „zablokowany.${f.type}” jest teraz używany przez inny program`);
      await expect(message).toContainText(`zamknij plik w programie ${f.app} albo zapisz jego kopię`);
      // Bez żargonu: ani „API”, ani kodów – nazwa błędu przeglądarki jest tylko w zwiniętych szczegółach.
      await expect(notice(page)).not.toContainText(/\bAPI\b|HTTP/);
      await expect(page.getByTestId('notice-details')).not.toHaveAttribute('open', '');
      await expect(page.getByTestId('notice-details').locator('p')).toBeHidden();
      // Pliku nie dało się odczytać, więc nic nie poszło do usługi.
      expect(requests).toEqual([]);

      // Formularz jest od razu do użycia: typ, pole pliku, przycisk z fokusem – bez ekranu błędu i „Wróć”.
      await expect(page.locator('form.setup')).toBeVisible();
      await expect(page.getByTestId(`file-type-${f.type}`)).toBeChecked();
      await expect(page.getByTestId('error')).toHaveCount(0);
      await expect(page.getByTestId('back-button')).toHaveCount(0);
      await expect(page.getByTestId('pick-button')).toBeEnabled();
      await expect(page.getByTestId('pick-button')).toBeFocused();
      await expect(page.getByTestId('pick-button')).toHaveAttribute('aria-describedby', /file-error/);

      // Blokada nadal trzyma: ponowienie kończy się drugą wersją komunikatu (wybierz plik od nowa albo wczytaj kopię).
      await page.getByTestId('notice-action-retry').click();
      await expect(notice(page)).toHaveAttribute('data-code', 'file-changed');
      await expect(page.getByTestId('file-error')).toContainText('Plik zmienił się albo nadal jest zablokowany');
      expect(requests).toEqual([]);

      // Po zwolnieniu blokady ten sam plik daje się odczytać bez wybierania go od nowa.
      await lock.release();
      await page.getByTestId('notice-action-retry').click();
      await expect(page.getByTestId('result')).toBeVisible();
      await expect(page.getByTestId('result')).toHaveAttribute('data-format', f.type);
      await expect(page.locator('.report-title')).toHaveText(`Raport: zablokowany.${f.type}`);
      await expect(notice(page)).toHaveCount(0);
      expect(requests).toHaveLength(1);
    });

    test(`plik otwarty tak, jak trzyma go ${f.app} (zapis + udostępniony odczyt), jest sprawdzany normalnie`, async ({ page }) => {
      const path = copyOf(f.sample, `otwarty.${f.type}`);
      await hold(path, 'Office');
      await openForm(page, f.type);

      const response = page.waitForResponse((r) => r.request().method() === 'POST' && /\/validate/.test(r.url()));
      await page.getByTestId('file-input').setInputFiles(path);

      expect((await response).status()).toBe(200);
      await expect(page.getByTestId('result')).toBeVisible();
      await expect(page.locator('.report-title')).toHaveText(`Raport: otwarty.${f.type}`);
      await expect(notice(page)).toHaveCount(0);
    });

    test('plik blokady „~$…” wybrany zamiast dokumentu: komunikat bez wysyłania pliku', async ({ page }) => {
      const path = join(dir, `~$otwarty.${f.type}`);
      writeFileSync(path, Buffer.alloc(162, 0x20));
      const requests = validateRequests(page);
      await openForm(page, f.type);

      await page.getByTestId('file-input').setInputFiles(path);

      await expect(notice(page)).toHaveAttribute('data-code', 'lock-file');
      await expect(page.getByTestId('file-error')).toContainText('To plik tymczasowy, a nie dokument');
      await expect(page.locator('form.setup')).toBeVisible();
      await expect(page.getByTestId('notice-action-pick')).toHaveText('Wybierz inny plik');
      expect(requests).toEqual([]);
    });

    test('usługa sprawdzania niedostępna: komunikat bez słowa „API”, „Spróbuj ponownie” wysyła plik jeszcze raz', async ({ page }) => {
      const path = copyOf(f.sample, `pismo.${f.type}`);
      await openForm(page, f.type);
      await page.route('**/api/wcag-*/validate', (route) => route.abort('connectionrefused'));

      await page.getByTestId('file-input').setInputFiles(path);

      await expect(notice(page)).toHaveAttribute('data-code', 'service-unreachable');
      await expect(page.getByTestId('file-error')).toContainText('Nie udało się połączyć z usługą sprawdzania');
      await expect(page.getByTestId('file-error')).toContainText('Plik nie został sprawdzony.');
      await expect(notice(page)).not.toContainText(/\bAPI\b/);
      await expect(page.locator('form.setup')).toBeVisible();
      await expect(page.getByTestId('pick-button')).toBeFocused();

      // Plik na dysku zostaje w tym czasie zablokowany na wyłączność – ponowienie wysyła kopię z pamięci, więc to nie przeszkadza.
      await hold(path, 'Exclusive');
      await page.unroute('**/api/wcag-*/validate');
      await page.getByTestId('notice-action-retry').click();
      await expect(page.getByTestId('result')).toBeVisible();
      await expect(page.locator('.report-title')).toHaveText(`Raport: pismo.${f.type}`);
    });
  });
}

test('usługa odpowiada błędem serwera pośredniczącego (502): ten sam komunikat o braku połączenia, kod tylko w szczegółach', async ({ page }) => {
  const path = copyOf(WORD_FILE_OK, 'pismo.docx');
  await openForm(page, 'docx');
  await page.route('**/api/wcag-documents/validate', (route) => route.fulfill({ status: 502, contentType: 'text/plain', body: '' }));

  await page.getByTestId('file-input').setInputFiles(path);

  await expect(notice(page)).toHaveAttribute('data-code', 'service-unreachable');
  await expect(page.getByTestId('file-error')).not.toContainText('502');
  await page.getByTestId('notice-details').locator('summary').click();
  await expect(page.getByTestId('notice-details').locator('p')).toContainText('Kod odpowiedzi HTTP 502');
});

test('lista standardów niedostępna: komunikat w sekcji „Standardy” i ponowienie bez odświeżania strony', async ({ page }) => {
  await page.route('**/api/wcag-documents/standards', (route) => route.abort('connectionrefused'));
  await page.goto('/');

  const problem = page.getByTestId('catalog-error');
  await expect(problem).toContainText('Nie udało się pobrać listy standardów');
  await expect(problem).not.toContainText(/\bAPI\b/);
  await expect(page.getByTestId('pick-button')).toBeDisabled();

  await page.unroute('**/api/wcag-documents/standards');
  await problem.getByTestId('notice-action-retry').click();
  await expect(page.locator('ul.standards input[type="checkbox"]').first()).toBeVisible();
  await expect(problem).toHaveCount(0);
  await expect(page.getByTestId('pick-button')).toBeEnabled();
});

test('komunikat: klawiatura (Tab, Enter, Escape), fokus wraca na „Wybierz plik”, komunikat nie znika sam', async ({ page }) => {
  const path = copyOf(WORD_FILE_OK, 'zablokowany.docx');
  await hold(path, 'Exclusive');
  await openForm(page, 'docx');
  await page.getByTestId('file-input').setInputFiles(path);
  await expect(notice(page)).toBeVisible();
  await expect(page.getByTestId('pick-button')).toBeFocused();

  // Kolejność tabulacji: „Wybierz plik” → szczegóły techniczne → akcje → zamknięcie.
  const focused = () => page.evaluate(() => document.activeElement?.getAttribute('data-testid') ?? document.activeElement?.tagName ?? null);
  await page.keyboard.press('Tab');
  expect(await focused()).toBe('SUMMARY');
  await page.keyboard.press('Enter');
  await expect(page.getByTestId('notice-details').locator('p')).toBeVisible();
  await expect(page.getByTestId('notice-details').locator('p')).toContainText('NotReadableError');
  await page.keyboard.press('Tab');
  expect(await focused()).toBe('notice-action-retry');
  await page.keyboard.press('Tab');
  expect(await focused()).toBe('notice-action-pick');
  await page.keyboard.press('Tab');
  expect(await focused()).toBe('notice-close');

  // Błąd zostaje na ekranie, dopóki użytkownik go nie zamknie (WCAG 2.2.1).
  await page.waitForTimeout(6000);
  await expect(notice(page)).toBeVisible();

  await page.keyboard.press('Escape');
  await expect(notice(page)).toHaveCount(0);
  await expect(page.getByTestId('pick-button')).toBeFocused();
  await expect(page.locator('form.setup')).toBeVisible();

  // Escape zamyka komunikat także wtedy, gdy fokus stoi na „Wybierz plik” – tam, gdzie aplikacja stawia go po błędzie
  // (bez wchodzenia tabulatorem do komunikatu). Fokus zostaje na przycisku.
  await page.getByTestId('file-input').setInputFiles(path);
  await expect(notice(page)).toBeVisible();
  await expect(page.getByTestId('pick-button')).toBeFocused();
  await page.keyboard.press('Escape');
  await expect(notice(page)).toHaveCount(0);
  await expect(page.getByTestId('pick-button')).toBeFocused();
  await expect(page.getByTestId('pick-button')).not.toHaveAttribute('aria-describedby', /file-error/);
  await expect(page.locator('form.setup')).toBeVisible();
});

test('komunikat: axe bez naruszeń (z kontrastem), wskaźnik fokusu, animacja wyłączona przy prefers-reduced-motion', async ({ page }) => {
  const path = copyOf(EXCEL_FILE_OK, 'zablokowany.xlsx');
  await hold(path, 'Exclusive');
  await openForm(page, 'xlsx');
  await page.getByTestId('file-input').setInputFiles(path);
  await expect(notice(page)).toBeVisible();
  await expect(notice(page).locator('.notice')).toHaveCSS('animation-name', /notice-in/);
  await page.getByTestId('notice-details').locator('summary').click();
  // Koniec animacji wejścia (przezroczystość w trakcie zaniżyłaby kontrast liczony przez axe).
  await page.waitForTimeout(400);

  await page.addScriptTag({ path: require.resolve('axe-core/axe.min.js') });
  const violations = await page.evaluate(async () => {
    type Result = { violations: { id: string; nodes: { target: string[] }[] }[]; passes: { id: string }[] };
    const w = window as unknown as { axe: { run: (ctx: Element, opts: object) => Promise<Result> } };
    const r = await w.axe.run(document.querySelector('[data-testid="upload-notice"]')!, { runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] } });
    return { violations: r.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(' | ')}`), passes: r.passes.map((p) => p.id) };
  });
  expect(violations.violations).toEqual([]);
  expect(violations.passes).toContain('color-contrast');

  // Fokus z klawiatury: obwódka w kolorze komunikatu (indygo), nie globalna pomarańczowa.
  await page.getByTestId('pick-button').focus();
  await page.keyboard.press('Tab');
  await page.keyboard.press('Tab');
  await expect(page.getByTestId('notice-action-retry')).toBeFocused();
  await expect(page.getByTestId('notice-action-retry')).toHaveCSS('outline-color', 'rgb(119, 36, 255)');
  await expect(page.getByTestId('notice-action-retry')).toHaveCSS('outline-style', 'solid');

  // Cel dotykowy przycisków co najmniej 24 × 24 px (WCAG 2.5.8).
  for (const id of ['notice-action-retry', 'notice-action-pick', 'notice-close']) {
    const box = (await page.getByTestId(id).boundingBox())!;
    expect(Math.min(box.width, box.height), id).toBeGreaterThanOrEqual(24);
  }

  await page.emulateMedia({ reducedMotion: 'reduce' });
  await expect(notice(page).locator('.notice')).toHaveCSS('animation-name', 'none');
});
