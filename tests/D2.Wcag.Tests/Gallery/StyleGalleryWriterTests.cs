using D2.Wcag.Docx;
using D2.Wcag.Standards;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;

namespace D2.Wcag.Tests.Gallery;

// Kopia dokumentu z Galerią stylów Standardu pism 2.0: zmieniają się tylko definicje stylów, treść zostaje.
public class StyleGalleryWriterTests
{
    private static readonly WcagStyleGalleryWriter Writer = new();

    private static byte[] Sample(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", name));

    private static T Read<T>(byte[] docx, Func<WordprocessingDocument, T> read)
    {
        using var package = WordprocessingDocument.Open(new MemoryStream(docx, writable: false), false);
        return read(package);
    }

    private static List<Style> Styles(WordprocessingDocument package) =>
        package.MainDocumentPart!.StyleDefinitionsPart!.Styles!.Elements<Style>().ToList();

    private static Style Named(WordprocessingDocument package, string name) =>
        Styles(package).Single(s => string.Equals(s.StyleName?.Val?.Value, name, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void EveryStyleOfTheStandard_IsInTheDocument_AndGalleryStylesAreQuickStyles()
    {
        var result = Writer.Apply(new DocxBuilder().Heading(1, "Tytuł").Paragraph("Treść.").Build());

        Assert.Equal(WcagStyleGalleryWriter.StyleNames, result.Styles.Select(s => s.Name));
        Read(result.Content, package =>
        {
            foreach (var entry in result.Styles)
            {
                var style = Named(package, entry.Name);
                Assert.Equal(entry.StyleId, style.StyleId!.Value);
                Assert.Equal(entry.InGallery, style.PrimaryStyle is not null);
                Assert.Null(style.SemiHidden);
            }

            return 0;
        });
        Assert.Contains(result.Styles, s => s.Name == "footer" && !s.InGallery);
        Assert.Equal(["Normalny", "Nagłówek 1", "Nagłówek 2"], result.Styles.Take(3).Select(s => s.DisplayName));
    }

    // Style wbudowane, których dokument nie definiuje (Tytuł, Cytat…), nie trafiają do Galerii „same z siebie”;
    // style zdefiniowane w dokumencie zostają w niej tak, jak były.
    [Fact]
    public void BuiltInStylesTheDocumentDoesNotDefine_AreKeptOutOfTheGallery_DocumentStylesStay()
    {
        var docx = Sample("przyklad_pismo_niezgodne.docx");
        var before = Read(docx, p => Styles(p).Where(s => s.PrimaryStyle is not null).Select(s => s.StyleId!.Value!).ToList());

        var result = Writer.Apply(docx);

        Read(result.Content, package =>
        {
            var latent = package.MainDocumentPart!.StyleDefinitionsPart!.Styles!.LatentStyles!;
            Assert.False(latent.DefaultPrimaryStyle!.Value);
            Assert.DoesNotContain(latent.Elements<LatentStyleExceptionInfo>(), e => e.PrimaryStyle is not null);
            var after = Styles(package).Where(s => s.PrimaryStyle is not null).Select(s => s.StyleId!.Value!).ToList();
            Assert.All(before, id => Assert.Contains(id, after));
            return 0;
        });
        Assert.DoesNotContain(Writer.Apply(new DocxBuilder().Paragraph("Treść.").Build()).Styles, s => s.Name == "Title");
    }

    [Fact]
    public void ExistingStyle_KeepsItsIdAndGetsTheStandardDefinition_MissingStyleIsAdded()
    {
        var result = Writer.Apply(new DocxBuilder().Heading(1, "Tytuł").Paragraph("Treść.").Build());

        Assert.Equal(StyleGalleryAction.Updated, result.Styles.Single(s => s.Name == "Normal").Action);
        Assert.Equal(StyleGalleryAction.Updated, result.Styles.Single(s => s.Name == "heading 1").Action);
        Assert.Equal(StyleGalleryAction.Added, result.Styles.Single(s => s.Name == "Dane rejestrowe").Action);
        Assert.Equal(result.Styles.Count, result.Added + result.Updated);

        Read(result.Content, package =>
        {
            var normal = Named(package, "Normal");
            Assert.Equal("Normalny", normal.StyleId!.Value);
            Assert.True(normal.Default!.Value);
            Assert.Equal(CorporateStandard20.TextFont, normal.StyleRunProperties!.RunFonts!.Ascii!.Value);
            Assert.Equal("20", normal.StyleRunProperties.FontSize!.Val!.Value);

            var h1 = Named(package, "heading 1");
            Assert.Equal("Nagwek1", h1.StyleId!.Value);
            Assert.Equal("Normalny", h1.BasedOn!.Val!.Value);
            Assert.Equal(CorporateStandard20.DisplayFont, h1.StyleRunProperties!.RunFonts!.Ascii!.Value);
            Assert.Equal("48", h1.StyleRunProperties.FontSize!.Val!.Value);
            Assert.Equal(0, h1.StyleParagraphProperties!.OutlineLevel!.Val!.Value);

            // Jeden styl o danej nazwie – nic się nie zdublowało.
            Assert.All(WcagStyleGalleryWriter.StyleNames, name => Named(package, name));
            return 0;
        });
    }

    [Fact]
    public void Content_IsNotTouched_OnlyStyleDefinitionsChange()
    {
        var docx = Sample("przyklad_pismo_niezgodne.docx");

        var result = Writer.Apply(docx);

        string Main(byte[] bytes) => Read(bytes, p => p.MainDocumentPart!.Document.OuterXml);
        Assert.Equal(Main(docx), Main(result.Content));
        Assert.Equal(
            Read(docx, p => p.MainDocumentPart!.FooterParts.Select(f => f.Footer.OuterXml).ToList()),
            Read(result.Content, p => p.MainDocumentPart!.FooterParts.Select(f => f.Footer.OuterXml).ToList()));
        Assert.NotEqual(
            Read(docx, p => p.MainDocumentPart!.StyleDefinitionsPart!.Styles!.OuterXml),
            Read(result.Content, p => p.MainDocumentPart!.StyleDefinitionsPart!.Styles!.OuterXml));
    }

    [Fact]
    public void Result_IsAValidPackage_AndApplyingTwiceChangesNothingMore()
    {
        var first = Writer.Apply(Sample("przyklad_pismo_niezgodne.docx"));
        var second = Writer.Apply(first.Content);

        Assert.All(second.Styles, s => Assert.Equal(StyleGalleryAction.Updated, s.Action));
        Assert.Equal(
            Read(first.Content, p => p.MainDocumentPart!.StyleDefinitionsPart!.Styles!.OuterXml),
            Read(second.Content, p => p.MainDocumentPart!.StyleDefinitionsPart!.Styles!.OuterXml));

        var errors = Read(first.Content, p => new OpenXmlValidator().Validate(p.MainDocumentPart!.StyleDefinitionsPart!).Select(e => e.Description).ToList());
        Assert.Empty(errors);
    }

    // Nagłówki sformatowane stylem (bez formatowania ręcznego) po podmianie definicji spełniają typografię standardu 2.0.
    [Fact]
    public void HeadingsFormattedByStyle_MeetTheStandardTypography_AfterTheGalleryIsApplied()
    {
        var docx = new DocxBuilder().Heading(1, "Tytuł pisma").Heading(2, "Rozdział").Heading(3, "Punkt").Paragraph("Treść.").Build();
        var profile = new WcagValidationProfile().WithStandards("firmowy/2.0");
        var validator = new WcagDocxValidator();
        Assert.Contains(validator.Validate(docx, profile).Issues, i => i.Code == IssueCodes.HeadingStyleMismatch);

        var result = Writer.Apply(docx);

        Assert.DoesNotContain(validator.Validate(result.Content, profile).Issues, i => i.Code == IssueCodes.HeadingStyleMismatch);
    }

    [Fact]
    public void DocumentWithoutStyles_GetsTheWholeSet_WithNormalAsDefault()
    {
        var result = Writer.Apply(new DocxBuilder { WithStyles = false }.Paragraph("Treść.").Build());

        Assert.All(result.Styles, s => Assert.Equal(StyleGalleryAction.Added, s.Action));
        Assert.True(Read(result.Content, p => Named(p, "Normal").Default!.Value));
    }

    [Fact]
    public void EmptyOrBrokenFile_IsRefusedWithAPolishMessage()
    {
        Assert.Equal("Plik jest pusty.", Assert.Throws<StyleGalleryException>(() => Writer.Apply([])).Message);
        var broken = Assert.Throws<StyleGalleryException>(() => Writer.Apply([1, 2, 3, 4]));
        Assert.StartsWith("Nie udało się odczytać pliku jako dokumentu Word", broken.Message);
    }

    [Fact]
    public void Template_IsRefused_OnlyPlainDocumentsAreSupported()
    {
        using var stream = new MemoryStream();
        var docx = new DocxBuilder().Paragraph("Treść.").Build();
        stream.Write(docx);
        using (var package = WordprocessingDocument.Open(stream, true))
        {
            package.ChangeDocumentType(DocumentFormat.OpenXml.WordprocessingDocumentType.Template);
        }

        var refused = Assert.Throws<StyleGalleryException>(() => Writer.Apply(stream.ToArray()));
        Assert.StartsWith("Galerię stylów można dodać tylko do dokumentu Word (*.docx)", refused.Message);
    }
}
