using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Documents;
using D2.Wcag.Api.Rendering;
using D2.Wcag.Api.Reports;
using D2.Wcag.Docx;
using D2.Wcag.Standards;
using Microsoft.Extensions.Options;

namespace D2.Wcag.Api.Validation;

// Walidator, naprawa i katalog pochodzą z AddD2Wcag. Profil z konfiguracji jest domyślny; żądanie może wskazać inne
// standardy i wtedy powstaje profil na to jedno wywołanie (nieznany klucz = StandardNotFoundException → 400).
// Po walidacji dokument i wystąpienia trafiają do pamięci (ReportStore), żeby ekran mógł dociągać podglądy.
public sealed class DocumentCheckService(
    IWcagDocxValidator validator,
    IWcagDocxFixer fixer,
    StandardCatalog catalog,
    IReportStore reports,
    IOptions<WcagValidationProfile> defaultProfile,
    IOptions<CorporateStandard20Options>? corporate = null,
    IOptions<StandardSelectionOptions>? selection = null,
    D2.Wcag.Api.Prepare.InstitutionTools? institutions = null) : IDocumentCheckService
{
    private readonly StandardSelectionOptions _selection = selection?.Value ?? new StandardSelectionOptions { Enabled = false };

    // Lista wyboru: bez standardów ukrytych (Wcag:Selection:Hidden) – także wśród domyślnych. Standardy dołączane same
    // (Wcag:Selection:Implied) dochodzą dopiero przy sprawdzaniu.
    public StandardsResponse Standards() => new(
        catalog.Infos.Where(i => !_selection.IsHidden(i.Key)).Select(StandardDto.From).ToList(),
        [.. defaultProfile.Value.EffectiveStandards.Where(key => !_selection.IsHidden(key))]);

    public ValidationResponse Validate(
        WordDocument document, IReadOnlyList<string>? standards, WcagDocumentKind? documentKind = null, string? institution = null,
        string? expectedTitle = null, string? expectedFooterText = null)
    {
        var profile = Profile(standards, documentKind);
        // Ustawienia z żądania: standard pism firmowych 2.0 sprawdza tytuł i autora z podaną nazwą firmy (zamiast nazwy
        // z konfiguracji) oraz – gdy je podano – oczekiwany tytuł i tekst stopki.
        var (ownValidator, ownFixer, ownCatalog) = institutions?.For(institution, expectedTitle, expectedFooterText) is { } own
            ? (own.Validator, own.Fixer, own.Catalog)
            : (validator, fixer, catalog);
        var result = ownValidator.Validate(document.Content, profile);
        if (!result.IsDocumentReadable)
        {
            throw new UnreadableDocumentException(result.Summary);
        }

        var response = ValidationResponse.From(result, document.FileName, ownFixer.FixableCodes(profile), ownCatalog, documentKind);
        return reports.Save(document.FileName, document.Content, response).Response;
    }

    public FixResponse Fix(WordDocument document, IReadOnlyList<string>? standards, string? title, string? author, string? language, WcagDocumentKind? documentKind = null)
    {
        var profile = Profile(standards, documentKind);
        var result = fixer.Fix(document.Content, profile, new WcagFixOptions
        {
            FileName = document.FileName,
            Title = title,
            Author = author,
            Language = language,
        });

        if (!result.Before.IsDocumentReadable)
        {
            throw new UnreadableDocumentException(result.Before.Summary);
        }

        var fixable = fixer.FixableCodes(profile);
        var before = ValidationResponse.From(result.Before, document.FileName, fixable, catalog, documentKind);
        var after = ValidationResponse.From(result.After, document.FixedFileName, fixable, catalog, documentKind);
        before = reports.Save(document.FileName, document.Content, before).Response;
        after = reports.Save(document.FixedFileName, result.Document, after).Response;

        return new FixResponse(
            document.FixedFileName,
            result.Changed,
            result.Applied.Select(f => new AppliedFixDto(f.Code, f.Description)).ToList(),
            before,
            after,
            Convert.ToBase64String(result.Document));
    }

    public FindingPreviewDto Preview(string reportId, int findingIndex)
    {
        var report = reports.Get(reportId);
        if (findingIndex < 0 || findingIndex >= report.Findings.Count)
        {
            throw new DocumentRejectedException($"Raport ma {report.Findings.Count} wystąpień; nie ma pozycji {findingIndex}.");
        }

        var finding = report.Findings[findingIndex];
        return Preview(report, finding.Location?.ToLocation());
    }

    public FindingPreviewDto PreviewLocation(string reportId, string key)
    {
        var report = reports.Get(reportId);
        if (!IssueLocation.TryParseKey(key, out _, out var kind, out _, out _))
        {
            throw new InvalidLocationException($"„{key}” nie jest kluczem miejsca w dokumencie (np. body:Paragraph:12).");
        }

        if (kind == LocationKind.Document)
        {
            return Preview(report, IssueLocation.Document());
        }

        // Klucz rozwiązywany na tych samych bajtach, które walidowano; opis miejsca (snippet) z samego elementu.
        IssueLocation? location;
        using (var package = DocumentFormat.OpenXml.Packaging.WordprocessingDocument.Open(new MemoryStream(report.Document, writable: false), false))
        {
            var document = new DocxDocument(package);
            location = document.Resolve(key) is { } element ? document.Locate(element) : null;
        }

        if (location is null)
        {
            throw new InvalidLocationException($"W dokumencie nie ma elementu o kluczu „{key}”.");
        }

        return Preview(report, location);
    }

    private static FindingPreviewDto Preview(StoredReport report, IssueLocation? location)
    {
        using var renderer = new SchematicDocxRenderer(report.Document);
        var preview = IssuePreviewRenderer.Render(renderer, location);
        var original = location is { Kind: LocationKind.Drawing } ? renderer.OriginalImageOf(location.Key) : null;
        return new FindingPreviewDto(
            preview.Page, preview.PageCount, preview.PageImage.Width, preview.PageImage.Height, preview.PageImage.DataUri, preview.Zoom?.DataUri,
            preview.Frames.Select(f => new PreviewFrameDto(f.Left, f.Top, f.Width, f.Height)).ToList(), preview.Note,
            original?.DataUri, original?.Description);
    }

    public ExportedReport Export(string reportId, ExportReportRequest request, string format)
    {
        var report = reports.Get(reportId);
        var verified = VerifiedScore.Valid(request.Verified, report.Findings.Count);
        var options = new ReportExportOptions(
            verified,
            request.IncludePreviews,
            request.Reviewer,
            Institution: corporate?.Value.Institution);
        // Wskaźnik w raporcie nie liczy zgłoszeń zweryfikowanych ręcznie – tak samo jak na ekranie.
        var docx = ReportDocxWriter.Write(report with { Response = VerifiedScore.Adjusted(report.Response, verified) }, options);
        var baseName = Path.GetFileNameWithoutExtension(report.FileName) + "_raport";

        return format.Trim().ToLowerInvariant() switch
        {
            "docx" => new ExportedReport(baseName + ".docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document", docx),
            "pdf" => new ExportedReport(baseName + ".pdf", "application/pdf", ReportPdfWriter.FromDocx(docx, ReportDocxWriter.Title(report.FileName, options.Institution), request.Reviewer)),
            _ => throw new DocumentRejectedException($"Nieznany format raportu „{format}”; dostępne: docx, pdf."),
        };
    }

    public AdjustedScoreResponse Score(string reportId, IReadOnlyList<int>? verified)
    {
        var report = reports.Get(reportId);
        return VerifiedScore.Apply(report.Response, VerifiedScore.Valid(verified, report.Findings.Count));
    }

    // Profil na jedno wywołanie tylko wtedy, gdy żądanie coś zmienia (standardy albo rodzaj dokumentu); inaczej domyślny.
    // Wybrane standardy (z żądania albo domyślne) są uzupełniane o dołączane same – np. „Formatowanie z Galerii stylów”
    // przy standardzie pism firmowych i „Hierarchia treści” przy standardzie firmowym albo WCAG.
    private WcagValidationProfile? Profile(IReadOnlyList<string>? standards, WcagDocumentKind? documentKind)
    {
        var requested = standards?.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).ToArray() ?? [];
        var selected = requested.Length == 0 ? defaultProfile.Value.EffectiveStandards : requested;
        var expanded = _selection.Expand(selected);
        var keys = expanded.Count == selected.Count ? requested : [.. expanded];
        var profile = keys.Length == 0 ? null : defaultProfile.Value.WithStandards(keys);
        return documentKind is { } kind ? (profile ?? defaultProfile.Value).WithDocumentKind(kind) : profile;
    }
}
