using System.Text.Json.Serialization;

namespace D2.Wcag.Api.Contracts;

// Krytyczność zgłoszeń i wskaźnik automatyczny – kontrakty wspólne dla dokumentów Word (api/wcag-documents)
// i skoroszytów Excel (api/wcag-workbooks). Reguły i tabela wyjątków: docs/criticality.md.

/// <summary>Liczba zgłoszeń na każdym poziomie krytyczności (Word: zgłoszenia jak w „counts”; Excel: zgłoszenia z listy).</summary>
public sealed record CriticalityCountsDto(int Critical, int High, int Medium, int Low)
{
    public static CriticalityCountsDto From(CriticalityCounts c) => new(c.Critical, c.High, c.Medium, c.Low);
}

/// <summary>Wagi poziomów krytyczności i mnożniki wyników użyte we wskaźniku.</summary>
public sealed record ScoreWeightsDto(int Critical, int High, int Medium, int Low, double Passed, double Warned, double Failed)
{
    public static ScoreWeightsDto Current { get; } = new(
        Criticalities.CriticalWeight, Criticalities.HighWeight, Criticalities.MediumWeight, Criticalities.LowWeight,
        AutomaticScore.PassedCredit, AutomaticScore.WarnedCredit, AutomaticScore.FailedCredit);
}

/// <summary>Rozbicie: ile pozycji policzono, z jakim wynikiem, ile wyłączono (ocena ręczna, nie dotyczy) i sumy wag.</summary>
public sealed record ScoreTotalsDto(int Counted, int Passed, int Warned, int Failed, int Excluded, int WeightTotal, double WeightEarned)
{
    public static ScoreTotalsDto From(ScoreTotals t) => new(t.Counted, t.Passed, t.Warned, t.Failed, t.Excluded, t.WeightTotal, t.WeightEarned);
}

/// <summary>Pozycja wskaźnika: kontrola standardu (Word) albo kryterium WCAG (Excel).</summary>
public sealed record ScoreItemDto(string Id, string Name, int Weight, ScoreOutcome Outcome, string OutcomeLabel, double Credit)
{
    /// <summary>Krytyczność nominalna kontroli (Word) – z niej wynika waga.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IssueCriticality? Criticality { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CriticalityLabel { get; init; }

    /// <summary>Poziom kryterium WCAG (Excel) – z niego wynika waga.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Level { get; init; }

    public static ScoreItemDto From(ScoreItem item) => new(item.Id, item.Name, item.Weight, item.Outcome, ScoreLabels.Outcome(item.Outcome), item.Credit)
    {
        Criticality = item.Criticality,
        CriticalityLabel = item.Criticality is { } criticality ? Criticalities.Label(criticality) : null,
        Level = item.Level,
    };
}

/// <summary>Część wskaźnika: standard (Word) albo profil WCAG (Excel). Brak pola „value” oznacza „brak danych” („valueText” jest zawsze).</summary>
public sealed record ScorePartDto(
    string Key,
    string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Value,
    string ValueText,
    ScoreTotalsDto Totals,
    IReadOnlyList<ScoreItemDto> Items)
{
    public static ScorePartDto From(ScorePart part) => new(
        part.Key, part.Name, part.Value, AutomaticScore.ValueText(part.Value), ScoreTotalsDto.From(part.Totals), part.Items.Select(ScoreItemDto.From).ToList());
}

/// <summary>
/// Wskaźnik automatyczny 0–100 (brak pola „value”: brak danych). NIE jest stopniem zgodności z WCAG; zawsze z „disclaimer”.
/// „formula” opisuje słowami, jak policzono wartość; „totals” i „parts[].items” pozwalają ją odtworzyć.
/// </summary>
public sealed record ScoreDto(
    string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Value,
    string ValueText,
    string Disclaimer,
    string Formula,
    ScoreWeightsDto Weights,
    ScoreTotalsDto Totals,
    IReadOnlyList<ScorePartDto> Parts)
{
    public static ScoreDto From(AutomaticScore score, string formula) => new(
        score.Label, score.Value, AutomaticScore.ValueText(score.Value), AutomaticScore.Disclaimer, formula, ScoreWeightsDto.Current,
        ScoreTotalsDto.From(score.Totals), score.Parts.Select(ScorePartDto.From).ToList());
}

