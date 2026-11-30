using System.ComponentModel.DataAnnotations;
using D2.Wcag.Api.Documents;
using D2.Wcag.Api.Gallery;
using D2.Wcag.Docx;
using D2.Wcag.Standards;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace D2.Wcag.Api.Prepare;

// „Przygotuj dokument” (tylko Word .docx): kopia wczytanego dokumentu z tym, czego wymaga każdy plik, a czego nie warto
// powtarzać ręcznie. Każda zmiana jest osobną decyzją z żądania (nic nie dzieje się bez zaznaczenia): Galeria stylów
// Standardu pism firmowych 2.0, tytuł, autor i język, stopka z numerem strony i tekstem, marginesy oraz pojedyncze
// poprawki (wyjustowanie, wiersz nagłówkowy tabel, niepodzielne wiersze, puste nagłówki, listy, tekst alternatywny).
// Bez raportu w pamięci.

// multipart/form-data: plik i ustawienia z ekranu.
public sealed class PrepareDocumentRequest
{
    [Required(ErrorMessage = "Nie przesłano pliku.")]
    public IFormFile? File { get; set; }

    // Nazwa firmy (spółki): autor dokumentu i dopisek w tytule; pusta = nazwa z konfiguracji API.
    [MaxLength(200)]
    public string? Institution { get; set; }

    // Tytuł dokumentu wpisywany do właściwości pliku (z opcją Metadata); pusty = tytuł z pliku albo z jego nazwy.
    [MaxLength(500)]
    public string? Title { get; set; }

    // Tekst dopisywany do stopki strony (z opcją Footer), np. nazwa spółki albo dane rejestrowe.
    [MaxLength(1000)]
    public string? FooterText { get; set; }

    // Style Standardu pism firmowych 2.0 dołożone do Galerii stylów (style z pliku zostają bez zmian).
    public bool Gallery { get; set; }

    // Tytuł z dopiskiem firmy, autor = firma, język dokumentu.
    public bool Metadata { get; set; }

    // Stopka z numerem strony (i tekstem z FooterText).
    public bool Footer { get; set; }

    // Marginesy ze standardu.
    public bool Margins { get; set; }

    // Wyrównanie do lewej zamiast wyjustowania.
    public bool Justification { get; set; }

    // Pierwszy wiersz tabeli oznaczony jako nagłówkowy (powtarzany na kolejnych stronach).
    public bool TableHeaders { get; set; }

    // Wiersze tabel niedzielone między strony.
    public bool TableRows { get; set; }

    // Styl nagłówka zdjęty z pustych akapitów.
    public bool EmptyHeadings { get; set; }

    // Akapity z ręcznym wypunktowaniem zamienione na listę.
    public bool Lists { get; set; }

    // Tymczasowy tekst alternatywny („Obraz N”) dla obrazów bez opisu.
    public bool AltText { get; set; }
}

// Wynik: plik w Base64, style Galerii (jak w style-gallery; bez opcji Gallery – pusto) i lista zmian jednym zdaniem każda.
public sealed record PrepareDocumentResponse(
    string FileName,
    string Standard,
    string Institution,
    int Added,
    int Existing,
    IReadOnlyList<StyleGalleryStyleDto> Styles,
    IReadOnlyList<string> Changes,
    string DocumentBase64);

/// <summary>
/// Walidator i naprawa dla nazwy firmy podanej w żądaniu: standard pism firmowych 2.0 z tą nazwą zamiast nazwy
/// z konfiguracji (przy wielu spółkach nazwa różni się między dokumentami). Bez nazwy – narzędzia z konfiguracji.
/// </summary>
public sealed class InstitutionTools(
    IWcagDocxValidator validator,
    IWcagDocxFixer fixer,
    StandardCatalog catalog,
    IOptions<WcagValidationProfile> profile,
    IOptions<CorporateStandard20Options> corporate)
{
    public string Default => string.IsNullOrWhiteSpace(corporate.Value.Institution) ? CorporateStandard20.DefaultInstitution : corporate.Value.Institution.Trim();

    /// <param name="institution">Nazwa firmy; pusta = z konfiguracji.</param>
    /// <param name="expectedTitle">Oczekiwany tytuł dokumentu; pusty = bez tej kontroli.</param>
    /// <param name="expectedFooterText">Tekst, który ma być w stopce; pusty = bez tej kontroli.</param>
    public (IWcagDocxValidator Validator, IWcagDocxFixer Fixer, StandardCatalog Catalog, string Institution) For(
        string? institution, string? expectedTitle = null, string? expectedFooterText = null)
    {
        var name = string.IsNullOrWhiteSpace(institution) ? Default : institution.Trim();
        var title = string.IsNullOrWhiteSpace(expectedTitle) ? null : expectedTitle.Trim();
        var footer = string.IsNullOrWhiteSpace(expectedFooterText) ? null : expectedFooterText.Trim();
        if (title is null && footer is null && string.Equals(name, Default, StringComparison.Ordinal))
        {
            return (validator, fixer, catalog, Default);
        }

        // Ten sam klucz „firmowy/2.0” zastępuje w katalogu standard z konfiguracji; układ i style danych rejestrowych zostają.
        var options = new CorporateStandard20Options
        {
            Institution = name,
            Layout = corporate.Value.Layout,
            RegistrationDataStyles = corporate.Value.RegistrationDataStyles,
            ExpectedTitle = title,
            ExpectedFooterText = footer,
        };
        var own = catalog.With(new CorporateStandard20(options));
        return (new WcagDocxValidator(profile.Value, own), new WcagDocxFixer(profile.Value, own), own, name);
    }
}

