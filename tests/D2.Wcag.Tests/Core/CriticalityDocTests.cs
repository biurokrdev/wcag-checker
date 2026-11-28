using System.Text;
using D2.Wcag.Standards;
using D2.Wcag.Xlsx;

namespace D2.Wcag.Tests.Core;

// docs/criticality.md: tabele „kod → krytyczność” (Word: dla każdego standardu wbudowanego; Excel: dla każdej reguły)
// są GENEROWANE z kodu między znacznikami BEGIN/END GENERATED. Test pada, gdy dokument odbiega od kodu (nowy kod,
// zmiana wyjątku, wagi albo statusu); aktualizacja: UPDATE_SNAPSHOTS=1 dotnet test. Nowy kod nie wymaga wpisu
// w tabeli wyjątków – wchodzi regułą domyślną i pojawia się w dokumencie po regeneracji.
public class CriticalityDocTests
{
    private const string Begin = "<!-- BEGIN GENERATED: criticality (UPDATE_SNAPSHOTS=1 dotnet test) -->";
    private const string End = "<!-- END GENERATED: criticality -->";

    private static string DocPath => Path.Combine(RepoPaths.Root, "docs", "criticality.md");

    [Fact]
    public void Doc_GeneratedTables_MatchCode()
    {
        Assert.True(File.Exists(DocPath), "Brak docs/criticality.md.");
        var text = File.ReadAllText(DocPath).Replace("\r\n", "\n");
        var begin = text.IndexOf(Begin, StringComparison.Ordinal);
        var end = text.IndexOf(End, StringComparison.Ordinal);
        Assert.True(begin >= 0 && end > begin, "docs/criticality.md: brak znaczników BEGIN/END GENERATED.");

        var expected = Begin + "\n\n" + Generate() + "\n";
        var actual = text[begin..end];
        if (Snapshot.Updating)
        {
            if (actual != expected)
            {
                File.WriteAllText(DocPath, text[..begin] + expected + text[end..], new UTF8Encoding(false));
            }

            return;
        }

        Assert.True(actual == expected,
            "docs/criticality.md nie odpowiada kodowi (tabela wyjątków, statusy, wagi albo nowe kody). Zregeneruj: UPDATE_SNAPSHOTS=1 dotnet test.");
    }

    [Fact]
    public void Doc_MentionsEveryKnownCode()
    {
        if (Snapshot.Updating)
        {
            // Tabele są właśnie regenerowane przez Doc_GeneratedTables_MatchCode (testy biegną równolegle).
            return;
        }

        var text = File.ReadAllText(DocPath);
        var codes = typeof(IssueCodes).GetFields().Select(f => (string)f.GetValue(null)!)
            .Concat(StandardCatalog.Default.All.SelectMany(CriticalityTests.Codes))
            .Concat(XlsxRules.All.SelectMany(r => r.Descriptors).Select(d => d.Code))
            .Concat(IssueCriticalities.Exceptions.Keys)
            .Concat(XlsxCriticalities.Exceptions.Keys)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var missing = codes.Where(c => !text.Contains($"`{c}`", StringComparison.Ordinal)).ToList();

        Assert.True(missing.Count == 0, "Kody bez wiersza w docs/criticality.md: " + string.Join(", ", missing));
    }

    [Fact]
    public void Doc_ContainsDisclaimerAndFormulaConstants()
    {
        var text = File.ReadAllText(DocPath);

        Assert.Contains(AutomaticScore.Disclaimer, text);
        Assert.Contains(AutomaticScore.WordLabel, text);
        Assert.Contains("krytyczny 4, wysoki 3, średni 2, niski 1", text);
    }

    // ---- generator

