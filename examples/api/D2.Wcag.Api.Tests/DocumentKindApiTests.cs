using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using D2.Wcag.Api.Contracts;
using D2.Wcag.Standards;
using D2.Wcag.Tests;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using static D2.Wcag.Api.Tests.ApiTestHost;

namespace D2.Wcag.Api.Tests;

// Rodzaj dokumentu w API: pole formularza documentKind (template | final) przy walidacji i naprawie, echo w odpowiedzi,
// tabela podsumowania dla dokumentu finalnego oraz „Rodzaj dokumentu: …” w eksporcie raportu i w kopii z komentarzami.
public class DocumentKindApiTests : IClassFixture<DefaultApiTestHost>
{
    private const string Base = "/api/wcag-documents";

    private static readonly string[] FinalCodes =
    [
        FinalDocumentCodes.VariantMarker, FinalDocumentCodes.Variable, FinalDocumentCodes.SampleMark, FinalDocumentCodes.TemplateColor,
    ];

    private readonly HttpClient _client;

    public DocumentKindApiTests(DefaultApiTestHost host)
    {
        _client = host.CreateClient();
    }

    private Task<HttpResponseMessage> Post(string fixture, string? kind, params string[] standards) =>
        _client.PostAsync($"{Base}/validate", Form(SnapshotCases.Load(fixture), fixture + ".docx", Fields(kind, standards)));

    private static (string Name, string Value)[] Fields(string? kind, string[] standards) =>
        [.. standards.Select(s => ("standards", s)), .. kind is null ? Array.Empty<(string, string)>() : [("documentKind", kind)]];

    private async Task<(ValidationResponse Response, JsonNode Json)> Validate(string fixture, string? kind, params string[] standards)
    {
        var response = await Post(fixture, kind, standards);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        return (System.Text.Json.JsonSerializer.Deserialize<ValidationResponse>(text, Json)!, JsonNode.Parse(text)!);
    }

    // Wiersze tabel raportu jako „komórka | komórka | …” (tabela „Sprawdzany plik” na stronie 1 i tabele kontroli).
    private async Task<List<string>> ExportedTableRows(string? reportId)
    {
        var response = await _client.PostAsJsonAsync($"{Base}/reports/{reportId}/export?format=docx", new ExportReportRequest { IncludePreviews = false });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var package = WordprocessingDocument.Open(new MemoryStream(await response.Content.ReadAsByteArrayAsync()), false);
        return package.MainDocumentPart!.Document.Body!.Descendants<TableRow>()
            .Select(r => string.Join(" | ", r.Elements<TableCell>().Select(c => c.InnerText)))
            .ToList();
    }

