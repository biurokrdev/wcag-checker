using D2.Wcag.Docx;
using D2.Wcag.Fixtures;
using D2.Wcag.Rules;
using D2.Wcag.Standards;
using D2.Wcag.Tests.Core;
using D2.Wcag.Tests.Corporate20;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace D2.Wcag.Tests.Final;

// Rodzaj dokumentu (WcagValidationProfile.DocumentKind): szablon działa jak dotąd, a w dokumencie finalnym reguły
// zapisu oznaczeń szablonu nie działają i każda pozostałość szablonu jest błędem (FIN-…, F20-FINAL-…).
public class FinalDocumentTests
{
    private static readonly string[] TemplateOnlyCodes =
    [
        IssueCodes.VariantMarkerUnbalanced, IssueCodes.VariantMarkerColorMismatch, IssueCodes.VariableColorMismatch,
        IssueCodes.VariantInflectionShortcut, IssueCodes.VariantSlashAlternative,
        IssueCodes.SampleMarkStyleMismatch, IssueCodes.SampleMarkNotOnEveryPage,
    ];

    private static readonly string[] FinalCodes =
    [
        FinalDocumentCodes.VariantMarker, FinalDocumentCodes.Variable, FinalDocumentCodes.SampleMark, FinalDocumentCodes.TemplateColor,
    ];

    private static WcagValidationProfile Profile(WcagDocumentKind kind, params string[] standards) =>
        new WcagValidationProfile().WithStandards(standards).WithDocumentKind(kind);

    private static WcagValidationResult Validate(byte[] docx, WcagDocumentKind kind, params string[] standards) =>
        new WcagDocxValidator().Validate(docx, Profile(kind, standards));

    private static WcagValidationResult Final20(byte[] docx) => Validate(docx, WcagDocumentKind.Final, Audit20.Key);

    // Pismo zgodne ze standardem 2.0 (DocxBuilder.Build20) z podaną treścią pod nagłówkiem H1.
    private static byte[] Letter(OpenXmlElement[] content, Action<MainDocumentPart>? tweak = null)
    {
        var builder = DocxBuilder.Compliant20().Heading(1, "Regulamin promocji");
        foreach (var element in content)
        {
            builder.Add(element);
        }

        return builder.Build20(tweak);
    }

    private static Paragraph P(params string[] runs) =>
        new(runs.Select(r => new Run(new Text(r) { Space = SpaceProcessingModeValues.Preserve })));

    // ---- profil, wynik i domyślne zachowanie

    [Fact]
    public void Profile_DefaultsToTemplate_AndCopiesKeepTheKind()
    {
        var profile = new WcagValidationProfile();
        var final = profile.WithDocumentKind(WcagDocumentKind.Final);

        Assert.Equal(WcagDocumentKind.Template, profile.DocumentKind);
        Assert.Equal(WcagDocumentKind.Template, WcagValidationProfile.Default.DocumentKind);
        Assert.Equal(WcagDocumentKind.Final, final.DocumentKind);
        Assert.Equal(WcagDocumentKind.Final, final.WithStandards("wcag/2.1").DocumentKind);
        Assert.Equal(["firmowy/2.0"], profile.WithStandards("firmowy/2.0").WithDocumentKind(WcagDocumentKind.Final).Standards);
    }

    [Theory]
    [InlineData("template", true, WcagDocumentKind.Template)]
    [InlineData(" Final ", true, WcagDocumentKind.Final)]
    [InlineData("szablon", false, WcagDocumentKind.Template)]
    [InlineData("", false, WcagDocumentKind.Template)]
    [InlineData(null, false, WcagDocumentKind.Template)]
    public void Kinds_ParseApiValues(string? value, bool parsed, WcagDocumentKind expected)
    {
        Assert.Equal(parsed, WcagDocumentKinds.TryParse(value, out var kind));
        Assert.Equal(expected, kind);
    }

    [Fact]
    public void Kinds_HavePolishLabelsAndApiValues()
    {
        Assert.Equal(("szablon", "template"), (WcagDocumentKinds.Label(WcagDocumentKind.Template), WcagDocumentKinds.Value(WcagDocumentKind.Template)));
        Assert.Equal(("dokument finalny", "final"), (WcagDocumentKinds.Label(WcagDocumentKind.Final), WcagDocumentKinds.Value(WcagDocumentKind.Final)));
    }

