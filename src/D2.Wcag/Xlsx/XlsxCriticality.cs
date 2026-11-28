namespace D2.Wcag.Xlsx;

/// <summary>
/// Krytyczność zgłoszeń skoroszytu Excel. Domyślnie WYNIKA Z DANYCH zgłoszenia (<see cref="Default"/>): waga i poziom
/// powiązanych kryteriów WCAG. Odstępstwa są w jednej tabeli <see cref="Exceptions"/> (kod → krytyczność + powód)
/// i dotyczą wyłącznie zgłoszeń o wadze błędu. Pełna tabela dla wszystkich kodów: <c>docs/criticality.md</c>.
/// </summary>
public static class XlsxCriticalities
{
    /// <summary>
    /// Reguła domyślna: błąd przy kryterium poziomu A → krytyczny; pozostałe błędy (kryterium AA) → wysoki;
    /// ostrzeżenie (heurystyka o wysokiej pewności) → średni; „do weryfikacji” (heurystyka o niższej pewności – narzędzie
    /// nie przesądza, że problem istnieje) → niski; informacja i dobra praktyka → niski.
    /// </summary>
    public static IssueCriticality Default(XlsxSeverity severity, IEnumerable<WcagRef> wcag)
    {
        ArgumentNullException.ThrowIfNull(wcag);
        return severity switch
        {
            XlsxSeverity.Error => wcag.Any(r => r.Level == "A") ? IssueCriticality.Critical : IssueCriticality.High,
            XlsxSeverity.Warning => IssueCriticality.Medium,
            _ => IssueCriticality.Low,
        };
    }

    /// <summary>Krytyczność zgłoszenia o danym kodzie i wadze: wyjątek (tylko dla błędu) albo reguła domyślna.</summary>
    public static IssueCriticality Of(string code, XlsxSeverity severity, IEnumerable<WcagRef> wcag)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (severity == XlsxSeverity.Error && ExceptionTable.TryGetValue(code, out var exception))
        {
            return exception.Criticality;
        }

        return Default(severity, wcag);
    }

    public static IssueCriticality Of(XlsxFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return Of(finding.Code, finding.Severity, finding.Wcag);
    }

    /// <summary>Tabela wyjątków: kod → krytyczność błędu i powód. Jedyne miejsce odstępstw od <see cref="Default"/>.</summary>
    public static IReadOnlyDictionary<string, CriticalityException> Exceptions => ExceptionTable;

    // Waga zgłoszeń Excela już wynika z typu kontroli i poziomu kryterium (XlsxSeverities.For), więc wyjątków jest mało:
    // „krytyczny” zostaje dla błędów poziomu A, które odcinają od treści albo od obsługi (obraz bez opisu, kontrolka bez
    // nazwy, brak tytułu skoroszytu).
    private static readonly Dictionary<string, CriticalityException> ExceptionTable = new(StringComparer.Ordinal)
    {
        ["XL-CHART-ALT"] = new(IssueCriticality.High,
            "Dane wykresu są zwykle dostępne w komórkach arkusza; brak opisu utrudnia odbiór, ale nie odcina od informacji."),
    };
}