    internal static string Generate()
    {
        var md = new StringBuilder();
        md.Append("## Tabele krytyczności (generowane)\n\n");
        md.Append("„Waga” i „Status” to wartości nominalne kodu w danym standardzie (najwyższa waga, z jaką reguła go zgłasza). ");
        md.Append("„Źródło”: *domyślna* – reguła wyprowadzania z danych; *wyjątek* – wpis w tabeli wyjątków (dotyczy tylko błędów). ");
        md.Append("Ten sam kod zgłoszony z niższą wagą ma krytyczność z reguły domyślnej: ostrzeżenie – średni, informacja – niski.\n\n");

        var totals = new Dictionary<IssueCriticality, int>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        md.Append("### Dokumenty Word\n\n");
        foreach (var standard in StandardCatalog.Default.All)
        {
            md.Append($"#### {standard.Name} (`{standard.Key()}`)\n\n");
            md.Append("| Kod | Zgłoszenie | Waga | Status | Kryteria WCAG | Krytyczność | Źródło | Uzasadnienie |\n");
            md.Append("|---|---|---|---|---|---|---|---|\n");
            var counts = new Dictionary<IssueCriticality, int>();
            foreach (var code in CriticalityTests.Codes(standard))
            {
                seen.Add(code);
                var criticality = AppendDocxRow(md, standard, code);
                counts[criticality] = counts.GetValueOrDefault(criticality) + 1;
                totals[criticality] = totals.GetValueOrDefault(criticality) + 1;
            }

            md.Append('\n').Append("Kody według krytyczności: ").Append(CountsLine(counts)).Append(".\n\n");

            md.Append("Kontrole do wskaźnika automatycznego (waga = krytyczność nominalna kontroli):\n\n");
            md.Append("| Kontrola | Krytyczność nominalna | Waga |\n|---|---|---|\n");
            var part = StandardScores.For([standard], []).Parts[0];
            foreach (var item in part.Items)
            {
                md.Append(item.Outcome == ScoreOutcome.Excluded
                    ? $"| {Cell(item.Name)} | – | poza wskaźnikiem (weryfikacja ręczna) |\n"
                    : $"| {Cell(item.Name)} | {Criticalities.Label(item.Criticality!.Value)} | {item.Weight} |\n");
            }

            md.Append($"\nSuma wag kontroli automatycznych: {part.Totals.WeightTotal} ({part.Totals.Counted} kontroli; poza wskaźnikiem: {part.Totals.Excluded}).\n\n");
        }

        var other = typeof(IssueCodes).GetFields().Select(f => (string)f.GetValue(null)!).Where(c => !seen.Contains(c)).ToList();
        if (other.Count > 0)
        {
            md.Append("#### Kody poza kontrolami standardów wbudowanych\n\n");
            md.Append("Kody zgłaszane tylko przy włączonych parametrach standardu (np. własna wersja standardu firmowego) albo poza kontrolami podsumowania; bez statusu specyfikacji.\n\n");
            md.Append("| Kod | Zgłoszenie | Waga | Status | Kryteria WCAG | Krytyczność | Źródło | Uzasadnienie |\n");
            md.Append("|---|---|---|---|---|---|---|---|\n");
            var wcag = StandardCatalog.Default.Get(WcagStandard.StandardKey);
            foreach (var code in other)
            {
                AppendDocxRow(md, wcag, code);
            }

            md.Append('\n');
        }

        md.Append($"Wiersze Word łącznie (kod × standard): {CountsLine(totals)}. Wyjątków w tabeli: {IssueCriticalities.Exceptions.Count}.\n\n");

        md.Append("### Skoroszyty Excel\n\n");
        md.Append("Waga zgłoszenia Excela wynika z typu kontroli: automatyczna przy kryterium A/AA – błąd; heurystyka – ostrzeżenie (wysoka pewność) ");
        md.Append("albo „do weryfikacji” (niższa pewność); dobra praktyka i informacja – informacja. Wiersz pokazuje typ z deskryptora reguły; trafienie reguły automatycznej zgłoszone wyjątkowo jako heurystyka (np. część przypadków XL-TITLE, XL-CONTRAST, XL-ALT-MISSING) ma wagę ostrzeżenia albo „do weryfikacji”, czyli krytyczność średnią albo niską.\n\n");
        md.Append("| Kod | Zgłoszenie | Typ kontroli | Kryteria WCAG | Waga | Krytyczność | Źródło | Uzasadnienie |\n");
        md.Append("|---|---|---|---|---|---|---|---|\n");
        var xlsxCounts = new Dictionary<IssueCriticality, int>();
        int heuristics = 0, manual = 0;
        foreach (var descriptor in XlsxRules.All.SelectMany(r => r.Descriptors).OrderBy(d => d.Code, StringComparer.Ordinal))
        {
            var refs = descriptor.Wcag.Count == 0 ? "–" : string.Join(", ", descriptor.Wcag.Select(r => $"{r.Sc} ({r.Level})"));
            var outside = descriptor.BestPractice || !descriptor.Wcag.Any(r => r.Level is "A" or "AA");
            if (descriptor.CheckType == XlsxCheckType.Manual)
            {
                md.Append($"| `{descriptor.Code}` | {Cell(descriptor.Title)} | ocena ręczna | {refs} | – | – | – | Pozycja checklisty, nie zgłoszenie – bez krytyczności. |\n");
                manual++;
                continue;
            }

            if (!outside && descriptor.CheckType == XlsxCheckType.Heuristic)
            {
                // Heurystyka: waga zależy od pewności trafienia, więc jeden wiersz z obiema możliwościami.
                var warning = XlsxCriticalities.Of(descriptor.Code, XlsxSeverity.Warning, descriptor.Wcag);
                var review = XlsxCriticalities.Of(descriptor.Code, XlsxSeverity.NeedsReview, descriptor.Wcag);
                md.Append($"| `{descriptor.Code}` | {Cell(descriptor.Title)} | heurystyka | {refs} | ostrzeżenie albo do weryfikacji | **{Criticalities.Label(warning)}** albo **{Criticalities.Label(review)}** | domyślna | Wysoka pewność (ostrzeżenie) – {Criticalities.Label(warning)}; niższa pewność (do weryfikacji) – {Criticalities.Label(review)}. |\n");
                heuristics++;
                continue;
            }

            var severity = outside ? XlsxSeverity.Info : XlsxSeverity.Error;
            var criticality = XlsxCriticalities.Of(descriptor.Code, severity, descriptor.Wcag);
            var exception = severity == XlsxSeverity.Error && XlsxCriticalities.Exceptions.TryGetValue(descriptor.Code, out var e) ? e : null;
            var reason = exception?.Reason ?? (severity == XlsxSeverity.Info
                ? "Informacja albo dobra praktyka spoza WCAG."
                : descriptor.Wcag.Any(r => r.Level == "A") ? "Błąd przy kryterium poziomu A." : "Błąd przy kryterium poziomu AA.");
            var type = descriptor.CheckType == XlsxCheckType.Auto ? "automatyczna" : "heurystyka";
            md.Append($"| `{descriptor.Code}` | {Cell(descriptor.Title)} | {type} | {refs} | {XlsxSeverityLabel(severity)} | **{Criticalities.Label(criticality)}** | {(exception is null ? "domyślna" : "wyjątek")} | {Cell(reason)} |\n");
            xlsxCounts[criticality] = xlsxCounts.GetValueOrDefault(criticality) + 1;
        }

        md.Append($"\nKody Excel według krytyczności: {CountsLine(xlsxCounts)}; heurystyki (średni albo niski, zależnie od pewności): {heuristics}; ");
        md.Append($"pozycje checklisty bez krytyczności: {manual}. Wyjątków w tabeli: {XlsxCriticalities.Exceptions.Count}.\n");
        return md.ToString();
    }

