using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Reports;
using D2.Wcag.Api.Workbooks;
using D2.Wcag.Docx;
using D2.Wcag.Tests;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using static D2.Wcag.Api.Tests.ApiTestHost;
using static D2.Wcag.Api.Tests.Workbooks.WorkbookTestData;

namespace D2.Wcag.Api.Tests;

// Wspólny układ raportów do pobrania (docs/raport-uklad.md): kolejność rozdziałów, kompletność (żadne miejsce zgłoszenia
// nie ginie), sformułowania, budowa tabel i samokontrola – raport przechodzi walidator biblioteki dla wcag/2.1,
// hierarchia/1.0, style/1.0 i firmowy/2.0 (poza regułami wariantów, które reagują na cytaty z nawiasami kwadratowymi).
public partial class ReportLayoutTests : IClassFixture<DefaultApiTestHost>
{
    private static readonly string[] AllStandards = ["wcag/2.1", "firmowy/2.0", "style/1.0", "hierarchia/1.0"];

    // Reguły wariantów standardu 2.0 czytają nawiasy kwadratowe w cytowanej treści pisma i w nazwach zgłoszeń („… zamiast [lub]”).
    private static readonly string[] QuotedVariantCodes =
    [
        IssueCodes.VariantMarkerUnbalanced, IssueCodes.VariantMarkerColorMismatch, IssueCodes.VariableColorMismatch,
        IssueCodes.VariantInflectionShortcut, IssueCodes.VariantSlashAlternative,
        // Cytowana instrukcja naprawy wymienia KRS, NIP i REGON, więc akapit wygląda jak blok danych rejestrowych.
        "F20-REGISTRATION-DATA-FORMAT",
    ];

    private readonly HttpClient _client;

    public ReportLayoutTests(DefaultApiTestHost host)
    {
        _client = host.CreateClient();
    }

    public static IEnumerable<object[]> WordDocuments() =>
        new[] { "przyklad_pismo_zgodne", "przyklad_pismo_niezgodne", "clean", "audit20-gaps", "edge", "hierarchy-broken", "direct-formatting" }.Select(d => new object[] { d });

    public static IEnumerable<object[]> Workbooks() =>
        XlsxSnapshotCases.Fixtures.Select(f => f.Name).Concat(["przyklad_arkusz_zgodny", "przyklad_arkusz_niezgodny"]).Select(d => new object[] { d });

    private static byte[] WordFile(string document) =>
        document.StartsWith("przyklad_pismo", StringComparison.Ordinal) ? Sample(document + ".docx") : SnapshotCases.Load(document);

    private static (byte[] Content, string FileName) WorkbookFile(string workbook) =>
        workbook.StartsWith("przyklad_arkusz", StringComparison.Ordinal) ? (Sample(workbook + ".xlsx"), workbook + ".xlsx") : (Fixture(workbook), FixtureFile(workbook));

    private async Task<(ValidationResponse Result, byte[] Docx)> ExportWord(string document, ExportReportRequest? request = null)
    {
        var fields = AllStandards.Select(s => ("standards", s)).ToArray();
        var result = await Body<ValidationResponse>(await _client.PostAsync("/api/wcag-documents/validate", Form(WordFile(document), document + ".docx", fields)));
        var response = await _client.PostAsJsonAsync($"/api/wcag-documents/reports/{result.ReportId}/export?format=docx", request ?? new ExportReportRequest());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (result, await response.Content.ReadAsByteArrayAsync());
    }

    private async Task<(WorkbookValidationResponse Result, byte[] Docx)> ExportWorkbook(string workbook)
    {
        var (content, fileName) = WorkbookFile(workbook);
        var result = await Body<WorkbookValidationResponse>(await _client.PostAsync(Validate, Form(content, fileName, ("wcagVersion", "2.2"))));
        var response = await _client.PostAsJsonAsync(Export(result.ReportId!, "docx"), new ExportWorkbookReportRequest());
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (result, await response.Content.ReadAsByteArrayAsync());
    }

    // ---- samokontrola

