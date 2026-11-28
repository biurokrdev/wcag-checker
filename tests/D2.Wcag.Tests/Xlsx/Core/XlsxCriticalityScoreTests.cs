using D2.Wcag.Xlsx;
using D2.Wcag.Xlsx.Criteria;

namespace D2.Wcag.Tests.Xlsx.Core;

// Krytyczność zgłoszeń Excela (reguła domyślna + wyjątki) i wskaźnik automatyczny po kryteriach profilu.
public class XlsxCriticalityScoreTests
{
    private static readonly WcagRef LevelA = XlsxWcagCriteria.Ref("1.1.1");
    private static readonly WcagRef LevelAa = XlsxWcagCriteria.Ref("1.4.3");

    private static XlsxFinding Finding(string code, XlsxSeverity severity, params WcagRef[] wcag) => new()
    {
        Code = code,
        Title = code,
        Wcag = wcag,
        CheckType = severity == XlsxSeverity.Error ? XlsxCheckType.Auto : XlsxCheckType.Heuristic,
        Severity = severity,
        Message = "x",
        FixInstruction = "x",
        Location = XlsxLocation.Workbook(),
    };

    private static XlsxCriterionResult Criterion(string sc, string level, XlsxCriterionStatus status) =>
        new(sc, "Kryterium " + sc, level, ["2.1", "2.2"], status, "powód", "https://example.org", [], 0);

    [Fact]
    public void Levels_OfTestCriteria()
    {
        Assert.Equal("A", LevelA.Level);
        Assert.Equal("AA", LevelAa.Level);
    }

    [Theory]
    [InlineData(XlsxSeverity.Error, "A", IssueCriticality.Critical)]
    [InlineData(XlsxSeverity.Error, "AA", IssueCriticality.High)]
    [InlineData(XlsxSeverity.Error, "A+AA", IssueCriticality.Critical)]
    [InlineData(XlsxSeverity.Error, "", IssueCriticality.High)]
    [InlineData(XlsxSeverity.Warning, "A", IssueCriticality.Medium)]
    [InlineData(XlsxSeverity.Warning, "AA", IssueCriticality.Medium)]
    // „Do weryfikacji” to heurystyka o niższej pewności – narzędzie nie przesądza, że problem istnieje.
    [InlineData(XlsxSeverity.NeedsReview, "A", IssueCriticality.Low)]
    [InlineData(XlsxSeverity.Info, "", IssueCriticality.Low)]
    public void Default_DerivesFromSeverityAndCriterionLevel(XlsxSeverity severity, string levels, IssueCriticality expected)
    {
        var wcag = levels.Split('+', StringSplitOptions.RemoveEmptyEntries).Select(l => l == "A" ? LevelA : LevelAa).ToArray();

        Assert.Equal(expected, XlsxCriticalities.Default(severity, wcag));
        Assert.Equal(expected, Finding("XL-TEST", severity, wcag).Criticality);
    }

    [Fact]
    public void Exceptions_ApplyOnlyToErrors_AndHaveReasons()
    {
        // Wykres bez opisu: kryterium poziomu A (domyślnie krytyczny), ale dane są w komórkach → wysoki.
        Assert.Equal(IssueCriticality.High, Finding("XL-CHART-ALT", XlsxSeverity.Error, LevelA).Criticality);
        Assert.Equal(IssueCriticality.Critical, Finding("XL-ALT-MISSING", XlsxSeverity.Error, LevelA).Criticality);
        Assert.Equal(IssueCriticality.Medium, Finding("XL-CHART-ALT", XlsxSeverity.Warning, LevelA).Criticality);
        Assert.Equal(IssueCriticality.Low, Finding("XL-CHART-ALT", XlsxSeverity.NeedsReview, LevelA).Criticality);

        var known = XlsxRules.All.SelectMany(r => r.Descriptors).ToDictionary(d => d.Code, StringComparer.Ordinal);
        Assert.All(XlsxCriticalities.Exceptions, e =>
        {
            Assert.False(string.IsNullOrWhiteSpace(e.Value.Reason), e.Key);
            Assert.True(e.Value.Criticality >= IssueCriticality.High, e.Key);
            // Wyjątek dotyczy istniejącej reguły automatycznej (tylko ona daje błąd) i zmienia wynik reguły domyślnej.
            Assert.True(known.TryGetValue(e.Key, out var descriptor), e.Key + ": nieznany kod");
            Assert.Equal(XlsxCheckType.Auto, descriptor!.CheckType);
            Assert.NotEqual(XlsxCriticalities.Default(XlsxSeverity.Error, descriptor.Wcag), e.Value.Criticality);
        });
    }

