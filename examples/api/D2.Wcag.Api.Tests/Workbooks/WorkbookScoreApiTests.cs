using System.Net;
using System.Net.Http.Json;
using D2.Wcag.Api.Reports;
using D2.Wcag.Api.Workbooks;
using D2.Wcag.Xlsx;
using static D2.Wcag.Api.Tests.ApiTestHost;
using static D2.Wcag.Api.Tests.Workbooks.WorkbookTestData;

namespace D2.Wcag.Api.Tests.Workbooks;

// Wskaźnik skoroszytu z pracą człowieka: odhaczone pytania checklisty (kryterium z kompletem odhaczeń liczy się jako
// spełnione) i zgłoszenia oznaczone jako zweryfikowane (nie liczą się jako błąd ani ostrzeżenie).
public class WorkbookScoreApiTests : IClassFixture<DefaultApiTestHost>
{
    private readonly HttpClient _client;

    public WorkbookScoreApiTests(DefaultApiTestHost host)
    {
        _client = host.CreateClient();
    }

    private async Task<WorkbookValidationResponse> ValidateFixture(string fixture) =>
        await Body<WorkbookValidationResponse>(await _client.PostAsync(Validate, Form(Fixture(fixture), FixtureFile(fixture), ("wcagVersion", "2.2"))));

    private async Task<AdjustedScoreResponse> Score(string reportId, object? body)
    {
        var url = $"/api/wcag-workbooks/reports/{reportId}/score";
        var response = body is null ? await _client.PostAsync(url, null) : await _client.PostAsJsonAsync(url, body);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await Body<AdjustedScoreResponse>(response);
    }

    [Fact]
    public async Task WithoutChecksAndVerifiedFindings_TheScoreIsTheSameAsInTheReport()
    {
        var result = await ValidateFixture("structure");

        foreach (var body in new object?[] { null, new { }, new { checkedManual = new[] { "nie-ma" }, verified = new[] { -1, 100_000 } } })
        {
            var score = await Score(result.ReportId!, body);

            Assert.Equal(0, score.Verified);
            Assert.Equal(result.Score!.Totals, score.Score!.Totals);
            Assert.Equal(result.Score.Formula, score.Score.Formula);
            Assert.Equal(result.Criticality, score.Criticality);
        }
    }

    [Fact]
    public async Task CriterionWithAllChecklistQuestionsTicked_CountsAsMet()
    {
        var result = await ValidateFixture("structure");
        var before = result.Score!;
        // Kryterium do oceny ręcznej, poza wskaźnikiem, z pytaniami na checkliście.
        var criterion = result.Criteria.First(c =>
            c.Status == XlsxCriterionStatus.ManualReview
            && before.Parts.Single().Items.Single(i => i.Id == c.Sc).Outcome == ScoreOutcome.Excluded
            && result.ManualChecks.Any(m => m.Wcag.Any(w => w.Sc == c.Sc)));
        var questions = result.ManualChecks.Where(m => m.Wcag.Any(w => w.Sc == criterion.Sc)).Select(m => m.Id).ToList();

        // Część pytań: kryterium zostaje poza wskaźnikiem (gdy ma więcej niż jedno pytanie).
        if (questions.Count > 1)
        {
            var partial = await Score(result.ReportId!, new { checkedManual = questions.Take(1) });
            Assert.Equal(ScoreOutcome.Excluded, partial.Score!.Parts.Single().Items.Single(i => i.Id == criterion.Sc).Outcome);
        }

        var all = await Score(result.ReportId!, new { checkedManual = questions });
        var item = all.Score!.Parts.Single().Items.Single(i => i.Id == criterion.Sc);
        Assert.Equal(ScoreOutcome.Passed, item.Outcome);
        Assert.True(all.Score.Totals.Counted > before.Totals.Counted);
        Assert.True(all.Score.Totals.Passed > before.Totals.Passed);
        Assert.Contains("Uwzględniono odhaczone pytania checklisty", all.Score.Formula);

        // Wszystkie pytania checklisty: żadne kryterium z pytaniami nie zostaje poza wskaźnikiem przez brak odhaczenia.
        var everything = await Score(result.ReportId!, new { checkedManual = result.ManualChecks.Select(m => m.Id) });
        Assert.True(everything.Score!.Totals.Counted >= all.Score.Totals.Counted);
    }

    [Fact]
    public async Task VerifiedFindings_DoNotCountAsErrors_AndLeaveTheCriticalityCounts()
    {
        var result = await ValidateFixture("structure");
        var before = result.Score!;
        Assert.True(before.Totals.Failed > 0);
        var errors = result.Findings.Where(f => f.Severity == XlsxSeverity.Error).Select(f => f.Index).ToList();

        var score = await Score(result.ReportId!, new { verified = errors });

        Assert.Equal(errors.Count, score.Verified);
        Assert.Equal(0, score.Score!.Totals.Failed);
        Assert.Equal(before.Totals.WeightTotal - WeightOfExcludedAgain(before, score.Score), score.Score.Totals.WeightTotal);
        Assert.True(
            score.Criticality.Critical + score.Criticality.High + score.Criticality.Medium + score.Criticality.Low
            == result.Criticality.Critical + result.Criticality.High + result.Criticality.Medium + result.Criticality.Low - errors.Count);
        Assert.Contains("Pominięto zgłoszenia oznaczone jako zweryfikowane ręcznie", score.Score.Formula);
    }

    // Kryterium, którego błędy zweryfikowano, a pytań checklisty nie odhaczono, wraca do „oceny ręcznej” (poza wskaźnik):
    // suma wag maleje o wagi takich kryteriów.
    private static int WeightOfExcludedAgain(Contracts.ScoreDto before, Contracts.ScoreDto after)
    {
        var was = before.Parts.Single().Items.ToDictionary(i => i.Id);
        return after.Parts.Single().Items.Where(i => i.Outcome == ScoreOutcome.Excluded && was[i.Id].Outcome != ScoreOutcome.Excluded).Sum(i => i.Weight);
    }

    [Fact]
    public async Task ExportedReport_UsesTheSameScore()
    {
        var result = await ValidateFixture("structure");
        var body = new { checkedManual = result.ManualChecks.Select(m => m.Id), verified = result.Findings.Select(f => f.Index) };
        var expected = await Score(result.ReportId!, body);
        Assert.NotEqual(result.Score!.ValueText, expected.Score!.ValueText);

        var response = await _client.PostAsJsonAsync(Export(result.ReportId!, "docx"), body);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var package = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(await response.Content.ReadAsByteArrayAsync()), false);
        var text = package.MainDocumentPart!.Document.Body!.InnerText;
        Assert.Contains(expected.Score.ValueText, text);
        Assert.Contains("Uwzględniono odhaczone pytania checklisty", text);
    }

    [Fact]
    public async Task UnknownReport_Is404()
    {
        var response = await _client.PostAsync("/api/wcag-workbooks/reports/nie-ma/score", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
