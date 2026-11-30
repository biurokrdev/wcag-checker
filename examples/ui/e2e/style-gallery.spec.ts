import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test } from '@playwright/test';
import { SAMPLES_DIR, WORD_FILE_BAD } from './helpers';

// „Przygotuj dokument” na prawdziwym API: plik .docx i ustawienia → po chwili „Pobierz plik” → kopia ze stylami
// Standardu pism 2.0 w Galerii i z tym, co zaznaczono; potem „Sprawdź przygotowany plik” pokazuje zwykły raport.

const COMPANY = 'SUN Leasing Sp. z o.o.';

test('Word: przygotowanie dokumentu – ustawienia, przycisk „Pobierz plik”, pobrany dokument i sprawdzenie kopii', async ({ page }) => {
  await page.goto('/');
  await expect(page.locator('ul.standards input[type="checkbox"]').first()).toBeVisible();

  await page.getByTestId('word-action-gallery').check();
  // Standardy i rodzaj dokumentu nie biorą udziału – znikają z formularza; dochodzą ustawienia przygotowania.
  await expect(page.locator('ul.standards')).toHaveCount(0);
  await expect(page.getByTestId('document-kinds')).toHaveCount(0);
  // Ustawienia są schowane pod przyciskiem przy nagłówku sekcji.
  await expect(page.getByTestId('settings')).toHaveCount(0);
  await page.getByTestId('settings-toggle').click();
  await expect(page.getByRole('heading', { name: 'Ustawienia', exact: true })).toBeFocused();
  await expect(page.getByTestId('settings-hide')).toHaveText('Ukryj');
  await expect(page.getByTestId('settings-toggle')).toHaveCount(0);
  await expect(page.getByTestId('setting-gallery')).toBeChecked();
  await expect(page.getByTestId('setting-metadata')).toBeChecked();
  await expect(page.getByTestId('setting-footer')).toBeChecked();
  await expect(page.getByTestId('setting-margins')).not.toBeChecked();
  for (const id of ['justification', 'tableHeaders', 'tableRows', 'emptyHeadings', 'lists', 'altText']) {
    await expect(page.getByTestId(`setting-${id}`)).not.toBeChecked();
  }
  await page.getByTestId('setting-institution').fill(COMPANY);
  await page.getByTestId('setting-footer-text').fill(`${COMPANY}, ul. Przykładowa 1, Warszawa`);
  await page.getByTestId('setting-justification').check();

  const validate = { called: false };
  page.on('request', (r) => {
    if (/\/api\/wcag-documents\/validate/.test(r.url())) validate.called = true;
  });
  const response = page.waitForResponse((r) => r.request().method() === 'POST' && /\/api\/wcag-documents\/prepare$/.test(r.url()));
  await page.getByTestId('file-input').setInputFiles(resolve(SAMPLES_DIR, WORD_FILE_BAD));
  expect((await response).status()).toBe(200);

  const name = WORD_FILE_BAD.replace('.docx', '_przygotowany.docx');
  await expect(page.getByTestId('gallery-download')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Dokument jest przygotowany' })).toBeFocused();
  await expect(page.getByTestId('gallery-file')).toHaveText(name);
  await expect(page.getByTestId('gallery-institution')).toHaveText(COMPANY);
  await expect(page.getByTestId('gallery-styles').locator('tbody tr')).toHaveCount(18);
  await expect(page.getByTestId('gallery-changes')).toContainText(`Autorem ustawiono „${COMPANY}”.`);
  await expect(page.getByTestId('gallery-changes')).toContainText(`Do stopki dopisano „${COMPANY}, ul. Przykładowa 1, Warszawa”.`);
  expect(validate.called).toBe(false);

  const [download] = await Promise.all([page.waitForEvent('download'), page.getByTestId('gallery-download').click()]);
  expect(download.suggestedFilename()).toBe(name);
  const saved = readFileSync((await download.path())!);
  expect(saved.subarray(0, 2).toString('latin1')).toBe('PK');
  expect(saved.length).toBeGreaterThan(1000);

  // Kopia idzie do zwykłego sprawdzania z tą samą nazwą firmy: autor jest już zgodny ze standardem.
  const checked = page.waitForResponse((r) => r.request().method() === 'POST' && /\/api\/wcag-documents\/validate/.test(r.url()));
  await page.getByTestId('gallery-check').click();
  const body = (await (await checked).json()) as { document: { fileName: string }; findings: { code: string }[] };
  expect(body.document.fileName).toBe(name);
  const codes = new Set(body.findings.map((f) => f.code));
  expect(codes.has('AUTHOR_NOT_INSTITUTION')).toBe(false);
  expect(codes.has('JUSTIFICATION_FORBIDDEN')).toBe(false);
  await expect(page.getByTestId('result')).toBeVisible();
});

test('Word: po „Zakończ” wraca formularz z tym samym trybem i zapamiętanymi ustawieniami', async ({ page }) => {
  await page.goto('/');
  await page.getByTestId('word-action-gallery').check();
  await page.getByTestId('settings-toggle').click();
  await page.getByTestId('setting-institution').fill(COMPANY);
  await page.getByTestId('file-input').setInputFiles(resolve(SAMPLES_DIR, WORD_FILE_BAD));
  await expect(page.getByTestId('gallery-download')).toBeVisible();

  await page.getByTestId('next-button').click();
  await expect(page.getByTestId('pick-button')).toBeFocused();
  await expect(page.getByTestId('word-action-gallery')).toBeChecked();

  // Po odświeżeniu strony nazwa firmy zostaje (pamięć przeglądarki).
  await page.reload();
  await page.getByTestId('settings-toggle').click();
  await expect(page.getByTestId('setting-institution')).toHaveValue(COMPANY);
});

test('Excel: wyboru „Co zrobić z plikiem” ani ustawień nie ma', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByTestId('word-actions')).toBeVisible();
  await page.getByTestId('file-type-tile-xlsx').locator('label').click();
  await expect(page.getByTestId('word-actions')).toHaveCount(0);
  await expect(page.getByTestId('settings-toggle')).toHaveCount(0);
});