public interface IDocumentPreparationService
{
    PrepareDocumentResponse Prepare(WordDocument document, PrepareDocumentRequest settings);
}

public sealed class DocumentPreparationService(IWcagStyleGalleryWriter gallery, InstitutionTools tools) : IDocumentPreparationService
{
    public const string FileNameSuffix = "_przygotowany";

    private const string FooterStyleName = WcagStyleGalleryWriter.Prefix + " Stopka";

    private static readonly string[] MetadataCodes =
    [
        IssueCodes.TitleMissing, IssueCodes.TitleGeneric, IssueCodes.TitleSuffixInvalid, IssueCodes.AuthorMissing,
        IssueCodes.AuthorNotInstitution, IssueCodes.LanguageMissing, IssueCodes.LanguageInvalid,
    ];

    private static readonly string[] FooterCodes = [IssueCodes.FooterMissing, IssueCodes.PageNumbersMissing];

    private static readonly string[] MarginCodes = [IssueCodes.MarginsMissing, IssueCodes.InvalidMargins];

    // Naprawy pochodzą z tych dwóch standardów, niezależnie od tego, co jest zaznaczone do sprawdzania.
    private static readonly string[] Standards = ["wcag/2.1", "firmowy/2.0"];

    public PrepareDocumentResponse Prepare(WordDocument document, PrepareDocumentRequest settings)
    {
        var (_, fixer, _, institution) = tools.For(settings.Institution);
        var content = document.Content;
        var changes = new List<string>();

        // Galeria tylko wtedy, gdy ją wybrano; bez niej plik nie dostaje żadnych stylów standardu.
        StyleGalleryDocument? styled = null;
        if (settings.Gallery)
        {
            try
            {
                styled = gallery.Apply(content);
            }
            catch (StyleGalleryException ex)
            {
                throw new StyleGalleryRejectedException(ex.Message);
            }

            content = styled.Content;
            if (styled.Added > 0)
            {
                changes.Add($"Dodano style standardu do Galerii stylów ({styled.Added}).");
            }
        }

        var title = settings.Title?.Trim();
        if (settings.Metadata && !string.IsNullOrEmpty(title))
        {
            content = Edit(content, package =>
            {
                var current = package.PackageProperties.Title?.Trim() ?? "";
                // Tytuł z ustawień zastępuje dotychczasowy; dopisek firmy dokłada naprawa metadanych.
                if (current.StartsWith(title, StringComparison.Ordinal))
                {
                    return false;
                }

                package.PackageProperties.Title = title;
                changes.Add($"Wpisano tytuł „{title}”.");
                return true;
            });
        }

        var codes = new HashSet<string>(StringComparer.Ordinal);
        if (settings.Metadata)
        {
            codes.UnionWith(MetadataCodes);
        }

        if (settings.Footer)
        {
            codes.UnionWith(FooterCodes);
        }

        if (settings.Margins)
        {
            codes.UnionWith(MarginCodes);
        }

        // Pojedyncze poprawki: każda jest osobną decyzją.
        (bool Chosen, string Code)[] single =
        [
            (settings.Justification, IssueCodes.JustificationForbidden),
            (settings.TableHeaders, IssueCodes.TableMissingHeaders),
            (settings.TableRows, IssueCodes.TableRowCanSplit),
            (settings.EmptyHeadings, IssueCodes.EmptyHeading),
            (settings.Lists, IssueCodes.ListMissingSemantic),
            (settings.AltText, IssueCodes.ImageMissingAltText),
        ];
        codes.UnionWith(single.Where(s => s.Chosen).Select(s => s.Code));

        if (codes.Count > 0)
        {
            var result = fixer.Fix(content, new WcagValidationProfile().WithStandards(Standards), new WcagFixOptions
            {
                FileName = document.FileName,
                Title = title,
                Author = institution,
                Codes = codes,
            });
            content = result.Document;
            changes.AddRange(result.Applied.Select(a => a.Description));
        }

        var footerText = settings.FooterText?.Trim();
        if (settings.Footer && !string.IsNullOrEmpty(footerText))
        {
            content = Edit(content, package =>
            {
                if (!AddFooterText(package, footerText))
                {
                    return false;
                }

                changes.Add($"Do stopki dopisano „{footerText}”.");
                return true;
            });
        }

        return new PrepareDocumentResponse(
            Path.GetFileNameWithoutExtension(document.FileName) + FileNameSuffix + ".docx",
            WcagStyleGalleryWriter.StandardName,
            institution,
            styled?.Added ?? 0,
            styled?.Existing ?? 0,
            styled?.Styles.Select(s => new StyleGalleryStyleDto(s.DisplayName, s.Kind, s.InGallery, s.Action)).ToList() ?? [],
            changes,
            Convert.ToBase64String(content));
    }

