using System.Globalization;
using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Reports;
using D2.Wcag.Xlsx;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using static D2.Wcag.Api.Reports.ReportSections;

namespace D2.Wcag.Api.Workbooks;

// Raport z automatycznej analizy skoroszytu jako DOCX, w układzie wspólnym z raportem Word (docs/raport-uklad.md):
// strona 1 – zdanie podsumowania z biblioteki, zastrzeżenie, wskaźnik, dane pliku, liczby i „co poprawić najpierw”;
// dalej karty zgłoszeń według krytyczności, checklista oceny ręcznej, wynik według kryteriów, zgłoszenia według
// arkusza i załączniki (pełna macierz kryteriów, metoda, legenda z indeksem kodów reguł). Raport nigdy nie stwierdza
// zgodności: zastrzeżenie stoi w treści (strona 1 i załącznik B) oraz w stopce każdej strony.
public static class WorkbookReportDocxWriter
{
    internal const string ScopeNote =
        "Raport z automatycznej analizy pliku; nie zastępuje audytu dostępności ani testów z technologiami wspomagającymi. "
        + "Interpretacja kryteriów dla dokumentów nie-webowych wg noty informacyjnej W3C WCAG2ICT.";

    internal const string SoftwareNote = "Zależy od programu użytego do otwarcia pliku; nie oceniano.";

    internal const string ChecklistNote =
        "Odhaczenie pozycji oznacza, że osoba sprawdzająca ją przejrzała. Nie zmienia statusów kryteriów ani podsumowania.";

    internal const string ChecklistCaption = "Checklista oceny ręcznej";

    // „Raport z automatycznej analizy”, nie „raport audytu”: narzędzie nie przeprowadza audytu dostępności (ScopeNote).
    // Dopisek z nazwą instytucji jest wymaganiem standardu pism firmowych 2.0 wobec tytułu dokumentu.
    public static string Title(WorkbookValidationResponse response, string? institution = null) =>
        $"Raport z automatycznej analizy dostępności: {response.File.FileName}. {ReportDocxWriter.Institution(institution)}";

    public static byte[] Write(StoredWorkbookReport report, IReadOnlySet<string> checkedManual, string? institution = null)
    {
        var r = report.Response;
        var disclaimer = Sentence(r.Disclaimer);
        using var stream = new MemoryStream();
        using (var package = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var layout = new ReportLayout(package);
            var cards = Ordered(BuildCards(r));

            layout.Heading(1, $"Raport z automatycznej analizy dostępności skoroszytu „{r.File.FileName}”");
            layout.Heading(2, "W skrócie");
            layout.Lead(r.Summary);
            layout.Lead(disclaimer);
            if (cards.Count > 0)
            {
                var critical = cards.Count(c => c.Criticality == IssueCriticality.Critical);
                var high = cards.Count(c => c.Criticality == IssueCriticality.High);
                layout.Text($"Zgłoszenia opisują {Count(cards.Count, "problem", "problemy", "problemów")} w {Count(r.Findings.Count, "miejscu", "miejscach", "miejscach")}."
                    + (critical + high > 0 ? $" Najpierw popraw problemy krytyczne ({N(critical)}) i wysokie ({N(high)})." : ""));
            }

            var w = r.Workbook;
            if (w.IsEmpty)
            {
                layout.Text("Skoroszyt jest pusty – nie ma treści do oceny.");
            }

            if (w.HasMacros)
            {
                layout.Text("Skoroszyt zawiera makra. Makra nie są uruchamiane ani oceniane przez audyt.");
            }

            ScoreBlock(layout, r.Score, excel: true);
            layout.Table(
                "Sprawdzany plik",
                "Dane sprawdzanego skoroszytu: nazwa pliku, profil kryteriów, data analizy i stan checklisty oceny ręcznej.",
                ["Pozycja", "Wartość"],
                [
                    ["Plik", $"{r.File.FileName} ({r.File.FormatName})"],
                    ["Profil", r.Profile.ProfileName],
                    ["Data analizy", Date(report.CreatedAt)],
                    ["Sprawdzenie ręczne", $"odhaczono {N(checkedManual.Count)} z {Count(r.ManualChecks.Count, "pozycji", "pozycji", "pozycji")} checklisty"],
                ], [3, 9]);
            CriticalityTable(layout, cards, "skoroszycie");
            Priorities(layout, cards);

            Cards(layout, cards,
                "Jedna karta opisuje jeden problem i wszystkie miejsca, w których występuje. Numery (Nr) są takie same jak na ekranie aplikacji. "
                + "Błąd pochodzi z kontroli automatycznej; ostrzeżenie i pozycja „do weryfikacji” to możliwy problem, który wymaga potwierdzenia przez człowieka.",
                "Kontrole automatyczne i heurystyczne nie zgłosiły żadnych pozycji. Kryteria oznaczone „Do oceny ręcznej” nadal wymagają sprawdzenia przez człowieka.");
            Checklist(layout, r, checkedManual);
            Criteria(layout, r);
            SheetIndex(layout, r);
            AppendixMatrix(layout, r);
            AppendixMethod(layout, r, disclaimer);
            layout.Heading(2, "Załącznik C. Legenda i słowniczek");
            Legend(layout, excel: true);
            TechnicalIndex(layout, r);

            layout.Finish(package, Title(r, institution), ReportDocxWriter.Institution(institution), report.CreatedAt.UtcDateTime, footerNote: disclaimer);
        }

        return stream.ToArray();
    }

