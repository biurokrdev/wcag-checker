using System.IO.Compression;
using System.Text;
using D2.Wcag.Docx;
using D2.Wcag.Fixtures;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using static D2.Wcag.Tests.CommentExport.CommentTestKit;

namespace D2.Wcag.Tests.CommentExport;

// Zapis komentarzy na zgłoszeniach zbudowanych ręcznie (także z polami nowego kontraktu: Status, Title, Fix, Range,
// Scope) – treść komentarza, kotwice w przypadkach brzegowych i komunikaty błędów.
public class CommentWriterTests
{
    private static readonly WcagCommentWriter Writer = new();

    private static readonly byte[] Edge = FixtureCatalog.Build("edge");

    private static WcagIssue Issue(string code, IssueSeverity severity, string message, params IssueLocation[] locations) =>
        new WcagIssue(code, severity, IssueCategory.Text, message).At(locations);

    private static IReadOnlyList<ReadComment> Annotate(byte[] docx, params WcagIssue[] issues) => Added(Writer.Annotate(docx, issues, Options).Content);

    private static IssueLocation BodyParagraph(byte[] docx, string text) =>
        Locate(docx, d => d.Body.Descendants<Paragraph>().First(p => p.InnerText.Contains(text)));

    // ------------------------------------------------------------ treść komentarza

    [Fact]
    public void Comment_HasCodeTitleStatus_Problem_AndFix()
    {
        var issue = Issue("STY-DIRECT-REDUNDANT", IssueSeverity.Error, "Interlinia 1,0; oczekiwano 1,5.", BodyParagraph(Edge, "Ostatni akapit dokumentu")) with
        {
            Status = SpecStatus.Required,
            Title = "Zbędne formatowanie bezpośrednie",
            Fix = "Zaznacz akapit i naciśnij Ctrl+Q.",
            Details = [new IssueDetail(FormatProps.LineSpacing, "12", "18", "formatowanie bezpośrednie")],
        };

        var comment = Assert.Single(Annotate(Edge, issue));

        Assert.Equal(
            [
                "Zbędne formatowanie bezpośrednie  ·  WYMAGANE → błąd  ·  poziom krytyczności: krytyczny  ·  kod STY-DIRECT-REDUNDANT",
                "Problem: Interlinia 1,0; oczekiwano 1,5.",
                "Jak naprawić: Zaznacz akapit i naciśnij Ctrl+Q.",
            ],
            comment.Lines);
        Assert.Equal("Ostatni akapit dokumentu.", comment.AnchorText);
        Assert.Equal("Audytor szablonów", comment.Author);
        Assert.Equal("AS", comment.Initials);
    }

    [Theory]
    [InlineData(SpecStatus.Required, IssueSeverity.Error, "WYMAGANE → błąd  ·  poziom krytyczności: krytyczny")]
    [InlineData(SpecStatus.Recommended, IssueSeverity.Warning, "REKOMENDOWANE → ostrzeżenie  ·  poziom krytyczności: średni")]
    [InlineData(SpecStatus.Conditional, IssueSeverity.Info, "WARUNKOWE → informacja  ·  poziom krytyczności: niski")]
    [InlineData(SpecStatus.ToVerify, IssueSeverity.Info, "DO WERYFIKACJI → informacja  ·  poziom krytyczności: niski")]
    public void Comment_ShowsSpecStatusWithSeverity(SpecStatus status, IssueSeverity severity, string expected)
    {
        var issue = Issue("X-1", severity, "Opis.", BodyParagraph(Edge, "Ostatni akapit dokumentu")) with { Status = status, Title = "Tytuł" };

        var comment = Assert.Single(Annotate(Edge, issue));

        Assert.Equal($"Tytuł  ·  {expected}  ·  kod X-1", comment.Lines[0]);
    }

    [Fact]
    public void Comment_WithoutStatusTitleAndFix_ShowsSeverityAndDictionaryTitle_AndSkipsFixLine()
    {
        var issue = Issue(IssueCodes.JustifiedText, IssueSeverity.Warning, "Akapit jest wyjustowany; wyrównaj do lewej.", BodyParagraph(Edge, "Ostatni akapit dokumentu"));

        var comment = Assert.Single(Annotate(Edge, issue));

        Assert.Equal(
            [$"{IssueLabels.Of(IssueCodes.JustifiedText)}  ·  ostrzeżenie  ·  poziom krytyczności: średni  ·  kod JUSTIFIED_TEXT", "Problem: Akapit jest wyjustowany; wyrównaj do lewej."],
            comment.Lines);
    }

