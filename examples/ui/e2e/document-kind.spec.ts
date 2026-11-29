import { expect, test } from '@playwright/test';
import { WORD_FILE_OK, WORD_STANDARDS, collectFindings, expectedWordCodes, manifest, openFinding, sorted, tab, uploadSample } from './helpers';

// Rodzaj dokumentu (sekcja „Rodzaj dokumentu” formularza Word): szablon – jak dotąd, dokument finalny – pozostałości
// szablonu są błędami. Oczekiwania dla plików z samples/ opisuje samples/README.md („Rodzaj dokumentu”).

const TEMPLATE_FILE = 'szablon_pisma_2.0.docx';
const LEFTOVER_CODES = ['FIN-SAMPLE-MARK', 'FIN-VARIABLE', 'FIN-VARIANT-MARKER'];

test('Word zgodny jako dokument finalny: ten sam wynik co dla szablonu, rodzaj w nagłówku raportu', async ({ page }) => {
  const api = await uploadSample(page, { file: WORD_FILE_OK, standards: WORD_STANDARDS, documentKind: 'final' });

  // API powtarza w odpowiedzi rodzaj podany w żądaniu (pole documentKind=final).
  expect(api.documentKind).toBe('final');
  await expect(page.getByTestId('document-kind-line')).toHaveText('dokument finalny');
  await expect(page.getByTestId('result')).toHaveAttribute('data-status', 'Valid');

  // Pismo zgodne jest gotowym pismem z danymi: jako dokument finalny daje te same zgłoszenia co manifest szablonu.
  const expected = expectedWordCodes(manifest(WORD_FILE_OK), WORD_STANDARDS);
  expect(sorted(new Set(api.findings.map((f) => f.code)))).toEqual(sorted(expected));
  expect(api.findings.filter((f) => f.severity === 'Error' || f.severity === 'Warning')).toEqual([]);
  const { codes } = await collectFindings(page);
  expect(sorted(new Set(codes))).toEqual(['MANUAL_CHECK_SUGGESTED']);
  // Standard 2.0 sam sprawdza pozostałości szablonu – zestaw „dokument finalny” nie jest dołączany.
  expect(api.standards!.map((s) => s.key)).toEqual([...WORD_STANDARDS]);

  // Standardy → standard pism 2.0: sekcja „Dokument finalny” zamiast „Warianty i oznaczenia”.
  await tab(page, 'standards').click();
  await page.locator('[data-standard-tab="firmowy/2.0"]').click();
  const summary = page.getByTestId('panel-standards');
  await expect(summary.locator('summary.section-bar', { hasText: 'Dokument finalny' })).toHaveCount(1);
  await expect(summary.locator('summary.section-bar', { hasText: 'Warianty i oznaczenia' })).toHaveCount(0);

  // Wybór zostaje po „Zakończ” i po zmianie typu pliku na Excel i z powrotem.
  await page.getByTestId('next-button').click();
  await expect(page.getByTestId('document-kind-final')).toBeChecked();
  await page.getByTestId('file-type-tile-xlsx').locator('label').click();
  await expect(page.getByTestId('document-kinds')).toHaveCount(0);
  await page.getByTestId('file-type-tile-docx').locator('label').click();
  await expect(page.getByTestId('document-kind-final')).toBeChecked();
  await expect(page.getByTestId('document-kind-template')).not.toBeChecked();
});

test('Szablon pisma 2.0: jako szablon poprawny, jako dokument finalny – błędy pozostałości szablonu', async ({ page }) => {
  const standards = ['wcag/2.1', 'firmowy/2.0'];

  // Szablon (domyślnie): żądanie bez pola documentKind – API powtarza rodzaj tylko wtedy, gdy żądanie go podało,
  // więc brak pola w odpowiedzi oznacza żądanie takie jak przed wprowadzeniem rodzaju dokumentu. Wynik poprawny.
  const template = await uploadSample(page, { file: TEMPLATE_FILE, standards });
  expect(template.documentKind ?? null).toBeNull();
  await expect(page.getByTestId('document-kind-line')).toHaveText('szablon');
  await expect(page.getByTestId('result')).toHaveAttribute('data-status', 'Valid');
  expect(template.findings.filter((f) => f.severity === 'Error')).toEqual([]);

  // Dokument finalny: te same pliki i standardy, dochodzą tylko błędy FIN-….
  const final = await uploadSample(page, { file: TEMPLATE_FILE, standards, documentKind: 'final' });
  expect(final.documentKind).toBe('final');
  await expect(page.getByTestId('document-kind-line')).toHaveText('dokument finalny');
  await expect(page.getByTestId('result')).toHaveAttribute('data-status', 'Invalid');
  const errors = final.findings.filter((f) => f.severity === 'Error');
  expect(sorted(new Set(errors.map((f) => f.code)))).toEqual(LEFTOVER_CODES);
  expect(sorted(new Set(final.findings.filter((f) => !f.code.startsWith('FIN-')).map((f) => f.code)))).toEqual(sorted(new Set(template.findings.map((f) => f.code))));
  // Każda pozostałość ma miejsce w dokumencie (akapit z zakresem znaków albo akapit nagłówka strony).
  expect(errors.every((f) => f.location?.kind === 'Paragraph' && !!f.location.key)).toBe(true);

  const { codes } = await collectFindings(page);
  expect(sorted(new Set(codes.filter((c) => c.startsWith('FIN-'))))).toEqual(LEFTOVER_CODES);

  // Szczegóły zgłoszenia: tytuł, status WYMAGANE, instrukcja naprawy i podgląd miejsca.
  const variable = final.findings.find((f) => f.code === 'FIN-VARIABLE')!;
  await openFinding(page, variable.index);
  const detail = page.getByTestId('finding-detail');
  await expect(detail).toContainText('Niewypełniony zapis zmienny w dokumencie finalnym');
  await expect(detail.getByTestId('finding-status')).toHaveText('WYMAGANE');
  await expect(detail).toContainText('Zastąp go właściwą wartością');

  // Standardy → standard pism 2.0: wiersze sekcji „Dokument finalny” ze statusem błędu.
  await tab(page, 'standards').click();
  await page.locator('[data-standard-tab="firmowy/2.0"]').click();
  const section = page.getByTestId('panel-standards').locator('details', { has: page.locator('summary.section-bar', { hasText: 'Dokument finalny' }) });
  await expect(section).toHaveCount(1);
  await expect(section).toContainText('Bez niewypełnionych zapisów zmiennych');
  await expect(section).toContainText('Bez napisu WZÓR');
});