    // ---- karty

    // Zgłoszenia tej samej reguły o tej samej wadze, krytyczności, kryteriach i instrukcji naprawy tworzą jedną kartę;
    // każde zachowuje numer, miejsce, komunikat i dowód.
    private static List<ReportCard> BuildCards(WorkbookValidationResponse r) => r.Findings
        .GroupBy(f => (f.Code, f.Title, f.Severity, f.Criticality, f.FixInstruction, f.CheckType, f.Confidence, Requirement: Requirement(f)))
        .Select(group =>
        {
            var findings = group.ToList();
            var first = findings[0];
            var sameMessage = findings.All(f => f.Message == first.Message);
            var single = findings.Count == 1;
            var what = new List<string>();
            if (sameMessage)
            {
                what.Add(first.Message);
            }

            if (single)
            {
                what.AddRange(Details(first));
            }

            return new ReportCard(
                first.Criticality,
                first.SeverityLabel.ToLower(CultureInfo.GetCultureInfo("pl-PL")),
                first.Severity switch { XlsxSeverity.Error => 3, XlsxSeverity.Warning => 2, XlsxSeverity.NeedsReview => 1, _ => 0 },
                first.Title,
                group.Key.Requirement,
                what,
                findings.Select(f => new ReportPlace(
                    f.Index + 1,
                    Where(f.Location),
                    single ? null : NullIfEmpty(string.Join(" ", (sameMessage ? [] : new[] { Sentence(f.Message) }).Concat(Details(f)))))).ToList(),
                first.FixInstruction)
            {
                Extra = ("Rodzaj kontroli", first.CheckTypeLabel + (first.Confidence is { } confidence ? $" (pewność {confidence.ToString("P0", CultureInfo.GetCultureInfo("pl-PL"))})" : "")),
            };
        }).ToList();

    private static string? NullIfEmpty(string text) => text.Length == 0 ? null : text;

    private static IEnumerable<string> Details(WorkbookFindingDto f)
    {
        if (f.Evidence.Count > 0)
        {
            yield return Sentence("Dowód: " + string.Join("; ", f.Evidence.Select(e => $"{e.Name}: {e.Value}")));
        }

        if (f.MoreCount > 0)
        {
            yield return $"+{N(f.MoreCount)} kolejnych wystąpień tej reguły na tym arkuszu.";
        }
    }

