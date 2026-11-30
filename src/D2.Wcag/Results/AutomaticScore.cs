namespace D2.Wcag;

/// <summary>Wynik jednej pozycji wskaźnika (kontroli standardu albo kryterium WCAG).</summary>
public enum ScoreOutcome
{
    /// <summary>Bez zgłoszeń (albo same informacje): pełny zaliczony udział, mnożnik 1.</summary>
    Passed,

    /// <summary>Tylko ostrzeżenia: połowa udziału, mnożnik 0,5.</summary>
    Warned,

    /// <summary>Błąd: mnożnik 0.</summary>
    Failed,

    /// <summary>Poza wskaźnikiem: ocena ręczna, nie dotyczy albo zależy od programu.</summary>
    Excluded,
}

/// <summary>
/// Pozycja wskaźnika: kontrola standardu (Word) albo kryterium WCAG (Excel) z wagą, wynikiem i mnożnikiem.
/// <see cref="Criticality"/> to krytyczność nominalna, z której wynika waga; <see cref="Level"/> – poziom kryterium WCAG.
/// </summary>
public sealed record ScoreItem(string Id, string Name, int Weight, ScoreOutcome Outcome)
{
    public IssueCriticality? Criticality { get; init; }

    public string? Level { get; init; }

    /// <summary>Mnożnik wagi: 1, 0,5 albo 0; pozycja wyłączona nie wchodzi do wskaźnika.</summary>
    public double Credit => AutomaticScore.Credit(Outcome);
}

/// <summary>Część wskaźnika: jeden standard (Word) albo profil WCAG (Excel) z własną wartością i pozycjami.</summary>
public sealed record ScorePart(string Key, string Name, IReadOnlyList<ScoreItem> Items)
{
    public ScoreTotals Totals { get; } = ScoreTotals.Of(Items);

    /// <summary>0–100 albo <c>null</c>, gdy żadna pozycja nie weszła do wskaźnika („brak danych”).</summary>
    public int? Value => Totals.Value;
}

/// <summary>Rozbicie wskaźnika: ile pozycji policzono, z jakim wynikiem, ile wyłączono i suma wag.</summary>
public sealed record ScoreTotals(int Counted, int Passed, int Warned, int Failed, int Excluded, int WeightTotal, double WeightEarned)
{
    /// <summary>
    /// round(100 × Σ waga·mnożnik / Σ waga), zaokrąglenie połówek w górę; <c>null</c> przy braku policzonych pozycji.
    /// 100 jest zarezerwowane dla sytuacji, w której wszystkie policzone pozycje są bez zastrzeżeń – wynik z ostrzeżeniem
    /// albo błędem, który zaokrągliłby się do 100, to 99.
    /// </summary>
    public int? Value
    {
        get
        {
            if (Counted == 0 || WeightTotal == 0)
            {
                return null;
            }

            var value = (int)Math.Round(100.0 * WeightEarned / WeightTotal, MidpointRounding.AwayFromZero);
            return value == 100 && (Warned > 0 || Failed > 0) ? 99 : value;
        }
    }

    public static ScoreTotals Of(IEnumerable<ScoreItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        int passed = 0, warned = 0, failed = 0, excluded = 0, total = 0;
        var earned = 0.0;
        foreach (var item in items)
        {
            switch (item.Outcome)
            {
                case ScoreOutcome.Excluded:
                    excluded++;
                    continue;
                case ScoreOutcome.Passed:
                    passed++;
                    break;
                case ScoreOutcome.Warned:
                    warned++;
                    break;
                default:
                    failed++;
                    break;
            }

            total += item.Weight;
            earned += item.Weight * item.Credit;
        }

        return new ScoreTotals(passed + warned + failed, passed, warned, failed, excluded, total, earned);
    }
}

/// <summary>
/// Wskaźnik automatyczny 0–100: ważony udział kontroli automatycznych bez zastrzeżeń. NIE jest stopniem zgodności
/// z WCAG ani ze standardem – zgodność z WCAG jest zero-jedynkowa dla każdego kryterium i wymaga oceny ręcznej;
/// wskaźnik nie ma progu „zaliczenia”. Zawsze pokazywany z <see cref="Disclaimer"/>.
/// </summary>
public sealed record AutomaticScore(string Label, IReadOnlyList<ScorePart> Parts)
{
    /// <summary>Obowiązkowe zastrzeżenie przy każdej prezentacji wskaźnika (ekran, eksport, dokumentacja API).</summary>
    public const string Disclaimer =
        "Wskaźnik automatyczny – nie potwierdza zgodności. Zgodność z WCAG wymaga spełnienia wszystkich kryteriów poziomu A i AA oraz oceny ręcznej.";

    /// <summary>Nazwa wskaźnika dla dokumentu Word.</summary>
    public const string WordLabel = "Wskaźnik zgodności z wybranymi standardami (automatyczny)";

    /// <summary>Nazwa wskaźnika dla skoroszytu Excel (raport Excela nigdy nie mówi o zgodności).</summary>
    public const string ExcelLabel = "Wskaźnik automatyczny";

    public const double PassedCredit = 1.0;

    public const double WarnedCredit = 0.5;

    public const double FailedCredit = 0.0;

    public static double Credit(ScoreOutcome outcome) => outcome switch
    {
        ScoreOutcome.Passed => PassedCredit,
        ScoreOutcome.Warned => WarnedCredit,
        _ => FailedCredit,
    };

    /// <summary>Łącznie po wszystkich częściach: pozycje wszystkich standardów w jednej puli (nie średnia z części).</summary>
    public ScoreTotals Totals { get; } = ScoreTotals.Of(Parts.SelectMany(p => p.Items));

    /// <summary>0–100 albo <c>null</c> („brak danych”), gdy nie było ani jednej kontroli automatycznej.</summary>
    public int? Value => Totals.Value;

    /// <summary>„72 na 100” albo „brak danych”.</summary>
    public static string ValueText(int? value) =>
        value is { } number ? $"{number} na 100" : "brak danych";
}
