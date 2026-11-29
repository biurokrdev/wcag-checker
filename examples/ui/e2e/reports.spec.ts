import { expect, test } from '@playwright/test';
import {
  EXCEL_FILE_BAD,
  EXCEL_FILE_OK,
  SCORE_DISCLAIMER,
  WORD_FILE_BAD,
  WORD_FILE_OK,
  WORD_STANDARDS,
  collectFindings,
  expectActiveTab,
  expectedExcelCodes,
  expectedWordCodes,
  expectedWordIssues,
  findingButtons,
  hasHierarchyRef,
  manifest,
  problemsLabel,
  panel,
  profile,
  sorted,
  tab,
  uploadSample,
} from './helpers';

// Raport dla czterech plików przykładowych: zakładka „Podsumowanie” domyślnie (z blokiem wskaźnika automatycznego
// i zastrzeżeniem), „Zgłoszenia (N)” z kodami równymi manifestowi (*.expected.json) i odznakami krytyczności oraz
// „Hierarchia dokumentu” z drzewem i licznikiem problemów.

interface Case {
  file: string;
  title: string;
  wcagVersion?: '2.2' | '2.1';
  compliant: boolean;
}

const cases: Case[] = [
  { file: WORD_FILE_OK, title: 'Word zgodny', compliant: true },
  { file: WORD_FILE_BAD, title: 'Word niezgodny', compliant: false },
  { file: EXCEL_FILE_OK, title: 'Excel zgodny, WCAG 2.2', wcagVersion: '2.2', compliant: true },
  { file: EXCEL_FILE_BAD, title: 'Excel niezgodny, WCAG 2.2', wcagVersion: '2.2', compliant: false },
  { file: EXCEL_FILE_BAD, title: 'Excel niezgodny, WCAG 2.1', wcagVersion: '2.1', compliant: false },
];

