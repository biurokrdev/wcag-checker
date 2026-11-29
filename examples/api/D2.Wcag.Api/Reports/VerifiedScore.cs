using System.Text.Json.Serialization;
using D2.Wcag.Api.Contracts;

namespace D2.Wcag.Api.Reports;

/// <summary>
/// Wskaźnik i liczniki krytyczności po odliczeniu zgłoszeń, które człowiek oznaczył w aplikacji jako zweryfikowane:
/// takie zgłoszenie nie liczy się już jako błąd ani ostrzeżenie. <see cref="Verified"/> to liczba pominiętych wystąpień.
/// </summary>
public sealed record AdjustedScoreResponse(int Verified, CriticalityCountsDto Criticality)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ScoreDto? Score { get; init; }
}

/// <summary>
/// Przelicza wskaźnik automatyczny raportu z pominięciem zweryfikowanych wystąpień. Kontrola wskaźnika, której
/// wszystkie błędy zweryfikowano, liczy się jak kontrola bez zastrzeżeń (albo tylko z ostrzeżeniami, jeśli te zostały);
/// wagi kontroli i kontrole wyłączone ze wskaźnika zostają bez zmian. Bez zweryfikowanych wystąpień wynik jest
/// dokładnie taki jak w raporcie.
/// </summary>
public static class VerifiedScore
{
    /// <summary>Indeksy wystąpień z żądania ograniczone do tych, które raport faktycznie ma.</summary>
    public static IReadOnlySet<int> Valid(IEnumerable<int>? verified, int findingCount) =>
        (verified ?? []).Where(i => i >= 0 && i < findingCount).ToHashSet();

    public static AdjustedScoreResponse Apply(ValidationResponse report, IReadOnlySet<int> verified)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(verified);
        if (verified.Count == 0)
        {
            return new AdjustedScoreResponse(0, report.Criticality) { Score = report.Score };
        }

        return new AdjustedScoreResponse(verified.Count, Criticality(report, verified))
        {
            Score = report.Score is { } score ? Score(report, score, verified) : null,
        };
    }

    /// <summary>Raport z podmienionym wskaźnikiem i licznikami – do eksportu.</summary>
    public static ValidationResponse Adjusted(ValidationResponse report, IReadOnlySet<int> verified)
    {
        var adjusted = Apply(report, verified);
        return report with { Score = adjusted.Score, Criticality = adjusted.Criticality };
    }

    private static ScoreDto Score(ValidationResponse report, ScoreDto score, IReadOnlySet<int> verified)
    {
        var parts = score.Parts.Select(part => new ScorePart(
            part.Key,
            part.Name,
            part.Items.Select(item => new ScoreItem(item.Id, item.Name, item.Weight, Outcome(report, part.Key, item, verified))
            {
                Criticality = item.Criticality,
                Level = item.Level,
            }).ToList())).ToList();
        return ScoreDto.From(new AutomaticScore(score.Label, parts), score.Formula);
    }

    private static ScoreOutcome Outcome(ValidationResponse report, string standard, ScoreItemDto item, IReadOnlySet<int> verified)
    {
        if (item.Outcome is ScoreOutcome.Passed or ScoreOutcome.Excluded)
        {
            return item.Outcome;
        }

        // Kody, które zdecydowały o wyniku kontroli: szczegóły jej wiersza w tabeli podsumowania; pozycja spoza kontroli
        // standardu (wiersz „Inne”) ma za identyfikator sam kod zgłoszenia.
        var codes = report.SummaryTable
            .Where(section => string.Equals(section.Standard, standard, StringComparison.OrdinalIgnoreCase))
            .SelectMany(section => section.Rows)
            .Where(row => string.Equals(row.Id, item.Id, StringComparison.Ordinal))
            .SelectMany(row => row.Details.Select(detail => detail.Code))
            .ToHashSet(StringComparer.Ordinal);
        if (codes.Count == 0)
        {
            codes.Add(item.Id);
        }

        var own = report.Findings
            .Where(f => string.Equals(f.Standard, standard, StringComparison.OrdinalIgnoreCase) && codes.Contains(f.Code))
            .ToList();
        if (own.Count == 0)
        {
            // Wyniku nie da się powiązać z wystąpieniami na liście – zostaje taki, jak policzyła biblioteka.
            return item.Outcome;
        }

        var outcome = ScoreOutcome.Passed;
        foreach (var finding in own.Where(f => !verified.Contains(f.Index)))
        {
            if (finding.Severity == IssueSeverity.Error)
            {
                return ScoreOutcome.Failed;
            }

            if (finding.Severity == IssueSeverity.Warning)
            {
                outcome = ScoreOutcome.Warned;
            }
        }

        return outcome;
    }

    // Liczniki krytyczności liczą zgłoszenia (nie wystąpienia): zgłoszenie znika z licznika, gdy zweryfikowano
    // wszystkie jego wystąpienia.
    private static CriticalityCountsDto Criticality(ValidationResponse report, IReadOnlySet<int> verified)
    {
        int critical = report.Criticality.Critical, high = report.Criticality.High, medium = report.Criticality.Medium, low = report.Criticality.Low;
        foreach (var issue in Issues(report.Findings))
        {
            if (!issue.All(f => verified.Contains(f.Index)))
            {
                continue;
            }

            switch (issue[0].Criticality)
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

    // Kolejne wystąpienia tego samego zgłoszenia stoją na liście obok siebie.
    private static IEnumerable<List<FindingDto>> Issues(IReadOnlyList<FindingDto> findings)
    {
        List<FindingDto>? current = null;
        foreach (var finding in findings)
        {
            if (current is not null && Same(current[0], finding) && current.Count < finding.OccurrenceCount)
            {
                current.Add(finding);
                continue;
            }

            if (current is not null)
            {
                yield return current;
            }

            current = [finding];
        }

        if (current is not null)
        {
            yield return current;
        }
    }

    private static bool Same(FindingDto a, FindingDto b) =>
        a.Code == b.Code && a.Standard == b.Standard && a.Severity == b.Severity && a.Message == b.Message && a.OccurrenceCount == b.OccurrenceCount;
}