    [Fact]
    public void Score_WeightsCriteriaByLevel_AndExcludesManualNotApplicableAndSoftware()
    {
        var criteria = new[]
        {
            Criterion("1.1.1", "A", XlsxCriterionStatus.Failed),
            Criterion("1.3.1", "A", XlsxCriterionStatus.NoIssuesDetected),
            Criterion("1.4.3", "AA", XlsxCriterionStatus.NoIssuesDetected),
            // Ostrzeżenie heurystyki o wysokiej pewności → 0,5.
            Criterion("2.4.6", "AA", XlsxCriterionStatus.ManualReview),
            // Samo „do weryfikacji” albo brak zgłoszeń: ocena ręczna, poza wskaźnikiem.
            Criterion("1.3.3", "A", XlsxCriterionStatus.ManualReview),
            Criterion("1.4.5", "AA", XlsxCriterionStatus.ManualReview),
            Criterion("2.1.1", "A", XlsxCriterionStatus.NotApplicable),
            Criterion("1.4.4", "AA", XlsxCriterionStatus.SoftwareDependent),
        };
        var findings = new[]
        {
            Finding("XL-ALT-MISSING", XlsxSeverity.Error, XlsxWcagCriteria.Ref("1.1.1")),
            Finding("XL-SHEET-NAME", XlsxSeverity.Warning, XlsxWcagCriteria.Ref("2.4.6")),
            Finding("XL-SENSORY", XlsxSeverity.NeedsReview, XlsxWcagCriteria.Ref("1.3.3")),
        };

        var score = XlsxScore.For("2.2", criteria, findings);

        var part = Assert.Single(score.Parts);
        Assert.Equal("wcag/2.2", part.Key);
        Assert.Equal(XlsxAuditProfile.NameOf("2.2"), part.Name);
        Assert.Equal(
            [
                ("1.1.1", 4, ScoreOutcome.Failed), ("1.3.1", 4, ScoreOutcome.Passed), ("1.4.3", 3, ScoreOutcome.Passed), ("2.4.6", 3, ScoreOutcome.Warned),
                ("1.3.3", 4, ScoreOutcome.Excluded), ("1.4.5", 3, ScoreOutcome.Excluded), ("2.1.1", 4, ScoreOutcome.Excluded), ("1.4.4", 3, ScoreOutcome.Excluded),
            ],
            part.Items.Select(i => (i.Id, i.Weight, i.Outcome)));
        // (4·0 + 4·1 + 3·1 + 3·0,5) / (4+4+3+3) = 8,5/14 = 60,7 → 61.
        Assert.Equal(new ScoreTotals(4, 2, 1, 1, 4, 14, 8.5), score.Totals);
        Assert.Equal(61, score.Value);
        Assert.Equal(AutomaticScore.ExcelLabel, score.Label);
    }

    [Fact]
    public void Score_IsNull_WhenNoCriterionWasEvaluatedAutomatically()
    {
        var score = XlsxScore.For("2.2", [Criterion("1.3.3", "A", XlsxCriterionStatus.ManualReview), Criterion("2.1.1", "A", XlsxCriterionStatus.NotApplicable)], []);

        Assert.Null(score.Value);
        Assert.Equal(2, score.Totals.Excluded);
    }

    public static IEnumerable<object[]> Cases() => XlsxSnapshotCases.All();

    [Theory]
    [MemberData(nameof(Cases))]
    public void Auditor_AttachesScoreAndCriticality_ConsistentWithCriteria(string fixture, string version)
    {
        var result = new WcagXlsxAuditor().Audit(XlsxSnapshotCases.Load(fixture), new XlsxAuditProfile { WcagVersion = version });

        var score = Assert.IsType<AutomaticScore>(result.Score);
        Assert.Equal(result.Criteria.Select(c => c.Sc), score.Parts.Single().Items.Select(i => i.Id));
        Assert.Equal(result.Criteria.Count(c => c.Status == XlsxCriterionStatus.Failed), score.Totals.Failed);
        Assert.Equal(result.Criteria.Count(c => c.Status == XlsxCriterionStatus.NoIssuesDetected), score.Totals.Passed);
        if (score.Value is { } value)
        {
            Assert.InRange(value, 0, 100);
            Assert.Equal(score.Totals.Failed == 0 && score.Totals.Warned == 0, value == 100);
        }
        else
        {
            Assert.Equal(0, score.Totals.Counted);
        }

        var counts = result.CriticalityCounts;
        Assert.Equal(result.Findings.Count, counts.Critical + counts.High + counts.Medium + counts.Low);
        Assert.Equal(result.Counts.Errors, counts.Critical + counts.High);
        Assert.Equal(result.Counts.Warnings, counts.Medium);
        Assert.Equal(result.Counts.NeedsReview + result.Counts.Info, counts.Low);
    }

    [Fact]
    public void UnreadableFile_HasNoScore()
    {
        var result = new WcagXlsxAuditor().Audit([1, 2, 3]);

        Assert.False(result.IsReadable);
        Assert.Null(result.Score);
        Assert.Equal(new CriticalityCounts(0, 0, 0, 0), result.CriticalityCounts);
    }
}
