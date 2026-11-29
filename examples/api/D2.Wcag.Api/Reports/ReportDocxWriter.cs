using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Rendering;
using D2.Wcag.Standards;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using static D2.Wcag.Api.Reports.ReportSections;

namespace D2.Wcag.Api.Reports;

/// <param name="Institution">Nazwa instytucji w tytule i autorze pakietu (wymaganie standardu pism 2.0); null = domyślna.</param>
public sealed record ReportExportOptions(IReadOnlySet<int> Verified, bool IncludePreviews, string? Reviewer, int MaxPreviews = 1000, string? Institution = null);

// Raport z automatycznej analizy dokumentu Word jako DOCX. Układ wspólny z raportem Excel (docs/raport-uklad.md):
// strona 1 – wynik, wskaźnik z zastrzeżeniem, dane pliku, liczby i lista „co poprawić najpierw”; dalej karty zgłoszeń
// według krytyczności (jedna karta = jeden problem ze wszystkimi miejscami), pozycje do sprawdzenia przez człowieka,
// wynik według wymagań, zgłoszenia według miejsca i załączniki. Raport nie stwierdza zgodności ani poprawności,
// nie podaje kodów reguł i sam przechodzi walidator biblioteki (ReportLayout).
public static class ReportDocxWriter
{
    /// <summary>Tytuł pakietu i stopki: „Raport z automatycznej analizy: {plik}. {instytucja}” (dopisek wymagany przez standard 2.0).</summary>
    public static string Title(string fileName, string? institution = null) =>
        $"Raport z automatycznej analizy: {fileName}. {Institution(institution)}";

    internal static string Institution(string? institution) =>
        string.IsNullOrWhiteSpace(institution) ? CorporateStandard20.DefaultInstitution : institution.Trim();

    public static byte[] Write(StoredReport report, ReportExportOptions options)
    {
        var r = report.Response;
        using var stream = new MemoryStream();
        using (var package = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var layout = new ReportLayout(package);
            using var previews = new Previews(report, options);
            var cards = Ordered(BuildCards(r, options, previews));
            var manual = ManualRows(r);
            // Zgłoszenie, którego wszystkie miejsca człowiek oznaczył w aplikacji jako zweryfikowane, nie liczy się już
            // jako problem: nie ma go w zdaniu wyniku, tabeli krytyczności ani w priorytetach (karty zostają w raporcie
            // z zaznaczeniem „sprawdzono ręcznie”).
            var open = cards.Where(c => !c.Places.All(p => p.Checked)).ToList();
            var verifiedPlaces = cards.Sum(c => c.Places.Count(p => p.Checked));

            layout.Heading(1, $"Raport z automatycznej analizy dokumentu „{report.FileName}”");
            layout.Heading(2, "W skrócie");
            foreach (var (sentence, lead) in Verdict(open, manual.Count))
            {
                if (lead)
                {
                    layout.Lead(sentence);
                }
                else
                {
                    layout.Text(sentence);
                }
            }

            if (r.Score is null)
            {
                layout.Text("Wynik kontroli automatycznych nie potwierdza zgodności ze standardami; część wymagań ocenia tylko człowiek.");
            }

            ScoreBlock(layout, r.Score, excel: false);
            if (verifiedPlaces > 0)
            {
                layout.Text(
                    $"Wskaźnik, zdanie wyniku i tabela krytyczności nie obejmują miejsc oznaczonych w aplikacji jako sprawdzone ręcznie ({N(verifiedPlaces)}"
                    + $"{(cards.Count > open.Count ? $"; w całości sprawdzone zgłoszenia: {N(cards.Count - open.Count)}" : "")}).");
            }

            FileTable(layout, report, options);
            CriticalityTable(layout, open, "dokumencie");
            Priorities(layout, open);

            Cards(layout, cards,
                "Jedna karta opisuje jeden problem i wszystkie miejsca, w których występuje. Numery (Nr) są takie same jak na ekranie aplikacji. "
                + "Karty są ułożone od najważniejszych.",
                $"Kontrole automatyczne nie zgłosiły żadnych pozycji. Pozycje z rozdziału „{ManualHeading}” nadal wymagają sprawdzenia.");
            Manual(layout, r, manual, options);
            Requirements(layout, r);
            PlaceIndex(layout, cards);
            AppendixPassed(layout, r);
            AppendixMethod(layout, r, previews.Used > 0, previews.Skipped, options.MaxPreviews);
            layout.Heading(2, "Załącznik C. Legenda i słowniczek");
            Legend(layout, excel: false);

            layout.Finish(package, Title(report.FileName, options.Institution), Institution(options.Institution), report.CreatedAt.UtcDateTime);
        }

        return stream.ToArray();
    }

