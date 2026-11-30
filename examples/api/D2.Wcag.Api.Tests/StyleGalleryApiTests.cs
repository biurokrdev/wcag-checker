using System.IO.Compression;
using System.Net;
using D2.Wcag.Api.Gallery;
using D2.Wcag.Docx;
using D2.Wcag.Tests;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Mvc;
using static D2.Wcag.Api.Tests.ApiTestHost;

namespace D2.Wcag.Api.Tests;

// „Plik z Galerią stylów”: POST style-gallery zwraca kopię dokumentu .docx ze stylami Standardu pism firmowych 2.0.
public class StyleGalleryApiTests : IClassFixture<DefaultApiTestHost>
{
    private const string Url = "/api/wcag-documents/style-gallery";

    private readonly HttpClient _client;

    public StyleGalleryApiTests(DefaultApiTestHost host)
    {
        _client = host.CreateClient();
    }

    private static List<string> GalleryStyles(byte[] docx)
    {
        using var package = WordprocessingDocument.Open(new MemoryStream(docx), false);
        return package.MainDocumentPart!.StyleDefinitionsPart!.Styles!.Elements<Style>()
            .Where(s => s.PrimaryStyle is not null)
            .Select(s => s.StyleName!.Val!.Value!)
            .ToList();
    }

    [Fact]
    public async Task Document_ComesBackWithTheStandardStyles_AndASummary()
    {
        var response = await _client.PostAsync(Url, Form(Sample("przyklad_pismo_niezgodne.docx"), "pismo.docx"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await Body<StyleGalleryResponse>(response);
        Assert.Equal("pismo_galeria_stylow.docx", body.FileName);
        Assert.Equal("Standard pism firmowych 2.0", body.Standard);
        Assert.Equal(WcagStyleGalleryWriter.StyleNames.Count, body.Styles.Count);
        Assert.Equal(body.Styles.Count, body.Added);
        Assert.Equal(0, body.Existing);
        Assert.Contains(body.Styles, s => s is { Name: "SUN Nagłówek 1", Kind: StyleGalleryKind.Paragraph, InGallery: true, Action: StyleGalleryAction.Added });
        Assert.Contains(body.Styles, s => s is { Name: "SUN Hiperłącze", Kind: StyleGalleryKind.Character });
        Assert.Contains(body.Styles, s => s is { Name: "SUN Tabela", Kind: StyleGalleryKind.Table });

        // Style, które były w Galerii wczytanego pliku, są w niej nadal; style standardu doszły.
        var copy = Convert.FromBase64String(body.DocumentBase64);
        var gallery = GalleryStyles(copy);
        Assert.All(GalleryStyles(Sample("przyklad_pismo_niezgodne.docx")), name => Assert.Contains(name, gallery));
        Assert.All(WcagStyleGalleryWriter.StyleNames, name => Assert.Contains(name, gallery));

        // Drugi raz ten sam plik: style już są, nic nie dochodzi.
        var again = await Body<StyleGalleryResponse>(await _client.PostAsync(Url, Form(copy, "pismo.docx")));
        Assert.Equal(0, again.Added);
        Assert.Equal(body.Styles.Count, again.Existing);
    }

    [Fact]
    public async Task FileVariant_ReturnsTheDocxWithCountsInHeaders()
    {
        var response = await _client.PostAsync(Url + "/file", Form(new DocxBuilder().Heading(1, "Tytuł").Paragraph("Treść.").Build(), "a.docx"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal("a_galeria_stylow.docx", response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition.FileName);
        var added = int.Parse(response.Headers.GetValues("X-Styles-Added").Single());
        var existing = int.Parse(response.Headers.GetValues("X-Styles-Existing").Single());
        Assert.Equal(WcagStyleGalleryWriter.StyleNames.Count, added);
        Assert.Equal(0, existing);
        Assert.Contains("SUN Dane rejestrowe", GalleryStyles(await response.Content.ReadAsByteArrayAsync()));
    }

    [Fact]
    public async Task NotAWordFile_Is400_AndATemplateIs422_WithPolishProblems()
    {
        var notWord = await _client.PostAsync(Url, Form([1, 2, 3], "a.docx"));
        Assert.Equal(HttpStatusCode.BadRequest, notWord.StatusCode);
        Assert.Equal("Nie można przyjąć pliku.", (await Body<ProblemDetails>(notWord)).Title);

        // Szablon (.dotx): ten sam pakiet, inny typ treści części głównej – tak zapisuje go Word.
        using var stream = new MemoryStream();
        stream.Write(new DocxBuilder().Paragraph("Treść.").Build());
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("[Content_Types].xml")!;
            string types;
            using (var reader = new StreamReader(entry.Open()))
            {
                types = reader.ReadToEnd();
            }

            Assert.Contains("wordprocessingml.document.main+xml", types);
            entry.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("[Content_Types].xml").Open());
            writer.Write(types.Replace("wordprocessingml.document.main+xml", "wordprocessingml.template.main+xml"));
        }

        var template = await _client.PostAsync(Url, Form(stream.ToArray(), "szablon.dotx"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, template.StatusCode);
        var problem = await Body<ProblemDetails>(template);
        Assert.Equal("Nie można przygotować pliku z Galerią stylów.", problem.Title);
        Assert.StartsWith("Galerię stylów można dodać tylko do dokumentu Word (*.docx)", problem.Detail);
    }

    [Fact]
    public async Task MissingFile_Is400()
    {
        var response = await _client.PostAsync(Url, Form(null, "a.docx", ("x", "y")));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