    [Fact]
    public void Result_StatesTheValidatedKind_AlsoForUnreadableFile()
    {
        var clean = FixtureCatalog.Build("clean");

        Assert.Equal(WcagDocumentKind.Template, new WcagDocxValidator().Validate(clean).DocumentKind);
        Assert.Equal(WcagDocumentKind.Final, Final20(clean).DocumentKind);
        Assert.Equal(WcagDocumentKind.Final, Final20([1, 2, 3]).DocumentKind);
        Assert.Equal(WcagDocumentKind.Final, new WcagDocxValidator(Profile(WcagDocumentKind.Final, "wcag/2.1")).Validate(clean).DocumentKind);
    }

    public static IEnumerable<object[]> TemplateCases() =>
        from fixture in FixtureCatalog.All
        from profile in SnapshotCases.Profiles
        select new object[] { fixture.Name, profile.Name };

    [Theory]
    [MemberData(nameof(TemplateCases))]
    public void Template_IsExactlyTheDefaultBehaviour(string fixture, string profile)
    {
        var docx = FixtureCatalog.Build(fixture);
        var standards = SnapshotCases.StandardsOf(profile);

        var implicitKind = new WcagDocxValidator().Validate(docx, new WcagValidationProfile().WithStandards(standards));
        var template = Validate(docx, WcagDocumentKind.Template, standards);

        Assert.Equal(Snapshot.Json(LibrarySnapshotTests.Project(implicitKind)), Snapshot.Json(LibrarySnapshotTests.Project(template)));
        Assert.DoesNotContain(template.Issues, i => FinalCodes.Contains(i.Code));
        Assert.DoesNotContain(template.Standards, s => s.Key == FinalDocumentStandard.StandardKey);
    }

    // ---- firmowy/2.0: reguły szablonu wyłączone, pozostałości są błędami

    [Fact]
    public void CleanTemplate_AsFinal_ReportsEveryLeftover_WithExactRanges()
    {
        var result = Final20(FixtureCatalog.Build("clean"));

        Assert.False(result.IsValid);
        Assert.Equal(
            [FinalDocumentCodes.SampleMark, FinalDocumentCodes.Variable, FinalDocumentCodes.VariantMarker],
            result.Issues.Select(i => i.Code).Order(StringComparer.Ordinal));

        var markers = Assert.Single(result.Of(FinalDocumentCodes.VariantMarker));
        Audit20.AssertDescribed(markers, SpecStatus.Required);
        Assert.Equal(IssueScope.Range, markers.Scope);
        Assert.Equal(["[wariant 1]", "[lub]", "[koniec wariantu 1]"], markers.Locations.Select(l => l.Snippet));
        Assert.All(markers.Locations, l =>
        {
            Assert.Equal(LocationKind.Paragraph, l.Kind);
            Assert.Equal("Szanowna [wariant 1] Pani [lub] Pan [koniec wariantu 1] <imię i nazwisko>,".Substring(l.Range!.Value.Start, l.Range.Value.Length), l.Snippet);
        });
        Assert.Contains("3 znaczniki wariantów", markers.Message);

        var variables = Assert.Single(result.Of(FinalDocumentCodes.Variable));
        Audit20.AssertDescribed(variables, SpecStatus.Required);
        Assert.Equal(
            ["<imię i nazwisko>", "<numer umowy>", "<data zawarcia umowy>", "<waluta>", "<imię i nazwisko pracownika>"],
            variables.Locations.Select(l => l.Snippet));
        Assert.All(variables.Locations, l => Assert.NotNull(l.Range));

        var sample = Assert.Single(result.Of(FinalDocumentCodes.SampleMark));
        Audit20.AssertDescribed(sample, SpecStatus.Required);
        var mark = Assert.Single(sample.Locations);
        Assert.Equal(("header/0", LocationKind.Paragraph, "WZÓR"), (mark.Story, mark.Kind, mark.Snippet));
    }

