using System.ComponentModel.DataAnnotations;
using D2.Wcag.Api.Documents;
using D2.Wcag.Docx;
using Microsoft.AspNetCore.Mvc;

namespace D2.Wcag.Api.Gallery;

// „Plik z Galerią stylów”: kopia wczytanego dokumentu Word (.docx) z dołożonymi stylami Standardu pism firmowych 2.0
// w Galerii stylów (style, które są w pliku, zostają bez zmian). Bez walidacji i bez raportu w pamięci – plik wchodzi i wraca w jednym żądaniu.
// Zły plik (pusty, za duży, nie DOCX) = 400 „Nie można przyjąć pliku.”; szablon, plik z makrami, plik uszkodzony
// = 422 „Nie można przygotować pliku z Galerią stylów.” (ProblemDetails).

// multipart/form-data z dokumentem wybranym przez użytkownika.
public sealed class StyleGalleryRequest
{
    [Required(ErrorMessage = "Nie przesłano pliku.")]
    public IFormFile? File { get; set; }
}

// Jeden styl zestawu: nazwa, rodzaj (Paragraph, Character, Table), czy widać go w Galerii stylów i co się z nim stało
// (Added – dodany, Existing – był już w pliku i został bez zmian).
public sealed record StyleGalleryStyleDto(string Name, StyleGalleryKind Kind, bool InGallery, StyleGalleryAction Action);

// Wynik: nazwa pliku do pobrania, plik w Base64 (jak w naprawie), nazwa standardu, liczniki i lista stylów.
public sealed record StyleGalleryResponse(
    string FileName,
    string Standard,
    int Added,
    int Existing,
    IReadOnlyList<StyleGalleryStyleDto> Styles,
    string DocumentBase64);

// Pliku nie da się uzupełnić o Galerię stylów: dokument przyjęto, odmowa dotyczy tylko tej operacji.
public sealed class StyleGalleryRejectedException(string message) : Exception(message);

[ApiController]
[Route("api/wcag-documents")]
public sealed class StyleGalleryController(IWcagStyleGalleryWriter writer) : ControllerBase
{
    public const string FileNameSuffix = "_galeria_stylow";

    private const string DocxContentType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private const long RequestLimitBytes = WordDocument.MaxSizeBytes + 1024 * 1024;

    [HttpPost("style-gallery")]
    [Consumes("multipart/form-data")]
    [Produces("application/json")]
    [RequestSizeLimit(RequestLimitBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = RequestLimitBytes)]
    [ProducesResponseType(typeof(StyleGalleryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<StyleGalleryResponse>> Apply([FromForm] StyleGalleryRequest request, CancellationToken ct)
    {
        var (fileName, result) = await ApplyAsync(request.File!, ct);
        return Ok(new StyleGalleryResponse(
            fileName,
            WcagStyleGalleryWriter.StandardName,
            result.Added,
            result.Existing,
            result.Styles.Select(s => new StyleGalleryStyleDto(s.DisplayName, s.Kind, s.InGallery, s.Action)).ToList(),
            Convert.ToBase64String(result.Content)));
    }

    // Wariant dla integracji: od razu plik, liczniki w nagłówkach X-Styles-Added i X-Styles-Existing.
    [HttpPost("style-gallery/file")]
    [Consumes("multipart/form-data")]
    [Produces(DocxContentType)]
    [RequestSizeLimit(RequestLimitBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = RequestLimitBytes)]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> ApplyFile([FromForm] StyleGalleryRequest request, CancellationToken ct)
    {
        var (fileName, result) = await ApplyAsync(request.File!, ct);
        Response.Headers["X-Styles-Added"] = result.Added.ToString();
        Response.Headers["X-Styles-Existing"] = result.Existing.ToString();
        return File(result.Content, DocxContentType, fileName);
    }

    private async Task<(string FileName, StyleGalleryDocument Result)> ApplyAsync(IFormFile file, CancellationToken ct)
    {
        if (file.Length > WordDocument.MaxSizeBytes)
        {
            throw new DocumentRejectedException($"Plik jest za duży. Dopuszczalny rozmiar to {WordDocument.MaxSizeBytes / (1024 * 1024)} MB.");
        }

        using var buffer = new MemoryStream((int)file.Length);
        await file.CopyToAsync(buffer, ct);
        var document = WordDocument.Create(file.FileName, buffer.ToArray());
        try
        {
            return (Path.GetFileNameWithoutExtension(document.FileName) + FileNameSuffix + ".docx", writer.Apply(document.Content));
        }
        catch (StyleGalleryException ex)
        {
            throw new StyleGalleryRejectedException(ex.Message);
        }
    }
}