    // ---- strona 1

    /// <summary>
    /// Pierwsze zdanie raportu z liczb zgłoszeń (kart) według wagi i liczby miejsc. Informacja nie jest problemem:
    /// „problemy” to tylko błędy i ostrzeżenia, a liczba zgłoszeń i miejsc „razem” jest taka jak w wierszu „Razem”
    /// tabeli „Zgłoszenia według krytyczności”.
    /// </summary>
    public static string VerdictLead(int errors, int warnings, int infos, int places)
    {
        var inPlaces = $"w {Count(places, "miejscu", "miejscach", "miejscach")}";
        var total = $"razem {Count(errors + warnings + infos, "zgłoszenie", "zgłoszenia", "zgłoszeń")} {inPlaces}";
        var infoCount = Count(infos, "informację", "informacje", "informacji");
        if (errors > 0)
        {
            var problems = Count(errors + warnings, "problem", "problemy", "problemów");
            return infos == 0
                ? $"Kontrole automatyczne wykryły {problems} {inPlaces} (błędy: {N(errors)}, ostrzeżenia: {N(warnings)}, informacje: 0)."
                : $"Kontrole automatyczne wykryły {problems} (błędy: {N(errors)}, ostrzeżenia: {N(warnings)}) i przekazały {infoCount} – {total}.";
        }

        if (warnings > 0)
        {
            var warningCount = Count(warnings, "ostrzeżenie", "ostrzeżenia", "ostrzeżeń");
            return infos == 0
                ? $"Kontrole automatyczne nie wykryły błędów; zgłosiły {warningCount} {inPlaces}."
                : $"Kontrole automatyczne nie wykryły błędów; zgłosiły {warningCount} i {infoCount} – {total}.";
        }

        return infos > 0
            ? $"Kontrole automatyczne nie wykryły błędów ani ostrzeżeń. Przekazały {infoCount}."
            : "Kontrole automatyczne nie zgłosiły żadnych pozycji.";
    }

    // Zdania wyniku z liczb; nigdy „poprawny”, „zgodny” ani „spełnia”. Pierwsze zdanie jest wyróżnione.
    private static IEnumerable<(string Sentence, bool Lead)> Verdict(IReadOnlyList<ReportCard> cards, int manual)
    {
        var places = cards.Sum(c => c.Places.Count);
        var errors = cards.Count(c => c.SeverityRank == 2);
        var warnings = cards.Count(c => c.SeverityRank == 1);
        var infos = cards.Count - errors - warnings;
        yield return (VerdictLead(errors, warnings, infos, places), true);

        var critical = cards.Count(c => c.Criticality == IssueCriticality.Critical);
        var high = cards.Count(c => c.Criticality == IssueCriticality.High);
        var next = new List<string>();
        if (critical + high > 0)
        {
            next.Add($"Najpierw popraw problemy krytyczne ({N(critical)}) i wysokie ({N(high)}).");
        }

        if (manual > 0)
        {
            next.Add($"Człowiek musi jeszcze sprawdzić {Count(manual, "pozycję", "pozycje", "pozycji")} – rozdział „{ManualHeading}”.");
        }

        if (next.Count > 0)
        {
            yield return (string.Join(" ", next), false);
        }
    }

