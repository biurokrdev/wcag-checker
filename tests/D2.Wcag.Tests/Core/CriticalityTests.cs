using D2.Wcag.Docx;
using D2.Wcag.Rules.Hierarchy;
using D2.Wcag.Standards;

namespace D2.Wcag.Tests.Core;

// Krytyczność zgłoszeń Word: reguła domyślna (z danych zgłoszenia), tabela wyjątków i krytyczność nominalna kodów.
public class CriticalityTests
{
    private static readonly IDocumentStandard Wcag = StandardCatalog.Default.Get("wcag/2.1");
    private static readonly IDocumentStandard Corporate20 = StandardCatalog.Default.Get("firmowy/2.0");

    [Theory]
    // Błąd przy kryterium poziomu A albo przy wymaganiu WYMAGANE → krytyczny.
    [InlineData(IssueSeverity.Error, null, "A", IssueCriticality.Critical)]
    [InlineData(IssueSeverity.Error, null, "A,AA", IssueCriticality.Critical)]
    [InlineData(IssueSeverity.Error, SpecStatus.Required, "", IssueCriticality.Critical)]
    [InlineData(IssueSeverity.Error, SpecStatus.Required, "AA", IssueCriticality.Critical)]
    // Pozostałe błędy → wysoki.
    [InlineData(IssueSeverity.Error, null, "AA", IssueCriticality.High)]
    [InlineData(IssueSeverity.Error, null, "AAA", IssueCriticality.High)]
    [InlineData(IssueSeverity.Error, null, "", IssueCriticality.High)]
    [InlineData(IssueSeverity.Error, SpecStatus.Recommended, "", IssueCriticality.High)]
    // Ostrzeżenie → średni, informacja → niski – bez względu na status i poziom kryterium.
    [InlineData(IssueSeverity.Warning, null, "A", IssueCriticality.Medium)]
    [InlineData(IssueSeverity.Warning, SpecStatus.Recommended, "", IssueCriticality.Medium)]
    [InlineData(IssueSeverity.Warning, SpecStatus.Required, "A", IssueCriticality.Medium)]
    [InlineData(IssueSeverity.Info, null, "A", IssueCriticality.Low)]
    [InlineData(IssueSeverity.Info, SpecStatus.Conditional, "", IssueCriticality.Low)]
    [InlineData(IssueSeverity.Info, SpecStatus.ToVerify, "AA", IssueCriticality.Low)]
    public void Default_DerivesFromSeverityStatusAndWcagLevel(IssueSeverity severity, SpecStatus? status, string levels, IssueCriticality expected)
    {
        var wcagLevels = levels.Split(',', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(expected, IssueCriticalities.Default(severity, status, wcagLevels));
    }

    [Theory]
    // Domyślnie (bez wyjątku): poziom A → krytyczny, tylko AA → wysoki.
    [InlineData(IssueCodes.ImageMissingAltText, IssueSeverity.Error, null, IssueCriticality.Critical)]
    [InlineData(IssueCodes.TableMissingHeaders, IssueSeverity.Error, null, IssueCriticality.Critical)]
    [InlineData(IssueCodes.TitleMissing, IssueSeverity.Error, null, IssueCriticality.Critical)]
    [InlineData(IssueCodes.LanguageMissing, IssueSeverity.Error, null, IssueCriticality.Critical)]
    [InlineData(IssueCodes.TextLowContrast, IssueSeverity.Error, null, IssueCriticality.High)]
    [InlineData(IssueCodes.TitlePhraseMissing, IssueSeverity.Error, null, IssueCriticality.High)]
    [InlineData(IssueCodes.VariantMarkerUnbalanced, IssueSeverity.Error, SpecStatus.Required, IssueCriticality.Critical)]
    // Wyjątki: w dół (poziom A albo WYMAGANE, ale treść dostępna) i w górę (AA, ale tekst niewidoczny).
    [InlineData(IssueCodes.EmptyHeading, IssueSeverity.Error, null, IssueCriticality.High)]
    [InlineData(IssueCodes.ListMissingSemantic, IssueSeverity.Error, null, IssueCriticality.High)]
    [InlineData(IssueCodes.InvalidMargins, IssueSeverity.Error, SpecStatus.Required, IssueCriticality.High)]
    [InlineData(IssueCodes.TableBorderMismatch, IssueSeverity.Error, SpecStatus.Required, IssueCriticality.High)]
    [InlineData(HierarchyCodes.Skip, IssueSeverity.Error, SpecStatus.Required, IssueCriticality.High)]
    [InlineData(IssueCodes.HiddenTextLowContrast, IssueSeverity.Error, null, IssueCriticality.Critical)]
    // Wyjątek dotyczy tylko błędu: ten sam kod jako ostrzeżenie albo informacja idzie regułą domyślną.
    [InlineData(IssueCodes.InvalidMargins, IssueSeverity.Warning, null, IssueCriticality.Medium)]
    [InlineData(IssueCodes.HeadingLevelSkipped, IssueSeverity.Warning, null, IssueCriticality.Medium)]
    [InlineData(IssueCodes.HiddenTextLowContrast, IssueSeverity.Info, null, IssueCriticality.Low)]
    // Kod nieznany (własny standard): tylko reguła domyślna.
    [InlineData("MOJ-KOD", IssueSeverity.Error, null, IssueCriticality.High)]
    [InlineData("MOJ-KOD", IssueSeverity.Error, SpecStatus.Required, IssueCriticality.Critical)]
    public void Of_AppliesExceptionOnlyToErrors_OtherwiseDefault(string code, IssueSeverity severity, SpecStatus? status, IssueCriticality expected)
    {
        Assert.Equal(expected, IssueCriticalities.Of(code, severity, status));
        Assert.Equal(expected, (new WcagIssue(code, severity, IssueCategory.Quality, "x") { Status = status }).Criticality);
    }

    [Fact]
    public void Exceptions_HaveReasons_AndKeepErrorsAtHighOrCritical()
    {
        Assert.NotEmpty(IssueCriticalities.Exceptions);
        Assert.All(IssueCriticalities.Exceptions, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Value.Reason), e.Key + ": powód");
            Assert.EndsWith(".", e.Value.Reason);
            // Błąd nigdy nie schodzi poniżej poziomu wysokiego – waga i krytyczność pozostają spójne.
            Assert.True(e.Value.Criticality >= IssueCriticality.High, e.Key);
        });
    }

    [Fact]
    public void Exceptions_ChangeTheDefault_ForSomeBuiltInStandard()
    {
        // Wpis, który niczego nie zmienia w żadnym standardzie wbudowanym, jest martwy – tabela ma zawierać same odstępstwa.
        var dead = IssueCriticalities.Exceptions
            .Where(e => !StandardCatalog.Default.All.Any(s =>
            {
                var (severity, status) = IssueCriticalities.Nominal(s, e.Key);
                return Knows(s, e.Key)
                    && severity == IssueSeverity.Error
                    && IssueCriticalities.Default(severity, status, IssueCriticalities.WcagLevels(e.Key)) != e.Value.Criticality;
            }))
            .Select(e => e.Key)
            .ToList();

        Assert.Empty(dead);
    }

    [Fact]
    public void Corporate20_RequiredFormattingRules_AreHigh_AndContentBlockersStayCritical()
    {
        // Bez wyjątków prawie każdy błąd standardu 2.0 byłby krytyczny (status WYMAGANE) i poziom nic by nie mówił.
        var critical = Codes(Corporate20).Where(c => IssueCriticalities.NominalCriticality(Corporate20, c) == IssueCriticality.Critical).ToList();

        Assert.Equal(
            new[] { IssueCodes.LanguageInvalid, IssueCodes.LanguageMissing, IssueCodes.TableMissingHeaders, IssueCodes.TitleMissing, IssueCodes.VariantMarkerUnbalanced }.Order(StringComparer.Ordinal),
            critical.Order(StringComparer.Ordinal));
        Assert.Equal(IssueCriticality.High, IssueCriticalities.NominalCriticality(Corporate20, IssueCodes.InvalidMargins));
        Assert.Equal(IssueCriticality.High, IssueCriticalities.NominalCriticality(Corporate20, IssueCodes.FontFamilyMismatch));
        Assert.Equal(IssueCriticality.High, IssueCriticalities.NominalCriticality(Corporate20, Corporate20Codes.FooterMissing));
    }

    [Fact]
    public void Nominal_UsesDescriptorThenStandardStatusThenRuleSeverity()
    {
        // Deskryptor reguły (status → waga).
        Assert.Equal((IssueSeverity.Error, (SpecStatus?)SpecStatus.Required), IssueCriticalities.Nominal(Corporate20, Corporate20Codes.FooterMissing));
        Assert.Equal((IssueSeverity.Warning, (SpecStatus?)SpecStatus.Recommended), IssueCriticalities.Nominal(Corporate20, Corporate20Codes.FooterFormat));
        // Status standardu dla istniejącego kodu: w 2.0 marginesy są WYMAGANE (błąd), w WCAG ten kod nie ma statusu (ostrzeżenie).
        Assert.Equal((IssueSeverity.Error, (SpecStatus?)SpecStatus.Required), IssueCriticalities.Nominal(Corporate20, IssueCodes.InvalidMargins));
        Assert.Equal((IssueSeverity.Warning, (SpecStatus?)null), IssueCriticalities.Nominal(Wcag, IssueCodes.InvalidMargins));
        // Waga z reguły wbudowanej.
        Assert.Equal((IssueSeverity.Error, (SpecStatus?)null), IssueCriticalities.Nominal(Wcag, IssueCodes.ImageMissingAltText));
        Assert.Equal((IssueSeverity.Info, (SpecStatus?)null), IssueCriticalities.Nominal(Wcag, IssueCodes.JustifiedText));
        // Kod nieznany liczony ostrożnie jak błąd (nowe kody nie wymagają wpisu – wchodzą regułą domyślną).
        Assert.Equal((IssueSeverity.Error, (SpecStatus?)null), IssueCriticalities.Nominal(Wcag, "NOWY-KOD"));
        Assert.Equal(IssueCriticality.High, IssueCriticalities.NominalCriticality(Wcag, "NOWY-KOD"));
    }

    public static IEnumerable<object[]> Cases() => SnapshotCases.All();

    [Theory]
    [MemberData(nameof(Cases))]
    public void RealIssues_NeverExceedNominalSeverity_AndMatchDerivation(string document, string profile)
    {
        // Pilnuje tabeli wag reguł wbudowanych (BuiltInSeverities): gdyby reguła zaczęła zgłaszać kod z wyższą wagą,
        // waga kontroli we wskaźniku byłaby zaniżona.
        var validator = new WcagDocxValidator();
        var result = validator.Validate(SnapshotCases.Load(document), new WcagValidationProfile().WithStandards(SnapshotCases.StandardsOf(profile)));

        Assert.All(result.Issues, issue =>
        {
            var standard = validator.Catalog.Get(issue.Standard!);
            Assert.True(issue.Severity <= IssueCriticalities.Nominal(standard, issue.Code).Severity, $"{issue.Standard} {issue.Code}: {issue.Severity}");
            Assert.True(issue.Criticality <= IssueCriticalities.NominalCriticality(standard, issue.Code), $"{issue.Standard} {issue.Code}: {issue.Criticality}");
            Assert.Equal(IssueCriticalities.Of(issue.Code, issue.Severity, issue.Status), issue.Criticality);
            // Spójność z wagą: błąd = krytyczny albo wysoki, ostrzeżenie = średni, informacja = niski.
            Assert.True(issue.Severity switch
            {
                IssueSeverity.Error => issue.Criticality >= IssueCriticality.High,
                IssueSeverity.Warning => issue.Criticality == IssueCriticality.Medium,
                _ => issue.Criticality == IssueCriticality.Low,
            }, $"{issue.Code}: {issue.Severity} / {issue.Criticality}");
        });
        var counts = result.CriticalityCounts;
        Assert.Equal(result.Issues.Count, counts.Critical + counts.High + counts.Medium + counts.Low);
        Assert.Equal(result.Errors.Count(), counts.Critical + counts.High);
        Assert.Equal(result.Warnings.Count(), counts.Medium);
        Assert.Equal(result.Infos.Count(), counts.Low);
    }

    [Fact]
    public void Labels_AndWeights_AreDefinedForEveryLevel()
    {
        Assert.Equal(["krytyczny", "wysoki", "średni", "niski"], Criticalities.Descending.Select(Criticalities.Label));
        Assert.Equal([4, 3, 2, 1], Criticalities.Descending.Select(Criticalities.Weight));
        Assert.Equal(new CriticalityCounts(2, 1, 1, 3), CriticalityCounts.Of(
        [
            IssueCriticality.Low, IssueCriticality.Critical, IssueCriticality.Medium, IssueCriticality.Low,
            IssueCriticality.High, IssueCriticality.Critical, IssueCriticality.Low,
        ]));
    }

    internal static IEnumerable<string> Codes(IDocumentStandard standard) =>
        standard.Checks.SelectMany(c => c.Codes).Concat(standard.Descriptors.Select(d => d.Code)).Distinct(StringComparer.Ordinal);

    // Kod zna standard z rejestru szablonu albo – dla rodzaju „dokument finalny” – zestaw reguł pozostałości szablonu.
    private static bool Knows(IDocumentStandard standard, string code) =>
        Codes(standard).Contains(code, StringComparer.Ordinal)
        || D2.Wcag.Rules.FinalDocumentRules.Descriptors.Any(d => string.Equals(d.Code, code, StringComparison.Ordinal));
}
