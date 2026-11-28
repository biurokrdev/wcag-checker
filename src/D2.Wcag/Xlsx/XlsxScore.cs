namespace D2.Wcag.Xlsx;

/// <summary>
/// Wskaźnik automatyczny skoroszytu Excel: ważony udział kryteriów WCAG profilu, które narzędzie oceniło automatycznie.
/// „Niespełnione” → 0; „Brak wykrytych problemów” → 1; „Do oceny ręcznej” z ostrzeżeniem (heurystyka o wysokiej pewności
/// wskazała prawdopodobny problem) → 0,5; pozostałe „Do oceny ręcznej” (także z samymi pozycjami „do weryfikacji”),
/// „Nie dotyczy” i „Zależy od programu” są poza wskaźnikiem. Waga: kryterium poziomu A = <see cref="LevelAWeight"/>,
/// AA = <see cref="LevelAaWeight"/>. Wskaźnik nie jest stopniem zgodności z WCAG (<see cref="AutomaticScore.Disclaimer"/>).
/// </summary>
public static class XlsxScore
{
    /// <summary>Waga kryterium poziomu A – jak kontroli krytycznej.</summary>
    public const int LevelAWeight = Criticalities.CriticalWeight;

    /// <summary>Waga kryterium poziomu AA – jak kontroli o wysokiej krytyczności.</summary>
    public const int LevelAaWeight = Criticalities.HighWeight;

    public static int Weight(string level) => level == "A" ? LevelAWeight : LevelAaWeight;

    public static AutomaticScore For(string wcagVersion, IReadOnlyList<XlsxCriterionResult> criteria, IReadOnlyList<XlsxFinding> findings)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        ArgumentNullException.ThrowIfNull(findings);
        var warned = findings
            .Where(f => f.Severity == XlsxSeverity.Warning)
            .SelectMany(f => f.Wcag.Select(r => r.Sc))
            .ToHashSet(StringComparer.Ordinal);
        var items = criteria
            .Select(c => new ScoreItem(c.Sc, $"{c.Sc} {c.Name}", Weight(c.Level), Outcome(c, warned)) { Level = c.Level })
            .ToList();
        return new AutomaticScore(AutomaticScore.ExcelLabel, [new ScorePart("wcag/" + wcagVersion, XlsxAuditProfile.NameOf(wcagVersion), items)]);
    }

    private static ScoreOutcome Outcome(XlsxCriterionResult criterion, HashSet<string> warned) => criterion.Status switch
    {
        XlsxCriterionStatus.Failed => ScoreOutcome.Failed,
        XlsxCriterionStatus.NoIssuesDetected => ScoreOutcome.Passed,
        XlsxCriterionStatus.ManualReview when warned.Contains(criterion.Sc) => ScoreOutcome.Warned,
        _ => ScoreOutcome.Excluded,
    };
}
