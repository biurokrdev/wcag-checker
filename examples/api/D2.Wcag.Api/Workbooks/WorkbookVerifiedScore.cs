using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Reports;
using D2.Wcag.Xlsx;

namespace D2.Wcag.Api.Workbooks;

/// <summary>
/// Wskaźnik skoroszytu z uwzględnieniem pracy człowieka w aplikacji:
/// <list type="bullet">
/// <item>odhaczone pytania checklisty – kryterium „do oceny ręcznej”, którego wszystkie pytania odhaczono (i które nie ma
/// już błędów ani ostrzeżeń), wchodzi do wskaźnika jako spełnione; nieodhaczone zostaje poza wskaźnikiem;</item>
/// <item>zgłoszenia oznaczone jako zweryfikowane – nie liczą się już jako błąd ani ostrzeżenie.</item>
/// </list>
/// Kryteria „nie dotyczy” i „zależy od programu” zostają poza wskaźnikiem; wagi się nie zmieniają. Bez odhaczeń
/// i weryfikacji wynik jest dokładnie taki jak w raporcie.
/// </summary>
public static class WorkbookVerifiedScore
{
    public static AdjustedScoreResponse Apply(WorkbookValidationResponse report, IReadOnlySet<string> checkedManual, IReadOnlySet<int> verified)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (checkedManual.Count == 0 && verified.Count == 0)
        {
            return new AdjustedScoreResponse(0, report.Criticality) { Score = report.Score };
        }

        return new AdjustedScoreResponse(verified.Count, Criticality(report, verified))
        {
            Score = report.Score is { } score ? Score(report, score, checkedManual, verified) : null,
        };
    }

    /// <summary>Raport z podmienionym wskaźnikiem i licznikami – do eksportu.</summary>
    public static WorkbookValidationResponse Adjusted(WorkbookValidationResponse report, IReadOnlySet<string> checkedManual, IReadOnlySet<int> verified)
    {
        var adjusted = Apply(report, checkedManual, verified);
        return report with { Score = adjusted.Score, Criticality = adjusted.Criticality };
    }

    public static IReadOnlySet<string> ValidChecks(WorkbookValidationResponse report, IEnumerable<string>? checkedManual)
    {
        var known = report.ManualChecks.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        return (checkedManual ?? []).Where(known.Contains).ToHashSet(StringComparer.Ordinal);
    }

    private static ScoreDto Score(WorkbookValidationResponse report, ScoreDto score, IReadOnlySet<string> checkedManual, IReadOnlySet<int> verified)
    {
        var criteria = report.Criteria.ToDictionary(c => c.Sc, StringComparer.Ordinal);
        var parts = score.Parts.Select(part => new ScorePart(
            part.Key,
            part.Name,
            part.Items.Select(item => new ScoreItem(
                item.Id, item.Name, item.Weight,
                criteria.TryGetValue(item.Id, out var criterion) ? Outcome(report, criterion, item.Outcome, checkedManual, verified) : item.Outcome)
            {
                Criticality = item.Criticality,
                Level = item.Level,
            }).ToList())).ToList();

        var notes = new List<string>();
        if (checkedManual.Count > 0)
        {
            notes.Add($"Uwzględniono odhaczone pytania checklisty ({checkedManual.Count}): kryterium, którego wszystkie pytania odhaczono, liczy się jako spełnione.");
        }

        if (verified.Count > 0)
        {
            notes.Add($"Pominięto zgłoszenia oznaczone jako zweryfikowane ręcznie ({verified.Count}).");
        }

        return ScoreDto.From(new AutomaticScore(score.Label, parts), string.Join(" ", new[] { score.Formula }.Concat(notes)));
    }

    private static ScoreOutcome Outcome(
        WorkbookValidationResponse report, WorkbookCriterionDto criterion, ScoreOutcome original, IReadOnlySet<string> checkedManual, IReadOnlySet<int> verified)
    {
        if (criterion.Status is XlsxCriterionStatus.NotApplicable or XlsxCriterionStatus.SoftwareDependent)
        {
            return original;
        }

        var findings = report.Findings.Where(f => f.Wcag.Any(w => w.Sc == criterion.Sc)).ToList();
        var errors = findings.Where(f => f.Severity == XlsxSeverity.Error).ToList();
        if (criterion.Status == XlsxCriterionStatus.Failed && errors.Count == 0)
        {
            // Stanu „niespełnione” nie da się powiązać ze zgłoszeniami z listy – zostaje wynik biblioteki.
            return original;
        }

        if (errors.Any(f => !verified.Contains(f.Index)))
        {
            return ScoreOutcome.Failed;
        }

        // Ostrzeżenie liczyło się we wskaźniku tylko wtedy, gdy biblioteka tak je potraktowała (albo kryterium miało błąd).
        var warningsCounted = original == ScoreOutcome.Warned || criterion.Status == XlsxCriterionStatus.Failed;
        if (warningsCounted && findings.Any(f => f.Severity == XlsxSeverity.Warning && !verified.Contains(f.Index)))
        {
            return ScoreOutcome.Warned;
        }

        if (criterion.Status == XlsxCriterionStatus.NoIssuesDetected)
        {
            return ScoreOutcome.Passed;
        }

        // Kryterium z częścią do oceny ręcznej: spełnione dopiero, gdy człowiek odhaczył wszystkie jego pytania.
        var checks = report.ManualChecks.Where(c => c.Wcag.Any(w => w.Sc == criterion.Sc)).ToList();
        if (checks.Count == 0)
        {
            // Bez pytań checklisty: kryterium, które miało tylko zweryfikowane zgłoszenia, jest bez zastrzeżeń;
            // samo „do oceny ręcznej” zostaje poza wskaźnikiem.
            return original is ScoreOutcome.Failed or ScoreOutcome.Warned ? ScoreOutcome.Passed : original;
        }

        return checks.All(c => checkedManual.Contains(c.Id)) ? ScoreOutcome.Passed : ScoreOutcome.Excluded;
    }

    // Excel: liczniki krytyczności liczą zgłoszenia z listy, więc każde zweryfikowane zgłoszenie odejmuje jedno.
    private static CriticalityCountsDto Criticality(WorkbookValidationResponse report, IReadOnlySet<int> verified)
    {
        int critical = report.Criticality.Critical, high = report.Criticality.High, medium = report.Criticality.Medium, low = report.Criticality.Low;
        foreach (var finding in report.Findings.Where(f => verified.Contains(f.Index)))
        {
            switch (finding.Criticality)
            {
                case IssueCriticality.Critical:
                    critical--;
                    break;
                case IssueCriticality.High:
                    high--;
                    break;
                case IssueCriticality.Medium:
                    medium--;
                    break;
                default:
                    low--;
                    break;
            }
        }

        return new CriticalityCountsDto(Math.Max(0, critical), Math.Max(0, high), Math.Max(0, medium), Math.Max(0, low));
    }
}