    [Fact]
    public void Comment_EscapesMarkup_DropsControlCharacters_AndSplitsMultilineFix()
    {
        var issue = Issue("X-2", IssueSeverity.Info, "Tekst <b>&amp; \"cudzysłów\" \u0001 koniec", BodyParagraph(Edge, "Ostatni akapit dokumentu")) with
        {
            Title = "A < B & C",
            Fix = "1. Otwórz okno Style.\r\n2. Wybierz „Normalny”.",
        };

        var annotated = Writer.Annotate(Edge, [issue], Options);
        var comment = Assert.Single(Added(annotated.Content));

        Assert.Equal(
            [
                "A < B & C  ·  informacja  ·  poziom krytyczności: niski  ·  kod X-2",
                "Problem: Tekst <b>&amp; \"cudzysłów\"   koniec",
                "Jak naprawić: 1. Otwórz okno Style.",
                "2. Wybierz „Normalny”.",
            ],
            comment.Lines);
        Assert.Empty(SchemaErrors(annotated.Content).Except(SchemaErrors(Edge)));
    }

    // ------------------------------------------------------------ kotwice

    [Fact]
    public void RangeAcrossRuns_CoversExactlyTheRange_SplittingRunsAtItsEnds()
    {
        var paragraph = BodyParagraph(Edge, "Administratorem danych jest");
        var text = "Administratorem danych jest Example Company S. A. z siedzibą w Warszawie.";
        var exact = paragraph with { Range = new TextRange(text.IndexOf("Example", StringComparison.Ordinal), "Example Company S. A.".Length) };
        var partial = paragraph with { Range = new TextRange(text.IndexOf("ompany", StringComparison.Ordinal), "ompany S.".Length) };
        var outside = paragraph with { Range = new TextRange(500, 3) };

        var annotated = Writer.Annotate(
            Edge,
            [Issue("R-EXACT", IssueSeverity.Info, "a", exact), Issue("R-PART", IssueSeverity.Info, "b", partial), Issue("R-OUT", IssueSeverity.Info, "c", outside)],
            Options);
        var comments = Added(annotated.Content).ToDictionary(c => CodeOf(c.Lines[0]));

        Assert.Equal("Example Company S. A.", comments["R-EXACT"].AnchorText);
        // Zakres w środku runów: runy są dzielone, komentarz obejmuje dokładnie wskazany tekst.
        Assert.Equal("ompany S.", comments["R-PART"].AnchorText);
        // Zakres poza tekstem akapitu: komentarz na całym akapicie.
        Assert.Equal(text, comments["R-OUT"].AnchorText);
        Assert.Equal(MainXml(Edge), MainXmlWithoutComments(annotated.Content));
    }

    // Kilka zakresów w tym samym runie, do tego komentarz do całego akapitu: każdy komentarz obejmuje dokładnie swój
    // tekst, a tekst i formatowanie akapitu po podziale runów się nie zmieniają.
    [Fact]
    public void SeveralRangesInOneRun_EachCommentCoversExactlyItsText()
    {
        var paragraph = BodyParagraph(Edge, "Administratorem danych jest");
        var text = "Administratorem danych jest Example Company S. A. z siedzibą w Warszawie.";
        IssueLocation Range(string part) => paragraph with { Range = new TextRange(text.IndexOf(part, StringComparison.Ordinal), part.Length) };

        var annotated = Writer.Annotate(
            Edge,
            [
                Issue("R-A", IssueSeverity.Info, "a", Range("danych")),
                Issue("R-B", IssueSeverity.Info, "b", Range("siedzibą")),
                Issue("R-C", IssueSeverity.Info, "c", Range("Warszawie")),
                Issue("R-D", IssueSeverity.Info, "d", Range("dan")),
                Issue("R-P", IssueSeverity.Info, "p", paragraph),
            ],
            Options);
        var comments = Added(annotated.Content).ToDictionary(c => CodeOf(c.Lines[0]));

        Assert.Equal(5, comments.Count);
        Assert.Equal("danych", comments["R-A"].AnchorText);
        Assert.Equal("siedzibą", comments["R-B"].AnchorText);
        Assert.Equal("Warszawie", comments["R-C"].AnchorText);
        Assert.Equal("dan", comments["R-D"].AnchorText);
        Assert.Equal(text, comments["R-P"].AnchorText);
        Assert.Equal(MainXml(Edge), MainXmlWithoutComments(annotated.Content));
    }