    [Fact]
    public void Final_DoesNotRunTemplateOnlyRules_ThatTheTemplateReports()
    {
        // Znaczniki w złym kolorze, niedomknięty wariant, skrót fleksyjny, ukośnik w wariancie, zapis zmienny na czarno
        // i napis WZÓR w treści: jako szablon komplet zgłoszeń G-14/G-16, jako dokument finalny żadnego z nich.
        var docx = Letter(
        [
            P("WZÓR"),
            P("[wariant 1] Zostałam [lub] em poinformowana o opłacie w PLN / EUR dla <imię>."),
            P("Dalsza treść pisma."),
        ]);

        var template = Validate(docx, WcagDocumentKind.Template, Audit20.Key);
        var final = Final20(docx);

        Assert.Equal(TemplateOnlyCodes.Order(), template.Issues.Select(i => i.Code).Where(TemplateOnlyCodes.Contains).Distinct().Order());
        Assert.DoesNotContain(final.Issues, i => TemplateOnlyCodes.Contains(i.Code));
        Assert.Equal(
            [FinalDocumentCodes.SampleMark, FinalDocumentCodes.Variable, FinalDocumentCodes.VariantMarker],
            final.Issues.Select(i => i.Code).Where(FinalCodes.Contains).Order(StringComparer.Ordinal));
        Assert.All(final.Issues.Where(i => FinalCodes.Contains(i.Code)), i => Assert.Equal(IssueSeverity.Error, i.Severity));
        // Reguły niezwiązane z szablonem dają w obu rodzajach te same zgłoszenia.
        Assert.Equal(
            template.Issues.Where(i => !TemplateOnlyCodes.Contains(i.Code)).Select(i => (i.Code, i.Message)),
            final.Issues.Where(i => !FinalCodes.Contains(i.Code)).Select(i => (i.Code, i.Message)));
    }

    [Fact]
    public void FinalCleanFixture_HasNoFindings_AsFinalDocument()
    {
        var result = Final20(FixtureCatalog.Build("final-clean"));

        Assert.True(result.IsDocumentReadable);
        Assert.True(result.Issues.Count == 0, string.Join("; ", result.Issues.Select(i => $"{i.Code}: {i.Message}")));
        Assert.True(result.IsValid);
    }

    [Fact]
    public void FinalLeftoversFixture_ReportsMarkersVariablesSampleMarkAndColors()
    {
        var result = Final20(FixtureCatalog.Build("final-leftovers"));

        Assert.Equal(FinalCodes.Order(StringComparer.Ordinal), result.Issues.Select(i => i.Code).Order(StringComparer.Ordinal));
        Assert.All(result.Issues, i => Audit20.AssertDescribed(i, SpecStatus.Required));

        // Znacznik „[koniec wariantu 2]” rozbity na dwa runy jest jednym wystąpieniem z zakresem całego znacznika.
        Assert.Equal(
            ["[wariant 1]", "[lub]", "[koniec wariantu 1]", "[wariant 2]", "[koniec wariantu 2]"],
            result.LocationsOf(FinalDocumentCodes.VariantMarker).Select(l => l.Snippet));
        Assert.Equal(new TextRange(0, "[koniec wariantu 2]".Length), result.LocationsOf(FinalDocumentCodes.VariantMarker)[^1].Range);

        // Zapis zmienny w stopce też jest pozostałością; adres e-mail w nawiasach ostrych i nierówność nie są.
        var variables = result.LocationsOf(FinalDocumentCodes.Variable);
        Assert.Equal(["<imię i nazwisko>", "<numer umowy>", "<data zawarcia umowy>", "<tytuł dokumentu>"], variables.Select(l => l.Snippet));
        Assert.Equal("footer/0", variables[^1].Story);

        Assert.Equal(["body", "header/0"], result.LocationsOf(FinalDocumentCodes.SampleMark).Select(l => l.Story).Order());

        // Kolory oznaczeń szablonu: wstawiona wartość w stylu „Zapis zmienny” i dopisek w stylu „Znacznik wariantu”;
        // same znaczniki i zapisy zmienne (także rozbite na runy) zgłasza już reguła pozostałości.
        var colors = result.LocationsOf(FinalDocumentCodes.TemplateColor);
        Assert.Equal(["PLN (#0000FF)", "Akapit tylko dla klientów z kartą. (#AB0066)"], colors.Select(l => l.Snippet));
        Assert.All(colors, l => Assert.Equal(LocationKind.Run, l.Kind));
    }

