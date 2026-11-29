using D2.Wcag.Api.Reports;
using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Documents;

namespace D2.Wcag.Api.Validation;

// Serwis aplikacyjny za kontrolerem: przyjęty dokument + wybrane standardy → biblioteka → odpowiedź.
public interface IDocumentCheckService
{
    StandardsResponse Standards();

    /// <param name="documentKind">Rodzaj dokumentu z żądania; <c>null</c> = pole pominięte (szablon).</param>
    /// <param name="institution">Nazwa firmy dla standardu pism firmowych 2.0; <c>null</c> albo pusta = z konfiguracji.</param>
    /// <param name="expectedTitle">Oczekiwany tytuł dokumentu (standard pism 2.0); pusty = bez tej kontroli.</param>
    /// <param name="expectedFooterText">Tekst, który ma być w stopce (standard pism 2.0); pusty = bez tej kontroli.</param>
    ValidationResponse Validate(
        WordDocument document, IReadOnlyList<string>? standards, WcagDocumentKind? documentKind = null, string? institution = null,
        string? expectedTitle = null, string? expectedFooterText = null);

    FixResponse Fix(WordDocument document, IReadOnlyList<string>? standards, string? title, string? author, string? language, WcagDocumentKind? documentKind = null);

    /// <summary>Podgląd wystąpienia z raportu w pamięci: strona schematu z zaznaczeniem i powiększony wycinek.</summary>
    FindingPreviewDto Preview(string reportId, int findingIndex);

    /// <summary>Podgląd dowolnego miejsca dokumentu po kluczu wystąpienia (np. <c>body:Paragraph:12</c>), także bez zgłoszenia.</summary>
    FindingPreviewDto PreviewLocation(string reportId, string key);

    /// <summary>Raport do pliku: <c>docx</c> (OpenXml) albo <c>pdf</c> (schemat stron), ze stanem weryfikacji ręcznej i wycinkami podglądu.</summary>
    ExportedReport Export(string reportId, ExportReportRequest request, string format);

    /// <summary>
    /// Wskaźnik i liczniki krytyczności raportu bez wystąpień oznaczonych jako zweryfikowane (nie liczą się już jako
    /// błąd ani ostrzeżenie); bez zweryfikowanych – jak w raporcie.
    /// </summary>
    AdjustedScoreResponse Score(string reportId, IReadOnlyList<int>? verified);
}

public sealed record ExportedReport(string FileName, string ContentType, byte[] Content);

// Podgląd miejsca po kluczu: klucz nie jest kluczem miejsca albo w dokumencie nie ma takiego elementu (400).
public sealed class InvalidLocationException(string message) : Exception(message);

public static class WcagProfileSection
{
    public const string Name = "Wcag";

    public const string CorporateStandards = "Wcag:CorporateStandards";

    public const string StyleGallery = "Wcag:StyleGallery";

    public const string Corporate20 = "Wcag:Corporate20";

    public const string Selection = "Wcag:Selection";
}

/// <summary>
/// Zasady wyboru standardów w aplikacji (sekcja <c>Wcag:Selection</c>): których standardów nie pokazuje lista wyboru
/// i które są dołączane same, gdy wybrano inny standard. Biblioteka tych zasad nie zna – profil dostaje gotową listę.
/// </summary>
public sealed class StandardSelectionOptions
{
    /// <summary>Wyłącznik całości (testy, integracje, które chcą dokładnie tych standardów, które podały).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Klucze „id/wersja” standardów, których <c>GET standards</c> nie zwraca (ekran nie daje ich wybrać).
    /// Żądanie nadal może wskazać taki standard wprost.
    /// </summary>
    public List<string> Hidden { get; set; } = [];

    /// <summary>Standardy dołączane same: zawsze wtedy, gdy wśród wybranych jest standard o jednym z podanych identyfikatorów.</summary>
    public List<ImpliedStandard> Implied { get; set; } = [];

    /// <summary>Wybrane standardy uzupełnione o dołączane same (na końcu, w kolejności z konfiguracji, bez powtórzeń).</summary>
    public IReadOnlyList<string> Expand(IReadOnlyList<string> selected)
    {
        if (!Enabled || Implied.Count == 0)
        {
            return selected;
        }

        var result = selected.ToList();
        var ids = selected.Select(key => key.Split('/')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var implied in Implied)
        {
            if (!string.IsNullOrWhiteSpace(implied.Standard)
                && implied.When.Any(ids.Contains)
                && !result.Contains(implied.Standard, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(implied.Standard);
            }
        }

        return result;
    }

    public bool IsHidden(string key) => Enabled && Hidden.Contains(key, StringComparer.OrdinalIgnoreCase);
}

/// <summary>Standard (<see cref="Standard"/>, klucz „id/wersja”) dołączany, gdy wybrano standard o identyfikatorze z <see cref="When"/> (np. <c>firmowy</c>, <c>wcag</c>).</summary>
public sealed class ImpliedStandard
{
    public string Standard { get; set; } = "";

    public List<string> When { get; set; } = [];
}