test('Word: lista standardów to WCAG 2.1 i standard pism 2.0, oba zaznaczone; Galeria stylów i Hierarchia treści dochodzą same', async ({ page }) => {
  await page.goto('/');
  const boxes = page.locator('ul.standards input[type="checkbox"]');
  await expect(boxes).toHaveCount(2);
  await expect(page.locator('ul.standards .name')).toHaveText(['WCAG 2.1 AA (dokument Word)', 'Standard pism firmowych 2.0']);
  await expect(page.getByTestId('standard-wcag/2.1')).toBeChecked();
  await expect(page.getByTestId('standard-firmowy/2.0')).toBeChecked();

  const response = page.waitForResponse((r) => r.request().method() === 'POST' && /\/api\/wcag-documents\/validate/.test(r.url()));
  await page.getByTestId('file-input').setInputFiles(resolve(SAMPLES_DIR, WORD_FILE_BAD));
  const body = (await (await response).json()) as { standards: { key: string }[] };
  expect(body.standards.map((s) => s.key)).toEqual(['wcag/2.1', 'firmowy/2.0', 'style/1.0', 'hierarchia/1.0']);
  await expect(page.getByTestId('standards-line')).toContainText('Formatowanie z Galerii stylów');
  await expect(page.getByTestId('standards-line')).toContainText('Hierarchia treści');
});

test('Word: sprawdzanie z ustawieniami – inny tytuł to błąd, brak tekstu w stopce to ostrzeżenie', async ({ page }) => {
  await page.goto('/');
  await expect(page.locator('ul.standards input[type="checkbox"]').first()).toBeVisible();
  await page.getByTestId('settings-toggle').click();
  // Te same trzy pola co przy przygotowaniu dokumentu; bez wyboru zakresu.
  await expect(page.getByTestId('setting-options')).toHaveCount(0);
  await page.getByTestId('setting-title').fill('Regulamin promocji');
  await page.getByTestId('setting-footer-text').fill('Tekst, którego w stopce nie ma');

  const response = page.waitForResponse((r) => r.request().method() === 'POST' && /\/api\/wcag-documents\/validate/.test(r.url()));
  await page.getByTestId('file-input').setInputFiles(resolve(SAMPLES_DIR, WORD_FILE_BAD));
  const body = (await (await response).json()) as { findings: { code: string; severity: string; message: string }[] };

  const title = body.findings.filter((f) => f.code === 'TITLE_NOT_EXPECTED');
  expect(title).toHaveLength(1);
  expect(title[0].severity).toBe('Error');
  expect(title[0].message).toContain('Regulamin promocji');
  const footer = body.findings.filter((f) => f.code === 'FOOTER_TEXT_MISSING');
  expect(footer).toHaveLength(1);
  expect(footer[0].severity).toBe('Warning');
  await page.getByTestId('tab-standards').click();
  await page.locator('[data-standard-tab="firmowy/2.0"]').click();
  await expect(page.locator('[data-testid="panel-standards"]')).toContainText('Tytuł zgodny z podanym w ustawieniach');
});
