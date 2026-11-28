using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Validation;
using D2.Wcag.Tests;
using static D2.Wcag.Api.Tests.ApiTestHost;

namespace D2.Wcag.Api.Tests;

// Zasady wyboru standardów z appsettings.json (Wcag:Selection): lista wyboru bez standardu 1.9, Galerii stylów
// i Hierarchii treści; domyślnie WCAG 2.1 i standard pism 2.0; Galeria stylów dochodzi sama przy standardzie pism
// firmowych, a Hierarchia treści – przy standardzie firmowym albo WCAG.
public sealed class ProductionSelectionHost() : ApiTestHost(("Wcag:Selection:Enabled", "true"));

public class StandardSelectionApiTests : IClassFixture<ProductionSelectionHost>
{
    private const string Base = "/api/wcag-documents";

    private readonly HttpClient _client;

    public StandardSelectionApiTests(ProductionSelectionHost host)
    {
        _client = host.CreateClient();
    }

    private static byte[] Document() => new DocxBuilder().Heading(1, "Tytuł").Paragraph("Treść.").Build();

    private async Task<List<string>> Applied(params string[] standards)
    {
        var response = await _client.PostAsync($"{Base}/validate", Form(Document(), "a.docx", standards.Select(s => ("standards", s)).ToArray()));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await Body<ValidationResponse>(response)).Standards.Select(s => s.Key).ToList();
    }

    [Fact]
    public async Task Catalog_OffersOnlyWcagAndTheCurrentCorporateStandard_BothSelectedByDefault()
    {
        var catalog = await Body<StandardsResponse>(await _client.GetAsync($"{Base}/standards"));

        Assert.Equal(["wcag/2.1", "firmowy/2.0"], catalog.Standards.Select(s => s.Key));
        Assert.Equal(["wcag/2.1", "firmowy/2.0"], catalog.Default);
    }

    [Fact]
    public async Task DefaultCheck_UsesWcagAndCorporate20_WithStyleGalleryAndHierarchy()
    {
        Assert.Equal(["wcag/2.1", "firmowy/2.0", "style/1.0", "hierarchia/1.0"], await Applied());
    }

    [Fact]
    public async Task CorporateStandard_AlwaysBringsStyleGalleryAndHierarchy()
    {
        Assert.Equal(["firmowy/2.0", "style/1.0", "hierarchia/1.0"], await Applied("firmowy/2.0"));
        // Także wersja, której lista wyboru już nie pokazuje – żądanie może ją wskazać wprost.
        Assert.Equal(["firmowy/1.9", "style/1.0", "hierarchia/1.0"], await Applied("firmowy/1.9"));
    }

    [Fact]
    public async Task WcagAlone_BringsHierarchyButNotStyleGallery()
    {
        Assert.Equal(["wcag/2.1", "hierarchia/1.0"], await Applied("wcag/2.1"));
    }

    [Fact]
    public async Task ImpliedStandardSentExplicitly_IsNotDuplicated()
    {
        Assert.Equal(["wcag/2.1", "hierarchia/1.0", "firmowy/2.0", "style/1.0"], await Applied("wcag/2.1", "hierarchia/1.0", "firmowy/2.0"));
    }

    [Fact]
    public void Expand_DoesNothingWhenDisabledOrNothingMatches()
    {
        var options = new StandardSelectionOptions { Implied = [new ImpliedStandard { Standard = "style/1.0", When = ["firmowy"] }] };

        Assert.Equal(["style/1.0"], options.Expand(["style/1.0"]));
        Assert.Equal(["firmowy/3.0", "style/1.0"], options.Expand(["firmowy/3.0"]));
        options.Enabled = false;
        Assert.Equal(["firmowy/3.0"], options.Expand(["firmowy/3.0"]));
    }
}
