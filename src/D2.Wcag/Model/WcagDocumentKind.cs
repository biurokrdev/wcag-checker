namespace D2.Wcag;

/// <summary>
/// Rodzaj sprawdzanego dokumentu. Decyduje, czy oznaczenia szablonu (znaczniki wariantów, zapisy zmienne, napis WZÓR)
/// są oczekiwaną częścią treści, czy pozostałością, której w gotowym piśmie być nie może.
/// </summary>
public enum WcagDocumentKind
{
    /// <summary>
    /// Szablon: może zawierać warianty (<c>[wariant N]</c>, <c>[koniec wariantu N]</c>, <c>[lub]</c>), zapisy zmienne
    /// (<c>&lt;…&gt;</c>) i napis WZÓR; reguły sprawdzają ich zapis i kolory. Wartość domyślna.
    /// </summary>
    Template,

    /// <summary>
    /// Dokument finalny z danymi: reguły zapisu oznaczeń szablonu nie działają, a każde pozostawione oznaczenie
    /// jest błędem (kody <c>FIN-…</c>).
    /// </summary>
    Final,
}

/// <summary>Nazwy rodzaju dokumentu: po polsku dla ludzi i jako wartość w API (<c>template</c>, <c>final</c>).</summary>
public static class WcagDocumentKinds
{
    public const string TemplateValue = "template";

    public const string FinalValue = "final";

    /// <summary>„szablon” albo „dokument finalny”.</summary>
    public static string Label(WcagDocumentKind kind) => kind switch
    {
        WcagDocumentKind.Template => "szablon",
        WcagDocumentKind.Final => "dokument finalny",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Nieznany rodzaj dokumentu."),
    };

    /// <summary>Wartość w API i konfiguracji: <c>template</c> albo <c>final</c>.</summary>
    public static string Value(WcagDocumentKind kind) => kind switch
    {
        WcagDocumentKind.Template => TemplateValue,
        WcagDocumentKind.Final => FinalValue,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Nieznany rodzaj dokumentu."),
    };

    /// <summary>Rozpoznaje <c>template</c> i <c>final</c> (bez rozróżniania wielkości liter, z pominięciem spacji na brzegach).</summary>
    public static bool TryParse(string? value, out WcagDocumentKind kind)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case TemplateValue:
                kind = WcagDocumentKind.Template;
                return true;
            case FinalValue:
                kind = WcagDocumentKind.Final;
                return true;
            default:
                kind = WcagDocumentKind.Template;
                return false;
        }
    }
}
