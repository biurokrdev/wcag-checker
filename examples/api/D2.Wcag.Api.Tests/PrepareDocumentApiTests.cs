using System.Net;
using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Prepare;
using D2.Wcag.Docx;
using D2.Wcag.Tests;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Mvc;
using static D2.Wcag.Api.Tests.ApiTestHost;

namespace D2.Wcag.Api.Tests;

// „Przygotuj dokument”: POST prepare – Galeria stylów zawsze, reszta według ustawień z żądania (nazwa firmy, tytuł,
// tekst stopki, metadane, stopka, marginesy, bezpieczne poprawki).
public class PrepareDocumentApiTests : IClassFixture<DefaultApiTestHost>
{
    private const string Base = "/api/wcag-documents";

    private readonly HttpClient _client;

    public PrepareDocumentApiTests(DefaultApiTestHost host)
    {
        _client = host.CreateClient();
    }

    // Dokument bez tytułu, autora i stopki, z szerokimi marginesami i wyjustowanym akapitem.
    private static byte[] Untidy() => new DocxBuilder { Title = null, Author = null, WithFooter = false, MarginTwips = 1440 }
        .Heading(1, "Regulamin")
        .Add(new Paragraph(new ParagraphProperties(new Justification { Val = JustificationValues.Both }), new Run(new Text("Akapit wyjustowany."))))
        .Build();

    private async Task<PrepareDocumentResponse> Prepare(byte[] document, params (string Name, string Value)[] fields)
    {
        var response = await _client.PostAsync($"{Base}/prepare", Form(document, "regulamin.docx", fields));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return await Body<PrepareDocumentResponse>(response);
    }

    private static T Read<T>(PrepareDocumentResponse response, Func<WordprocessingDocument, T> read)
    {
        using var package = WordprocessingDocument.Open(new MemoryStream(Convert.FromBase64String(response.DocumentBase64)), false);
        return read(package);
    }

    private static string FooterText(WordprocessingDocument package) =>
        string.Join("|", package.MainDocumentPart!.FooterParts.Select(f => string.Join("/", f.Footer.Elements<Paragraph>().Select(p => p.InnerText))));

    [Fact]
    public async Task WithoutOptions_OnlyTheStyleGalleryIsAdded()
    {
        var original = Untidy();

        var prepared = await Prepare(original);

        Assert.Equal("regulamin_przygotowany.docx", prepared.FileName);
        Assert.Equal(WcagStyleGalleryWriter.StyleNames.Count, prepared.Added);
        Assert.Equal(["Dodano style standardu do Galerii stylów (18)."], prepared.Changes);
        Assert.Equal("Example Company S. A.", prepared.Institution);
        string Main(byte[] bytes)
        {
            using var package = WordprocessingDocument.Open(new MemoryStream(bytes), false);
            return package.MainDocumentPart!.Document.OuterXml + "|" + package.PackageProperties.Title + "|" + package.PackageProperties.Creator;
        }

        Assert.Equal(Main(original), Main(Convert.FromBase64String(prepared.DocumentBase64)));
    }

    [Fact]
    public async Task Metadata_UsesTheCompanyNameAndTitleFromTheSettings()
    {
        var prepared = await Prepare(Untidy(), ("metadata", "true"), ("institution", "SUN Leasing Sp. z o.o."), ("title", "Regulamin promocji"));

        Assert.Equal("SUN Leasing Sp. z o.o.", prepared.Institution);
        Assert.Equal("Regulamin promocji. SUN Leasing Sp. z o.o.", Read(prepared, p => p.PackageProperties.Title));
        Assert.Equal("SUN Leasing Sp. z o.o.", Read(prepared, p => p.PackageProperties.Creator));
        Assert.Contains("Wpisano tytuł „Regulamin promocji”.", prepared.Changes);
        // Bez pozostałych opcji stopka, marginesy i wyjustowanie zostają.
        Assert.Equal("", Read(prepared, FooterText));
        Assert.Contains("w:val=\"both\"", Read(prepared, p => p.MainDocumentPart!.Document.OuterXml));
    }

    [Fact]
    public async Task Footer_GetsThePageNumberAndTheTextFromTheSettings_Once()
    {
        var prepared = await Prepare(Untidy(), ("footer", "true"), ("footerText", "SUN Leasing Sp. z o.o., ul. Przykładowa 1, Warszawa"));

        var footer = Read(prepared, FooterText);
        Assert.StartsWith("SUN Leasing Sp. z o.o., ul. Przykładowa 1, Warszawa/", footer);
        Assert.Contains(" PAGE ", Read(prepared, p => p.MainDocumentPart!.FooterParts.Single().Footer.OuterXml));
        Assert.Contains("Do stopki dopisano „SUN Leasing Sp. z o.o., ul. Przykładowa 1, Warszawa”.", prepared.Changes);

        // Ponowne przygotowanie tego samego pliku niczego nie dubluje.
        var again = await Prepare(Convert.FromBase64String(prepared.DocumentBase64), ("footer", "true"), ("footerText", "SUN Leasing Sp. z o.o., ul. Przykładowa 1, Warszawa"));
        Assert.Equal(footer, Read(again, FooterText));
        Assert.Empty(again.Changes);
        Assert.Equal(0, again.Added);
    }

