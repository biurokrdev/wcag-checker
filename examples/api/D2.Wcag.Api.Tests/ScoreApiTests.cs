using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Workbooks;
using D2.Wcag.Tests;
using D2.Wcag.Xlsx;
using DocumentFormat.OpenXml.Packaging;
using static D2.Wcag.Api.Tests.ApiTestHost;
using static D2.Wcag.Api.Tests.Workbooks.WorkbookTestData;

namespace D2.Wcag.Api.Tests;

// Krytyczność zgłoszeń i wskaźnik automatyczny w kontraktach API (Word i Excel) oraz w eksporcie raportów.
public class ScoreApiTests : IClassFixture<DefaultApiTestHost>
{
    private const string ValidateDocument = "/api/wcag-documents/validate";
    private const string Disclaimer =
        "Wskaźnik automatyczny – nie potwierdza zgodności. Zgodność z WCAG wymaga spełnienia wszystkich kryteriów poziomu A i AA oraz oceny ręcznej.";

    private static readonly string[] Labels = ["krytyczny", "wysoki", "średni", "niski"];

    private readonly HttpClient _client;

    public ScoreApiTests(DefaultApiTestHost host)
    {
        _client = host.CreateClient();
    }

    private async Task<(ValidationResponse Result, JsonNode Json)> ValidateWord(string sample, params string[] standards)
    {
        var response = await _client.PostAsync(ValidateDocument, Form(Sample(sample), sample, [.. standards.Select(s => ("standards", s))]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        return (System.Text.Json.JsonSerializer.Deserialize<ValidationResponse>(text, Json)!, JsonNode.Parse(text)!);
    }

    private static string DocxText(byte[] docx)
    {
        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        return package.MainDocumentPart!.Document.Body!.InnerText;
    }

    // ------------------------------------------------------------ Word

    [Fact]
    public async Task Word_Findings_Issues_AndSummaryDetails_CarryCriticality()
    {
        var (result, json) = await ValidateWord("przyklad_pismo_niezgodne.docx", "wcag/2.1", "firmowy/2.0");

        // Pole jest w JSON przy każdym zgłoszeniu, jako nazwa enumu i polska etykieta.
        var first = json["findings"]![0]!;
        Assert.Contains(first["criticality"]!.GetValue<string>(), new[] { "Critical", "High", "Medium", "Low" });
        Assert.Contains(first["criticalityLabel"]!.GetValue<string>(), Labels);
        Assert.NotNull(json["issues"]![0]!["criticality"]);

        Assert.All(result.Findings, f =>
        {
            Assert.Equal(Criticalities.Label(f.Criticality), f.CriticalityLabel);
            // Spójność z wagą: błąd = krytyczny albo wysoki, ostrzeżenie = średni, informacja = niski.
            Assert.True(f.Severity switch
            {
                IssueSeverity.Error => f.Criticality >= IssueCriticality.High,
                IssueSeverity.Warning => f.Criticality == IssueCriticality.Medium,
                _ => f.Criticality == IssueCriticality.Low,
            }, f.Code);
        });
        Assert.Equal(IssueCriticality.Critical, result.Findings.First(f => f.Code == IssueCodes.ImageMissingAltText).Criticality);
        Assert.Equal(IssueCriticality.Critical, result.Findings.First(f => f.Code == IssueCodes.HiddenTextLowContrast).Criticality);
        Assert.Equal(IssueCriticality.High, result.Findings.First(f => f.Code == IssueCodes.EmptyHeading).Criticality);
        // Wymagana reguła układu standardu 2.0: wysoki (wyjątek), nie krytyczny.
        Assert.Equal(IssueCriticality.High, result.Findings.First(f => f.Code == IssueCodes.InvalidMargins && f.Standard == "firmowy/2.0").Criticality);

        // Liczniki jak „counts”: po zgłoszeniach, nie po wystąpieniach.
        Assert.Equal(CriticalityCountsDto.From(CriticalityCounts.Of(result.Issues.Select(i => i.Criticality))), result.Criticality);
        Assert.Equal(result.Counts.Errors, result.Criticality.Critical + result.Criticality.High);
        Assert.Equal(result.Counts.Warnings, result.Criticality.Medium);
        Assert.Equal(result.Counts.Infos, result.Criticality.Low);

        var details = result.SummaryTable.SelectMany(s => s.Rows).SelectMany(r => r.Details).ToList();
        Assert.NotEmpty(details);
        Assert.All(details, d => Assert.Equal(Criticalities.Label(d.Criticality), d.CriticalityLabel));
        Assert.Equal(IssueCriticality.Critical, details.First(d => d.Code == IssueCodes.ImageMissingAltText).Criticality);
    }

    [Fact]
    public async Task Word_FindingsOrder_IsUnchanged_SeverityThenCategoryThenCode()
    {
        var (result, _) = await ValidateWord("przyklad_pismo_niezgodne.docx", "wcag/2.1", "firmowy/2.0");

        // Kolejność listy nie zależy od krytyczności: waga malejąco (błędy, ostrzeżenia, informacje), jak dotąd.
        Assert.Equal(result.Findings.OrderByDescending(f => f.Severity).Select(f => f.Index), result.Findings.Select(f => f.Index));
        Assert.Equal(Enumerable.Range(0, result.Findings.Count), result.Findings.Select(f => f.Index));
    }

    [Fact]
    public async Task Word_Score_HasValueDisclaimerPartsPerStandard_AndMatchesSummaryTable()
    {
        var (result, json) = await ValidateWord("przyklad_pismo_niezgodne.docx", "wcag/2.1", "firmowy/2.0");

        var score = result.Score!;
        Assert.Equal("Wskaźnik zgodności z wybranymi standardami (automatyczny)", score.Label);
        Assert.Equal(27, score.Value);
        Assert.Equal("27 na 100", score.ValueText);
        Assert.Equal(Disclaimer, score.Disclaimer);
        Assert.Equal(Disclaimer, json["score"]!["disclaimer"]!.GetValue<string>());
        Assert.Contains("krytyczny 4, wysoki 3, średni 2, niski 1", score.Formula);
        Assert.Equal(new ScoreWeightsDto(4, 3, 2, 1, 1, 0.5, 0), score.Weights);
        Assert.Equal(new ScoreTotalsDto(47, 7, 16, 24, 14, 133, 36), score.Totals);
        Assert.Equal([("wcag/2.1", 42), ("firmowy/2.0", 13)], score.Parts.Select(p => (p.Key, p.Value!.Value)));

        // Rozbicie odtwarza liczbę: Σ waga·mnożnik / Σ waga po pozycjach policzonych.
        var counted = score.Parts.SelectMany(p => p.Items).Where(i => i.Outcome != ScoreOutcome.Excluded).ToList();
        Assert.Equal(score.Totals.WeightTotal, counted.Sum(i => i.Weight));
        Assert.Equal(score.Totals.WeightEarned, counted.Sum(i => i.Weight * i.Credit));
        Assert.Equal(score.Value, (int)Math.Round(100.0 * score.Totals.WeightEarned / score.Totals.WeightTotal, MidpointRounding.AwayFromZero));

        // Pozycje wskaźnika to wiersze tabeli podsumowania z tym samym stanem.
        foreach (var part in score.Parts)
        {
            var rows = result.SummaryTable.Where(s => s.Standard == part.Key && s.Section != "Inne").SelectMany(s => s.Rows).ToDictionary(r => r.Id);
            Assert.All(part.Items.Where(i => rows.ContainsKey(i.Id)), item => Assert.Equal(rows[item.Id].Status switch
            {
                CheckStatus.ManualReview => ScoreOutcome.Excluded,
                CheckStatus.Error => ScoreOutcome.Failed,
                CheckStatus.Warning => ScoreOutcome.Warned,
                _ => ScoreOutcome.Passed,
            }, item.Outcome));
            Assert.Equal(rows.Count, part.Items.Count(i => rows.ContainsKey(i.Id)));
            Assert.All(part.Items.Where(i => i.Outcome != ScoreOutcome.Excluded), i =>
            {
                Assert.Equal(Criticalities.Weight(i.Criticality!.Value), i.Weight);
                Assert.Equal(Criticalities.Label(i.Criticality!.Value), i.CriticalityLabel);
            });
        }
    }

    [Fact]
    public async Task Word_CleanDocument_Scores100_ButStillCarriesTheDisclaimer()
    {
        var (result, _) = await ValidateWord("przyklad_pismo_zgodne.docx", "wcag/2.1", "firmowy/2.0");

        Assert.Equal(100, result.Score!.Value);
        Assert.Equal(Disclaimer, result.Score.Disclaimer);
        Assert.Equal(14, result.Score.Totals.Excluded);
    }

    [Theory]
    [InlineData("docx")]
    [InlineData("pdf")]
    public async Task Word_Export_ContainsScoreDisclaimerBreakdownAndCriticality(string format)
    {
        var (result, _) = await ValidateWord("przyklad_pismo_niezgodne.docx", "wcag/2.1", "firmowy/2.0");

        var response = await _client.PostAsJsonAsync($"/api/wcag-documents/reports/{result.ReportId}/export?format={format}", new ExportReportRequest { IncludePreviews = false });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadAsByteArrayAsync();
        if (format == "pdf")
        {
            // PDF powstaje z tego samego DOCX (schemat stron) – treść sprawdzamy na DOCX; tu tylko, że się wygenerował.
            Assert.StartsWith("%PDF-", System.Text.Encoding.ASCII.GetString(content, 0, 5));
            return;
        }

        var text = DocxText(content);
        Assert.Contains("Wskaźnik zgodności z wybranymi standardami (automatyczny): 27 na 100.", text);
        Assert.Contains(Disclaimer, text);
        Assert.Contains("Wskaźnik automatyczny według standardów", text);
        Assert.Contains("Jak to policzono.", text);
        Assert.Contains("Suma wag: 36 z 133.", text);
        Assert.Contains("Zgłoszenia według krytyczności: krytyczny: 5, wysoki: 42, średni: 31, niski: 5.", text);
        Assert.Contains("Krytyczność", text);
        // Pokrycie i zastrzeżenie stoją bezpośrednio po wartości wskaźnika, na stronie 1; rozbicie – w załączniku B.
        Assert.Contains("27 na 100." + ScoreLabels.Coverage(result.Score!.Totals, excel: false) + Disclaimer, text);
        Assert.Matches(@"27 na 100\.Policzono \d+ z \d+ kontroli; \d+ wymagaj?ą? sprawdzenia przez człowieka\.", text);
        Assert.True(text.IndexOf(Disclaimer, StringComparison.Ordinal) < text.IndexOf("Co poprawić w pierwszej kolejności", StringComparison.Ordinal));
        Assert.True(text.IndexOf("Jak to policzono.", StringComparison.Ordinal) > text.IndexOf("Załącznik B.", StringComparison.Ordinal));
        Assert.DoesNotContain("zgodność z WCAG: ", text, StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------ Excel

    public static IEnumerable<object[]> Fixtures() => XlsxSnapshotCases.All();

    [Theory]
    [MemberData(nameof(Fixtures))]
    public async Task Excel_Findings_CarryCriticality_AndScoreNeverClaimsConformance(string fixture, string version)
    {
        var response = await _client.PostAsync(Validate, Form(Fixture(fixture), FixtureFile(fixture), ("wcagVersion", version)));
        var text = await response.Content.ReadAsStringAsync();
        var result = System.Text.Json.JsonSerializer.Deserialize<WorkbookValidationResponse>(text, Json)!;

        Assert.All(result.Findings, f =>
        {
            Assert.Equal(Criticalities.Label(f.Criticality), f.CriticalityLabel);
            Assert.True(f.Severity switch
            {
                XlsxSeverity.Error => f.Criticality >= IssueCriticality.High,
                XlsxSeverity.Warning => f.Criticality == IssueCriticality.Medium,
                _ => f.Criticality == IssueCriticality.Low,
            }, f.Code);
            if (f.Severity == XlsxSeverity.Error && f.Code != "XL-CHART-ALT")
            {
                Assert.Equal(f.Wcag.Any(w => w.Level == "A") ? IssueCriticality.Critical : IssueCriticality.High, f.Criticality);
            }
        });
        Assert.Equal(result.Counts.Errors, result.Criticality.Critical + result.Criticality.High);
        Assert.Equal(result.Counts.Warnings, result.Criticality.Medium);
        Assert.Equal(result.Counts.NeedsReview + result.Counts.Info, result.Criticality.Low);
        // Kolejność zgłoszeń bez zmian: waga (błąd → informacja).
        Assert.Equal(result.Findings.OrderBy(f => f.Severity).Select(f => f.Index), result.Findings.Select(f => f.Index));

        var score = result.Score!;
        Assert.Equal("Wskaźnik automatyczny", score.Label);
        Assert.Equal(Disclaimer, score.Disclaimer);
        var part = Assert.Single(score.Parts);
        Assert.Equal(result.Profile.ProfileName, part.Name);
        Assert.Equal(result.Criteria.Select(c => c.Sc), part.Items.Select(i => i.Id));
        Assert.All(part.Items, i => Assert.Equal(i.Level == "A" ? 4 : 3, i.Weight));
        Assert.Equal(result.Criteria.Count(c => c.Status == XlsxCriterionStatus.Failed), score.Totals.Failed);
        Assert.Equal(result.Criteria.Count(c => c.Status == XlsxCriterionStatus.NoIssuesDetected), score.Totals.Passed);
        Assert.Equal(result.Criteria.Count, score.Totals.Counted + score.Totals.Excluded);
        if (score.Totals.Counted == 0)
        {
            // Brak kryteriów ocenionych automatycznie: brak danych, nie 100; pole „value” jest pominięte.
            Assert.Null(score.Value);
            Assert.Equal("brak danych", score.ValueText);
            var scoreJson = JsonNode.Parse(text)!["score"]!.AsObject();
            Assert.False(scoreJson.ContainsKey("value"));
            Assert.False(scoreJson["parts"]![0]!.AsObject().ContainsKey("value"));
        }
        else
        {
            Assert.Equal($"{score.Value} na 100", score.ValueText);
        }

        // Teksty wskaźnika nie sugerują zgodności (te same reguły co dla całego raportu Excela).
        Assert.DoesNotMatch(ConformanceClaim(), string.Join(" ", score.Label, score.ValueText, score.Formula, string.Join(" ", part.Items.Select(i => i.OutcomeLabel))));
        Assert.DoesNotMatch(ConformanceClaimInReport(), score.Disclaimer);
        Assert.DoesNotContain("%", score.ValueText);
    }

    [Fact]
    public async Task Excel_Export_ContainsScoreDisclaimerAndCriticality_WithoutConformanceClaims()
    {
        var result = await Body<WorkbookValidationResponse>(await _client.PostAsync(Validate, Form(Fixture("nontext"), FixtureFile("nontext"))));
        Assert.NotNull(result.Score!.Value);

        var response = await _client.PostAsJsonAsync(Export(result.ReportId!, "docx"), new ExportWorkbookReportRequest());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = DocxText(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains($"Wskaźnik automatyczny: {result.Score.Value} na 100." + ScoreLabels.Coverage(result.Score.Totals, excel: true) + Disclaimer, text);
        Assert.Matches(@"na 100\.Policzono \d+ z \d+ kryteriów; \d+ wymagaj?ą? oceny ręcznej, nie dotycz", text);
        Assert.Contains("Kryteria policzone we wskaźniku automatycznym", text);
        Assert.Contains("Jak to policzono.", text);
        Assert.Contains("Zgłoszenia według krytyczności", text);
        Assert.Contains("Krytyczność: ", text);
        // Wartość i zastrzeżenie stoją na stronie 1 (przed listą „co poprawić”), rozbicie – w załączniku B.
        Assert.True(text.IndexOf(Disclaimer, StringComparison.Ordinal) < text.IndexOf("Co poprawić w pierwszej kolejności", StringComparison.Ordinal));
        Assert.True(text.IndexOf("Jak to policzono.", StringComparison.Ordinal) > text.IndexOf("Załącznik B.", StringComparison.Ordinal));
        Assert.DoesNotMatch(ConformanceClaimInReport(), text);
        // Najmocniejsze zdanie raportu pozostaje zdaniem podsumowania z biblioteki.
        Assert.Contains(result.Summary, text);
    }
}