test('Dokument finalny bez standardu 2.0: dołączany zestaw „Dokument finalny: pozostałości szablonu”', async ({ page }) => {
  // Sam WCAG: „Hierarchia treści” dochodzi sama, a zestaw dokumentu finalnego – na końcu.
  const api = await uploadSample(page, { file: TEMPLATE_FILE, standards: ['wcag/2.1'], documentKind: 'final' });

  expect(api.standards!.map((s) => s.key)).toEqual(['wcag/2.1', 'hierarchia/1.0', 'dokument-finalny/1.0']);
  await expect(page.getByTestId('standards-line')).toContainText('Dokument finalny: pozostałości szablonu');
  expect(sorted(new Set(api.findings.filter((f) => f.code.startsWith('FIN-')).map((f) => f.code)))).toEqual(LEFTOVER_CODES);
  // Zestaw ma własną zakładkę na liście standardów w zakładce „Standardy”.
  await page.getByTestId('tab-standards').click();
  await page.locator('[data-standard-tab="dokument-finalny/1.0"]').click();
  await expect(page.locator('[data-testid="panel-standards"] .standard-block[data-standard="dokument-finalny/1.0"]')).toBeVisible();
  await expect(page.locator('[data-testid="panel-standards"] .standard-block')).toHaveCount(1);
});

test('Sekcja „Rodzaj dokumentu”: klawiatura, widoczny fokus, nazwa i opis, axe bez naruszeń (z kontrastem)', async ({ page }) => {
  await page.goto('/');
  const group = page.getByTestId('document-kinds');
  const template = page.getByTestId('document-kind-template');
  const final = page.getByTestId('document-kind-final');
  await expect(group).toBeVisible();

  // Nazwa grupy z legendy, opis z podpowiedzi; pola nazwane etykietami.
  await expect(page.getByRole('group', { name: 'Rodzaj dokumentu' })).toBeVisible();
  await expect(group).toHaveAttribute('aria-describedby', 'document-kind-hint');
  await expect(page.getByTestId('document-kind-hint')).toContainText('W dokumencie finalnym pozostawione znaczniki wariantów');
  await expect(page.getByRole('radio', { name: 'Szablon (może zawierać warianty i zmienne)' })).toBeChecked();
  await expect(page.getByRole('radio', { name: 'Dokument finalny (z danymi)' })).not.toBeChecked();

  // Klawiatura: fokus na zaznaczonym polu, strzałki zmieniają wybór (natywna grupa pól wyboru).
  await template.focus();
  await page.keyboard.press('ArrowDown');
  await expect(final).toBeChecked();
  await expect(final).toBeFocused();
  // Widoczny fokus: obwódka 2 px (styl :focus-visible sekcji).
  const outline = await final.evaluate((e) => {
    const s = getComputedStyle(e);
    return { style: s.outlineStyle, width: s.outlineWidth };
  });
  expect(outline).toEqual({ style: 'solid', width: '2px' });
  await page.keyboard.press('ArrowUp');
  await expect(template).toBeChecked();
  // Tab wychodzi z grupy jednym krokiem – do sekcji pliku (pole pliku albo przycisk „Wybierz plik”).
  await page.keyboard.press('Tab');
  expect(['file-input', 'pick-button']).toContain(await page.evaluate(() => document.activeElement?.getAttribute('data-testid')));

  // axe-core na panelu sekcji, reguły WCAG 2.x A i AA razem z kontrastem kolorów.
  await page.addScriptTag({ path: require.resolve('axe-core/axe.min.js') });
  const violations = await page.evaluate(async () => {
    const panel = document.querySelector('[data-testid="document-kinds"]')!.parentElement!;
    const w = window as unknown as { axe: { run: (ctx: Element, opts: object) => Promise<{ violations: { id: string; nodes: { target: string[] }[] }[] }> } };
    const r = await w.axe.run(panel, { runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] }, resultTypes: ['violations'] });
    return r.violations.map((v) => `${v.id}: ${v.nodes.map((n) => n.target.join(' ')).join(' | ')}`);
  });
  expect(violations).toEqual([]);
});