    private static void FileTable(ReportLayout layout, StoredReport report, ReportExportOptions options)
    {
        var r = report.Response;
        // Brak pola w odpowiedzi = szablon. Ekran wysyła documentKind tylko dla dokumentu finalnego, a zawsze pokazuje
        // zaznaczoną opcję, więc raport nie rozróżnia szablonu wybranego od domyślnego.
        var kind = WcagDocumentKinds.Label(WcagDocumentKinds.TryParse(r.DocumentKind, out var declared) ? declared : WcagDocumentKind.Template);
        var verified = r.Findings.Count(f => options.Verified.Contains(f.Index));
        var manualState = $"sprawdzono ręcznie {N(verified)} z {Count(r.Findings.Count, "miejsca", "miejsc", "miejsc")}";
        layout.Table(
            "Sprawdzany plik",
            "Dane sprawdzanego dokumentu: nazwa pliku, rodzaj dokumentu, zastosowane standardy, data analizy i stan sprawdzenia ręcznego.",
            ["Pozycja", "Wartość"],
            [
                ["Plik", report.FileName],
                ["Rodzaj dokumentu", kind],
                ["Sprawdzono według", string.Join("; ", r.Standards.Select(s => s.Name + (s.Confirmed ? "" : " (wersja robocza)")))],
                ["Data analizy", Date(report.CreatedAt)],
                ["Sprawdzenie ręczne", string.IsNullOrWhiteSpace(options.Reviewer) ? manualState : $"{options.Reviewer.Trim()}; {manualState}"],
            ], [3, 9]);
    }

    // ---- karty

    // Wystąpienia tego samego zgłoszenia (kolejne pozycje listy z numerem wystąpienia 1…n) tworzą jedną kartę.
    private static List<ReportCard> BuildCards(ValidationResponse r, ReportExportOptions options, Previews previews)
    {
        var groups = new List<List<FindingDto>>();
        foreach (var finding in r.Findings)
        {
            var last = groups.Count > 0 ? groups[^1] : null;
            if (last is not null && finding.Occurrence > 1 && SameIssue(last[0], finding))
            {
                last.Add(finding);
            }
            else
            {
                groups.Add([finding]);
            }
        }

        return groups.Select(group =>
        {
            var first = group[0];
            var what = new List<string> { first.Message };
            what.AddRange((first.Details ?? []).Select(DetailText));
            return new ReportCard(
                first.Criticality,
                SeverityLabel(first.Severity),
                first.Severity switch { IssueSeverity.Error => 2, IssueSeverity.Warning => 1, _ => 0 },
                first.Label,
                Requirement(first),
                what,
                group.Select(f => new ReportPlace(f.Index + 1, Where(f.Location), Checked: options.Verified.Contains(f.Index)) { Group = PlaceGroup(f.Location) }).ToList(),
                first.Fix)
            {
                Figures = () => previews.For(group),
            };
        }).ToList();
    }

    private static bool SameIssue(FindingDto a, FindingDto b) =>
        a.Code == b.Code && a.Standard == b.Standard && a.Severity == b.Severity && a.Message == b.Message && a.OccurrenceCount == b.OccurrenceCount;

    private static string DetailText(FindingDetailDto detail)
    {
        var parts = new List<string>();
        if (detail.Actual is not null)
        {
            parts.Add($"jest „{detail.Actual}”");
        }

        if (detail.Expected is not null)
        {
            parts.Add($"powinno być „{detail.Expected}”");
        }

        return $"{detail.Label}: {string.Join(", ", parts)}{(detail.Source is null ? "" : $" (źródło: {detail.Source})")}.";
    }

    private static string Requirement(FindingDto finding)
    {
        var parts = new List<string> { finding.StandardName ?? finding.Standard ?? "bez wskazanego standardu" };
        if (finding.Criteria.Count > 0)
        {
            parts.Add((finding.Criteria.Count == 1 ? "kryterium WCAG " : "kryteria WCAG ") + string.Join(", ", finding.Criteria.Select(CriterionName)));
        }

        if (finding.StatusLabel is not null)
        {
            parts.Add($"status wymagania w standardzie: {finding.StatusLabel}");
        }

        return string.Join("; ", parts);
    }

    private static string CriterionName(string id) =>
        WcagStandard.Criteria.FirstOrDefault(c => c.Id == id) is { } criterion ? $"{criterion.Id} {criterion.Name} ({criterion.Level})" : id;

