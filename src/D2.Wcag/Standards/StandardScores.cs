namespace D2.Wcag.Standards;

/// <summary>
/// Wskaźnik automatyczny dokumentu Word: ważony udział kontroli automatycznych standardów bez zastrzeżeń.
/// Pozycjami są kontrole standardu (<see cref="IDocumentStandard.Checks"/>, te same wiersze co w tabeli podsumowania);
/// kontrole ręczne są wyłączone. Standard bez zadeklarowanych kontroli jest liczony po kodach swoich reguł
/// (<see cref="IDocumentStandard.Descriptors"/>). Waga kontroli to waga jej krytyczności nominalnej – najwyższej,
/// jaką mogą dać jej kody w tym standardzie (<see cref="IssueCriticalities.NominalCriticality"/>). Wynik kontroli:
/// błąd → 0, tylko ostrzeżenia → 0,5, bez zgłoszeń albo same informacje → 1.
/// </summary>
public static class StandardScores
{
    /// <summary>Wskaźnik dla zgłoszeń <paramref name="issues"/> (ostemplowanych kluczem standardu) i zastosowanych standardów.</summary>
    public static AutomaticScore For(IReadOnlyList<IDocumentStandard> standards, IReadOnlyList<WcagIssue> issues, WcagDocumentKind kind = WcagDocumentKind.Template)
    {
        ArgumentNullException.ThrowIfNull(standards);
        ArgumentNullException.ThrowIfNull(issues);
        return new AutomaticScore(AutomaticScore.WordLabel, standards.Select(s => Part(s, issues, kind)).ToList());
    }

    /// <summary>Krytyczność nominalna kontroli: najwyższa z krytyczności nominalnych jej kodów; bez kodów – niska.</summary>
    public static IssueCriticality NominalCriticality(IDocumentStandard standard, StandardCheck check)
    {
        ArgumentNullException.ThrowIfNull(standard);
        ArgumentNullException.ThrowIfNull(check);
        return check.Codes.Count == 0
            ? IssueCriticality.Low
            : check.Codes.Max(code => IssueCriticalities.NominalCriticality(standard, code));
    }

    private static ScorePart Part(IDocumentStandard standard, IReadOnlyList<WcagIssue> issues, WcagDocumentKind kind)
    {
        var key = standard.Key();
        var own = issues.Where(i => string.Equals(i.Standard, key, StringComparison.OrdinalIgnoreCase)).ToList();
        // Kontrole właściwe dla rodzaju dokumentu (dokument finalny ma własną sekcję zamiast wariantów).
        var checks = standard.ChecksFor(kind);
        if (checks.Count == 0)
        {
            checks = standard.Descriptors
                .GroupBy(d => d.Code, StringComparer.Ordinal)
                .Select(g => new StandardCheck(g.Key, standard.Name, g.First().Title, [g.Key]))
                .ToList();
        }

        var items = new List<ScoreItem>();
        var covered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var check in checks)
        {
            covered.UnionWith(check.Codes);
            if (check.Manual)
            {
                items.Add(new ScoreItem(check.Id, check.Name, 0, ScoreOutcome.Excluded));
                continue;
            }

            var criticality = NominalCriticality(standard, check);
            var matched = own.Where(i => check.Codes.Contains(i.Code, StringComparer.Ordinal));
            items.Add(new ScoreItem(check.Id, check.Name, Criticalities.Weight(criticality), Outcome(matched)) { Criticality = criticality });
        }

        // Zgłoszenie spoza kontroli standardu (wiersz „Inne” w podsumowaniu) nie może zniknąć ze wskaźnika: błąd albo
        // ostrzeżenie o takim kodzie jest osobną pozycją. Sama informacja nie jest kontrolą i wskaźnika nie zmienia.
        foreach (var group in own.Where(i => !covered.Contains(i.Code)).GroupBy(i => i.Code, StringComparer.Ordinal))
        {
            var outcome = Outcome(group);
            if (outcome == ScoreOutcome.Passed)
            {
                continue;
            }

            var criticality = IssueCriticalities.NominalCriticality(standard, group.Key);
            var top = group.Max(i => i.Criticality);
            criticality = top > criticality ? top : criticality;
            var first = group.First();
            items.Add(new ScoreItem(group.Key, first.Title ?? IssueLabels.Of(group.Key), Criticalities.Weight(criticality), outcome) { Criticality = criticality });
        }

        return new ScorePart(key, standard.Name, items);
    }

    private static ScoreOutcome Outcome(IEnumerable<WcagIssue> matched)
    {
        var outcome = ScoreOutcome.Passed;
        foreach (var issue in matched)
        {
            if (issue.Severity == IssueSeverity.Error)
            {
                return ScoreOutcome.Failed;
            }

            if (issue.Severity == IssueSeverity.Warning)
            {
                outcome = ScoreOutcome.Warned;
            }
        }

        return outcome;
    }
}