    private static void AssertPassesOwnValidator(byte[] docx)
    {
        var validator = new WcagDocxValidator();
        foreach (var standard in AllStandards)
        {
            var result = validator.Validate(docx, new WcagValidationProfile().WithStandards(standard));
            var allowed = standard == "firmowy/2.0" ? QuotedVariantCodes : [];
            var problems = result.Issues
                .Where(i => i.Severity != IssueSeverity.Info && !allowed.Contains(i.Code))
                .Select(i => $"{standard} {i.Severity} {i.Code}: {i.Message} [{string.Join(" | ", i.Locations.Take(3).Select(l => l.Snippet))}]")
                .ToList();
            Assert.True(problems.Count == 0, string.Join("\n", problems));
        }
    }

    [Theory]
    [MemberData(nameof(WordDocuments))]
    public async Task WordReport_PassesTheLibraryValidator_ForAllStandards(string document)
    {
        var (result, docx) = await ExportWord(document, new ExportReportRequest { Verified = [0], Reviewer = "Anna Nowak" });

        AssertPassesOwnValidator(docx);
        Assert.NotEmpty(result.Standards);
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public async Task WorkbookReport_PassesTheLibraryValidator_ForAllStandards(string workbook)
    {
        var (_, docx) = await ExportWorkbook(workbook);

        AssertPassesOwnValidator(docx);
    }

    // ---- kompletność

    // Porównanie treści niezależne od podziału na akapity.
    private static string Squash(string text) => Whitespace().Replace(text, "");

    // Instrukcja „1. … 2. …” jest w raporcie listą numerowaną: sprawdzamy każdy krok osobno, bez numerów.
    private static void AssertContainsFix(string fix, string squashedText) =>
        Assert.All(StepNumbers().Split(fix).Select(Squash).Where(step => step.Length > 0), step => Assert.Contains(step, squashedText));

    private static List<int> CardNumbers(Body body)
    {
        var numbers = new List<int>();
        foreach (var heading in Headings(body, 4))
        {
            var match = CardHeading().Match(heading);
            Assert.True(match.Success, heading);
            foreach (var part in match.Groups[1].Value.Split(", "))
            {
                var range = part.Split('–');
                var from = int.Parse(range[0]);
                var to = int.Parse(range[^1]);
                numbers.AddRange(Enumerable.Range(from, to - from + 1));
            }
        }

        return numbers;
    }

    private static List<string> Headings(Body body, int level) => body.Elements<Paragraph>()
        .Where(p => p.ParagraphProperties?.ParagraphStyleId?.Val?.Value == $"Nagwek{level}")
        .Select(p => p.InnerText)
        .ToList();

    [Theory]
    [MemberData(nameof(WordDocuments))]
    public async Task WordReport_KeepsEveryOccurrence_WithMessageFixAndPlace(string document)
    {
        var verified = new List<int> { 0, 1 };
        var (result, docx) = await ExportWord(document, new ExportReportRequest { Verified = verified, IncludePreviews = false });

        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        var body = package.MainDocumentPart!.Document.Body!;
        var text = Squash(body.InnerText);

        // Każde wystąpienie ma dokładnie jedną kartę; numery jak na ekranie (indeks + 1).
        Assert.Equal(Enumerable.Range(1, result.Findings.Count), CardNumbers(body).Order());
        Assert.All(result.Findings, f =>
        {
            Assert.Contains(Squash(f.Label), text);
            Assert.Contains(Squash(f.Message), text);
            if (f.Fix is not null)
            {
                AssertContainsFix(f.Fix, text);
            }

            if (f.Location is { Kind: not LocationKind.Document, Snippet.Length: > 0 } location)
            {
                Assert.Contains(Squash(location.Snippet), text);
            }
        });

        // Stan sprawdzenia ręcznego: dopisek przy miejscach i liczba na stronie 1.
        var expected = verified.Count(i => i < result.Findings.Count);
        Assert.Equal(expected, Regex.Matches(body.InnerText, Regex.Escape("(sprawdzono ręcznie)")).Count);
        Assert.Contains($"sprawdzono ręcznie {expected} z {result.Findings.Count} ", body.InnerText);

        // Wszystkie kontrole standardów i kryteria WCAG nadal są w raporcie.
        Assert.All(result.SummaryTable.SelectMany(s => s.Rows), row => Assert.Contains(Squash(row.Name), text));
        Assert.All(result.Wcag!.Criteria, c => Assert.Contains(Squash($"{c.Id} {c.Name}"), text));
    }

    [Theory]
    [MemberData(nameof(Workbooks))]
    public async Task WorkbookReport_KeepsEveryFinding_WithMessageEvidenceFixAndPlace(string workbook)
    {
        var (result, docx) = await ExportWorkbook(workbook);

        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        var body = package.MainDocumentPart!.Document.Body!;
        var text = Squash(body.InnerText);

        Assert.Equal(Enumerable.Range(1, result.Findings.Count), CardNumbers(body).Order());
        Assert.All(result.Findings, f =>
        {
            Assert.Contains(Squash(f.Title), text);
            Assert.Contains(Squash(f.Message), text);
            AssertContainsFix(f.FixInstruction, text);
            Assert.Contains(Squash(f.Location.Display), text);
            Assert.All(f.Evidence, e => Assert.Contains(Squash($"{e.Name}: {e.Value}"), text));
            Assert.Contains(f.Code, body.InnerText);
        });
        Assert.All(result.ManualChecks, c => Assert.Contains(Squash(c.Question), text));
        Assert.All(result.Criteria, c => Assert.Contains(Squash($"{c.Sc} {c.Name}"), text));
        Assert.All(result.Criteria, c => Assert.Contains(Squash(c.Reason), text));
    }

    // ---- kolejność rozdziałów i strona 1

    private static void AssertInOrder(string text, params string[] fragments)
    {
        var position = -1;
        foreach (var fragment in fragments)
        {
            var next = text.IndexOf(fragment, position + 1, StringComparison.Ordinal);
            Assert.True(next > position, $"„{fragment}” nie stoi po poprzednim fragmencie");
            position = next;
        }
    }

    [Fact]
    public async Task WordReport_HasTheSharedOutline_AndPageOneAnswersWhatToDo()
    {
        var (result, docx) = await ExportWord("przyklad_pismo_niezgodne", new ExportReportRequest { Reviewer = "Anna Nowak", IncludePreviews = false });

        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        var body = package.MainDocumentPart!.Document.Body!;
        Assert.Equal(["Raport z automatycznej analizy dokumentu „przyklad_pismo_niezgodne.docx”"], Headings(body, 1));
        Assert.Equal(
        [
            "W skrócie",
            "Co poprawić w pierwszej kolejności",
            "Zgłoszenia",
            "Do sprawdzenia przez człowieka",
            "Wynik według wymagań",
            "Zgłoszenia według miejsca",
            "Załącznik A. Kontrole bez uwag",
            "Załącznik B. Metoda i ograniczenia",
            "Załącznik C. Legenda i słowniczek",
        ], Headings(body, 2));
        Assert.Equal(["Krytyczne", "Wysokie", "Średnie", "Niskie"], Headings(body, 3).Where(h => char.IsDigit(h[^2])).Select(h => h.Split(' ')[0]));

        var text = body.InnerText;
        var score = result.Score!;
        AssertInOrder(text,
            "W skrócie",
            "Kontrole automatyczne wykryły ",
            $"razem {result.Issues.Count} zgłoszeń w {result.Findings.Count} miejscach.",
            "Najpierw popraw problemy krytyczne",
            "Człowiek musi jeszcze sprawdzić",
            $"{score.Label}: {score.ValueText}.",
            $"Policzono {score.Totals.Counted} z {score.Totals.Counted + score.Totals.Excluded} kontroli; {score.Totals.Excluded} ",
            " sprawdzenia przez człowieka.",
            score.Disclaimer,
            "Sprawdzany plik",
            "Rodzaj dokumentu" + "szablon" + "Sprawdzono według",
            "Sprawdzenie ręczne" + "Anna Nowak; sprawdzono ręcznie 0 z",
            "Zgłoszenia według krytyczności",
            "Co poprawić w pierwszej kolejności",
            "(zgłoszenie nr ",
            "Zgłoszenia",
            "Jak to policzono.");

        // Liczby na stronie 1 zgadzają się z licznikami API: problemy = zgłoszenia, miejsca = wystąpienia.
        var counts = body.Elements<Table>().Single(t => t.InnerText.StartsWith("KrytycznośćWagaZgłoszeniaMiejsca", StringComparison.Ordinal));
        var rows = counts.Elements<TableRow>().Skip(1).Select(r => r.Elements<TableCell>().Select(c => c.InnerText).ToList()).ToList();
        Assert.Equal(
            [result.Criticality.Critical, result.Criticality.High, result.Criticality.Medium, result.Criticality.Low, result.Issues.Count],
            rows.Select(r => int.Parse(r[2])));
        Assert.Equal(result.Findings.Count, int.Parse(rows[^1][3]));

        // Instrukcje naprawy są listą numerowaną, a nie numerami wpisanymi w tekst.
        Assert.DoesNotContain(body.Descendants<Paragraph>(), p => TypedNumber().IsMatch(p.InnerText));
        Assert.Contains(body.Elements<Paragraph>(), p => p.ParagraphProperties?.NumberingProperties?.NumberingId?.Val?.Value > 1);

        // Metadane: tytuł i autor z nazwą instytucji (wymaganie standardu 2.0), osoba sprawdzająca w treści.
        Assert.Equal("Raport z automatycznej analizy: przyklad_pismo_niezgodne.docx. Example Company S. A.", package.PackageProperties.Title);
        Assert.Equal("Example Company S. A.", package.PackageProperties.Creator);
        Assert.Equal("pl-PL", package.PackageProperties.Language);
        Assert.StartsWith("Strona: 1 z 1. Raport z automatycznej analizy: przyklad_pismo_niezgodne.docx.", package.MainDocumentPart.FooterParts.Single().Footer.InnerText);
    }

    [Fact]
    public async Task WordReport_WithoutFindings_SaysWhatWasNotFound_AndPointsToManualChecks()
    {
        var (_, docx) = await ExportWord("przyklad_pismo_zgodne");

        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        var text = package.MainDocumentPart!.Document.Body!.InnerText;
        Assert.Contains("Kontrole automatyczne nie wykryły błędów ani ostrzeżeń. Przekazały 1 informację.", text);
        Assert.Contains("Kontrole automatyczne zgłosiły tylko pozycje o niskiej krytyczności.", text);
        Assert.DoesNotContain("poprawny", text);
    }

    // Informacja nie jest problemem; liczby „razem” zgadzają się z wierszem „Razem” tabeli „Zgłoszenia według krytyczności”.
    [Theory]
    [InlineData(3, 2, 0, 12, "Kontrole automatyczne wykryły 5 problemów w 12 miejscach (błędy: 3, ostrzeżenia: 2, informacje: 0).")]
    [InlineData(1, 0, 0, 1, "Kontrole automatyczne wykryły 1 problem w 1 miejscu (błędy: 1, ostrzeżenia: 0, informacje: 0).")]
    [InlineData(2, 1, 1, 9, "Kontrole automatyczne wykryły 3 problemy (błędy: 2, ostrzeżenia: 1) i przekazały 1 informację – razem 4 zgłoszenia w 9 miejscach.")]
    [InlineData(0, 1, 1, 2, "Kontrole automatyczne nie wykryły błędów; zgłosiły 1 ostrzeżenie i 1 informację – razem 2 zgłoszenia w 2 miejscach.")]
    [InlineData(0, 5, 2, 30, "Kontrole automatyczne nie wykryły błędów; zgłosiły 5 ostrzeżeń i 2 informacje – razem 7 zgłoszeń w 30 miejscach.")]
    [InlineData(0, 2, 0, 3, "Kontrole automatyczne nie wykryły błędów; zgłosiły 2 ostrzeżenia w 3 miejscach.")]
    [InlineData(0, 0, 1, 1, "Kontrole automatyczne nie wykryły błędów ani ostrzeżeń. Przekazały 1 informację.")]
    [InlineData(0, 0, 0, 0, "Kontrole automatyczne nie zgłosiły żadnych pozycji.")]
    public void WordReport_FirstSentence_NeverCallsAnInformationAProblem(int errors, int warnings, int infos, int places, string expected)
    {
        Assert.Equal(expected, ReportDocxWriter.VerdictLead(errors, warnings, infos, places));
    }

    [Theory]
    [InlineData(false, 47, 14, "Policzono 47 z 61 kontroli; 14 wymaga sprawdzenia przez człowieka.")]
    [InlineData(false, 47, 3, "Policzono 47 z 50 kontroli; 3 wymagają sprawdzenia przez człowieka.")]
    [InlineData(false, 47, 1, "Policzono 47 z 48 kontroli; 1 wymaga sprawdzenia przez człowieka.")]
    [InlineData(false, 61, 0, "Policzono 61 z 61 kontroli.")]
    [InlineData(true, 2, 53, "Policzono 2 z 55 kryteriów; 53 wymagają oceny ręcznej, nie dotyczą tego pliku albo zależą od programu.")]
    [InlineData(true, 30, 25, "Policzono 30 z 55 kryteriów; 25 wymaga oceny ręcznej, nie dotyczy tego pliku albo zależy od programu.")]
    [InlineData(true, 43, 12, "Policzono 43 z 55 kryteriów; 12 wymaga oceny ręcznej, nie dotyczy tego pliku albo zależy od programu.")]
    [InlineData(true, 0, 1, "Policzono 0 z 1 kryterium; 1 wymaga oceny ręcznej, nie dotyczy tego pliku albo zależy od programu.")]
    public void ScoreCoverage_IsOnePlainSentence_WithPolishNumberAgreement(bool excel, int counted, int excluded, string expected)
    {
        var sentence = ScoreLabels.Coverage(new ScoreTotalsDto(counted, counted, 0, 0, excluded, 0, 0), excel);

        Assert.Equal(expected, sentence);
        Assert.DoesNotMatch(@"(?i)\bzgodn|spełnia|zaliczon", sentence);
    }

    [Fact]
    public async Task WorkbookReport_HasTheSharedOutline()
    {
        var (result, docx) = await ExportWorkbook("przyklad_arkusz_niezgodny");

        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        var body = package.MainDocumentPart!.Document.Body!;
        Assert.Equal(
        [
            "W skrócie",
            "Co poprawić w pierwszej kolejności",
            "Zgłoszenia",
            "Do sprawdzenia przez człowieka",
            "Wynik według kryteriów WCAG 2.2",
            "Zgłoszenia według miejsca",
            "Załącznik A. Macierz kryteriów WCAG 2.2 (poziomy A i AA)",
            "Załącznik B. Metoda i ograniczenia",
            "Załącznik C. Legenda i słowniczek",
        ], Headings(body, 2));

        var text = body.InnerText;
        AssertInOrder(text,
            result.Summary,
            "Wynik automatyczny nie potwierdza zgodności z WCAG.",
            $"{result.Score!.Label}: {result.Score.ValueText}.",
            $"Policzono {result.Score.Totals.Counted} z {result.Score.Totals.Counted + result.Score.Totals.Excluded} kryteriów; {result.Score.Totals.Excluded} ",
            " tego pliku albo ",
            result.Score.Disclaimer,
            "Sprawdzany plik",
            "Zgłoszenia według krytyczności",
            "Co poprawić w pierwszej kolejności",
            "Checklista oceny ręcznej",
            "Indeks techniczny");

        // Kody reguł tylko w załącznikach (uzasadnienia macierzy i indeks techniczny).
        // Wskazówki checklisty są cytowane dosłownie z biblioteki i same odsyłają do kodów („Przejrzyj zgłoszenia XL-CONTRAST…”).
        var main = result.ManualChecks.Where(c => c.Hint is not null)
            .Aggregate(text[..text.IndexOf("Załącznik A.", StringComparison.Ordinal)], (t, c) => t.Replace(c.Hint!, " "));
        Assert.All(result.Findings.Select(f => f.Code).Distinct(), code => Assert.DoesNotContain(code, main));

        var counts = body.Elements<Table>().Single(t => t.InnerText.StartsWith("KrytycznośćWagaZgłoszeniaMiejsca", StringComparison.Ordinal));
        var rows = counts.Elements<TableRow>().Skip(1).Select(r => r.Elements<TableCell>().Select(c => c.InnerText).ToList()).ToList();
        Assert.Equal(
            [result.Criticality.Critical, result.Criticality.High, result.Criticality.Medium, result.Criticality.Low, result.Findings.Count],
            rows.Select(r => int.Parse(r[3])));
    }

    // ---- sformułowania i tabele

    public static IEnumerable<object[]> AllReports() =>
        WordDocuments().Select(d => new object[] { "word", d[0] }).Concat(Workbooks().Select(d => new object[] { "excel", d[0] }));

    [Theory]
    [MemberData(nameof(AllReports))]
    public async Task Report_NeverClaimsConformance_HasNoCodesInTheWordReport_AndWellFormedTables(string kind, string name)
    {
        byte[] docx;
        IEnumerable<string> wordCodes = [];
        // Teksty z biblioteki cytowane dosłownie (nazwy kontroli, komunikaty, instrukcje) mogą zawierać słowo „zgodne”
        // w znaczeniu wymagania („Style H1–H5 zgodne z tabelą typografii”) – zakaz dotyczy zdań samego raportu.
        IEnumerable<string> quoted = [];
        if (kind == "word")
        {
            (var result, docx) = await ExportWord(name, new ExportReportRequest { IncludePreviews = false });
            wordCodes = result.Findings.Select(f => f.Code).Distinct();
            quoted = result.SummaryTable.SelectMany(s => s.Rows).SelectMany(r => new[] { r.Name, r.Note })
                .Concat(result.Findings.SelectMany(f => new[] { f.Label, f.Message, f.Location?.Snippet }))
                .Concat(result.Findings.Where(f => f.Fix is not null).SelectMany(f => StepNumbers().Split(f.Fix!)))
                .Concat(result.Wcag!.Criteria.Select(c => c.Note))
                .Where(t => !string.IsNullOrWhiteSpace(t))
                .Select(t => t!.Trim())
                .Distinct()
                .OrderByDescending(t => t.Length)
                .ToList();
        }
        else
        {
            (_, docx) = await ExportWorkbook(name);
        }

        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        var body = package.MainDocumentPart!.Document.Body!;
        var text = body.InnerText;

        Assert.DoesNotMatch(ConformanceClaimInReport(), quoted.Aggregate(text, (t, q) => t.Replace(q, " ")));
        Assert.DoesNotContain("„”", text);
        Assert.DoesNotContain("Zatwierdzono", text);
        Assert.DoesNotContain("spełnione,", text);
        Assert.All(wordCodes, code => Assert.DoesNotContain(code, text));
        Assert.Contains("PDF bez znaczników struktury", text);
        Assert.All(Headings(body, 1).Concat(Headings(body, 2)), h => Assert.DoesNotContain("walidacji", h));

        var tables = body.Elements<Table>().ToList();
        Assert.NotEmpty(tables);
        Assert.All(tables, t =>
        {
            var rows = t.Elements<TableRow>().ToList();
            Assert.NotNull(rows[0].TableRowProperties?.GetFirstChild<TableHeader>());
            Assert.All(rows, r => Assert.NotNull(r.TableRowProperties?.GetFirstChild<CantSplit>()));
            Assert.All(rows, r => Assert.InRange(r.Elements<TableCell>().Count(), 2, 5));
            var properties = t.GetFirstChild<TableProperties>()!;
            Assert.StartsWith("Tabela ", properties.GetFirstChild<TableCaption>()?.Val?.Value);
            Assert.False(string.IsNullOrWhiteSpace(properties.GetFirstChild<TableDescription>()?.Val?.Value));
            Assert.All(t.Descendants<TableCell>(), c => Assert.False(string.IsNullOrWhiteSpace(c.InnerText)));
        });
    }

    [Fact]
    public async Task WordReport_PutsAPreviewForEveryLocatedPlace_WithAltTextAndCaption()
    {
        var (result, docx) = await ExportWord("przyklad_pismo_niezgodne");

        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        var main = package.MainDocumentPart!;
        var text = main.Document.Body!.InnerText;
        var captions = Regex.Matches(text, @"Rysunek \d+\. Miejsce nr (\d+) na schemacie strony").Select(m => int.Parse(m.Groups[1].Value)).ToList();
        Assert.Equal(main.ImageParts.Count(), captions.Count);
        Assert.Equal(captions.Count, captions.Distinct().Count());

        // Wycinek jest obowiązkowy dla każdego wystąpienia wskazanego w treści dokumentu (nie jeden na kartę).
        var inBody = result.Findings
            .Where(f => f.Location is { Kind: not LocationKind.Document, Story: "body" })
            .Select(f => f.Index + 1)
            .ToList();
        Assert.NotEmpty(inBody);
        Assert.Empty(inBody.Except(captions));
        Assert.True(captions.Count > Headings(main.Document.Body!, 4).Count / 2, "wycinki przy wystąpieniach, nie pojedynczo");
        Assert.All(main.Document.Body!.Descendants<DocumentFormat.OpenXml.Drawing.Wordprocessing.DocProperties>(),
            p => Assert.StartsWith("Schematyczny wycinek strony", p.Description?.Value));
    }

    // PDF raportu (schemat stron w trybie raportu): nic nie wychodzi poza obszar tekstu – w starym układzie wysoki wiersz
    // tabeli wypadał poza stronę – a raport bez wycinków mieści się w rozsądnej liczbie stron.
    [Theory]
    [InlineData("word", "przyklad_pismo_niezgodne", 35)]
    [InlineData("word", "przyklad_pismo_zgodne", 10)]
    [InlineData("excel", "przyklad_arkusz_niezgodny", 32)]
    [InlineData("excel", "przyklad_arkusz_zgodny", 16)]
    public async Task ReportPdfLayout_KeepsContentInsideThePage_AndStaysShort(string kind, string name, int maxPages)
    {
        var docx = kind == "word"
            ? (await ExportWord(name, new ExportReportRequest { IncludePreviews = false })).Docx
            : (await ExportWorkbook(name)).Docx;

        using var renderer = new D2.Wcag.Api.Rendering.SchematicDocxRenderer(docx, showContentFrame: false, reportMode: true);

        const float marginPx = 720 * 96f / 1440f;
        Assert.InRange(renderer.PageCount, 2, maxPages);
        // Prostokąty tabel i komórek (akapity w komórkach mają też ślad po próbnym układzie wiersza przed przeniesieniem na nową stronę).
        var cells = renderer.PlacementKeys.Where(k => k.StartsWith("body:Table", StringComparison.Ordinal)).SelectMany(renderer.PlacementsOf).ToList();
        Assert.NotEmpty(cells);
        Assert.All(cells, p =>
        {
            Assert.InRange(p.Rect.Top, marginPx - 2, renderer.PageHeightPx - marginPx + 2);
            Assert.InRange(p.Rect.Bottom, marginPx - 2, renderer.PageHeightPx - marginPx + 2);
            Assert.True(p.Rect.Right <= renderer.PageWidthPx - marginPx + 2, "tekst wychodzi poza prawy margines");
        });
    }

    [GeneratedRegex(@"^Nr ([\d–, ]+)\. ")]
    private static partial Regex CardHeading();

    [GeneratedRegex(@"(?<![\w.,])\d{1,2}\.\s+(?=\S)")]
    private static partial Regex StepNumbers();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^\s*\d{1,2}[.)]\s+\S")]
    private static partial Regex TypedNumber();
}
