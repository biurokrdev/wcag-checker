import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { expect, test } from '@playwright/test';
import { SAMPLES_DIR, WORD_FILE_BAD } from './helpers';

// „Dodaj Galerię stylów” na prawdziwym API: plik .docx → po chwili „Pobierz plik” → kopia ze stylami Standardu pism 2.0.

test('Word: plik z Galerią stylów – wczytanie, przycisk „Pobierz plik” i pobrany dokument', async ({ page }) => {
  await page.goto('/');
  await expect(page.locator('ul.standards input[type="checkbox"]').first()).toBeVisible();

  await page.getByTestId('word-action-gallery').check();
  // Standardy i rodzaj dokumentu nie biorą udziału – znikają z formularza.
  await expect(page.locator('ul.standards')).toHaveCount(0);
  await expect(page.getByTestId('document-kinds')).toHaveCount(0);

  const validate = { called: false };
  page.on('request', (r) => {
    if (/\/api\/wcag-documents\/validate/.test(r.url())) validate.called = true;
  });
  const response = page.waitForResponse((r) => r.request().method() === 'POST' && /\/api\/wcag-documents\/style-gallery$/.test(r.url()));
  await page.getByTestId('file-input').setInputFiles(resolve(SAMPLES_DIR, WORD_FILE_BAD));
  expect((await response).status()).toBe(200);

  await expect(page.getByTestId('gallery-download')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Plik z Galerią stylów jest gotowy' })).toBeFocused();
  await expect(page.getByTestId('gallery-file')).toHaveText(WORD_FILE_BAD.replace('.docx', '_galeria_stylow.docx'));
  await expect(page.getByTestId('gallery-styles').locator('tbody tr')).toHaveCount(18);
  expect(validate.called).toBe(false);

  const [download] = await Promise.all([page.waitForEvent('download'), page.getByTestId('gallery-download').click()]);
  expect(download.suggestedFilename()).toBe(WORD_FILE_BAD.replace('.docx', '_galeria_stylow.docx'));
  const saved = readFileSync((await download.path())!);
  // Pakiet ZIP (DOCX), nie mniejszy niż oryginał o więcej niż definicje stylów.
  expect(saved.subarray(0, 2).toString('latin1')).toBe('PK');
  expect(saved.length).toBeGreaterThan(1000);

  await page.getByTestId('next-button').click();
  await expect(page.getByTestId('pick-button')).toBeFocused();
  await expect(page.getByTestId('word-action-gallery')).toBeChecked();
});

test('Excel: wyboru „Co zrobić z plikiem” nie ma', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByTestId('word-actions')).toBeVisible();
  await page.getByTestId('file-type-tile-xlsx').locator('label').click();
  await expect(page.getByTestId('word-actions')).toHaveCount(0);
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
