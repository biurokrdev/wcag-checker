using D2.Wcag.Docx;
using D2.Wcag.Fixes;
using D2.Wcag.Rules;
using D2.Wcag.Standards;

namespace D2.Wcag.Tests.Core;

// Wskaźnik automatyczny: arytmetyka (wagi, mnożniki, zaokrąglenie), przypadki brzegowe i liczenie po kontrolach standardu.
public class AutomaticScoreTests
{
    private static ScoreItem Item(int weight, ScoreOutcome outcome) => new("x", "x", weight, outcome);

    [Fact]
    public void Totals_WeightPassedWarnedFailed_AndSkipExcluded()
    {
        var totals = ScoreTotals.Of(
        [
            Item(4, ScoreOutcome.Passed), Item(4, ScoreOutcome.Failed), Item(3, ScoreOutcome.Warned),
            Item(2, ScoreOutcome.Passed), Item(1, ScoreOutcome.Warned), Item(0, ScoreOutcome.Excluded), Item(9, ScoreOutcome.Excluded),
        ]);

        // Σ waga = 4+4+3+2+1 = 14; Σ waga·mnożnik = 4·1 + 4·0 + 3·0,5 + 2·1 + 1·0,5 = 8; 100·8/14 = 57,14 → 57.
        Assert.Equal(new ScoreTotals(Counted: 5, Passed: 2, Warned: 2, Failed: 1, Excluded: 2, WeightTotal: 14, WeightEarned: 8), totals);
        Assert.Equal(57, totals.Value);
    }

    [Theory]
    [InlineData(ScoreOutcome.Passed, 1.0)]
    [InlineData(ScoreOutcome.Warned, 0.5)]
    [InlineData(ScoreOutcome.Failed, 0.0)]
    [InlineData(ScoreOutcome.Excluded, 0.0)]
    public void Credit_PerOutcome(ScoreOutcome outcome, double credit)
    {
        Assert.Equal(credit, AutomaticScore.Credit(outcome));
        Assert.Equal(credit, Item(3, outcome).Credit);
    }

    [Fact]
    public void Value_IsNull_WhenNothingWasCounted_Never100()
    {
        Assert.Null(ScoreTotals.Of([]).Value);
        Assert.Null(ScoreTotals.Of([Item(0, ScoreOutcome.Excluded), Item(4, ScoreOutcome.Excluded)]).Value);
        Assert.Null(new AutomaticScore("x", []).Value);
        Assert.Null(new AutomaticScore("x", [new ScorePart("a/1", "A", [])]).Value);
        Assert.Equal("brak danych", AutomaticScore.ValueText(null));
        Assert.Equal("72 na 100", AutomaticScore.ValueText(72));
    }

    [Fact]
    public void Value_Extremes_AndRounding()
    {
        Assert.Equal(100, ScoreTotals.Of([Item(4, ScoreOutcome.Passed), Item(1, ScoreOutcome.Passed)]).Value);
        Assert.Equal(0, ScoreTotals.Of([Item(4, ScoreOutcome.Failed), Item(1, ScoreOutcome.Failed)]).Value);
        Assert.Equal(50, ScoreTotals.Of([Item(3, ScoreOutcome.Warned)]).Value);
        // Połówki w górę: 100·1/8 = 12,5 → 13.
        Assert.Equal(13, ScoreTotals.Of([Item(1, ScoreOutcome.Passed), Item(3, ScoreOutcome.Failed), Item(4, ScoreOutcome.Failed)]).Value);
    }

    [Fact]
    public void Value_100_IsReservedForNoWarningsAndNoErrors()
    {
        // 399,5/400 = 99,875 → zaokrągla się do 100, ale jedna kontrola ma ostrzeżenie: wskaźnik to 99.
        var items = Enumerable.Repeat(Item(4, ScoreOutcome.Passed), 99).Append(Item(1, ScoreOutcome.Warned)).Append(Item(3, ScoreOutcome.Passed)).ToList();
        var totals = ScoreTotals.Of(items);

        Assert.Equal(399.5, totals.WeightEarned);
        Assert.Equal(400, totals.WeightTotal);
        Assert.Equal(99, totals.Value);
    }

