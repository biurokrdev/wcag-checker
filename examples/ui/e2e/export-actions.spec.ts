import { expect, test } from '@playwright/test';
import { EXCEL_FILE_BAD, WORD_FILE_BAD, uploadSample } from './helpers';

// Przyciski w nagłówku raportu: Excel – tylko raport DOCX i „Zakończ” (bez PDF i bez zapowiedzi komentarzy);
// Word – dodatkowo „Pobierz z komentarzami”.

test('Excel: w nagłówku tylko „Pobierz raport (docx)” i „Zakończ”', async ({ page }) => {
  await uploadSample(page, { file: EXCEL_FILE_BAD });
  await expect(page.getByTestId('export').locator('button')).toHaveText(['Pobierz raport (docx)', 'Zakończ']);
  await expect(page.getByTestId('export-pdf')).toHaveCount(0);
  await expect(page.getByTestId('export-comments')).toHaveCount(0);
  await expect(page.getByTestId('export-comments-soon')).toHaveCount(0);
});

test('Word: „Pobierz z komentarzami” dostępny', async ({ page }) => {
  await uploadSample(page, { file: WORD_FILE_BAD });
  const button = page.getByTestId('export-comments');
  await expect(button).toHaveText('Pobierz z komentarzami');
  await expect(button).toBeEnabled();
  await expect(page.getByTestId('export-comments-soon')).toHaveCount(0);
});