    // Dokument finalny z pozostałościami szablonu: komentarz stoi dokładnie na zapisie zmiennej albo znaczniku wariantu.
    [Fact]
    public void FinalDocumentLeftovers_AreMarkedExactly_OneCommentPerFinding()
    {
        var docx = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", "szablon_pisma_2.0.docx"));
        var result = new WcagDocxValidator().Validate(
            docx, new WcagValidationProfile().WithStandards("firmowy/2.0").WithDocumentKind(WcagDocumentKind.Final));

        var annotated = Writer.Annotate(docx, result, Options);
        var read = Added(annotated.Content);

        Assert.Equal(result.Issues.Sum(i => Math.Max(1, i.Locations.Count)), read.Count);
        var ranged = result.Issues.SelectMany(i => i.Locations.Select(l => (Issue: i, Location: l))).Where(x => x.Location.Range is not null).ToList();
        Assert.NotEmpty(ranged);
        Assert.All(ranged, x =>
        {
            var written = annotated.Comments.Where(c => c.Code == x.Issue.Code && c.LocationKey == x.Location.Key).Select(c => c.Id).ToList();
            Assert.Contains(read.Where(c => written.Contains(c.Id)), c => c.AnchorText == x.Location.Snippet);
        });
        Assert.Equal(MainXml(docx), MainXmlWithoutComments(annotated.Content));
    }