    private static IssueCriticality AppendDocxRow(StringBuilder md, IDocumentStandard standard, string code)
    {
        var (severity, status) = IssueCriticalities.Nominal(standard, code);
        var criticality = IssueCriticalities.Of(code, severity, status);
        var criteria = WcagStandard.CriteriaFor(code).Select(c => $"{c.Id} ({c.Level})").ToList();
        var exception = severity == IssueSeverity.Error && IssueCriticalities.Exceptions.TryGetValue(code, out var e) ? e : null;
        var title = standard.Descriptors.Concat(IssueCriticalities.OptionalDescriptors).FirstOrDefault(d => d.Code == code)?.Title ?? IssueLabels.Of(code);
        var levels = IssueCriticalities.WcagLevels(code);
        var reason = exception?.Reason ?? severity switch
        {
            IssueSeverity.Error when status == SpecStatus.Required && levels.Contains("A") => "Błąd: status WYMAGANE i kryterium WCAG poziomu A.",
            IssueSeverity.Error when status == SpecStatus.Required => "Błąd: status WYMAGANE.",
            IssueSeverity.Error when levels.Contains("A") => "Błąd przy kryterium WCAG poziomu A.",
            IssueSeverity.Error when levels.Count > 0 => "Błąd przy kryterium WCAG poziomu " + string.Join("/", levels) + ".",
            IssueSeverity.Error => "Błąd bez statusu WYMAGANE i bez kryterium poziomu A.",
            IssueSeverity.Warning => "Ostrzeżenie.",
            _ => "Informacja.",
        };
        md.Append($"| `{code}` | {Cell(title)} | {SeverityLabel(severity)} | {(status is { } s ? SpecStatuses.Label(s) : "–")} | {(criteria.Count == 0 ? "–" : string.Join(", ", criteria))} | **{Criticalities.Label(criticality)}** | {(exception is null ? "domyślna" : "wyjątek")} | {Cell(reason)} |\n");
        return criticality;
    }

    private static string CountsLine(Dictionary<IssueCriticality, int> counts) =>
        string.Join(", ", Criticalities.Descending.Select(c => $"{Criticalities.Label(c)}: {counts.GetValueOrDefault(c)}"));

    private static string Cell(string text) => text.Replace("|", "\\|").Replace("\n", " ");

    private static string SeverityLabel(IssueSeverity severity) => severity switch
    {
        IssueSeverity.Error => "błąd",
        IssueSeverity.Warning => "ostrzeżenie",
        _ => "informacja",
    };

    private static string XlsxSeverityLabel(XlsxSeverity severity) => severity switch
    {
        XlsxSeverity.Error => "błąd",
        XlsxSeverity.Warning => "ostrzeżenie",
        XlsxSeverity.NeedsReview => "do weryfikacji",
        _ => "informacja",
    };
}