    [Fact]
    public void Overall_PoolsItemsOfAllParts_NotAverageOfParts()
    {
        var score = new AutomaticScore("x",
        [
            new ScorePart("a/1", "A", [Item(4, ScoreOutcome.Passed), Item(4, ScoreOutcome.Passed), Item(4, ScoreOutcome.Passed)]),
            new ScorePart("b/1", "B", [Item(4, ScoreOutcome.Failed)]),
        ]);

        Assert.Equal([100, 0], score.Parts.Select(p => p.Value));
        Assert.Equal(75, score.Value);
        Assert.Equal(4, score.Totals.Counted);
    }

    // ---- kontrole standardu

    private sealed class TestStandard(string id, IReadOnlyList<StandardCheck> checks, IReadOnlyList<RuleDescriptor>? descriptors = null) : DocumentStandard
    {
        public override string Id => id;

        public override string Version => "1.0";

        public override string Name => "Standard " + id;

        public override IReadOnlyList<IDocumentRule> Rules => [];

        public override IReadOnlyList<IDocumentFix> Fixes => [];

        public override IReadOnlyList<StandardCheck> Checks => checks;

        public override IReadOnlyList<RuleDescriptor> Descriptors => descriptors ?? [];
    }

    private static RuleDescriptor Descriptor(string code, SpecStatus status) => new(code, status, IssueCategory.Quality, "Reguła " + code, "Popraw.");

    private static WcagIssue Issue(string code, IssueSeverity severity, string standard, SpecStatus? status = null) =>
        new(code, severity, IssueCategory.Quality, "x") { Standard = standard, Status = status };

    [Fact]
    public void Standard_ChecksAreItems_ManualExcluded_WeightFromNominalCriticality()
    {
        var standard = new TestStandard("t",
        [
            new StandardCheck("alt", "S", "Tekst alternatywny", [IssueCodes.ImageMissingAltText, IssueCodes.ImageAltTextPlaceholder]),
            new StandardCheck("contrast", "S", "Kontrast", [IssueCodes.TextLowContrast]),
            new StandardCheck("caps", "S", "Wielkie litery", [IssueCodes.CapsTextPresent]),
            new StandardCheck("justified", "S", "Justowanie", [IssueCodes.JustifiedText]),
            new StandardCheck("manual", "S", "Ręczna", [], Manual: true),
        ]);
        var issues = new[]
        {
            // Kontrola „alt” ma wagę 4 (kod błędu poziomu A), ale zgłoszono tylko ostrzeżenie → 0,5.
            Issue(IssueCodes.ImageAltTextPlaceholder, IssueSeverity.Warning, "t/1.0"),
            Issue(IssueCodes.TextLowContrast, IssueSeverity.Error, "t/1.0"),
            Issue(IssueCodes.JustifiedText, IssueSeverity.Info, "t/1.0"),
            // Zgłoszenie innego standardu nie obciąża tego.
            Issue(IssueCodes.CapsTextPresent, IssueSeverity.Warning, "inny/1.0"),
        };

        var score = StandardScores.For([standard], issues);

        var part = Assert.Single(score.Parts);
        Assert.Equal("t/1.0", part.Key);
        Assert.Equal(
            [
                ("alt", IssueCriticality.Critical, 4, ScoreOutcome.Warned),
                ("contrast", IssueCriticality.High, 3, ScoreOutcome.Failed),
                ("caps", IssueCriticality.Medium, 2, ScoreOutcome.Passed),
                ("justified", IssueCriticality.Low, 1, ScoreOutcome.Passed),
            ],
            part.Items.Where(i => i.Outcome != ScoreOutcome.Excluded).Select(i => (i.Id, i.Criticality!.Value, i.Weight, i.Outcome)));
        Assert.Equal(ScoreOutcome.Excluded, part.Items.Single(i => i.Id == "manual").Outcome);
        // (4·0,5 + 3·0 + 2·1 + 1·1) / (4+3+2+1) = 5/10 → 50.
        Assert.Equal(new ScoreTotals(4, 2, 1, 1, 1, 10, 5), part.Totals);
        Assert.Equal(50, score.Value);
        Assert.Equal(AutomaticScore.WordLabel, score.Label);
    }