    [Fact]
    public void SeveralIssuesInOnePlace_GetSeparateComments_OrderedBySeverityThenCode()
    {
        var run = Locate(Edge, d => d.Body.Descendants<Run>().First(r => r.InnerText == "rozjaśniony akcent"));

        var annotated = Writer.Annotate(
            Edge,
            [
                Issue("B-WARN", IssueSeverity.Warning, "2", run),
                Issue("Z-INFO", IssueSeverity.Info, "4", run),
                Issue("C-ERR", IssueSeverity.Error, "1", run),
                Issue("A-WARN", IssueSeverity.Warning, "3", run),
                Issue("A-ERR", IssueSeverity.Error, "0", run),
            ],
            Options);
        var comments = Added(annotated.Content);

        Assert.Equal(["A-ERR", "C-ERR", "A-WARN", "B-WARN", "Z-INFO"], comments.Select(c => CodeOf(c.Lines[0])));
        Assert.Equal([1, 2, 3, 4, 5], comments.Select(c => c.Id));
        Assert.All(comments, c => Assert.Equal("rozjaśniony akcent", c.AnchorText));

        // Układ znaczników: wszystkie początki przed runem, potem pary „koniec + odwołanie” w kolejności komentarzy.
        using var package = WordprocessingDocument.Open(new MemoryStream(annotated.Content), false);
        var target = package.MainDocumentPart!.Document.Body!.Descendants<Run>().First(r => r.InnerText == "rozjaśniony akcent");
        var siblings = target.Parent!.ChildElements.ToList();
        var index = siblings.IndexOf(target);
        Assert.Equal(["1", "2", "3", "4", "5"], siblings.Skip(index - 5).Take(5).Cast<CommentRangeStart>().Select(m => m.Id!.Value));
        var after = siblings.Skip(index + 1).Take(10).ToList();
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal((i + 1).ToString(), Assert.IsType<CommentRangeEnd>(after[2 * i]).Id!.Value);
            Assert.Equal((i + 1).ToString(), Assert.IsType<Run>(after[2 * i + 1]).GetFirstChild<CommentReference>()!.Id!.Value);
        }
    }

    [Fact]
    public void FooterFindings_AreAnchoredOnFirstParagraphOfTheirSection_WithStoryPrefix()
    {
        var firstPage = Locate(Edge, d => StoryRoot(d, "footer/1").Descendants<Paragraph>().First());
        var secondSection = Locate(Edge, d => StoryRoot(d, "footer/3").Descendants<Run>().First());
        var header = Locate(Edge, d => StoryRoot(d, "header/0").Descendants<Paragraph>().Last());

        var comments = Annotate(
            Edge,
            Issue("F-FIRST", IssueSeverity.Warning, "Stopka pierwszej strony.", firstPage),
            Issue("F-SECOND", IssueSeverity.Warning, "Stopka drugiej sekcji.", secondSection),
            Issue("H-ALL", IssueSeverity.Warning, "Nagłówek.", header));
        var byCode = comments.ToDictionary(c => CodeOf(c.Lines[1]));

        Assert.Equal("Dotyczy stopki (sekcja 1, strona: pierwsza): Stopka pierwszej strony", byCode["F-FIRST"].Lines[0]);
        Assert.Equal("Przypadki brzegowe", byCode["F-FIRST"].AnchorText);
        Assert.Equal(0, byCode["F-FIRST"].Paragraph);

        Assert.StartsWith("Dotyczy stopki (sekcja 2, strony: nieparzyste): ", byCode["F-SECOND"].Lines[0]);
        Assert.Equal("Druga sekcja", byCode["F-SECOND"].AnchorText);

        Assert.Equal("Dotyczy nagłówka strony (sekcja 1, strony: nieparzyste): WZÓR", byCode["H-ALL"].Lines[0]);
        Assert.Equal(0, byCode["H-ALL"].Paragraph);
        Assert.All(comments, c => Assert.Equal(3, c.Lines.Count));
    }

    [Fact]
    public void FootnoteFinding_IsAnchoredOnParagraphWithTheReference()
    {
        var note = Locate(Edge, d => StoryRoot(d, "footnotes").Descendants<Paragraph>().First(p => p.InnerText.Contains("Treść przypisu")));

        var comment = Assert.Single(Annotate(Edge, Issue("N-1", IssueSeverity.Info, "Przypis.", note)));

        Assert.StartsWith("Dotyczy przypisów dolnych: ", comment.Lines[0]);
        Assert.Equal("Zdanie z przypisem dolnym.", comment.AnchorText);
    }

    [Fact]
    public void TextBoxFindings_InChoiceAndFallback_AreAnchoredOnTheParagraphHoldingTheShape()
    {
        IssueLocation Inner(int which) => Locate(Edge, d => d.Body.Descendants<Paragraph>().Where(p => p.InnerText == "Uwaga w polu tekstowym.").ElementAt(which));
        var innerRun = Locate(Edge, d => d.Body.Descendants<Run>().First(r => r.InnerText == "Uwaga w polu tekstowym." && r.Ancestors().Any(a => a.LocalName == "txbxContent")));

        var annotated = Writer.Annotate(
            Edge,
            [Issue("T-CHOICE", IssueSeverity.Info, "a", Inner(0)), Issue("T-FALLBACK", IssueSeverity.Info, "b", Inner(1)), Issue("T-RUN", IssueSeverity.Info, "c", innerRun)],
            Options);
        var comments = Added(annotated.Content);

        Assert.Equal(3, comments.Count);
        Assert.All(comments, c =>
        {
            Assert.Equal("Dotyczy pola tekstowego zakotwiczonego w tym akapicie (Word nie pozwala komentować wnętrza pola tekstowego): Uwaga w polu tekstowym.", c.Lines[0]);
            Assert.Equal("Akapit z polem tekstowym: Uwaga w polu tekstowym.", c.AnchorText);
        });

        using var package = WordprocessingDocument.Open(new MemoryStream(annotated.Content), false);
        var body = package.MainDocumentPart!.Document.Body!;
        Assert.DoesNotContain(body.Descendants<AlternateContent>().SelectMany(a => a.Descendants()), e => e is CommentRangeStart or CommentRangeEnd or CommentReference);
        Assert.Equal(MainXml(Edge), MainXmlWithoutComments(annotated.Content));
    }

    [Fact]
    public void Table_Cell_Hyperlink_AndDrawing_GetReasonableAnchors()
    {
        var table = Locate(Edge, d => d.Body.Descendants<Table>().First());
        var cell = Locate(Edge, d => d.Body.Descendants<TableCell>().First(c => c.InnerText == "Decyzja"));
        var link = Locate(Edge, d => d.Body.Descendants<Hyperlink>().First());
        var linkRun = Locate(Edge, d => d.Body.Descendants<Hyperlink>().First().Descendants<Run>().First());
        var drawing = Locate(Edge, d => d.Body.Descendants<Drawing>().First());

        var annotated = Writer.Annotate(
            Edge,
            [
                Issue("K-TABLE", IssueSeverity.Info, "a", table),
                Issue("K-CELL", IssueSeverity.Info, "b", cell),
                Issue("K-LINK", IssueSeverity.Info, "c", link),
                Issue("K-LINKRUN", IssueSeverity.Info, "d", linkRun),
                Issue("K-DRAWING", IssueSeverity.Info, "e", drawing),
            ],
            Options);
        var comments = Added(annotated.Content);
        ReadComment Of(string code) => comments.Single(c => c.Lines.Any(l => l.EndsWith($"  ·  kod {code}", StringComparison.Ordinal)));

        // Tabela: zakres komentarza od pierwszej do ostatniej komórki.
        Assert.Equal("Dotyczy całej tabeli.", Of("K-TABLE").Lines[0]);
        Assert.StartsWith("Etap", Of("K-TABLE").AnchorText);
        Assert.True(Of("K-TABLE").EndParagraph > Of("K-TABLE").Paragraph, "zakres kończy się w ostatniej komórce tabeli");
        Assert.Equal("Decyzja", Of("K-CELL").AnchorText);
        Assert.Equal("Regulamin (PDF)", Of("K-LINK").AnchorText);
        Assert.Equal("Regulamin (PDF)", Of("K-LINKRUN").AnchorText);
        // Rysunek (kształt pola tekstowego): kotwicą jest run, w którym leży.
        Assert.Equal("Uwaga w polu tekstowym.", Of("K-DRAWING").AnchorText);
        Assert.Equal(2, Of("K-DRAWING").Lines.Count);

        Assert.Equal(MainXml(Edge), MainXmlWithoutComments(annotated.Content));
        Assert.Empty(SchemaErrors(annotated.Content).Except(SchemaErrors(Edge)));
    }

    [Fact]
    public void SectionScope_AddsNote()
    {
        var first = Locate(Edge, d => d.Resolve(d.LocateSection(1)!)!);

        var comment = Assert.Single(Annotate(Edge, Issue("S-1", IssueSeverity.Error, "Marginesy sekcji.", first) with { Scope = IssueScope.Section }));

        Assert.Equal("Dotyczy całej sekcji, która zaczyna się w tym miejscu.", comment.Lines[0]);
        Assert.Equal("Druga sekcja", comment.AnchorText);
    }

    // ------------------------------------------------------------ zgłoszenia bez miejsca w treści i brak zgłoszeń

    [Fact]
    public void IssuesWithoutPlaceInContent_GetOneCommentEach_OnTheFirstParagraph_GroupedAndOrdered()
    {
        var annotated = Writer.Annotate(
            Edge,
            [
                Issue("STY-UNUSED", IssueSeverity.Warning, "Styl „Stary” nie jest używany.") with { Scope = IssueScope.Styles, Title = "Nieużywany styl", Fix = "Usuń styl." },
                Issue(IssueCodes.TitleMissing, IssueSeverity.Error, "Brak tytułu w metadanych."),
                Issue(IssueCodes.AuthorMissing, IssueSeverity.Warning, "Brak autora.", IssueLocation.Document()),
                Issue("STY-BROKEN", IssueSeverity.Error, "Styl „Zły” ma złą czcionkę.") with { Scope = IssueScope.Styles, Status = SpecStatus.Required, Title = "Zły styl" },
                Issue("F-ORPHAN", IssueSeverity.Info, "Stopka bez sekcji.", new IssueLocation(LocationKind.Paragraph, "footer/9", 0, null, "osierocona")),
                Issue("P-GONE", IssueSeverity.Info, "Akapit, którego nie ma.", new IssueLocation(LocationKind.Paragraph, IssueLocation.BodyStory, 9999, null, "zniknął")),
                Issue("P-OK", IssueSeverity.Info, "Zwykłe wystąpienie.", BodyParagraph(Edge, "Ostatni akapit dokumentu")),
            ],
            Options);

        // Sześć zgłoszeń bez miejsca = sześć osobnych komentarzy (nie jeden zbiorczy), potem komentarz w treści.
        Assert.Equal(6, annotated.UnplacedIssues);
        Assert.Equal(
            [CommentKind.Unplaced, CommentKind.Unplaced, CommentKind.Unplaced, CommentKind.Unplaced, CommentKind.Unplaced, CommentKind.Unplaced, CommentKind.Occurrence],
            annotated.Comments.Select(c => c.Kind));
        Assert.Equal(
            [IssueCodes.TitleMissing, IssueCodes.AuthorMissing, "STY-BROKEN", "STY-UNUSED", "F-ORPHAN", "P-GONE", "P-OK"],
            annotated.Comments.Select(c => c.Code));
        var comments = Added(annotated.Content);
        Assert.Equal(7, comments.Count);
        Assert.All(comments.Take(6), c =>
        {
            Assert.Equal(0, c.Paragraph);
            Assert.Equal("Przypadki brzegowe", c.AnchorText);
        });

        Assert.Equal(
            [
                "Uwaga do całego dokumentu (dokument i metadane) – nie dotyczy tylko tego akapitu.",
                $"{IssueLabels.Of(IssueCodes.TitleMissing)}  ·  błąd  ·  poziom krytyczności: krytyczny  ·  kod TITLE_MISSING",
                "Problem: Brak tytułu w metadanych.",
            ],
            comments[0].Lines);
        Assert.Equal(
            [
                "Uwaga do całego dokumentu (dokument i metadane) – nie dotyczy tylko tego akapitu.",
                $"{IssueLabels.Of(IssueCodes.AuthorMissing)}  ·  ostrzeżenie  ·  poziom krytyczności: średni  ·  kod AUTHOR_MISSING",
                "Problem: Brak autora.",
            ],
            comments[1].Lines);
        Assert.Equal(
            [
                "Uwaga do stylów dokumentu – nie dotyczy tylko tego akapitu.",
                "Zły styl  ·  WYMAGANE → błąd  ·  poziom krytyczności: krytyczny  ·  kod STY-BROKEN",
                "Problem: Styl „Zły” ma złą czcionkę.",
            ],
            comments[2].Lines);
        Assert.Equal(
            [
                "Uwaga do stylów dokumentu – nie dotyczy tylko tego akapitu.",
                "Nieużywany styl  ·  ostrzeżenie  ·  poziom krytyczności: średni  ·  kod STY-UNUSED",
                "Problem: Styl „Stary” nie jest używany.",
                "Jak naprawić: Usuń styl.",
            ],
            comments[3].Lines);
        Assert.Equal(
            [
                "Uwaga do nagłówków i stopek – nie dotyczy tylko tego akapitu.",
                "Dotyczy stopki (nieużywanej w żadnej sekcji): osierocona",
                $"{IssueLabels.Of("F-ORPHAN")}  ·  informacja  ·  poziom krytyczności: niski  ·  kod F-ORPHAN",
                "Problem: Stopka bez sekcji.",
            ],
            comments[4].Lines);
        Assert.Equal(
            [
                "Miejsca tej uwagi nie udało się wskazać w treści – komentarz stoi na pierwszym akapicie.",
                "Miejsce: zniknął",
                $"{IssueLabels.Of("P-GONE")}  ·  informacja  ·  poziom krytyczności: niski  ·  kod P-GONE",
                "Problem: Akapit, którego nie ma.",
            ],
            comments[5].Lines);
    }

    [Fact]
    public void NoIssues_GivesOneComment_NamingTheStandardsThatWereChecked()
    {
        var clean = FixtureCatalog.Build("clean");
        var result = Validate(clean, "firmowy/2.0");
        Assert.Empty(result.Issues);

        var annotated = Writer.Annotate(clean, result, Options);
        var comment = Assert.Single(Added(annotated.Content));

        Assert.Equal(CommentKind.NoIssues, Assert.Single(annotated.Comments).Kind);
        Assert.Equal(
            ["Brak uwag po walidacji", "Dokument spełnia wszystkie automatycznie sprawdzane wymagania standardu: Standard pism firmowych 2.0."],
            comment.Lines);
        Assert.Equal(0, comment.Paragraph);
    }

    [Fact]
    public void NoIssues_ListsEveryStandard_OrNoneWhenUnknown()
    {
        var clean = FixtureCatalog.Build("clean");

        var two = Assert.Single(Added(Writer.Annotate(clean, [], Options with { StandardNames = ["WCAG 2.1 AA", "Hierarchia treści"] }).Content));
        var none = Assert.Single(Added(Writer.Annotate(clean, [], Options).Content));

        Assert.Equal("Dokument spełnia wszystkie automatycznie sprawdzane wymagania standardów: WCAG 2.1 AA; Hierarchia treści.", two.Lines[1]);
        Assert.Equal("Dokument spełnia wszystkie automatycznie sprawdzane wymagania.", none.Lines[1]);
        Assert.DoesNotContain("2.0", none.Text);
    }

    // ------------------------------------------------------------ pakiet

    [Fact]
    public void DocumentWithoutComments_GetsCommentsPart_Relationship_AndContentType()
    {
        var docx = new DocxBuilder().Heading(1, "Wstęp").Paragraph("Treść akapitu.").Build();
        Assert.DoesNotContain("word/comments.xml", FixtureDocx.Parts(docx).Keys);

        var annotated = Writer.Annotate(docx, [Issue("X-1", IssueSeverity.Error, "Opis.", BodyParagraph(docx, "Treść akapitu"))], Options);

        var parts = FixtureDocx.Parts(annotated.Content);
        Assert.Contains("word/comments.xml", parts.Keys);
        Assert.Contains("PartName=\"/word/comments.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.comments+xml\"", Encoding.UTF8.GetString(parts["[Content_Types].xml"]));
        Assert.Contains("relationships/comments\" Target=\"comments.xml\"", Encoding.UTF8.GetString(parts["word/_rels/document.xml.rels"]));
        Assert.DoesNotContain(parts.Keys, name => name.EndsWith('/'));

        using var package = WordprocessingDocument.Open(new MemoryStream(annotated.Content), false);
        var comment = Assert.Single(package.MainDocumentPart!.WordprocessingCommentsPart!.Comments.Elements<Comment>());
        Assert.Equal("0", comment.Id!.Value);
        Assert.Empty(SchemaErrors(annotated.Content).Except(SchemaErrors(docx)));
        Assert.Equal(MainXml(docx), MainXmlWithoutComments(annotated.Content));
    }

    [Fact]
    public void MainPartUnderAnotherName_GetsCommentsNextToIt()
    {
        // Zmiana typu dokumentu w SDK przenosi część główną pod inną nazwę (word/document2.xml…) i zapisuje relacje z adresami bezwzględnymi.
        using var stream = new MemoryStream();
        stream.Write(new DocxBuilder().Heading(1, "Wstęp").Paragraph("Treść akapitu.").Build());
        string mainName;
        using (var package = WordprocessingDocument.Open(stream, true))
        {
            package.ChangeDocumentType(WordprocessingDocumentType.Template);
            package.ChangeDocumentType(WordprocessingDocumentType.Document);
            mainName = package.MainDocumentPart!.Uri.OriginalString.TrimStart('/');
        }

        var docx = stream.ToArray();
        Assert.NotEqual("word/document.xml", mainName);

        var annotated = Writer.Annotate(docx, [Issue("X-1", IssueSeverity.Error, "Opis.", BodyParagraph(docx, "Treść akapitu"))], Options);

        var parts = FixtureDocx.Parts(annotated.Content);
        Assert.Contains("word/comments.xml", parts.Keys);
        Assert.Contains("Target=\"comments.xml\"", Encoding.UTF8.GetString(parts[$"word/_rels/{mainName[5..]}.rels"]));
        var comment = Assert.Single(Added(annotated.Content));
        Assert.Equal("Treść akapitu.", comment.AnchorText);
        Assert.Empty(SchemaErrors(annotated.Content).Except(SchemaErrors(docx)));
        Assert.True(Validate(annotated.Content, "wcag/2.1").IsDocumentReadable);
    }

    [Fact]
    public void ExistingComment_IsKept_AndNewIdsContinueAfterIt()
    {
        var annotated = Writer.Annotate(Edge, [Issue("X-1", IssueSeverity.Error, "Opis.", BodyParagraph(Edge, "Ostatni akapit dokumentu"))], Options);

        var all = Read(annotated.Content);

        Assert.Equal([0, 1], all.Select(c => c.Id));
        Assert.Equal(("Jan Kowalski", "JK", "Proszę doprecyzować ten fragment.", "fragment z istniejącym komentarzem"), (all[0].Author, all[0].Initials, all[0].Text, all[0].AnchorText));
        var before = FixtureDocx.Parts(Edge);
        var after = FixtureDocx.Parts(annotated.Content);
        Assert.Equal(before.Keys, after.Keys);
        Assert.True(before["word/_rels/document.xml.rels"].AsSpan().SequenceEqual(after["word/_rels/document.xml.rels"]));
        Assert.True(before["[Content_Types].xml"].AsSpan().SequenceEqual(after["[Content_Types].xml"]));
    }

    // ------------------------------------------------------------ szablony i pliki z makrami: kopia tego samego typu

    public static TheoryData<string, WordprocessingDocumentType, string, string> OtherWordTypes() => new()
    {
        { "application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml", WordprocessingDocumentType.Template, ".dotx", "application/vnd.openxmlformats-officedocument.wordprocessingml.template" },
        { "application/vnd.ms-word.document.macroEnabled.main+xml", WordprocessingDocumentType.MacroEnabledDocument, ".docm", "application/vnd.ms-word.document.macroEnabled.12" },
        { "application/vnd.ms-word.template.macroEnabledTemplate.main+xml", WordprocessingDocumentType.MacroEnabledTemplate, ".dotm", "application/vnd.ms-word.template.macroEnabled.12" },
    };

    // Plik prosto z Worda: budowa pakietu jak w .docx (word/document.xml), różni się tylko typ zawartości części głównej.
    internal static byte[] WithMainContentType(byte[] docx, string contentType)
    {
        using var stream = new MemoryStream();
        stream.Write(docx);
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
            writer.Write(types.Replace("application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", contentType));
        }

        return stream.ToArray();
    }

    [Theory]
    [MemberData(nameof(OtherWordTypes))]
    public void TemplatesAndMacroFiles_GetACopyOfTheSameType(string contentType, WordprocessingDocumentType type, string extension, string mediaType)
    {
        var original = WithMainContentType(Edge, contentType);
        var result = Validate(original, "wcag/2.1", "firmowy/2.0");
        Assert.True(result.IsDocumentReadable);

        var annotated = Writer.Annotate(original, result, Options);

        Assert.Equal(extension, annotated.FileExtension);
        Assert.Equal(mediaType, annotated.MediaType);
        Assert.True(annotated.Comments.Count > 1);

        // COMMENT_TEST_DUMP=<katalog>: kopia do ręcznego otwarcia w Wordzie pod właściwym rozszerzeniem.
        if (Environment.GetEnvironmentVariable("COMMENT_TEST_DUMP") is { Length: > 0 } folder)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "edge_z_komentarzami" + annotated.FileExtension), annotated.Content);
        }

        // Typ zawartości części głównej zostaje: spis typów jest bajt w bajt taki sam, a pakiet otwiera się jako ten sam typ.
        var before = FixtureDocx.Parts(original);
        var after = FixtureDocx.Parts(annotated.Content);
        Assert.True(before["[Content_Types].xml"].AsSpan().SequenceEqual(after["[Content_Types].xml"]));
        using (var package = WordprocessingDocument.Open(new MemoryStream(annotated.Content), false))
        {
            Assert.Equal(type, package.DocumentType);
            Assert.Equal(contentType, package.MainDocumentPart!.ContentType);
        }

        Assert.Equal(annotated.Comments.Count, Added(annotated.Content).Count);
        Assert.Equal(MainXml(original), MainXmlWithoutComments(annotated.Content));
        Assert.Empty(SchemaErrors(annotated.Content).Except(SchemaErrors(original)));
    }

    [Theory]
    [InlineData(WordprocessingDocumentType.MacroEnabledDocument, ".docm")]
    [InlineData(WordprocessingDocumentType.Template, ".dotx")]
    [InlineData(WordprocessingDocumentType.MacroEnabledTemplate, ".dotm")]
    public void TemplatesAndMacroFiles_WithoutCommentsPart_GetItRegistered_AndKeepTheirType(WordprocessingDocumentType type, string extension)
    {
        // Zmiana typu w SDK: część główna pod inną nazwą, komentarzy jeszcze nie ma.
        using var stream = new MemoryStream();
        stream.Write(new DocxBuilder().Paragraph("Treść.").Build());
        using (var package = WordprocessingDocument.Open(stream, true))
        {
            package.ChangeDocumentType(type);
        }

        var annotated = Writer.Annotate(stream.ToArray(), [], Options);

        Assert.Equal(extension, annotated.FileExtension);
        using var reopened = WordprocessingDocument.Open(new MemoryStream(annotated.Content), false);
        Assert.Equal(type, reopened.DocumentType);
        Assert.Single(reopened.MainDocumentPart!.WordprocessingCommentsPart!.Comments.Elements<Comment>());
    }

    [Fact]
    public void OrdinaryDocument_IsDocx()
    {
        var annotated = Writer.Annotate(Edge, [], Options);

        Assert.Equal(".docx", annotated.FileExtension);
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", annotated.MediaType);
    }

    // ------------------------------------------------------------ pliki, których nie da się opatrzyć komentarzami

    [Fact]
    public void EmptyCorruptedAndEncryptedFiles_AreRejectedWithPolishMessage()
    {
        byte[] encrypted = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0];
        var truncated = Edge.Take(Edge.Length / 2).ToArray();
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry("word/document.xml").Open();
            entry.Write("<nie-xml"u8);
        }

        Assert.Equal("Plik jest pusty.", Assert.Throws<CommentExportException>(() => Writer.Annotate([], [], Options)).Message);
        Assert.StartsWith("Plik jest zaszyfrowany (chroniony hasłem do otwarcia)", Assert.Throws<CommentExportException>(() => Writer.Annotate(encrypted, [], Options)).Message);
        Assert.StartsWith("Nie udało się odczytać pliku jako DOCX", Assert.Throws<CommentExportException>(() => Writer.Annotate("to nie jest plik Worda"u8.ToArray(), [], Options)).Message);
        Assert.StartsWith("Nie udało się odczytać pliku jako DOCX", Assert.Throws<CommentExportException>(() => Writer.Annotate(truncated, [], Options)).Message);
        Assert.StartsWith("Nie udało się", Assert.Throws<CommentExportException>(() => Writer.Annotate(zip.ToArray(), [], Options)).Message);

        // Pakiet poprawny, ale część główna to niedomknięty XML.
        using var broken = new MemoryStream();
        broken.Write(Edge);
        using (var archive = new ZipArchive(broken, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry("word/document.xml")!.Delete();
            using var entry = archive.CreateEntry("word/document.xml").Open();
            entry.Write("<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>x</w:body></w:document>"u8);
        }

        Assert.StartsWith("Nie udało się odczytać pliku jako DOCX", Assert.Throws<CommentExportException>(() => Writer.Annotate(broken.ToArray(), [], Options)).Message);
    }

    [Fact]
    public void UnreadableValidationResult_IsRejectedWithItsReason()
    {
        var garbage = "to nie jest plik Worda"u8.ToArray();
        var result = Validate(garbage, "wcag/2.1");

        var ex = Assert.Throws<CommentExportException>(() => Writer.Annotate(garbage, result, Options));

        Assert.Equal(result.Summary, ex.Message);
    }

    [Fact]
    public void DocumentWithoutParagraphs_IsRejectedWithExplanation()
    {
        using var stream = new MemoryStream();
        using (var package = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            package.AddMainDocumentPart().Document = new Document(new Body(new SectionProperties()));
        }

        var ex = Assert.Throws<CommentExportException>(() => Writer.Annotate(stream.ToArray(), [], Options));

        Assert.Equal("Dokument nie ma w treści żadnego akapitu, w którym Word pozwala umieścić komentarz.", ex.Message);
    }

    [Fact]
    public void Date_IsWrittenInUtc_WithSecondPrecision()
    {
        var local = new DateTimeOffset(2025, 3, 1, 12, 0, 5, 987, TimeSpan.FromHours(2));

        var comment = Assert.Single(Added(Writer.Annotate(Edge, [], Options with { Date = local }).Content));

        Assert.Equal("2025-03-01T10:00:05Z", comment.Date);
    }
}