    private async Task<List<string>> Comments(string? reportId)
    {
        var response = await _client.PostAsync($"{Base}/reports/{reportId}/commented-document", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var package = WordprocessingDocument.Open(new MemoryStream(await response.Content.ReadAsByteArrayAsync()), false);
        return package.MainDocumentPart!.WordprocessingCommentsPart!.Comments.Elements<Comment>()
            .Select(c => string.Join("\n", c.Elements<Paragraph>().Select(p => p.InnerText)))
            .ToList();
    }

    [Fact]
    public async Task WithoutTheField_TheDocumentIsATemplate_AndTheResponseIsUnchanged()
    {
        var (response, json) = await Validate("clean", null, "firmowy/2.0");

        Assert.Null(response.DocumentKind);
        Assert.False(json.AsObject().ContainsKey("documentKind"));
        Assert.Equal(ValidationOutcome.Valid, response.Status);
        Assert.Empty(response.Findings);
        Assert.Contains(response.SummaryTable.SelectMany(s => s.Rows), r => r.Id == "g14");
    }

    [Theory]
    [InlineData("template")]
    [InlineData("Template")]
    [InlineData(" template ")]
    public async Task ExplicitTemplate_GivesTheSameResult_AndIsEchoed(string value)
    {
        var (implicitKind, _) = await Validate("clean", null, "firmowy/2.0");
        var (response, json) = await Validate("clean", value, "firmowy/2.0");

        Assert.Equal("template", json["documentKind"]!.GetValue<string>());
        Assert.Equal(implicitKind.Status, response.Status);
        Assert.Equal(implicitKind.Summary, response.Summary);
        Assert.Equal(implicitKind.Findings.Select(f => f.Code), response.Findings.Select(f => f.Code));
        Assert.Equal(implicitKind.SummaryTable.SelectMany(s => s.Rows).Select(r => r.Id), response.SummaryTable.SelectMany(s => s.Rows).Select(r => r.Id));
    }

    [Fact]
    public async Task Final_ReportsTemplateLeftoversAsErrors_InCorporate20()
    {
        var (response, json) = await Validate("clean", "final", "firmowy/2.0");

        Assert.Equal("final", json["documentKind"]!.GetValue<string>());
        Assert.Equal(ValidationOutcome.Invalid, response.Status);
        Assert.Equal(
            [FinalDocumentCodes.SampleMark, FinalDocumentCodes.Variable, FinalDocumentCodes.VariantMarker],
            response.Issues.Select(i => i.Code).Order(StringComparer.Ordinal));
        Assert.All(response.Findings, f =>
        {
            Assert.Equal(IssueSeverity.Error, f.Severity);
            Assert.Equal((SpecStatus.Required, "WYMAGANE"), (f.Status, f.StatusLabel));
            Assert.Equal("firmowy/2.0", f.Standard);
            Assert.StartsWith("1. ", f.Fix);
            Assert.False(f.Fixable);
            Assert.Empty(f.Criteria);
            Assert.NotNull(f.Location);
        });
        // 3 znaczniki + 5 zapisów zmiennych (każdy z zakresem znaków) + napis WZÓR w nagłówku strony.
        Assert.Equal(9, response.Findings.Count);
        Assert.Equal(8, response.Findings.Count(f => f.Location!.Range is not null));
        Assert.Contains(response.Findings, f => f.Code == FinalDocumentCodes.SampleMark && f.Location!.Story == "header/0");
        Assert.Equal("Znacznik wariantu w dokumencie finalnym", response.Findings.First(f => f.Code == FinalDocumentCodes.VariantMarker).Label);

        // Tabela podsumowania: sekcja „Dokument finalny” zamiast „Warianty i oznaczenia” (G-14, G-16).
        var rows = response.SummaryTable.Where(s => s.Section == FinalDocumentStandard.Section).SelectMany(s => s.Rows).ToList();
        Assert.Equal(["final-variants", "final-variables", "final-sample-mark", "final-template-colors"], rows.Select(r => r.Id));
        Assert.Equal([CheckStatus.Error, CheckStatus.Error, CheckStatus.Error, CheckStatus.Passed], rows.Select(r => r.Status));
        Assert.Equal(5, rows[1].Details.Single().Occurrences);
        Assert.DoesNotContain(response.SummaryTable, s => s.Section == "Warianty i oznaczenia" || s.Section == "Inne");
        Assert.DoesNotContain(response.SummaryTable.SelectMany(s => s.Rows), r => r.Id is "g14" or "g16");
    }

    [Fact]
    public async Task Final_WithDefaultStandards_AddsTheFinalDocumentSet()
    {
        var (template, _) = await Validate("final-leftovers", null);
        var (response, _) = await Validate("final-leftovers", "final");

        Assert.Equal(["wcag/2.1", "firmowy/1.9", FinalDocumentStandard.StandardKey], response.Standards.Select(s => s.Key));
        var leftovers = response.Findings.Where(f => f.Standard == FinalDocumentStandard.StandardKey).ToList();
        Assert.Equal(
            [FinalDocumentCodes.SampleMark, FinalDocumentCodes.Variable, FinalDocumentCodes.VariantMarker],
            leftovers.Select(f => f.Code).Distinct().Order(StringComparer.Ordinal));
        Assert.All(leftovers, f => Assert.Equal("Dokument finalny: pozostałości szablonu", f.StandardName));
        Assert.DoesNotContain(response.Findings, f => f.Code == FinalDocumentCodes.TemplateColor);

        var section = Assert.Single(response.SummaryTable, s => s.Standard == FinalDocumentStandard.StandardKey);
        Assert.Equal(FinalDocumentStandard.Section, section.Section);
        Assert.Equal([CheckStatus.Error, CheckStatus.Error, CheckStatus.Error], section.Rows.Select(r => r.Status));

        // Pozostałe standardy i raport kryteriów WCAG bez zmian względem szablonu.
        Assert.Equal(template.Findings.Select(f => (f.Standard, f.Code)), response.Findings.Where(f => f.Standard != FinalDocumentStandard.StandardKey).Select(f => (f.Standard, f.Code)));
        Assert.Equal(template.Wcag!.Criteria.Select(c => (c.Id, c.Status)), response.Wcag!.Criteria.Select(c => (c.Id, c.Status)));
        Assert.DoesNotContain(template.Standards, s => s.Key == FinalDocumentStandard.StandardKey);
    }

    [Fact]
    public async Task Final_CleanFinalLetter_IsValid_AndTheSummaryShowsPassedChecks()
    {
        var (response, _) = await Validate("final-clean", "final", "firmowy/2.0");

        Assert.Equal(ValidationOutcome.Valid, response.Status);
        Assert.Empty(response.Findings);
        var rows = response.SummaryTable.Where(s => s.Section == FinalDocumentStandard.Section).SelectMany(s => s.Rows).ToList();
        Assert.Equal(4, rows.Count);
        Assert.All(rows, r => Assert.Equal(CheckStatus.Passed, r.Status));
    }

    [Theory]
    [InlineData("szablon")]
    [InlineData("finalny")]
    [InlineData("1")]
    [InlineData("template,final")]
    public async Task UnknownKind_Returns400_WithPolishMessage(string value)
    {
        var response = await Post("clean", value, "firmowy/2.0");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await Body<Microsoft.AspNetCore.Mvc.ProblemDetails>(response);
        Assert.Equal(400, problem.Status);
        Assert.Equal("Nieznany rodzaj dokumentu.", problem.Title);
        Assert.Equal($"Nieznany rodzaj dokumentu „{value}”. Dozwolone wartości: template (szablon), final (dokument finalny).", problem.Detail);
    }

    [Fact]
    public async Task EmptyKind_IsTreatedAsOmitted()
    {
        var (response, json) = await Validate("clean", "", "firmowy/2.0");

        Assert.False(json.AsObject().ContainsKey("documentKind"));
        Assert.Equal(ValidationOutcome.Valid, response.Status);
    }

    [Fact]
    public async Task ExportedReport_StatesTheKind_WhenTheRequestGaveIt()
    {
        var (omitted, _) = await Validate("clean", null, "firmowy/2.0");
        var (template, _) = await Validate("clean", "template", "firmowy/2.0");
        var (final, _) = await Validate("clean", "final", "firmowy/2.0");

        // Raport zawsze podaje rodzaj dokumentu; żądanie bez pola to szablon – bez dopisku „(domyślnie)”, bo ekran
        // wysyła pole tylko dla dokumentu finalnego, a zawsze pokazuje zaznaczoną opcję.
        Assert.Contains("Rodzaj dokumentu | szablon", await ExportedTableRows(omitted.ReportId));
        Assert.DoesNotContain(await ExportedTableRows(omitted.ReportId), row => row.Contains("domyślnie", StringComparison.Ordinal));
        Assert.Contains("Rodzaj dokumentu | szablon", await ExportedTableRows(template.ReportId));
        var rows = await ExportedTableRows(final.ReportId);
        Assert.Contains("Rodzaj dokumentu | dokument finalny", rows);
        Assert.Contains(rows, r => r.StartsWith("Dokument finalny | ", StringComparison.Ordinal));
        // Wiersz stoi w tabeli „Sprawdzany plik” na stronie 1: zaraz po nazwie pliku.
        Assert.StartsWith("Plik | ", rows[rows.IndexOf("Rodzaj dokumentu | dokument finalny") - 1]);

        var pdf = await _client.PostAsJsonAsync($"{Base}/reports/{final.ReportId}/export?format=pdf", new ExportReportRequest { IncludePreviews = false });
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        Assert.StartsWith("%PDF-", System.Text.Encoding.Latin1.GetString(await pdf.Content.ReadAsByteArrayAsync())[..5]);
    }

    [Fact]
    public async Task CommentedDocument_StatesTheKind_InTheFirstComment_WhenTheRequestGaveIt()
    {
        var (omitted, _) = await Validate("clean", null, "firmowy/2.0");
        var (template, _) = await Validate("clean", "template", "firmowy/2.0");
        var (final, _) = await Validate("clean", "final", "firmowy/2.0");

        Assert.DoesNotContain(await Comments(omitted.ReportId), c => c.Contains("Rodzaj dokumentu", StringComparison.Ordinal));

        var templateComment = Assert.Single(await Comments(template.ReportId));
        Assert.StartsWith("Rodzaj dokumentu: szablon.\nBrak uwag po walidacji", templateComment);

        var finalComments = await Comments(final.ReportId);
        Assert.Equal(final.Findings.Count, finalComments.Count);
        Assert.StartsWith("Rodzaj dokumentu: dokument finalny.\n", finalComments[0]);
        Assert.Single(finalComments, c => c.Contains("Rodzaj dokumentu", StringComparison.Ordinal));
        Assert.Contains(finalComments, c => c.Contains("Niewypełniony zapis zmienny w dokumencie finalnym  ·  ", StringComparison.Ordinal) && c.Contains("  ·  kod FIN-VARIABLE", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Fix_RevalidatesWithTheSameKind()
    {
        var form = Form(SnapshotCases.Load("clean"), "clean.docx", ("standards", "firmowy/2.0"), ("documentKind", "final"));

        var response = await _client.PostAsync($"{Base}/fix", form);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var fix = await Body<FixResponse>(response);
        Assert.Equal(("final", "final"), (fix.Before.DocumentKind, fix.After.DocumentKind));
        Assert.Contains(fix.Before.Findings, f => f.Code == FinalDocumentCodes.Variable);
        Assert.Contains(fix.After.Findings, f => f.Code == FinalDocumentCodes.Variable);

        var invalid = await _client.PostAsync($"{Base}/fix", Form(SnapshotCases.Load("clean"), "clean.docx", ("documentKind", "gotowy")));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("Nieznany rodzaj dokumentu.", (await Body<Microsoft.AspNetCore.Mvc.ProblemDetails>(invalid)).Title);
    }

    [Fact]
    public async Task FinalFindings_HavePreviews_ForRangesAndHeader()
    {
        var (final, _) = await Validate("clean", "final", "firmowy/2.0");

        foreach (var finding in final.Findings.Where(f => FinalCodes.Contains(f.Code)))
        {
            var preview = await _client.GetAsync($"{Base}/reports/{final.ReportId}/findings/{finding.Index}/preview");
            Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        }
    }
}
