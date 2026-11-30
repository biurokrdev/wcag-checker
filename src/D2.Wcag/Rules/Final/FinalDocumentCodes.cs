namespace D2.Wcag;

/// <summary>
/// Kody zgłoszeń dokumentu finalnego (<see cref="WcagDocumentKind.Final"/>): pozostałości szablonu. Tytuł i instrukcję
/// naprawy niesie samo zgłoszenie, więc kodów nie ma w <see cref="IssueCodes"/> ani <see cref="IssueLabels"/>.
/// </summary>
public static class FinalDocumentCodes
{
    /// <summary>Pozostawiony znacznik wariantu: <c>[wariant N]</c>, <c>[koniec wariantu N]</c> albo <c>[lub]</c>.</summary>
    public const string VariantMarker = "FIN-VARIANT-MARKER";

    /// <summary>Niewypełniony zapis zmienny <c>&lt;…&gt;</c>.</summary>
    public const string Variable = "FIN-VARIABLE";

    /// <summary>Pozostawiony napis WZÓR (w treści, nagłówku strony albo jako znak wodny).</summary>
    public const string SampleMark = "FIN-SAMPLE-MARK";

    /// <summary>
    /// Tylko standard pism firmowych 2.0: tekst w kolorze zarezerwowanym dla oznaczeń szablonu (#0000FF, #AB0066),
    /// np. wstawiona wartość, której nie przywrócono koloru tekstu.
    /// </summary>
    public const string TemplateColor = "F20-FINAL-TEMPLATE-COLOR";
}
