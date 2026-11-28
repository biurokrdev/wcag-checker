using D2.Wcag.Docx;
using D2.Wcag.Standards;
using DocumentFormat.OpenXml.Wordprocessing;

namespace D2.Wcag.Tests.Corporate20;

// Wartości oczekiwane z ustawień sprawdzania (CorporateStandard20Options.ExpectedTitle / ExpectedFooterText):
// tytuł dokumentu ma być taki jak podany (z dopiskiem instytucji), a stopka ma zawierać podany tekst.
// Bez ustawień reguły i ich kontrole nie istnieją – wynik standardu jest taki jak dotąd.
public class ExpectedValuesTests
{
    private const string Company = "SUN Leasing Sp. z o.o.";

    private static byte[] Document(string title = "Regulamin promocji. " + Company, string footer = "SUN Leasing Sp. z o.o., ul. Przykładowa 1, Warszawa") =>
        new DocxBuilder { Title = title, Author = Company }.Heading(1, "A").Paragraph("Treść.").Build20(main =>
            main.FooterParts.Single().Footer.PrependChild(new Paragraph(new Run(new Text(footer)))));

    private static WcagValidationResult Check(byte[] document, string? title = null, string? footer = null)
    {
        var standard = new CorporateStandard20(new CorporateStandard20Options { Institution = Company, ExpectedTitle = title, ExpectedFooterText = footer });
        return new WcagDocxValidator(null, StandardCatalog.Default.With(standard)).Validate(document, new WcagValidationProfile().WithStandards("firmowy/2.0"));
    }

    [Fact]
    public void WithoutSettings_ThereAreNoExpectedValueChecks()
    {
        var standard = new CorporateStandard20(Company);

        Assert.DoesNotContain(standard.Checks.SelectMany(c => c.Codes), code => code is IssueCodes.TitleNotExpected or IssueCodes.FooterTextMissing);
        Assert.Equal(new CorporateStandard20().Checks.Count, standard.Checks.Count);
        Assert.DoesNotContain(Check(Document("Coś innego. " + Company, "inna stopka")).Issues, i => i.Code is IssueCodes.TitleNotExpected or IssueCodes.FooterTextMissing);
    }

    [Theory]
    [InlineData("Regulamin promocji")]
    [InlineData("Regulamin promocji.")]
    [InlineData("regulamin promocji. SUN Leasing Sp. z o.o.")]
    public void MatchingTitle_PassesWithOrWithoutTheCompanySuffixInTheSettings(string expected)
    {
        var result = Check(Document(), title: expected);

        Assert.DoesNotContain(result.Issues, i => i.Code == IssueCodes.TitleNotExpected);
        var standard = new CorporateStandard20(new CorporateStandard20Options { Institution = Company, ExpectedTitle = expected });
        Assert.Contains(standard.Checks, check => check.Id == "expected-title");
        Assert.DoesNotContain(standard.Checks, check => check.Id == "expected-footer");
    }

    [Fact]
    public void DifferentTitle_IsAnError_WithTheExpectedTitleInTheMessage()
    {
        var issue = Assert.Single(Check(Document("Cennik usług. " + Company), title: "Regulamin promocji").Issues, i => i.Code == IssueCodes.TitleNotExpected);

        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal("Tytuł „Cennik usług. SUN Leasing Sp. z o.o.” jest inny niż podany w ustawieniach: „Regulamin promocji. SUN Leasing Sp. z o.o.”.", issue.Message);
        Assert.Equal(LocationKind.Document, issue.Locations.Single().Kind);
        Assert.False(string.IsNullOrWhiteSpace(issue.Fix));
    }

    [Theory]
    [InlineData("SUN Leasing Sp. z o.o., ul. Przykładowa 1, Warszawa")]
    [InlineData("sun leasing sp. z o.o.,  UL. PRZYKŁADOWA 1")]
    [InlineData("ul. Przykładowa 1, Warszawa")]
    public void FooterWithTheText_Passes_IgnoringCaseAndSpacing(string expected)
    {
        Assert.DoesNotContain(Check(Document(), footer: expected).Issues, i => i.Code == IssueCodes.FooterTextMissing);
    }

    [Fact]
    public void FooterWithoutTheText_IsAWarning_WithTheExpectedTextInTheMessage()
    {
        var issue = Assert.Single(Check(Document(footer: "Inna spółka"), footer: "SUN Leasing Sp. z o.o.").Issues, i => i.Code == IssueCodes.FooterTextMissing);

        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Equal("Stopka strony nie zawiera tekstu podanego w ustawieniach: „SUN Leasing Sp. z o.o.”.", issue.Message);
        Assert.False(string.IsNullOrWhiteSpace(issue.Fix));
    }
}