    [Theory]
    [InlineData("Napisz: Jan Kowalski <jan.kowalski@example.org>.")]
    [InlineData("Formularz: <https://www.example.org/kontakt>, strona <www.example.org>, adres <mailto:biuro@example.org>.")]
    [InlineData("Warunek: saldo < 5000 zł i obrót > 3000 zł.")]
    [InlineData("Dla a<b i c>d zachodzi nierówność; podobnie x<y, y>2.")]
    [InlineData("Przedział <5 i 10> oraz wynik <0,5>.")]
    [InlineData("Zakres a <b i c > d jest pusty.")]
    [InlineData("Lista wariantów oferty: [1] podstawowy, [2] rozszerzony; lub inny po uzgodnieniu [zob. regulamin].")]
    [InlineData("Wartość należy do przedziału <a, b> zgodnie z umową, a wynik do <0, 10> albo <-5; 5>.")]
    [InlineData("Tekst <b>pogrubiony</b> w kodzie HTML.")]
    [InlineData("Kwota <niższa niż 100 zł, ale >50 zł.")]
    [InlineData("Kwota <niższa niż 100 zł, ale > 50 zł.")]
    [InlineData("Jeżeli a < b i c > d, to rabat rośnie.")]
    [InlineData("Jeżeli saldo < limit i obrót > próg, to rabat rośnie.")]
    [InlineData("Stawka wynosi <5% i >3% w zależności od obrotu.")]
    [InlineData("Znaki < > oraz <.> i <1.5 mln> nie są zmiennymi.")]
    [InlineData("Wzór umowy stanowi załącznik nr 1. WZÓR UMOWY przekazujemy osobno.")]
    [InlineData("Wzór")]
    [InlineData("WZÓR UMOWY")]
    [InlineData("Zgodnie z przypisem [1] i [zob. regulamin] oraz [sic], także [wariantowość] i [koniec].")]
    public void OrdinaryText_IsNotALeftover(string text)
    {
        var result = Final20(Letter([P(text)]));

        Assert.DoesNotContain(result.Issues, i => FinalCodes.Contains(i.Code));
    }

    [Theory]
    [InlineData("Szanowny Panie <imię i nazwisko>,", "<imię i nazwisko>")]
    [InlineData("Umowa nr <numer umowy>.", "<numer umowy>")]
    [InlineData("Termin: (<data>)", "<data>")]
    [InlineData("Imię: <...> i nazwisko.", "<...>")]
    [InlineData("Imię: <…> i nazwisko.", "<…>")]
    [InlineData("Imię: <___> i nazwisko.", "<___>")]
    [InlineData("Dane: <1. imię> i nazwisko.", "<1. imię>")]
    [InlineData("Do zapłaty <kwota w zł > brutto.", "<kwota w zł >")]
    [InlineData("Szanowna Pani < imię >,", "< imię >")]
    [InlineData("Szanowna Pani < imię i nazwisko >,", "< imię i nazwisko >")]
    [InlineData("NIP: <NIP>, termin <data: dd.mm.rrrr>.", "<NIP>")]
    // Nazwa klawisza w nawiasach ostrych jest nie do odróżnienia od zapisu zmiennego – zostaje zgłoszona.
    [InlineData("Po wpisaniu kodu naciśnij <Enter> na klawiaturze.", "<Enter>")]
    public void UnfilledVariable_IsReported(string text, string variable)
    {
        var result = Final20(Letter([P(text)]));

        var location = result.LocationsOf(FinalDocumentCodes.Variable)[0];
        Assert.Equal(variable, location.Snippet);
        Assert.Equal(new TextRange(text.IndexOf('<'), variable.Length), location.Range);
    }