    private static string Where(LocationDto? location)
    {
        if (location is null)
        {
            return "cały dokument";
        }

        if (location.Kind == LocationKind.Document)
        {
            return string.IsNullOrWhiteSpace(location.Snippet) ? "cały dokument" : $"cały dokument {location.Snippet.Trim()}";
        }

        var element = ElementLabel(location);
        if (string.IsNullOrWhiteSpace(location.Snippet))
        {
            return $"{element} bez tekstu";
        }

        // Opis miejsca z biblioteki bywa już nazwany („tabela 2”, „obraz „Logo””) – wtedy bez powtórzenia rodzaju.
        var snippet = location.Snippet.Trim();
        return snippet.StartsWith(KindLabel(location.Kind), StringComparison.OrdinalIgnoreCase)
            ? snippet + StorySuffix(location.Story)
            : $"{element}: „{snippet}”";
    }

    private static string PlaceGroup(LocationDto? location) =>
        location is null || location.Kind == LocationKind.Document ? "cały dokument" : ElementLabel(location);

    private static string ElementLabel(LocationDto location) => KindLabel(location.Kind) + StorySuffix(location.Story);

    private static string StorySuffix(string story) => story switch
    {
        _ when story.StartsWith("header", StringComparison.Ordinal) => " w nagłówku strony",
        _ when story.StartsWith("footer", StringComparison.Ordinal) => " w stopce",
        "footnotes" => " w przypisie dolnym",
        "endnotes" => " w przypisie końcowym",
        _ => "",
    };

    // Wycinki podglądu: jeden na każde miejsce karty, które da się pokazać na schemacie strony (w kolejności miejsc),
    // najwyżej MaxPreviews w raporcie.
    private sealed class Previews(StoredReport report, ReportExportOptions options) : IDisposable
    {
        private SchematicDocxRenderer? _renderer;

        public int Used { get; private set; }

        /// <summary>Liczba miejsc, których wycinek pominięto przez limit <c>MaxPreviews</c>.</summary>
        public int Skipped { get; private set; }

        public IReadOnlyList<ReportFigure> For(IReadOnlyList<FindingDto> group)
        {
            var figures = new List<ReportFigure>();
            if (!options.IncludePreviews)
            {
                return figures;
            }

            foreach (var finding in group.Where(f => f.Location is { Kind: not LocationKind.Document }))
            {
                var location = finding.Location!;
                _renderer ??= new SchematicDocxRenderer(report.Document);
                var preview = IssuePreviewRenderer.Render(_renderer, location.ToLocation(), includePage: false);
                if (preview.Zoom is not { } zoom)
                {
                    continue;
                }

                if (Used >= options.MaxPreviews)
                {
                    Skipped++;
                    continue;
                }

                Used++;
                var element = ElementLabel(location);
                figures.Add(new ReportFigure(
                    zoom,
                    $"Schematyczny wycinek strony {N(preview.Page)} z {N(preview.PageCount)} sprawdzanego dokumentu z ramką wokół elementu: {element}.",
                    $"Miejsce nr {N(finding.Index + 1)} na schemacie strony {N(preview.Page)} z {N(preview.PageCount)}: {Where(location)}."));
            }

            return figures;
        }

        public void Dispose() => _renderer?.Dispose();
    }

    // ---- do sprawdzenia przez człowieka

    private static List<string[]> ManualRows(ValidationResponse r)
    {
        var rows = new List<string[]>();
        foreach (var section in r.SummaryTable)
        {
            rows.AddRange(section.Rows.Where(row => row.Status == CheckStatus.ManualReview)
                .Select(row => new[] { row.Name, row.Note ?? "", section.StandardName }));
        }

        if (r.Wcag is { } wcag)
        {
            // Kryterium, które standard WCAG ma już jako kontrolę ręczną o tej samej nazwie, nie jest powtarzane.
            var listed = rows.Select(row => row[0]).ToHashSet(StringComparer.Ordinal);
            var standard = r.Standards.FirstOrDefault(s => string.Equals(s.Key, WcagStandard.StandardKey, StringComparison.OrdinalIgnoreCase))?.Name ?? "WCAG 2.1";
            rows.AddRange(wcag.Criteria
                .Where(c => c.Status is CriterionStatus.NeedsReview or CriterionStatus.NotChecked && !listed.Contains($"{c.Id} {c.Name}"))
                .Select(c => new[] { $"Kryterium {c.Id} {c.Name} ({c.Level})", c.Note, standard }));
        }

        return rows;
    }

