using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using D2.Wcag.Api.Contracts;
using D2.Wcag.Tests;
using static D2.Wcag.Api.Tests.ApiTestHost;

namespace D2.Wcag.Api.Tests;

// Snapshoty API dla dokumentu finalnego (documentKind=final): tests/snapshots/api/final/{doc}__{profil}.*.
// Osobny katalog – snapshoty szablonu (tests/snapshots/api/*.json, *.txt) zostają bez zmian.
public partial class SnapshotApiTests
{
    public static IEnumerable<object[]> FinalCases() =>
        from document in new[] { "clean", "final-clean", "final-leftovers" }
        from profile in new[] { "firmowy20", "wcag+firmowy19" }
        select new object[] { document, profile };

    [Theory]
    [MemberData(nameof(FinalCases))]
    public async Task FinalValidateAndExport_MatchSnapshots(string document, string profile)
    {
        (string, string)[] fields = [.. SnapshotCases.StandardsOf(profile).Select(s => ("standards", s)), ("documentKind", "final")];

        var response = await _client.PostAsync($"{Base}/validate", Form(SnapshotCases.Load(document), document + ".docx", fields));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        var reportId = json["reportId"]!.GetValue<string>();
        json["reportId"] = "<id>";
        Snapshot.Match($"api/final/{document}__{profile}.validate.json", Pretty(json));

        var docx = await _client.PostAsJsonAsync($"{Base}/reports/{reportId}/export?format=docx", new ExportReportRequest { IncludePreviews = false });
        var pdf = await _client.PostAsJsonAsync($"{Base}/reports/{reportId}/export?format=pdf", new ExportReportRequest { IncludePreviews = false });

        Assert.Equal(HttpStatusCode.OK, docx.StatusCode);
        Assert.Equal(HttpStatusCode.OK, pdf.StatusCode);
        var report = ReportText(await docx.Content.ReadAsByteArrayAsync()) + PdfLine(await pdf.Content.ReadAsByteArrayAsync());
        Snapshot.Match($"api/final/{document}__{profile}.report.txt", report);
    }
}
