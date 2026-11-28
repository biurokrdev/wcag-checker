using D2.Wcag.Docx;
using D2.Wcag.Xlsx;

namespace D2.Wcag.Tests.Core;

// Przykłady rachunku z docs/criticality.md na plikach z samples/ – liczby w dokumencie nie mogą rozjechać się z kodem.
public class ScoreExamplesTests
{
    private static byte[] Sample(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", name));

    [Fact]
    public void NonCompliantLetter_WcagAndCorporate20_Scores27()
    {
        var result = new WcagDocxValidator().Validate(Sample("przyklad_pismo_niezgodne.docx"), new WcagValidationProfile().WithStandards("wcag/2.1", "firmowy/2.0"));

        var score = result.Score!;
        Assert.Equal(new ScoreTotals(Counted: 24, Passed: 6, Warned: 11, Failed: 7, Excluded: 8, WeightTotal: 65, WeightEarned: 27), score.Parts[0].Totals);
        Assert.Equal(42, score.Parts[0].Value);
        Assert.Equal(new ScoreTotals(Counted: 23, Passed: 1, Warned: 5, Failed: 17, Excluded: 6, WeightTotal: 68, WeightEarned: 9), score.Parts[1].Totals);
        Assert.Equal(13, score.Parts[1].Value);
        Assert.Equal(new ScoreTotals(Counted: 47, Passed: 7, Warned: 16, Failed: 24, Excluded: 14, WeightTotal: 133, WeightEarned: 36), score.Totals);
        Assert.Equal(27, score.Value);
        Assert.Equal(new CriticalityCounts(Critical: 5, High: 42, Medium: 31, Low: 5), result.CriticalityCounts);
    }

    [Fact]
    public void NonCompliantLetter_WcagOnly_Scores42()
    {
        var result = new WcagDocxValidator().Validate(Sample("przyklad_pismo_niezgodne.docx"), new WcagValidationProfile().WithStandards("wcag/2.1"));

        Assert.Equal(42, result.Score!.Value);
        Assert.Equal(new CriticalityCounts(Critical: 4, High: 5, Medium: 20, Low: 3), result.CriticalityCounts);
    }

    [Fact]
    public void CompliantLetter_Scores100_WithManualChecksOutside()
    {
        var result = new WcagDocxValidator().Validate(Sample("przyklad_pismo_zgodne.docx"), new WcagValidationProfile().WithStandards("wcag/2.1", "firmowy/2.0"));

        Assert.Equal(100, result.Score!.Value);
        Assert.Equal(new ScoreTotals(Counted: 47, Passed: 47, Warned: 0, Failed: 0, Excluded: 14, WeightTotal: 133, WeightEarned: 133), result.Score.Totals);
    }

    [Fact]
    public void NonCompliantWorkbook_Scores32()
    {
        var result = new WcagXlsxAuditor().Audit(Sample("przyklad_arkusz_niezgodny.xlsx"));

        var score = result.Score!;
        Assert.Equal(new ScoreTotals(Counted: 9, Passed: 0, Warned: 6, Failed: 3, Excluded: 46, WeightTotal: 33, WeightEarned: 10.5), score.Totals);
        Assert.Equal(32, score.Value);
        var items = score.Parts.Single().Items;
        Assert.Equal(["1.1.1", "2.4.2", "4.1.2"], items.Where(i => i.Outcome == ScoreOutcome.Failed).Select(i => i.Id));
        Assert.Equal(["1.3.1", "1.4.1", "1.4.3", "1.4.11", "2.4.6", "3.3.1"], items.Where(i => i.Outcome == ScoreOutcome.Warned).Select(i => i.Id));
        Assert.Equal(new CriticalityCounts(Critical: 3, High: 1, Medium: 9, Low: 21), result.CriticalityCounts);
    }

    [Fact]
    public void CompliantWorkbook_Scores100_OnTheFewCriteriaEvaluatedAutomatically()
    {
        var result = new WcagXlsxAuditor().Audit(Sample("przyklad_arkusz_zgodny.xlsx"));

        Assert.Equal(100, result.Score!.Value);
        Assert.Equal(new ScoreTotals(Counted: 2, Passed: 2, Warned: 0, Failed: 0, Excluded: 53, WeightTotal: 8, WeightEarned: 8), result.Score.Totals);
        // Zdanie podsumowania pozostaje bez zmian – wskaźnik niczego w nim nie zmienia i nie stwierdza zgodności.
        Assert.StartsWith("Nie wykryto automatycznie niezgodności.", result.Summary);
    }
}
