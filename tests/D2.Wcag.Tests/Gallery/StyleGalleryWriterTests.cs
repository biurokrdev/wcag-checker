using D2.Wcag.Docx;
using D2.Wcag.Standards;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using DocumentFormat.OpenXml.Wordprocessing;

namespace D2.Wcag.Tests.Gallery;

// Kopia dokumentu z Galerią stylów Standardu pism 2.0: style standardu są dokładane, a wszystko, co było w pliku
// (style, treść, definicje list), zostaje bez zmian.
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

    // Zestaw ma styl na każdy element opisany w guidebooku – dokument poprawia się wyborem stylu z Galerii.
    [Fact]
    public void Set_CoversEveryElementTheGuidebookFormats()
    {
        Assert.Equal(
            [
                "SUN Tekst", "SUN Nagłówek 1", "SUN Nagłówek 2", "SUN Nagłówek 3", "SUN Nagłówek 4", "SUN Nagłówek 5",
                "SUN Tytuł dokumentu", "SUN Zwrot grzecznościowy", "SUN Obowiązuje od", "SUN Lista punktowana", "SUN Lista numerowana",
                "SUN Nagłówek tabeli", "SUN Nagłówek spisu treści", "SUN Hiperłącze", "SUN Dane rejestrowe", "SUN Stopka",
                "SUN Napis WZÓR", "SUN Tabela",
            ],
            WcagStyleGalleryWriter.StyleNames);
    }

    [Fact]
    public void EveryStyleOfTheStandard_IsAdded_AsAGalleryStyleWithAFullDefinition()
    {
        var result = Writer.Apply(new DocxBuilder().Heading(1, "Tytuł").Paragraph("Treść.").Build());

        Assert.Equal(WcagStyleGalleryWriter.StyleNames, result.Styles.Select(s => s.Name));
        Assert.All(result.Styles, s => Assert.Equal(StyleGalleryAction.Added, s.Action));
        Assert.Equal(result.Styles.Count, result.Added);
        Assert.Equal(0, result.Existing);
        Read(result.Content, package =>
        {
            foreach (var entry in result.Styles)
            {
                var style = Named(package, entry.Name);
                Assert.Equal(entry.StyleId, style.StyleId!.Value);
                Assert.NotNull(style.PrimaryStyle);
                Assert.True(style.CustomStyle!.Value);
                // Pełna definicja: styl nie zależy od żadnego stylu dokumentu.
                Assert.Null(style.BasedOn);
            }

            var h1 = Named(package, "SUN Nagłówek 1");
            Assert.Equal(CorporateStandard20.DisplayFont, h1.StyleRunProperties!.RunFonts!.Ascii!.Value);
            Assert.Equal("48", h1.StyleRunProperties.FontSize!.Val!.Value);
            Assert.Equal(0, h1.StyleParagraphProperties!.OutlineLevel!.Val!.Value);
            Assert.Equal(Named(package, "SUN Tekst").StyleId!.Value, h1.NextParagraphStyle!.Val!.Value);
            return 0;
        });
    }

    // Najważniejsze wymaganie: nic, co było w pliku, nie znika i się nie zmienia – ani style, ani to, co widać w Galerii.
    [Theory]
    [InlineData("przyklad_pismo_niezgodne.docx")]
    [InlineData("przyklad_pismo_zgodne.docx")]
    [InlineData("szablon_pisma_2.0.docx")]
    [InlineData("przyklad.docx")]
    public void StylesAlreadyInTheFile_StayExactlyAsTheyWere(string sample)
    {
        var docx = Sample(sample);
        var before = Read(docx, p => Styles(p).Select(s => s.OuterXml).ToList());
        var latentBefore = Read(docx, p => p.MainDocumentPart!.StyleDefinitionsPart!.Styles!.LatentStyles?.OuterXml);
        var defaultsBefore = Read(docx, p => p.MainDocumentPart!.StyleDefinitionsPart!.Styles!.DocDefaults?.OuterXml);

        var result = Writer.Apply(docx);

        Read(result.Content, package =>
        {
            var styles = package.MainDocumentPart!.StyleDefinitionsPart!.Styles!;
            var after = Styles(package).Select(s => s.OuterXml).ToList();
            // Dotychczasowe style stoją na początku, w tej samej kolejności i z tą samą definicją; nowe są dopisane za nimi.
            Assert.Equal(before, after.Take(before.Count));
            Assert.Equal(before.Count + result.Added, after.Count);
            Assert.Equal(latentBefore, styles.LatentStyles?.OuterXml);
            Assert.Equal(defaultsBefore, styles.DocDefaults?.OuterXml);
            return 0;
        });
    }

    [Fact]
    public void Content_AndExistingListDefinitions_AreNotTouched()
    {
        var docx = Sample("przyklad_pismo_niezgodne.docx");

        var result = Writer.Apply(docx);

        string Main(byte[] bytes) => Read(bytes, p => p.MainDocumentPart!.Document.OuterXml);
        Assert.Equal(Main(docx), Main(result.Content));
        Assert.Equal(
            Read(docx, p => p.MainDocumentPart!.FooterParts.Select(f => f.Footer.OuterXml).ToList()),
            Read(result.Content, p => p.MainDocumentPart!.FooterParts.Select(f => f.Footer.OuterXml).ToList()));

        List<string> Lists(byte[] bytes) => Read(bytes, p => p.MainDocumentPart!.NumberingDefinitionsPart!.Numbering.ChildElements.Select(e => e.OuterXml).ToList());
        var listsBefore = Lists(docx);
        var listsAfter = Lists(result.Content);
        Assert.All(listsBefore, xml => Assert.Contains(xml, listsAfter));
        Assert.Equal(listsBefore.Count + 4, listsAfter.Count);
    }

    // Ponowne użycie: style standardu już są w pliku, więc nic się nie zmienia (także własne poprawki użytkownika w nich).
    [Fact]
    public void ApplyingTwice_AddsNothingMore()
    {
        var first = Writer.Apply(Sample("przyklad_pismo_niezgodne.docx"));
        var second = Writer.Apply(first.Content);

        Assert.All(second.Styles, s => Assert.Equal(StyleGalleryAction.Existing, s.Action));
        Assert.Equal(0, second.Added);
        Assert.Equal(first.Styles.Select(s => s.StyleId), second.Styles.Select(s => s.StyleId));
        Assert.Equal(
            Read(first.Content, p => p.MainDocumentPart!.StyleDefinitionsPart!.Styles!.OuterXml),
            Read(second.Content, p => p.MainDocumentPart!.StyleDefinitionsPart!.Styles!.OuterXml));
        Assert.Equal(
            Read(first.Content, p => p.MainDocumentPart!.NumberingDefinitionsPart!.Numbering.OuterXml),
            Read(second.Content, p => p.MainDocumentPart!.NumberingDefinitionsPart!.Numbering.OuterXml));
    }

    [Fact]
    public void Result_IsAValidPackage_AndListStylesCarryTheirListDefinitions()
    {
        var result = Writer.Apply(Sample("przyklad_pismo_niezgodne.docx"));

        Read(result.Content, package =>
        {
            var main = package.MainDocumentPart!;
            var validator = new OpenXmlValidator();
            Assert.Empty(validator.Validate(main.StyleDefinitionsPart!).Select(e => e.Description));
            Assert.Empty(validator.Validate(main.NumberingDefinitionsPart!).Select(e => e.Description));

            var numbering = main.NumberingDefinitionsPart!.Numbering;
            foreach (var name in new[] { "SUN Lista punktowana", "SUN Lista numerowana" })
            {
                var style = Named(package, name);
                var numId = style.StyleParagraphProperties!.NumberingProperties!.NumberingId!.Val!.Value;
                var instance = numbering.Elements<NumberingInstance>().Single(i => i.NumberID!.Value == numId);
                var definition = numbering.Elements<AbstractNum>().Single(a => a.AbstractNumberId!.Value == instance.AbstractNumId!.Val!.Value);
                Assert.Equal(style.StyleId!.Value, definition.Elements<Level>().First().ParagraphStyleIdInLevel!.Val!.Value);
            }

            return 0;
        });
    }

    // Akapity, którym nadano style z Galerii (bez formatowania ręcznego), przechodzą reguły typografii standardu 2.0 –
    // także w dokumencie, którego własne style są niezgodne ze standardem.
    [Fact]
    public void ParagraphsFormattedWithGalleryStyles_PassTheStandardRules()
    {
        var result = Writer.Apply(new DocxBuilder().Build());
        var ids = result.Styles.ToDictionary(s => s.Name, s => s.StyleId);

        using var stream = new MemoryStream();
        stream.Write(result.Content);
        using (var package = WordprocessingDocument.Open(stream, true))
        {
            var body = package.MainDocumentPart!.Document.Body!;
            Paragraph Styled(string style, string text) =>
                new(new ParagraphProperties(new ParagraphStyleId { Val = ids["SUN " + style] }), new Run(new Text(text)));

            body.PrependChild(Styled("Tekst", "Treść pisma."));
            body.PrependChild(Styled("Lista numerowana", "drugi krok,"));
            body.PrependChild(Styled("Lista punktowana", "pierwsza pozycja,"));
            body.PrependChild(Styled("Nagłówek 3", "Szczegóły"));
            body.PrependChild(Styled("Nagłówek 2", "Zakres"));
            body.PrependChild(Styled("Nagłówek spisu treści", "Spis treści"));
            body.PrependChild(Styled("Zwrot grzecznościowy", "Szanowni Państwo,"));
            body.PrependChild(Styled("Tytuł dokumentu", "Regulamin promocji"));
        }

        var checkedDocument = new WcagDocxValidator().Validate(stream.ToArray(), new WcagValidationProfile().WithStandards("firmowy/2.0"));

        Assert.Equal(["Regulamin promocji", "Zakres", "Szczegóły"], checkedDocument.Outline.Select(o => o.Text));
        Assert.Equal([1, 2, 3], checkedDocument.Outline.Select(o => o.Level));
        Assert.DoesNotContain(checkedDocument.Issues, i => i.Code is IssueCodes.HeadingStyleMismatch or IssueCodes.BodyTextSizeMismatch
            or IssueCodes.ListBulletColorMismatch or IssueCodes.ListNumberNotBold or IssueCodes.TocHeadingInToc or IssueCodes.TocHeadingStyleMismatch
            or IssueCodes.JustificationForbidden);
    }

    [Fact]
    public void DocumentWithoutStyles_GetsTheWholeSet()
    {
        var result = Writer.Apply(new DocxBuilder { WithStyles = false }.Paragraph("Treść.").Build());

        Assert.All(result.Styles, s => Assert.Equal(StyleGalleryAction.Added, s.Action));
        Assert.Equal(WcagStyleGalleryWriter.StyleNames.Count, Read(result.Content, p => Styles(p).Count));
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