    // Zmiana w kopii pakietu; gdy akcja nic nie zmieniła, zwracane są te same bajty.
    private static byte[] Edit(byte[] content, Func<WordprocessingDocument, bool> change)
    {
        using var stream = new MemoryStream();
        stream.Write(content);
        bool changed;
        using (var package = WordprocessingDocument.Open(stream, true))
        {
            changed = change(package);
        }

        return changed ? stream.ToArray() : content;
    }

    // Tekst trafia na początek stopki domyślnej ostatniej sekcji, w stylu „SUN Stopka” (gdy plik go ma); nic nie robi, gdy
    // dokument nie ma stopki albo stopka już ten tekst zawiera.
    private static bool AddFooterText(WordprocessingDocument package, string text)
    {
        var main = package.MainDocumentPart;
        var section = main?.Document.Body?.Elements<SectionProperties>().LastOrDefault();
        var reference = section?.Elements<FooterReference>().FirstOrDefault(r => r.Type is null || r.Type == HeaderFooterValues.Default);
        if (main is null || reference?.Id?.Value is not { } id || !main.TryGetPartById(id, out var part) || part is not FooterPart { Footer: { } footer })
        {
            return false;
        }

        if (footer.InnerText.Contains(text, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var paragraph = new Paragraph(new Run(new Text(text) { Space = DocumentFormat.OpenXml.SpaceProcessingModeValues.Preserve }));
        var styleId = main.StyleDefinitionsPart?.Styles?.Elements<Style>()
            .FirstOrDefault(s => string.Equals(s.StyleName?.Val?.Value, FooterStyleName, StringComparison.OrdinalIgnoreCase))?.StyleId?.Value;
        if (styleId is not null)
        {
            paragraph.PrependChild(new ParagraphProperties(new ParagraphStyleId { Val = styleId }));
        }

        footer.PrependChild(paragraph);
        return true;
    }
}

[ApiController]
[Route("api/wcag-documents")]
public sealed class PrepareDocumentController(IDocumentPreparationService service) : ControllerBase
{
    private const long RequestLimitBytes = WordDocument.MaxSizeBytes + 1024 * 1024;

    // 400 „Nie można przyjąć pliku.” (pusty, za duży, nie DOCX); 422 „Nie można przygotować pliku z Galerią stylów.”
    // (szablon, plik z makrami, Strict Open XML, plik uszkodzony).
    [HttpPost("prepare")]
    [Consumes("multipart/form-data")]
    [Produces("application/json")]
    [RequestSizeLimit(RequestLimitBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = RequestLimitBytes)]
    [ProducesResponseType(typeof(PrepareDocumentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PrepareDocumentResponse>> Prepare([FromForm] PrepareDocumentRequest request, CancellationToken ct)
    {
        var file = request.File!;
        if (file.Length > WordDocument.MaxSizeBytes)
        {
            throw new DocumentRejectedException($"Plik jest za duży. Dopuszczalny rozmiar to {WordDocument.MaxSizeBytes / (1024 * 1024)} MB.");
        }

        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        return Ok(service.Prepare(WordDocument.Create(file.FileName, buffer.ToArray()), request));
    }
}