    [Theory]
    [InlineData("[wariant 1]")]
    [InlineData("[koniec wariantu 1.2]")]
    [InlineData("[LUB]")]
    [InlineData("[ lub ]")]
    [InlineData("[wariant]")]
    [InlineData("[koniec wariantu]")]
    [InlineData("[Wariant 3 ]")]
    [InlineData("[Wariant A]")]
    [InlineData("[wariant 1a]")]
    [InlineData("[WARIANT 2.1]")]
    [InlineData("[wariant nr 3]")]
    [InlineData("[wariant I]")]
    [InlineData("[Wariant 1: klient firmowy]")]
    [InlineData("[wariant1]")]
    [InlineData("[koniec wariantu A]")]
    [InlineData("[Koniec wariantu 1: klient firmowy]")]
    public void VariantMarker_IsReported_AlsoInLooseNotation(string marker)
    {
        var result = Final20(Letter([P("Treść ", marker, " dalsza treść.")]));

        var location = Assert.Single(result.LocationsOf(FinalDocumentCodes.VariantMarker));
        Assert.Equal(marker, location.Snippet);
        Assert.Equal(new TextRange("Treść ".Length, marker.Length), location.Range);
    }

    // Udokumentowane ograniczenie: „[lub]” w zwykłym zdaniu i znacznik przytoczony w cudzysłowie też są zgłaszane.
    [Theory]
    [InlineData("W formularzu zaznacz pole [lub] zostaw je puste.", "[lub]")]
    [InlineData("W szablonie znacznik „[wariant 1]” oznacza początek wariantu.", "[wariant 1]")]
    public void VariantMarker_InProseOrQuoted_StaysReported(string text, string marker)
    {
        var result = Final20(Letter([P(text)]));

        Assert.Equal(marker, Assert.Single(result.LocationsOf(FinalDocumentCodes.VariantMarker)).Snippet);
    }

    [Fact]
    public void VariantMarker_LongBracketedSentence_IsNotAMarker()
    {
        var result = Final20(Letter([P("Zobacz [wariant oferty opisany szczegółowo w załączniku numer trzy do umowy ramowej] oraz [warianty].")]));

        Assert.Equal(["[warianty]"], result.LocationsOf(FinalDocumentCodes.VariantMarker).Select(l => l.Snippet));
    }

    [Theory]
    [InlineData("WZÓR")]
    [InlineData("WZÓR ")]
    [InlineData("- WZÓR -")]
    [InlineData("— WZÓR —")]
    [InlineData("*** WZÓR ***")]
    [InlineData("W Z Ó R")]
    [InlineData("WZÓR DOKUMENTU")]
    [InlineData("WZÓR PISMA")]
    [InlineData("(WZÓR)")]
    public void SampleMark_AloneInParagraph_IsReported_AlsoDecorated(string text)
    {
        var result = Final20(Letter([P("Treść pisma."), P(text)]));

        var location = Assert.Single(result.LocationsOf(FinalDocumentCodes.SampleMark));
        Assert.Equal(("body", text.Trim()), (location.Story, location.Snippet));
    }

    [Fact]
    public void SampleMark_InTableCell_IsReported_OnlyWhenItIsTheWholeCell()
    {
        var docx = Letter(
        [
            P("Treść pisma."),
            new Table(new TableRow(
                new TableCell(P("WZÓR")),
                new TableCell(P("WZÓR"), P("podpisu")),
                new TableCell(P("Wzór")))),
        ]);

        var result = Final20(docx);

        Assert.Equal("WZÓR", Assert.Single(result.LocationsOf(FinalDocumentCodes.SampleMark)).Snippet);
    }

    [Fact]
    public void SampleMark_AsWordWatermark_IsReported_ButNotInSharedTableCell()
    {
        const string v = "urn:schemas-microsoft-com:vml";
        var docx = Letter(
            [P("Treść pisma."), new Table(new TableRow(new TableCell(P("WZÓR"), P("podpisu"))))],
            main =>
            {
                var header = main.AddNewPart<HeaderPart>("rIdWatermark");
                var shape = new OpenXmlUnknownElement("v", "shape", v);
                var path = new OpenXmlUnknownElement("v", "textpath", v);
                path.SetAttribute(new OpenXmlAttribute("string", "", "WZÓR"));
                shape.Append(path);
                header.Header = new Header(new Paragraph(new Run(new Picture(shape))));
                main.Document.Body!.Elements<SectionProperties>().Last().PrependChild(new HeaderReference { Type = HeaderFooterValues.Default, Id = "rIdWatermark" });
            });

        var result = Final20(docx);

        var location = Assert.Single(result.LocationsOf(FinalDocumentCodes.SampleMark));
        Assert.Equal("WZÓR (znak wodny)", location.Snippet);
        Assert.StartsWith("header/", location.Story);
    }