    private static string Requirement(WorkbookFindingDto f) => f.BestPractice || f.Wcag.Count == 0
        ? f.CategoryLabel ?? XlsxFinding.BestPracticeLabel
        : (f.Wcag.Count == 1 ? "kryterium WCAG " : "kryteria WCAG ") + string.Join("; ", f.Wcag.Select(Criterion));

    private static string Where(WorkbookLocationDto location) => location.Display + (location.Snippet is null ? "" : $" „{location.Snippet}”");

    // ---- checklista

    private static void Checklist(ReportLayout layout, WorkbookValidationResponse r, IReadOnlySet<string> checkedManual)
    {
        layout.Heading(2, ManualHeading);
        if (r.ManualChecks.Count == 0)
        {
            layout.Text("Brak pozycji do oceny ręcznej.");
            return;
        }

        layout.Text("Tych pytań narzędzie nie rozstrzyga. Sprawdź je w skoroszycie i odhacz w aplikacji – stan trafia do raportu.");
        layout.Text($"Odhaczono {N(checkedManual.Count)} z {N(r.ManualChecks.Count)}. {ChecklistNote}");
        layout.Table(
            ChecklistCaption,
            "Pytania do oceny przez człowieka: kryterium, pytanie, sposób sprawdzenia i informacja, czy pozycję odhaczono.",
            ["Nr", "Kryterium", "Pytanie", "Jak sprawdzić", "Odhaczono"],
            r.ManualChecks.Select((c, i) => new[]
            {
                N(i + 1),
                c.Wcag.Count == 0 ? XlsxFinding.BestPracticeLabel : string.Join("\n", c.Wcag.Select(Criterion)),
                c.Question + (c.Location is null ? "" : $"\nMiejsce: {c.Location.Display}"),
                c.Hint ?? "",
                checkedManual.Contains(c.Id) ? "tak" : "nie",
            }).ToList(), [1, 5, 8, 7, 3]);
    }

    // ---- wynik według kryteriów

    private static void Criteria(ReportLayout layout, WorkbookValidationResponse r)
    {
        layout.Heading(2, $"Wynik według kryteriów WCAG {r.Profile.WcagVersion}");
        var own = r.Criteria.Where(c => !c.SoftwareDependent).ToList();
        layout.Text(string.Join("; ", own.GroupBy(c => c.Status).OrderBy(g => g.Key).Select(g => $"{g.First().StatusLabel}: {N(g.Count())}"))
            + $". Kryteria zależne od programu użytego do otwarcia pliku: {N(r.Criteria.Count - own.Count)}.");

        var flagged = r.Criteria.Where(c => c.Status == XlsxCriterionStatus.Failed || FindingNumbers(r, c.Sc).Count > 0).ToList();
        if (flagged.Count == 0)
        {
            layout.Text("Żadne kryterium nie ma zgłoszeń z kontroli automatycznych. Pełną macierz z uzasadnieniami zawiera załącznik A.");
            return;
        }

        layout.Table(
            "Kryteria ze zgłoszeniami",
            "Kryteria WCAG, przy których kontrole coś zgłosiły: poziom, stan i numery zgłoszeń.",
            ["Kryterium", "Poziom", "Stan", "Zgłoszenia"],
            flagged.Select(c => new[] { $"{c.Sc} {c.Name}", c.Level, c.StatusLabel, NumbersText(FindingNumbers(r, c.Sc)) }).ToList(), [7, 2, 5, 6]);
        layout.Text("Pozostałe kryteria i uzasadnienie każdego stanu zawiera załącznik A.");
    }

    private static List<int> FindingNumbers(WorkbookValidationResponse r, string sc) =>
        r.Findings.Where(f => !f.BestPractice && f.Wcag.Any(w => w.Sc == sc)).Select(f => f.Index + 1).ToList();

    private static string NumbersText(List<int> numbers) => numbers.Count == 0 ? ReportLayout.Dash : "nr " + Numbers(numbers);

    // ---- zgłoszenia według arkusza