public static class ScoreLabels
{
    public const string WordFormula =
        "Wskaźnik = 100 × (suma wag kontroli pomnożonych przez wynik) / (suma wag kontroli). Liczone są kontrole automatyczne wybranych standardów; "
        + "kontrole do weryfikacji ręcznej są pominięte. Waga kontroli wynika z jej krytyczności: krytyczny 4, wysoki 3, średni 2, niski 1. "
        + "Wynik kontroli: bez zgłoszeń albo same informacje – 1; tylko ostrzeżenia – 0,5; błąd – 0.";

    public const string ExcelFormula =
        "Wskaźnik = 100 × (suma wag kryteriów pomnożonych przez wynik) / (suma wag kryteriów). Liczone są kryteria WCAG profilu ocenione automatycznie; "
        + "kryteria do oceny ręcznej, niedotyczące pliku i zależne od programu są pominięte. Waga kryterium: poziom A – 4, poziom AA – 3. "
        + "Wynik kryterium: „Brak wykrytych problemów” – 1; ostrzeżenie heurystyki o wysokiej pewności – 0,5; „Niespełnione” – 0.";

    public static string Outcome(ScoreOutcome outcome) => outcome switch
    {
        ScoreOutcome.Passed => "bez wykrytych problemów",
        ScoreOutcome.Warned => "ostrzeżenie",
        ScoreOutcome.Failed => "błąd",
        _ => "poza wskaźnikiem",
    };

    /// <summary>
    /// Pokrycie wskaźnika jednym zdaniem – stoi bezpośrednio przy wartości (raport do pobrania; ekran buduje to samo zdanie
    /// z „totals”): „Policzono 47 z 61 kontroli; 14 wymaga sprawdzenia przez człowieka.” (Word),
    /// „Policzono 2 z 55 kryteriów; 53 wymagają oceny ręcznej, nie dotyczą tego pliku albo zależą od programu.” (Excel).
    /// </summary>
    public static string Coverage(ScoreTotalsDto t, bool excel)
    {
        var all = t.Counted + t.Excluded;
        var items = excel ? (all == 1 ? "kryterium" : "kryteriów") : "kontroli";
        var counted = $"Policzono {t.Counted} z {all} {items}";
        if (t.Excluded == 0)
        {
            return counted + ".";
        }

        var mod10 = t.Excluded % 10;
        var mod100 = t.Excluded % 100;
        var plural = t.Excluded != 1 && mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14;
        var rest = (excel, plural) switch
        {
            (false, false) => "wymaga sprawdzenia przez człowieka",
            (false, true) => "wymagają sprawdzenia przez człowieka",
            (true, false) => "wymaga oceny ręcznej, nie dotyczy tego pliku albo zależy od programu",
            (true, true) => "wymagają oceny ręcznej, nie dotyczą tego pliku albo zależą od programu",
        };
        return $"{counted}; {t.Excluded} {rest}.";
    }

    /// <summary>„Policzono kontroli: 24 (bez wykrytych problemów: 18, z ostrzeżeniem: 2, z błędem: 4); pominięto: 7 (weryfikacja ręczna). Suma wag: 55,5 z 71.”</summary>
    public static string Breakdown(ScoreTotalsDto t, bool excel)
    {
        var pl = System.Globalization.CultureInfo.GetCultureInfo("pl-PL");
        var what = excel ? "kryteriów" : "kontroli";
        var excluded = excel ? "ocena ręczna, nie dotyczy albo zależy od programu" : "weryfikacja ręczna";
        return $"Policzono {what}: {t.Counted} (bez wykrytych problemów: {t.Passed}, z ostrzeżeniem: {t.Warned}, z błędem: {t.Failed}); "
            + $"pominięto: {t.Excluded} ({excluded}). Suma wag: {t.WeightEarned.ToString("0.#", pl)} z {t.WeightTotal}.";
    }
}