    // ---- inne zestawy standardów: zestaw samoczynny „dokument finalny”

    [Theory]
    [InlineData("wcag/2.1")]
    [InlineData("firmowy/1.9")]
    [InlineData("style/1.0")]
    [InlineData("hierarchia/1.0")]
    [InlineData("wcag/2.1", "firmowy/1.9")]
    public void WithoutCorporate20_LeftoversComeFromTheImplicitFinalDocumentSet(params string[] standards)
    {
        var docx = FixtureCatalog.Build("final-leftovers");

        var template = Validate(docx, WcagDocumentKind.Template, standards);
        var final = Validate(docx, WcagDocumentKind.Final, standards);

        Assert.Equal([.. standards, FinalDocumentStandard.StandardKey], final.Standards.Select(s => s.Key));
        var leftovers = final.For(FinalDocumentStandard.StandardKey).ToList();
        Assert.Equal(
            [FinalDocumentCodes.SampleMark, FinalDocumentCodes.Variable, FinalDocumentCodes.VariantMarker],
            leftovers.Select(i => i.Code).Order(StringComparer.Ordinal));
        Assert.All(leftovers, i =>
        {
            Assert.Equal(IssueSeverity.Error, i.Severity);
            Assert.Equal(SpecStatus.Required, i.Status);
            Assert.StartsWith("1. ", i.Fix);
            Assert.Empty(WcagStandard.CriteriaFor(i.Code));
        });
        // Kolory oznaczeń szablonu definiuje tylko standard 2.0.
        Assert.DoesNotContain(final.Issues, i => i.Code == FinalDocumentCodes.TemplateColor);
        // Pozostałe standardy dają w dokumencie finalnym to samo co w szablonie.
        Assert.Equal(
            template.Issues.Select(i => (i.Standard, i.Code, i.Message)),
            final.Issues.Where(i => i.Standard != FinalDocumentStandard.StandardKey).Select(i => (i.Standard, i.Code, i.Message)));
    }

    [Fact]
    public void WithCorporate20_LeftoversBelongToThatStandard_AndAreReportedOnce()
    {
        var result = Validate(FixtureCatalog.Build("final-leftovers"), WcagDocumentKind.Final, "wcag/2.1", Audit20.Key, "hierarchia/1.0");

        Assert.Equal(["wcag/2.1", Audit20.Key, "hierarchia/1.0"], result.Standards.Select(s => s.Key));
        Assert.All(FinalCodes, code => Assert.Equal(Audit20.Key, Assert.Single(result.Of(code)).Standard));
    }

    [Fact]
    public void FinalClean_WithEveryStandardSet_HasNoLeftovers_AndTheImplicitSetIsListed()
    {
        var result = Validate(FixtureCatalog.Build("final-clean"), WcagDocumentKind.Final, "wcag/2.1");

        Assert.Contains(result.Standards, s => s.Key == FinalDocumentStandard.StandardKey);
        Assert.Empty(result.For(FinalDocumentStandard.StandardKey));
    }

    [Fact]
    public void ImplicitSet_IsNotInTheCatalog_ButCanBeFoundByKey()
    {
        Assert.Null(StandardCatalog.Default.Find(FinalDocumentStandard.StandardKey));
        Assert.Same(FinalDocumentStandard.Instance, FinalDocumentStandard.Find(" Dokument-Finalny/1.0 "));
        Assert.Null(FinalDocumentStandard.Find("wcag/2.1"));
        Assert.Equal(
            [FinalDocumentCodes.VariantMarker, FinalDocumentCodes.Variable, FinalDocumentCodes.SampleMark],
            FinalDocumentStandard.Instance.Checks.SelectMany(c => c.Codes));
    }

    // ---- rejestr reguł i tabela podsumowania standardu 2.0