    private static void Manual(ReportLayout layout, ValidationResponse r, List<string[]> rows, ReportExportOptions options)
    {
        layout.Heading(2, ManualHeading);
        var verified = r.Findings.Count(f => options.Verified.Contains(f.Index));
        if (r.Findings.Count > 0)
        {
            layout.Text($"Miejsca zgłoszeń oznaczone w aplikacji jako sprawdzone ręcznie: {N(verified)} z {N(r.Findings.Count)}. W kartach mają dopisek „{CheckedLabel}”.");
        }

        if (rows.Count == 0)
        {
            layout.Text("Wybrane standardy nie mają pozycji, które ocenia wyłącznie człowiek.");
            return;
        }

        layout.Text("Tych pozycji narzędzie nie ocenia albo ocenia tylko częściowo. Sprawdź je w dokumencie.");
        layout.Table(
            "Pozycje do sprawdzenia przez człowieka",
            "Kontrole standardów i kryteria WCAG, których narzędzie nie ocenia w całości, ze wskazówką i nazwą standardu.",
            ["Nr", "Co sprawdzić", "Wskazówka", "Wymaganie"],
            rows.Select((row, i) => new[] { N(i + 1), row[0], row[1], row[2] }).ToList(), [1, 6, 9, 4]);
    }

    // ---- wynik według wymagań

    private static void Requirements(ReportLayout layout, ValidationResponse r)
    {
        layout.Heading(2, "Wynik według wymagań");
        layout.Text($"Tabele pokazują kontrole, które coś zgłosiły, z numerami zgłoszeń z rozdziału „{FindingsHeading}”. Kontrole bez uwag wymienia załącznik A.");
        foreach (var standard in r.SummaryTable.GroupBy(s => s.Standard))
        {
            var name = standard.First().StandardName;
            layout.Heading(3, name);
            var all = standard.SelectMany(s => s.Rows.Select(row => (Section: s.Section, Row: row))).ToList();
            var passed = all.Count(x => x.Row.Status == CheckStatus.Passed);
            var manual = all.Count(x => x.Row.Status == CheckStatus.ManualReview);
            var flagged = all.Where(x => x.Row.Status is CheckStatus.Error or CheckStatus.Warning or CheckStatus.Info).ToList();
            layout.Text($"Kontrole ze zgłoszeniami: {N(flagged.Count)}; bez uwag z kontroli automatycznej: {N(passed)}; do sprawdzenia przez człowieka: {N(manual)}.");
            if (flagged.Count == 0)
            {
                continue;
            }

            layout.Table(
                $"Kontrole ze zgłoszeniami – {name}",
                $"Kontrole standardu „{name}”, które coś zgłosiły: sekcja, nazwa kontroli, stan i numery zgłoszeń.",
                ["Sekcja", "Kontrola", "Stan", "Zgłoszenia"],
                flagged.Select(x => new[]
                {
                    x.Section,
                    x.Row.Name,
                    StatusLabel(x.Row.Status),
                    FindingNumbers(r, standard.Key, x.Row.Details.Select(d => d.Code)),
                }).ToList(), [4, 8, 3, 5]);
        }

        if (r.Wcag is not { } wcag)
        {
            return;
        }

        layout.Heading(3, "Kryteria WCAG 2.1");
        layout.Text($"Niespełnione: {N(wcag.Failed)}; do sprawdzenia przez człowieka: {N(wcag.NeedsReview)}; bez uwag z kontroli automatycznej: {N(wcag.Passed)}; niesprawdzone: {N(wcag.NotChecked)}. "
            + "„Bez uwag z kontroli automatycznej” znaczy tylko, że narzędzie nic nie zgłosiło.");
        layout.Table(
            "Stan kryteriów WCAG 2.1",
            "Kryteria WCAG 2.1 sprawdzane w dokumencie Word: poziom, zakres kontroli automatycznej, stan po analizie oraz numery zgłoszeń albo uwaga.",
            ["Kryterium", "Poziom", "Zakres kontroli", "Stan", "Zgłoszenia i uwagi"],
            wcag.Criteria.Select(c => new[]
            {
                $"{c.Id} {c.Name}",
                c.Level,
                CoverageLabel(c.Coverage),
                CriterionLabel(c.Status),
                c.Issues.Count > 0 ? FindingNumbers(r, null, c.Issues.Select(i => i.Code), c.Issues.Select(i => i.Standard).ToHashSet())
                    : c.Status is CriterionStatus.NeedsReview or CriterionStatus.NotChecked ? $"wskazówka w rozdziale „{ManualHeading}”"
                    : c.Note,
            }).ToList(), [5, 2, 3, 4, 6]);
    }