for (const c of cases) {
  test(`${c.title} (${c.file}): Podsumowanie, Zgłoszenia, Hierarchia`, async ({ page }) => {
    const isWord = c.file.endsWith('.docx');
    const m = manifest(c.file);
    const api = await uploadSample(page, isWord ? { file: c.file, standards: WORD_STANDARDS } : { file: c.file, wcagVersion: c.wcagVersion });

    // 1. Podsumowanie – aktywne po wczytaniu.
    await expectActiveTab(page, 'summary');
    if (isWord) {
      // Kontrole standardów: zakładka „Standardy”, jeden standard naraz – tyle zakładek, ile standardów, plus kryteria WCAG.
      await expect(page.locator('[data-testid="panel-summary"] .standard-block')).toHaveCount(0);
      await page.getByTestId('tab-standards').click();
      await expectActiveTab(page, 'standards');
      const standardTabs = page.locator('[data-testid="standard-tabs"] [role="tab"]');
      const withChecks = new Set(api.summaryTable!.map((s) => s.standard));
      await expect(standardTabs).toHaveText(['Wszystkie', ...api.standards!.filter((s) => withChecks.has(s.key)).map((s) => (s.key === 'wcag/2.1' ? 'WCAG 2.1 – kontrole' : s.name)), 'WCAG 2.1 – kryteria']);
      const count = await standardTabs.count();
      // Pierwsza zakładka „Wszystkie” jest wybrana domyślnie i pokazuje wszystkie bloki naraz.
      await expect(standardTabs.first()).toHaveAttribute('aria-selected', 'true');
      await expect(page.locator('[data-testid="panel-standards"] .standard-block')).toHaveCount(count - 1);
      for (let i = 1; i < count; i++) {
        await standardTabs.nth(i).click();
        await expect(standardTabs.nth(i)).toHaveAttribute('aria-selected', 'true');
        await expect(page.locator('[data-testid="panel-standards"] .standard-block')).toHaveCount(1);
      }
      await page.getByTestId('tab-summary').click();
    } else {
      // Excel: zakładka „Standardy” z macierzą kryteriów (i uwagami o skoroszycie, gdy są).
      await expect(page.locator('[data-testid="panel-summary"] .standard-block')).toHaveCount(0);
      await page.getByTestId('tab-standards').click();
      await expectActiveTab(page, 'standards');
      await expect(page.getByTestId('xlsx-summary')).toBeVisible();
      const standardTabs = page.locator('[data-testid="standard-tabs"] [role="tab"]');
      await expect(standardTabs.last()).toHaveText(`WCAG ${c.wcagVersion} – kryteria`);
      await standardTabs.last().click();
      await expect(page.locator('[data-testid="panel-standards"] .standard-block')).toHaveCount(1);
      await expect(page.locator('[data-testid="xlsx-summary"] .standard-bar')).toHaveText(`WCAG ${c.wcagVersion} – kryteria`);
      await expect(page.getByTestId('xlsx-counts')).toHaveCount(0);
      await expect(page.getByTestId('xlsx-disclaimer')).toHaveCount(0);
      await page.getByTestId('tab-summary').click();
    }

    // 1a. Wskaźnik automatyczny: pierwszy blok „Podsumowania”, liczba tekstem i paskiem (role="meter"), zastrzeżenie
    // bezpośrednio pod nią, liczniki krytyczności. Wartości jak w odpowiedzi API; nigdy „X%” ani „zgodność z WCAG”.
    const score = api.score;
    const block = page.getByTestId('score-block');
    await expect(block).toBeVisible();
    expect(await panel(page, 'summary').locator(':scope > *').first().evaluate((e) => e.tagName.toLowerCase())).toBe('app-score-block');
    await expect(page.getByTestId('score-label')).toHaveText(isWord ? 'Wskaźnik zgodności z wybranymi standardami (automatyczny)' : 'Wskaźnik automatyczny');
    expect(score.value, 'plik przykładowy ma kontrole automatyczne').toBeDefined();
    await expect(page.getByTestId('score-value')).toHaveText(`${score.value} na 100`);
    const meter = page.getByRole('meter', { name: score.label });
    await expect(meter).toHaveAttribute('aria-valuenow', String(score.value));
    await expect(meter).toHaveAttribute('aria-valuetext', `${score.value} na 100`);
    await expect(page.getByTestId('score-disclaimer')).toHaveText(SCORE_DISCLAIMER);
    // Pokrycie wskaźnika: zawsze widoczne zdanie pod wartością (bez rozwijania „Jak to policzono”), liczby z odpowiedzi API.
    const coverage = page.getByTestId('score-coverage');
    await expect(coverage).toBeVisible();
    const all = score.totals.counted + score.totals.excluded;
    await expect(coverage).toContainText(`Policzono ${score.totals.counted} z ${all} ${isWord ? 'kontroli' : 'kryteriów'}`);
    if (score.totals.excluded > 0) {
      await expect(coverage).toHaveText(
        isWord
          ? new RegExp(`; ${score.totals.excluded} wymagaj?ą? sprawdzenia przez człowieka\\.$`)
          : new RegExp(`; ${score.totals.excluded} wymagaj?ą? oceny ręcznej, nie dotycz(y|ą) tego pliku albo zależ(y|ą) od programu\\.$`),
      );
    }
    await expect(meter).toHaveAttribute('aria-describedby', (await coverage.getAttribute('id'))!);
    await expect(block).not.toContainText('%');
    const levels = ['critical', 'high', 'medium', 'low'] as const;
    for (const level of levels) {
      await expect(page.locator(`[data-testid="criticality-counts"] li[data-criticality="${level}"] .count`)).toHaveText(String(api.criticality[level]));
    }
    if (isWord) {
      await expect(page.locator('[data-testid="score-parts"] tbody tr')).toHaveCount(WORD_STANDARDS.length);
      expect(score.parts.map((p) => p.key)).toEqual([...WORD_STANDARDS]);
    } else {
      // Excel: jeden profil – bez tabeli standardów; tekst bloku nie sugeruje zgodności.
      await expect(page.getByTestId('score-parts')).toHaveCount(0);
      expect((await block.innerText()).replaceAll('nie potwierdza zgodności', '')).not.toMatch(/\bzgodn[yae]\b|\bspełnia\b|brak błędów/i);
    }
    if (c.compliant) {
      expect(score.value).toBe(100);
    } else {
      expect(score.value!).toBeLessThan(100);
      expect(score.totals.failed).toBeGreaterThan(0);
      // Przykład z docs/criticality.md: arkusz niezgodny, WCAG 2.2 → 10,5 z 33 → 32.
      if (!isWord && c.wcagVersion === '2.2') expect(score.value).toBe(32);
    }
    await page.getByTestId('score-how').locator('summary').click();
    await expect(page.getByTestId('score-breakdown')).toContainText(`Policzono ${isWord ? 'kontroli' : 'kryteriów'}: ${score.totals.counted}`);
    await expect(page.getByTestId('score-breakdown')).toContainText(`pominięto: ${score.totals.excluded}`);

    // 2. Zgłoszenia (N): N = liczba wystąpień, kody ze wszystkich stron listy = manifest.
    const n = api.findings.length;
    await expect(tab(page, 'findings')).toHaveText(new RegExp(`^\\s*Zgłoszenia \\(${n}\\)\\s*$`));
    const expected = isWord ? expectedWordCodes(m, WORD_STANDARDS) : expectedExcelCodes(m, c.wcagVersion!);
    const { codes, indices } = await collectFindings(page);
    await expectActiveTab(page, 'findings');
    expect(codes).toHaveLength(n);
    expect(indices).toEqual([...Array(n).keys()]);
    expect(sorted(new Set(codes))).toEqual(sorted(expected));
    expect(sorted(new Set(api.findings.map((f) => f.code)))).toEqual(sorted(expected));

    // 2a. Odznaka krytyczności przy każdej pozycji listy (tekstem, obok wagi) i w szczegółach; spójna z wagą.
    const visible = await findingButtons(page).count();
    await expect(page.locator('[data-testid="findings-list"] [data-testid="finding-criticality"]')).toHaveCount(visible);
    for (const f of api.findings) {
      expect(['Critical', 'High', 'Medium', 'Low']).toContain(f.criticality);
      if (f.severity === 'Error') expect(['Critical', 'High']).toContain(f.criticality);
      if (f.severity === 'Warning') expect(f.criticality).toBe('Medium');
      if (f.severity === 'Info' || f.severity === 'NeedsReview') expect(f.criticality).toBe('Low');
    }
    if (n > 0) {
      const first = api.findings[0];
      // Na liście skrót (C, H, M, L) z pełną nazwą w podpowiedzi; w szczegółach pełna nazwa.
      const badge = page.getByTestId('finding-0').getByTestId('finding-criticality');
      await expect(badge).toHaveText(`${first.criticality[0]} krytyczność: ${first.criticalityLabel}`);
      await expect(badge.locator('.crit')).toHaveAttribute('title', `Krytyczność: ${first.criticalityLabel}`);
      await page.getByTestId('finding-0').click();
      await expect(page.getByTestId('finding-detail-criticality')).toHaveText(`krytyczność: ${first.criticalityLabel}`);
    }
    if (!c.compliant) {
      // Plik niezgodny ma zgłoszenia krytyczne (np. obraz bez tekstu alternatywnego) i wysokie.
      expect(api.criticality.critical).toBeGreaterThan(0);
      expect(api.criticality.high).toBeGreaterThan(0);
    }

    if (c.compliant) {
      // Zgodny: 0 błędów i 0 ostrzeżeń; Word może mieć tylko informację MANUAL_CHECK_SUGGESTED.
      expect(api.findings.filter((f) => f.severity === 'Error' || f.severity === 'Warning')).toEqual([]);
      if (isWord) expect(sorted(new Set(codes))).toEqual(['MANUAL_CHECK_SUGGESTED']);
      else await expect(page.getByTestId('no-findings')).toHaveText('Brak uwag po walidacji');
    } else if (!isWord) {
      // Excel: liczby wag i wystąpień jak w manifeście.
      const p = profile(m, `WCAG ${c.wcagVersion}`);
      const count = (s: string) => api.findings.filter((f) => f.severity === s).length;
      expect({ errors: count('Error'), warnings: count('Warning'), needsReview: count('NeedsReview'), info: count('Info') }).toEqual({
        errors: p.errors,
        warnings: p.warnings,
        needsReview: p.needsReview,
        info: p.info,
      });
      expect(n).toBe(p.issues.reduce((a, i) => a + i.locations.length, 0));
    }

    // 3. Hierarchia dokumentu: drzewo i licznik.
    await tab(page, 'hierarchy').click();
    await expectActiveTab(page, 'hierarchy');
    await expect(page.getByTestId('hierarchy-panel')).toHaveAttribute('data-status', 'ok');
    const tree = page.locator('[data-testid="panel-hierarchy"] [role="tree"]');
    await expect(tree).toBeVisible();

    let problems: number;
    if (isWord) {
      await expect(page.getByTestId('content-tree')).toBeVisible();
      await expect(tree).toHaveAttribute('aria-label', 'Hierarchia treści dokumentu');
      expect(await tree.getByRole('treeitem').count()).toBeGreaterThan(5);
      await expect(tree.locator('[role="treeitem"][data-kind="Heading"]').first()).toBeVisible();
      // Licznik liczy zgłoszenia HIER-* oraz STY-FAKE-HEADING – walidator scala z nim HIER-FAKE (grupa deduplikacji
      // „fake-heading”), więc liczba problemów jest taka jak przy samym standardzie „Hierarchia treści”.
      const isHier = (code: string) => code.startsWith('HIER-') || code === 'STY-FAKE-HEADING';
      problems = api.findings.filter((f) => isHier(f.code)).length;
      const hierOnly = expectedWordIssues(m, ['hierarchia/1.0']).filter((i) => i.code.startsWith('HIER-'));
      expect(problems).toBe(hierOnly.reduce((a, i) => a + i.locations.length, 0));
    } else {
      await expect(page.getByTestId('workbook-tree')).toBeVisible();
      await expect(tree).toHaveAttribute('aria-label', 'Struktura skoroszytu');
      await page.getByTestId('tree-expand-all').click();
      const structure = api.structure as { sheets: { name: string; key: string }[] };
      const sheets = tree.locator('[role="treeitem"][data-kind="sheet"], [role="treeitem"][data-kind="chart-sheet"]');
      await expect(sheets).toHaveCount(structure.sheets.length);
      for (const [i, s] of structure.sheets.entries()) await expect(sheets.nth(i).locator('.text')).toHaveText(s.name);
      await expect(tree.locator('[role="treeitem"][data-kind="workbook"]')).toContainText(c.file);
      const keys = new Set(await tree.locator('[role="treeitem"]').evaluateAll((els) => els.map((e) => e.getAttribute('data-key'))));
      problems = api.findings.filter((f) => hasHierarchyRef(f, 'xlsx') && keys.has(f.location?.kind === 'Workbook' ? '-001|Workbook|0000000|00000||' : (f.location?.key ?? ''))).length;
      if (!c.compliant) expect(problems).toBeGreaterThan(0);
    }
    // Licznik na zakładce jest tylko wtedy, gdy są problemy – „0 problemów” się nie pokazuje.
    if (problems > 0) await expect(page.getByTestId('hierarchy-count')).toHaveText(` (${problemsLabel(problems)})`);
    else await expect(page.getByTestId('hierarchy-count')).toHaveCount(0);
    await expect(tab(page, 'hierarchy')).toHaveText(
      problems > 0 ? new RegExp(`Hierarchia dokumentu \\(${problemsLabel(problems)}\\)`) : /^\s*Hierarchia dokumentu\s*$/,
    );
  });
}
