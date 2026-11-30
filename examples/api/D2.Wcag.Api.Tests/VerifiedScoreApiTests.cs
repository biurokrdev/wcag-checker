using System.Net;
using System.Net.Http.Json;
using D2.Wcag.Api.Comments;
using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Reports;
using D2.Wcag.Tests;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using static D2.Wcag.Api.Tests.ApiTestHost;

namespace D2.Wcag.Api.Tests;

// Zgłoszenie oznaczone w aplikacji jako zweryfikowane nie liczy się już jako błąd ani ostrzeżenie: wskaźnik
// (POST reports/{id}/score), raport do pobrania i kopia z komentarzami biorą listę zweryfikowanych wystąpień.
public class VerifiedScoreApiTests : IClassFixture<DefaultApiTestHost>
{
    private const string Base = "/api/wcag-documents";

    private readonly HttpClient _client;

    public VerifiedScoreApiTests(DefaultApiTestHost host)
    {
        _client = host.CreateClient();
    }

    private async Task<ValidationResponse> Validate() =>
        await Body<ValidationResponse>(await _client.PostAsync(
            $"{Base}/validate", Form(SnapshotCases.Load("przyklad"), "przyklad.docx", ("standards", "wcag/2.1"), ("standards", "firmowy/2.0"))));

    private async Task<AdjustedScoreResponse> Score(string? reportId, IEnumerable<int>? verified)
    {
        var response = verified is null
            ? await _client.PostAsync($"{Base}/reports/{reportId}/score", null)
            : await _client.PostAsJsonAsync($"{Base}/reports/{reportId}/score", new { verified });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await Body<AdjustedScoreResponse>(response);
    }

    private static string Text(byte[] docx)
    {
        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        return string.Join("\n", package.MainDocumentPart!.Document.Body!.Descendants<Paragraph>().Select(p => p.InnerText));
    }

    [Fact]
    public async Task WithoutVerifiedFindings_TheScoreIsTheSameAsInTheReport()
    {
        var result = await Validate();

        foreach (var verified in new IEnumerable<int>?[] { null, [], [-1, 100_000] })
        {
            var score = await Score(result.ReportId, verified);

            Assert.Equal(0, score.Verified);
            Assert.Equal(result.Score!.Value, score.Score!.Value);
            Assert.Equal(result.Score.Totals, score.Score.Totals);
            Assert.Equal(result.Criticality, score.Criticality);
        }
    }

    [Fact]
    public async Task VerifiedFindings_DoNotCountAsErrorsOrWarnings()
    {
        var result = await Validate();
        var before = result.Score!;
        Assert.True(before.Totals.Failed > 0);

        // Jedno z kilku wystąpień tego samego kodu: kontrola nadal ma błąd, więc wskaźnik się nie zmienia.
        var repeated = result.Findings.GroupBy(f => (f.Standard, f.Code)).First(g => g.Count() > 1 && g.All(f => f.Severity == IssueSeverity.Error));
        var one = await Score(result.ReportId, [repeated.First().Index]);
        Assert.Equal(1, one.Verified);
        Assert.Equal(before.Totals.Failed, one.Score!.Totals.Failed);

        // Wszystkie błędy zweryfikowane: żadna kontrola nie ma już wyniku „błąd”, wskaźnik rośnie, wagi zostają.
        var errors = result.Findings.Where(f => f.Severity == IssueSeverity.Error).Select(f => f.Index).ToList();
        var withoutErrors = await Score(result.ReportId, errors);
        Assert.Equal(0, withoutErrors.Score!.Totals.Failed);
        Assert.Equal(before.Totals.Counted, withoutErrors.Score.Totals.Counted);
        Assert.Equal(before.Totals.WeightTotal, withoutErrors.Score.Totals.WeightTotal);
        Assert.True(withoutErrors.Score.Value > before.Value);
        Assert.Equal(0, withoutErrors.Criticality.Critical);

        // Wszystko zweryfikowane: komplet punktów i puste liczniki krytyczności.
        var all = await Score(result.ReportId, result.Findings.Select(f => f.Index));
        Assert.Equal(100, all.Score!.Value);
        Assert.Equal(0, all.Score.Totals.Failed + all.Score.Totals.Warned);
        Assert.Equal(new CriticalityCountsDto(0, 0, 0, 0), all.Criticality);
    }

    [Fact]
    public async Task UnknownReport_Is404()
    {
        var response = await _client.PostAsJsonAsync($"{Base}/reports/nie-ma/score", new { verified = new[] { 1 } });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ExportedReport_LeavesVerifiedFindingsOutOfTheScoreAndSaysSo()
    {
        var result = await Validate();
        var errors = result.Findings.Where(f => f.Severity == IssueSeverity.Error).Select(f => f.Index).ToList();
        var expected = await Score(result.ReportId, errors);

        async Task<string> Report(IEnumerable<int> verified)
        {
            var response = await _client.PostAsJsonAsync($"{Base}/reports/{result.ReportId}/export?format=docx", new { verified, includePreviews = false });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return Text(await response.Content.ReadAsByteArrayAsync());
        }

        var plain = await Report([]);
        Assert.Contains(result.Score!.ValueText, plain);
        Assert.DoesNotContain("nie obejmują miejsc oznaczonych w aplikacji jako sprawdzone ręcznie", plain);

        var adjusted = await Report(errors);
        Assert.Contains(expected.Score!.ValueText, adjusted);
        Assert.Contains($"nie obejmują miejsc oznaczonych w aplikacji jako sprawdzone ręcznie ({errors.Count}", adjusted);
    }

    [Fact]
    public async Task CommentedDocument_MarksVerifiedFindings()
    {
        var result = await Validate();
        var verified = result.Findings.Take(2).Select(f => f.Index).ToList();

        async Task<List<string>> Comments(object? body)
        {
            var response = body is null
                ? await _client.PostAsync($"{Base}/reports/{result.ReportId}/commented-document", null)
                : await _client.PostAsJsonAsync($"{Base}/reports/{result.ReportId}/commented-document", body);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            using var package = WordprocessingDocument.Open(new MemoryStream(await response.Content.ReadAsByteArrayAsync()), false);
            return package.MainDocumentPart!.WordprocessingCommentsPart!.Comments.Elements<Comment>()
                .Select(c => string.Join("\n", c.Elements<Paragraph>().Select(p => p.InnerText))).ToList();
        }

        // Bez listy (stary klient): żaden komentarz nie jest oznaczony.
        Assert.DoesNotContain(await Comments(null), c => c.Contains(CommentExportService.VerifiedPrefix, StringComparison.Ordinal));

        var marked = await Comments(new { verified });
        // Komentarzy jest tyle samo – zweryfikowane nie znikają, tylko zaczynają tytuł od „Zweryfikowano ręcznie”.
        Assert.Equal(result.Findings.Count, marked.Count(c => c.Contains("Problem: ", StringComparison.Ordinal)));
        Assert.Equal(2, marked.Count(c => c.Split('\n').Any(line => line.StartsWith(CommentExportService.VerifiedPrefix, StringComparison.Ordinal))));
    }
}