    [Fact]
    public void Corporate20_TemplateRegistryIsUnchanged_FinalSwapsVariantRulesForLeftoverRules()
    {
        var standard = new CorporateStandard20();

        Assert.Same(standard.Rules, standard.RulesFor(WcagDocumentKind.Template));
        Assert.Same(standard.Checks.GetType(), standard.ChecksFor(WcagDocumentKind.Template).GetType());
        Assert.Equal(standard.Checks.Select(c => c.Id), standard.ChecksFor(WcagDocumentKind.Template).Select(c => c.Id));
        Assert.DoesNotContain(standard.Descriptors, d => FinalCodes.Contains(d.Code));

        var final = standard.RulesFor(WcagDocumentKind.Final);
        Assert.DoesNotContain(final, r => r is Variants20Rule or SampleMark20Rule);
        Assert.Equal(standard.Rules.Count - 2 + FinalCodes.Length, final.Count);
        Assert.Equal(FinalCodes, final.OfType<IDescribedRule>().SelectMany(r => r.Descriptors).Select(d => d.Code).Where(FinalCodes.Contains));

        var checks = standard.ChecksFor(WcagDocumentKind.Final);
        Assert.DoesNotContain(checks, c => c.Id is "g14" or "g16");
        Assert.DoesNotContain(checks.SelectMany(c => c.Codes), TemplateOnlyCodes.Contains);
        Assert.Equal(FinalCodes, checks.Where(c => c.Section == FinalDocumentStandard.Section).SelectMany(c => c.Codes));
        Assert.Equal(standard.Checks.Count - 2 + FinalCodes.Length, checks.Count);
    }

    [Fact]
    public void FinalDescriptors_AreComplete_AndDoNotCollideWithExistingCodes()
    {
        var descriptors = new CorporateStandard20().RulesFor(WcagDocumentKind.Final).OfType<IDescribedRule>().SelectMany(r => r.Descriptors)
            .Where(d => FinalCodes.Contains(d.Code)).ToList();
        var existing = typeof(IssueCodes).GetFields().Select(f => (string)f.GetValue(null)!)
            .Concat(StandardCatalog.Default.All.SelectMany(s => s.Descriptors).Select(d => d.Code)).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(FinalCodes.Length, descriptors.Count);
        Assert.All(descriptors, d =>
        {
            Assert.DoesNotContain(d.Code, existing);
            Assert.Equal((SpecStatus.Required, IssueSeverity.Error), (d.Status, d.Severity));
            Assert.False(string.IsNullOrWhiteSpace(d.Title));
            Assert.False(string.IsNullOrWhiteSpace(d.SpecRef));
            Assert.StartsWith("1. ", d.Fix);
            Assert.Contains("„Szablon”", d.Fix);
        });
    }

    // ---- naprawa i komentarze przenoszą rodzaj dokumentu

    [Fact]
    public void Fixer_RevalidatesWithTheSameKind()
    {
        var result = new WcagDocxFixer().Fix(FixtureCatalog.Build("clean"), Profile(WcagDocumentKind.Final, Audit20.Key));

        Assert.Equal(WcagDocumentKind.Final, result.Before.DocumentKind);
        Assert.Equal(WcagDocumentKind.Final, result.After.DocumentKind);
        Assert.Contains(result.After.Issues, i => i.Code == FinalDocumentCodes.Variable);
    }

    [Fact]
    public void CommentWriter_StatesTheKind_InTheFirstComment_ForFinalResultOrWhenAsked()
    {
        var docx = FixtureCatalog.Build("clean");
        var writer = new WcagCommentWriter();
        var options = new CommentOptions { Date = new DateTimeOffset(2026, 4, 14, 10, 0, 0, TimeSpan.Zero) };
        var template = Validate(docx, WcagDocumentKind.Template, Audit20.Key);
        var final = Final20(docx);

        var plain = writer.Annotate(docx, template, options);
        var stated = writer.Annotate(docx, template, options with { DocumentKind = WcagDocumentKind.Template });
        var finalCopy = writer.Annotate(docx, final, options);

        Assert.DoesNotContain(plain.Comments, c => c.Text.Contains("Rodzaj dokumentu", StringComparison.Ordinal));
        Assert.StartsWith("Rodzaj dokumentu: szablon.\nBrak uwag po walidacji", Assert.Single(stated.Comments).Text);
        Assert.StartsWith("Rodzaj dokumentu: dokument finalny.\n", finalCopy.Comments[0].Text);
        Assert.Single(finalCopy.Comments, c => c.Text.Contains("Rodzaj dokumentu", StringComparison.Ordinal));
        Assert.Equal(final.Issues.Sum(i => i.Locations.Count), finalCopy.Comments.Count);
    }
}