    // Numery miejsc zgłoszeń o podanych kodach (w danym standardzie) – odsyłacz do kart zamiast powtarzania komunikatów.
    private static string FindingNumbers(ValidationResponse r, string? standard, IEnumerable<string> codes, HashSet<string?>? standards = null)
    {
        var set = codes.ToHashSet(StringComparer.Ordinal);
        var numbers = r.Findings
            .Where(f => set.Contains(f.Code) && (standard is null ? standards is null || standards.Contains(f.Standard) : string.Equals(f.Standard, standard, StringComparison.OrdinalIgnoreCase)))
            .Select(f => f.Index + 1)
            .ToList();
        return numbers.Count == 0 ? ReportLayout.Dash : "nr " + Numbers(numbers);
    }

    // ---- zgłoszenia według miejsca

    private static void PlaceIndex(ReportLayout layout, IReadOnlyList<ReportCard> cards)
    {
        if (cards.Count == 0)
        {
            return;
        }

        layout.Heading(2, "Zgłoszenia według miejsca");
        var groups = cards.SelectMany(c => c.Places)
            .GroupBy(p => p.Group ?? p.Where, StringComparer.Ordinal)
            .OrderBy(g => g.Min(p => p.Number))
            .Select(g => new[] { g.Key, N(g.Count()), "nr " + Numbers(g.Select(p => p.Number)) })
            .ToList();
        layout.Table(
            "Zgłoszenia według rodzaju miejsca",
            "Rodzaje elementów dokumentu z liczbą miejsc i numerami zgłoszeń.",
            ["Miejsce", "Liczba miejsc", "Numery zgłoszeń"], groups, [5, 2, 8]);
    }

    // ---- załączniki

    private static void AppendixPassed(ReportLayout layout, ValidationResponse r)
    {
        layout.Heading(2, "Załącznik A. Kontrole bez uwag");
        var any = false;
        foreach (var standard in r.SummaryTable.GroupBy(s => s.Standard))
        {
            var passed = standard.SelectMany(s => s.Rows).Where(row => row.Status == CheckStatus.Passed).Select(row => row.Name).ToList();
            if (passed.Count == 0)
            {
                continue;
            }

            if (!any)
            {
                layout.Text("Kontrole automatyczne, które nic nie zgłosiły. Nie jest to potwierdzenie spełnienia wymagania – tylko brak zgłoszeń narzędzia.");
                any = true;
            }

            layout.Labeled($"{standard.First().StandardName} ({N(passed.Count)})", string.Join("; ", passed) + ".");
        }

        if (!any)
        {
            layout.Text("Każda kontrola automatyczna coś zgłosiła albo wymaga sprawdzenia przez człowieka.");
        }
    }