    private static void SheetIndex(ReportLayout layout, WorkbookValidationResponse r)
    {
        if (r.Findings.Count == 0)
        {
            return;
        }

        layout.Heading(2, "Zgłoszenia według miejsca");
        // Najpierw zgłoszenia dotyczące całego skoroszytu, potem arkusze w kolejności skoroszytu.
        var groups = r.Findings
            .GroupBy(f => f.Location.Sheet, StringComparer.Ordinal)
            .OrderBy(g => g.Key is null ? -1 : g.Min(f => f.Location.SheetIndex ?? int.MaxValue))
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => new[] { g.Key is null ? "Skoroszyt" : $"Arkusz „{g.Key}”", N(g.Count()), "nr " + Numbers(g.Select(f => f.Index + 1)) })
            .ToList();
        layout.Table(
            "Zgłoszenia według arkusza",
            "Arkusze skoroszytu z liczbą miejsc i numerami zgłoszeń; pierwszy wiersz to zgłoszenia dotyczące całego skoroszytu.",
            ["Miejsce", "Liczba miejsc", "Numery zgłoszeń"], groups, [5, 2, 8]);
    }

    // ---- załączniki

    private static void AppendixMatrix(ReportLayout layout, WorkbookValidationResponse r)
    {
        var version = r.Profile.WcagVersion;
        var own = r.Criteria.Where(c => !c.SoftwareDependent).ToList();
        var software = r.Criteria.Where(c => c.SoftwareDependent).ToList();

        layout.Heading(2, $"Załącznik A. Macierz kryteriów WCAG {version} (poziomy A i AA)");
        layout.Text(
            "„Brak wykrytych problemów” oznacza wyłącznie, że kontrole automatyczne nic nie zgłosiły – nie jest potwierdzeniem spełnienia kryterium; "
            + "pytanie o część, której narzędzie nie sprawdza, jest na checkliście oceny ręcznej. "
            + "„Nie dotyczy” oznacza, że w pliku nie występuje treść, której dotyczy kryterium – zgodnie z WCAG2ICT (Comments on Conformance) kryterium nie jest wtedy naruszane. "
            + "„Zależy od programu – nie oceniano” oznacza kryterium realizowane przez program użyty do otwarcia pliku (np. Excel); narzędzie go nie oceniało.");
        layout.Table(
            $"Stan kryteriów WCAG {version} po analizie automatycznej",
            $"Wszystkie kryteria WCAG {version} poziomu A i AA zależne od autora skoroszytu: poziom, status po analizie i uzasadnienie statusu.",
            ["Kryterium", "Poziom", "Status", "Uzasadnienie"],
            own.Select(c => new[]
            {
                $"{c.Sc} {c.Name}",
                c.Level,
                c.StatusLabel,
                c.Reason + (FindingNumbers(r, c.Sc) is { Count: > 0 } numbers ? $"\nZgłoszenia: nr {Numbers(numbers)}." : "")
                    + (c.ManualChecks > 0 ? $"\nPozycje checklisty: {N(c.ManualChecks)}." : ""),
            }).ToList(), [18, 7, 12, 43]);

        if (software.Count == 0)
        {
            return;
        }

        layout.Heading(3, "Kryteria zależne od oprogramowania");
        layout.Text("Te kryteria realizuje program użyty do otwarcia pliku, np. Excel, a nie autor skoroszytu – narzędzie ich nie oceniało. "
            + "Kryterium z częścią zależną od autora (np. 1.4.10) ma status „Do oceny ręcznej” i pozycję na checkliście.");
        layout.Table(
            "Kryteria zależne od programu użytego do otwarcia pliku",
            "Kryteria WCAG realizowane przez program otwierający plik: poziom, adnotacja i uzasadnienie.",
            ["Kryterium", "Poziom", "Adnotacja", "Uzasadnienie"],
            software.Select(c => new[]
            {
                $"{c.Sc} {c.Name}",
                c.Level,
                c.Status == XlsxCriterionStatus.SoftwareDependent ? c.StatusLabel : $"{c.StatusLabel}\n{SoftwareNote}",
                c.Reason + (c.ManualChecks > 0 ? $"\nPozycje checklisty: {N(c.ManualChecks)}." : ""),
            }).ToList(), [18, 7, 12, 43]);
    }

    private static void AppendixMethod(ReportLayout layout, WorkbookValidationResponse r, string disclaimer)
    {
        layout.Heading(2, "Załącznik B. Metoda i ograniczenia");
        layout.Lead(disclaimer);
        layout.Text(ScopeNote);
        layout.Text("Narzędzie czyta plik skoroszytu; nie otwiera go w Excelu, nie uruchamia makr i nie sprawdza działania z czytnikiem ekranu.");
        var w = r.Workbook;
        layout.Labeled("Sprawdzany skoroszyt", $"tytuł „{w.Title ?? "brak"}”, język {w.Language ?? "brak"}; arkusze: {N(w.Sheets)} (w tym ukryte: {N(w.HiddenSheets)}), "
            + $"komórki: {w.Cells.ToString(CultureInfo.InvariantCulture)}, tabele: {N(w.Tables)}, obrazy: {N(w.Images)}, wykresy: {N(w.Charts)}.");
        layout.Text(PdfNote);

        var c = r.Criticality;
        layout.Heading(3, "Jak policzono wskaźnik");
        layout.Text($"Zgłoszenia według krytyczności: krytyczny: {c.Critical}, wysoki: {c.High}, średni: {c.Medium}, niski: {c.Low}.");
        if (r.Score is not { } score)
        {
            layout.Text("Dla tego wyniku wskaźnika automatycznego nie policzono.");
            return;
        }

        var t = score.Totals;
        layout.Table(
            "Kryteria policzone we wskaźniku automatycznym",
            "Rozbicie wskaźnika automatycznego: liczba kryteriów policzonych z podziałem na wyniki, liczba pominiętych i suma wag.",
            ["Pozycja", "Liczba"],
            [
                ["Kryteria policzone (ocenione automatycznie)", N(t.Counted)],
                ["w tym: brak wykrytych problemów (wynik 1)", N(t.Passed)],
                ["w tym: ostrzeżenie heurystyki o wysokiej pewności (wynik 0,5)", N(t.Warned)],
                ["w tym: niespełnione (wynik 0)", N(t.Failed)],
                ["Kryteria pominięte (ocena ręczna, nie dotyczy albo zależy od programu)", N(t.Excluded)],
                ["Suma wag (poziom A – 4, poziom AA – 3)", $"{t.WeightEarned.ToString("0.#", CultureInfo.GetCultureInfo("pl-PL"))} z {N(t.WeightTotal)}"],
            ], [9, 3]);
        layout.Text(new Part("Jak to policzono. ", true), new Part(score.Formula));
    }

    // Kody reguł tylko tutaj – w tekście głównym zgłoszenia mają nazwy.
    private static void TechnicalIndex(ReportLayout layout, WorkbookValidationResponse r)
    {
        if (r.Findings.Count == 0)
        {
            return;
        }

        layout.Heading(3, "Indeks techniczny");
        layout.Text("Kody reguł do rozmowy z osobami utrzymującymi narzędzie.");
        layout.Table(
            "Kody reguł zgłoszeń",
            "Numery zgłoszeń z nazwą zgłoszenia i kodem reguły.",
            ["Numery zgłoszeń", "Zgłoszenie i kod reguły"],
            r.Findings.GroupBy(f => (f.Code, f.Title))
                .Select(g => new[] { "nr " + Numbers(g.Select(f => f.Index + 1)), $"{g.Key.Title} – kod {g.Key.Code}" })
                .ToList(), [3, 9]);
    }

    private static string Criterion(WorkbookWcagRefDto reference) =>
        $"{reference.Sc}{(reference.Name is null ? "" : " " + reference.Name)} ({reference.Level})";
}