    [Fact]
    public async Task MarginsAndSafeFixes_AreAppliedOnlyWhenChosen()
    {
        var prepared = await Prepare(Untidy(), ("margins", "true"), ("safeFixes", "true"));

        var xml = Read(prepared, p => p.MainDocumentPart!.Document.OuterXml);
        Assert.DoesNotContain("w:val=\"both\"", xml);
        Assert.Contains("w:top=\"720\"", xml);
        Assert.Null(Read(prepared, p => p.PackageProperties.Title));
    }

    [Fact]
    public async Task PreparedDocument_PassesTheChecksCoveredByTheOptions_WithTheSameCompanyName()
    {
        var prepared = await Prepare(Untidy(), ("metadata", "true"), ("footer", "true"), ("margins", "true"), ("safeFixes", "true"), ("institution", "SUN Leasing Sp. z o.o."));

        var response = await _client.PostAsync($"{Base}/validate", Form(Convert.FromBase64String(prepared.DocumentBase64), prepared.FileName,
            ("standards", "wcag/2.1"), ("standards", "firmowy/2.0"), ("institution", "SUN Leasing Sp. z o.o.")));
        var codes = (await Body<ValidationResponse>(response)).Findings.Select(f => f.Code).ToHashSet();

        Assert.DoesNotContain(IssueCodes.TitleMissing, codes);
        Assert.DoesNotContain(IssueCodes.TitleSuffixInvalid, codes);
        Assert.DoesNotContain(IssueCodes.AuthorNotInstitution, codes);
        Assert.DoesNotContain(IssueCodes.FooterMissing, codes);
        Assert.DoesNotContain(IssueCodes.PageNumbersMissing, codes);
        Assert.DoesNotContain(IssueCodes.InvalidMargins, codes);
        Assert.DoesNotContain(IssueCodes.JustificationForbidden, codes);

        // Ta sama kopia sprawdzana z nazwą z konfiguracji: autor i dopisek w tytule są wtedy niezgodne.
        var other = await _client.PostAsync($"{Base}/validate", Form(Convert.FromBase64String(prepared.DocumentBase64), prepared.FileName,
            ("standards", "firmowy/2.0")));
        Assert.Contains(IssueCodes.AuthorNotInstitution, (await Body<ValidationResponse>(other)).Findings.Select(f => f.Code));
    }

    // Sprawdzanie z tymi samymi ustawieniami co przygotowanie: tytuł i tekst stopki są porównywane z dokumentem.
    [Fact]
    public async Task Check_ComparesTheTitleAndFooterTextFromTheSettings_AndThePreparedCopyPasses()
    {
        (string, string)[] settings = [("institution", "SUN Leasing Sp. z o.o."), ("title", "Regulamin promocji"), ("footerText", "SUN Leasing, Warszawa")];

        async Task<List<FindingDto>> Check(byte[] document, params (string, string)[] extra)
        {
            var response = await _client.PostAsync($"{Base}/validate", Form(document, "regulamin.docx", [("standards", "firmowy/2.0"), .. extra]));
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
            return (await Body<ValidationResponse>(response)).Findings.ToList();
        }

        var other = new DocxBuilder { Title = "Cennik usług. SUN Leasing Sp. z o.o.", Author = "SUN Leasing Sp. z o.o." }.Heading(1, "A").Paragraph("Treść.").Build();
        var found = await Check(other, settings);
        var title = Assert.Single(found, f => f.Code == IssueCodes.TitleNotExpected);
        Assert.Equal(IssueSeverity.Error, title.Severity);
        Assert.Contains("„Regulamin promocji. SUN Leasing Sp. z o.o.”", title.Message);
        Assert.False(string.IsNullOrWhiteSpace(title.Fix));
        var footer = Assert.Single(found, f => f.Code == IssueCodes.FooterTextMissing);
        Assert.Equal(IssueSeverity.Warning, footer.Severity);

        // Bez ustawień tych kontroli nie ma.
        Assert.DoesNotContain(await Check(other), f => f.Code is IssueCodes.TitleNotExpected or IssueCodes.FooterTextMissing);

        var prepared = await Prepare(Untidy(), [.. settings, ("metadata", "true"), ("footer", "true")]);
        Assert.DoesNotContain(await Check(Convert.FromBase64String(prepared.DocumentBase64), settings),
            f => f.Code is IssueCodes.TitleNotExpected or IssueCodes.FooterTextMissing);
    }

    [Fact]
    public async Task NotAWordFile_Is400()
    {
        var response = await _client.PostAsync($"{Base}/prepare", Form([1, 2, 3], "a.docx"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Nie można przyjąć pliku.", (await Body<ProblemDetails>(response)).Title);
    }
}