    private static void AppendixMethod(ReportLayout layout, ValidationResponse r, bool hasFigures, int skippedFigures, int maxPreviews)
    {
        layout.Heading(2, "Załącznik B. Metoda i ograniczenia");
        layout.Text("Raport powstał automatycznie w aplikacji D2.Wcag. Narzędzie czyta plik DOCX; nie otwiera go w Wordzie i nie ogląda wydruku.");
        var d = r.Document;
        layout.Labeled("Sprawdzany dokument", $"tytuł „{d.Title ?? "brak"}”, autor „{d.Author ?? "brak"}”, język {d.Language ?? "brak"}; "
            + $"akapity: {N(d.Paragraphs)}, nagłówki: {N(d.Headings)}, tabele: {N(d.Tables)}, obrazy: {N(d.Images)}.");
        layout.Text("Narzędzie nie ocenia sensu tekstów alternatywnych, zrozumiałości języka, kolejności odczytu na stronie ani działania dokumentu z czytnikiem ekranu. "
            + "Raport nie zastępuje audytu dostępności ani testów z technologiami wspomagającymi.");
        if (hasFigures)
        {
            layout.Text("Wycinki stron w kartach są schematyczne: pokazują miejsce elementu, a nie wierny wygląd strony w Wordzie. "
                + "Wycinek ma każde miejsce zgłoszenia, które da się wskazać na stronie; zgłoszenia dotyczące całego dokumentu wycinka nie mają.");
            if (skippedFigures > 0)
            {
                layout.Text($"Raport zawiera pierwsze {N(maxPreviews)} wycinków; pominięto wycinki dla {Count(skippedFigures, "miejsca", "miejsc", "miejsc")}.");
            }
        }

        layout.Text(PdfNote);

        var c = r.Criticality;
        layout.Heading(3, "Jak policzono wskaźnik");
        layout.Text($"Zgłoszenia według krytyczności: krytyczny: {c.Critical}, wysoki: {c.High}, średni: {c.Medium}, niski: {c.Low}.");
        if (r.Score is not { } score)
        {
            layout.Text("Dla tego wyniku wskaźnika automatycznego nie policzono.");
            return;
        }

        var rows = score.Parts.Select(p => ScoreRow(p.Name, p.ValueText, p.Totals)).ToList();
        if (score.Parts.Count > 1)
        {
            rows.Add(ScoreRow("Łącznie", score.ValueText, score.Totals));
        }

        layout.Table(
            "Wskaźnik automatyczny według standardów",
            "Rozbicie wskaźnika automatycznego na standardy: wartość, liczba policzonych kontroli, wyniki kontroli i suma wag.",
            ["Standard", "Wskaźnik", "Policzone kontrole", "Wyniki kontroli", "Suma wag"], rows, [5, 3, 3, 7, 3]);
        layout.Text(new Part("Jak to policzono. ", true), new Part(score.Formula + " " + ScoreLabels.Breakdown(score.Totals, excel: false)));
    }

    private static string[] ScoreRow(string name, string value, ScoreTotalsDto t) =>
    [
        name,
        value,
        N(t.Counted),
        $"bez wykrytych problemów: {N(t.Passed)}\nz ostrzeżeniem: {N(t.Warned)}\nz błędem: {N(t.Failed)}\npominięte (ręczne): {N(t.Excluded)}",
        $"{t.WeightEarned.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("pl-PL"))} z {N(t.WeightTotal)}",
    ];

    // ---- etykiety

    private static string StatusLabel(CheckStatus status) => status switch
    {
        CheckStatus.Passed => "bez uwag",
        CheckStatus.Error => "błąd",
        CheckStatus.Warning => "ostrzeżenie",
        CheckStatus.Info => "informacja",
        _ => "do sprawdzenia przez człowieka",
    };

    private static string CriterionLabel(CriterionStatus status) => status switch
    {
        CriterionStatus.Passed => "bez uwag z kontroli automatycznej",
        CriterionStatus.Failed => "niespełnione",
        CriterionStatus.NeedsReview => "do sprawdzenia przez człowieka",
        _ => "niesprawdzone",
    };

    private static string CoverageLabel(CriterionCoverage coverage) => coverage switch
    {
        CriterionCoverage.Automatic => "automatycznie",
        CriterionCoverage.Partial => "częściowo",
        _ => "ręcznie",
    };

    private static string SeverityLabel(IssueSeverity severity) => severity switch
    {
        IssueSeverity.Error => "błąd",
        IssueSeverity.Warning => "ostrzeżenie",
        _ => "informacja",
    };

    private static string KindLabel(LocationKind kind) => kind switch
    {
        LocationKind.Paragraph => "akapit",
        LocationKind.Run => "fragment tekstu",
        LocationKind.Table => "tabela",
        LocationKind.TableCell => "komórka tabeli",
        LocationKind.Drawing => "obraz",
        LocationKind.Hyperlink => "łącze",
        _ => "dokument",
    };
}