    [Fact]
    public void Standard_WithoutChecks_IsScoredByRuleDescriptors()
    {
        var standard = new TestStandard("d", [], [Descriptor("D-REQ", SpecStatus.Required), Descriptor("D-REC", SpecStatus.Recommended), Descriptor("D-COND", SpecStatus.Conditional)]);

        var clean = StandardScores.For([standard], []);
        var broken = StandardScores.For([standard], [Issue("D-REQ", IssueSeverity.Error, "d/1.0", SpecStatus.Required)]);

        Assert.Equal([("D-REQ", 4), ("D-REC", 2), ("D-COND", 1)], clean.Parts[0].Items.Select(i => (i.Id, i.Weight)));
        Assert.Equal(100, clean.Value);
        // (0 + 2 + 1) / 7 = 42,86 → 43.
        Assert.Equal(43, broken.Value);
    }

    [Fact]
    public void Standard_WithoutAutomaticChecks_HasNoData()
    {
        var onlyManual = new TestStandard("m", [new StandardCheck("manual", "S", "Ręczna", [], Manual: true)]);
        var empty = new TestStandard("e", []);

        var score = StandardScores.For([onlyManual, empty], []);

        Assert.Null(score.Value);
        Assert.All(score.Parts, p => Assert.Null(p.Value));
        Assert.Equal(1, score.Totals.Excluded);
        Assert.Equal(0, score.Totals.Counted);
    }

    [Fact]
    public void IssueOutsideChecks_CountsWhenWarningOrError_InfoDoesNot()
    {
        var standard = new TestStandard("o", [new StandardCheck("caps", "S", "Wielkie litery", [IssueCodes.CapsTextPresent])]);

        var info = StandardScores.For([standard], [Issue(IssueCodes.ManualCheckSuggested, IssueSeverity.Info, "o/1.0")]);
        var error = StandardScores.For([standard], [Issue("OBCY-KOD", IssueSeverity.Error, "o/1.0")]);

        Assert.Equal(100, info.Value);
        Assert.Single(info.Parts[0].Items);
        // Kontrola „caps” (waga 2) zaliczona, błąd spoza kontroli (wysoki, waga 3) → 2/5 = 40.
        Assert.Equal(40, error.Value);
        Assert.Equal(("OBCY-KOD", 3, ScoreOutcome.Failed), error.Parts[0].Items.Select(i => (i.Id, i.Weight, i.Outcome)).Last());
    }

    [Fact]
    public void BuiltInStandards_HaveAutomaticChecksWithWeights()
    {
        Assert.All(StandardCatalog.Default.All, standard =>
        {
            var part = Assert.Single(StandardScores.For([standard], []).Parts);
            Assert.Equal(100, part.Value);
            Assert.All(part.Items.Where(i => i.Outcome != ScoreOutcome.Excluded), i => Assert.InRange(i.Weight, 1, 4));
            Assert.Equal(standard.Checks.Count(c => c.Manual), part.Totals.Excluded);
        });
    }

    public static IEnumerable<object[]> Cases() => SnapshotCases.All();

    [Theory]
    [MemberData(nameof(Cases))]
    public void Validator_AttachesScore_ConsistentWithIssues(string document, string profile)
    {
        var result = new WcagDocxValidator().Validate(SnapshotCases.Load(document), new WcagValidationProfile().WithStandards(SnapshotCases.StandardsOf(profile)));

        var score = Assert.IsType<AutomaticScore>(result.Score);
        Assert.Equal(result.Standards.Select(s => s.Key), score.Parts.Select(p => p.Key));
        Assert.InRange(score.Value!.Value, 0, 100);
        // Brak błędów i ostrzeżeń ⇔ 100; błąd albo ostrzeżenie zawsze obniża wskaźnik.
        Assert.Equal(!result.Errors.Any() && !result.Warnings.Any(), score.Value == 100);
        Assert.Equal(result.Errors.Any(), score.Totals.Failed > 0);
    }

    [Fact]
    public void UnreadableDocument_HasNoScore()
    {
        var result = new WcagDocxValidator().Validate([1, 2, 3]);

        Assert.False(result.IsDocumentReadable);
        Assert.Null(result.Score);
    }

    [Fact]
    public void Disclaimer_AndLabels_AreFixed()
    {
        Assert.Equal(
            "Wskaźnik automatyczny – nie potwierdza zgodności. Zgodność z WCAG wymaga spełnienia wszystkich kryteriów poziomu A i AA oraz oceny ręcznej.",
            AutomaticScore.Disclaimer);
        Assert.Equal("Wskaźnik zgodności z wybranymi standardami (automatyczny)", AutomaticScore.WordLabel);
        Assert.Equal("Wskaźnik automatyczny", AutomaticScore.ExcelLabel);
    }
}
