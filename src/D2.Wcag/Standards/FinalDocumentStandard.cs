using D2.Wcag.Rules;

namespace D2.Wcag.Standards;

/// <summary>
/// Zestaw kontroli dokumentu finalnego: pozostałości szablonu (znaczniki wariantów, zapisy zmienne, napis WZÓR).
/// Nie jest standardem do wyboru i nie ma go w <see cref="StandardCatalog"/>: walidator dołącza go sam, gdy profil ma
/// <see cref="WcagDocumentKind.Final"/>, a żaden wybrany standard nie sprawdza pozostałości szablonu (robi to
/// standard pism firmowych 2.0). Dzięki temu deklaracja „dokument finalny” działa przy każdym zestawie standardów,
/// a zgłoszenia nie są przypisywane do WCAG ani do standardu, który ich nie definiuje.
/// </summary>
public sealed class FinalDocumentStandard : DocumentStandard
{
    public const string StandardId = "dokument-finalny";

    public const string StandardVersion = "1.0";

    /// <summary>Nazwa sekcji w tabeli podsumowania.</summary>
    public const string Section = "Dokument finalny";

    public static readonly string StandardKey = Standards.StandardKey.Of(StandardId, StandardVersion);

    private FinalDocumentStandard()
    {
        Rules = FinalDocumentRules.Leftovers();
    }

    public static FinalDocumentStandard Instance { get; } = new();

    public override string Id => StandardId;

    public override string Version => StandardVersion;

    public override string Name => "Dokument finalny: pozostałości szablonu";

    public override string? Note => "Dołączany samoczynnie, gdy sprawdzany plik oznaczono jako dokument finalny.";

    public override IReadOnlyList<IDocumentRule> Rules { get; }

    public override IReadOnlyList<StandardCheck> Checks => FinalDocumentRules.LeftoverChecks();

    /// <summary>Ten zestaw, jeśli <paramref name="key"/> jest jego kluczem; inaczej <c>null</c>.</summary>
    public static IDocumentStandard? Find(string? key) =>
        string.Equals(key?.Trim(), StandardKey, StringComparison.OrdinalIgnoreCase) ? Instance : null;
}
