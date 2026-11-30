using System.ComponentModel.DataAnnotations;

namespace D2.Wcag.Api.Contracts;

// multipart/form-data z dokumentem wybranym przez użytkownika.
public sealed class CheckDocumentRequest
{
    [Required(ErrorMessage = "Nie przesłano pliku.")]
    public IFormFile? File { get; set; }

    // Klucze standardów „id/wersja” (pole powtarzane); pusto = domyślne z konfiguracji API.
    public List<string>? Standards { get; set; }

    // Rodzaj dokumentu: template (szablon, domyślnie) albo final (dokument finalny – pozostałości szablonu są błędami).
    // Inna wartość = 400 „Nieznany rodzaj dokumentu.” (DocumentKindField.Parse).
    public string? DocumentKind { get; set; }

    // Nazwa firmy (spółki), z którą standard pism firmowych 2.0 porównuje tytuł i autora; pusta = nazwa z konfiguracji API.
    [MaxLength(200)]
    public string? Institution { get; set; }

    // Oczekiwany tytuł dokumentu (z dopiskiem firmy albo bez): inny tytuł w pliku = zgłoszenie TITLE_NOT_EXPECTED
    // standardu pism 2.0; pusty = bez tej kontroli.
    [MaxLength(500)]
    public string? Title { get; set; }

    // Tekst, który ma być w stopce strony: brak = zgłoszenie FOOTER_TEXT_MISSING standardu pism 2.0; pusty = bez tej kontroli.
    [MaxLength(1000)]
    public string? FooterText { get; set; }
}

// Wartość pola documentKind spoza listy: 400 „Nieznany rodzaj dokumentu.” (ProblemDetails, jak nieznany standard).
public sealed class UnknownDocumentKindException(string value)
    : Exception($"Nieznany rodzaj dokumentu „{value}”. Dozwolone wartości: template (szablon), final (dokument finalny).");

// Pole formularza documentKind wspólne dla walidacji i naprawy.
public static class DocumentKindField
{
    // null albo puste = pole pominięte (szablon, bez podawania rodzaju w odpowiedzi i raporcie).
    public static WcagDocumentKind? Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return WcagDocumentKinds.TryParse(value, out var kind) ? kind : throw new UnknownDocumentKindException(value.Trim());
    }
}

// JSON z listą wystąpień oznaczonych w aplikacji jako zweryfikowane: przeliczenie wskaźnika (reports/{id}/score)
// i kopia z komentarzami (reports/{id}/commented-document). Treść żądania jest opcjonalna.
public sealed class VerifiedFindingsRequest
{
    public List<int>? Verified { get; set; }
}

// JSON do eksportu raportu: które wystąpienia człowiek oznaczył jako zweryfikowane i czy dołączyć wycinki podglądu.
public sealed class ExportReportRequest
{
    public List<int>? Verified { get; set; }

    public bool IncludePreviews { get; set; } = true;

    [MaxLength(200)]
    public string? Reviewer { get; set; }
}

// multipart/form-data z dokumentem i danymi, których naprawa nie wymyśli sama (wszystkie opcjonalne).
public sealed class FixDocumentRequest
{
    [Required(ErrorMessage = "Nie przesłano pliku.")]
    public IFormFile? File { get; set; }

    public List<string>? Standards { get; set; }

    // Jak w walidacji: naprawa sprawdza dokument przed i po, więc rodzaj dokumentu przechodzi do obu wyników.
    public string? DocumentKind { get; set; }

    [MaxLength(500)]
    public string? Title { get; set; }

    [MaxLength(200)]
    public string? Author { get; set; }

    // Np. pl-PL; pusty = język domyślny z profilu.
    [MaxLength(20)]
    public string? Language { get; set; }
}
