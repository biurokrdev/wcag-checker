using D2.Wcag.Docx;
using D2.Wcag.SampleGenerator;
using D2.Wcag.Standards;

namespace D2.Wcag.Tests.Final;

// Pliki z samples/ sprawdzone jako dokument finalny (opis: samples/README.md, „Rodzaj dokumentu”). Manifesty
// *.expected.json opisują wynik dla szablonu i nie mają profili dokumentu finalnego – oczekiwania są tutaj.
public class FinalSamplesTests
{
    private static byte[] Sample(string fileName) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", fileName));

    private static WcagValidationResult Final(string fileName, params string[] standards) =>
        new WcagDocxValidator().Validate(Sample(fileName), new WcagValidationProfile().WithStandards(standards).WithDocumentKind(WcagDocumentKind.Final));

    private static WcagValidationResult Template(string fileName, params string[] standards) =>
        new WcagDocxValidator().Validate(Sample(fileName), new WcagValidationProfile().WithStandards(standards));

    private static string Describe(WcagValidationResult result) =>
        string.Join("; ", result.Issues.Select(i => $"{i.Code} [{i.Standard}] × {Math.Max(1, i.Locations.Count)}: {string.Join(", ", i.Locations.Select(l => l.Snippet))}"));

    // Pismo zgodne jest gotowym pismem z danymi (bez wariantów, zapisów zmiennych i napisu WZÓR), więc jako dokument
    // finalny daje dokładnie to samo co jako szablon: 0 błędów i 0 ostrzeżeń.
    [Theory]
    [InlineData("wcag/2.1")]
    [InlineData("firmowy/2.0")]
    [InlineData("wcag/2.1", "firmowy/1.9")]
    [InlineData("wcag/2.1", "firmowy/2.0", "style/1.0", "hierarchia/1.0")]
    public void CompliantLetter_AsFinal_GivesTheSameResultAsTemplate(params string[] standards)
    {
        var template = Template(SampleCatalog.CompliantLetterFile, standards);
        var final = Final(SampleCatalog.CompliantLetterFile, standards);

        Assert.Equal(WcagDocumentKind.Final, final.DocumentKind);
        Assert.Equal(template.Issues.Select(i => (i.Standard, i.Code, i.Message)), final.Issues.Select(i => (i.Standard, i.Code, i.Message)));
        Assert.True(!final.Issues.Any(i => i.Code.StartsWith("FIN-", StringComparison.Ordinal) || i.Code == FinalDocumentCodes.TemplateColor), Describe(final));
        Assert.Equal(template.Outcome, final.Outcome);
        // Bez standardu 2.0 dochodzi tylko zestaw „dokument finalny” (bez zgłoszeń).
        var extra = final.Standards.Select(s => s.Key).Except(template.Standards.Select(s => s.Key)).ToList();
        Assert.Equal(standards.Contains("firmowy/2.0") ? [] : [FinalDocumentStandard.StandardKey], extra);
    }

    // Wzorcowy szablon pisma 2.0 jest szablonem: jako dokument finalny ma błędy pozostałości szablonu.
    [Fact]
    public void LetterTemplate20_AsFinal_IsInvalid_BecauseOfTemplateLeftovers()
    {
        var template = Template("szablon_pisma_2.0.docx", "wcag/2.1", "firmowy/2.0");
        var final = Final("szablon_pisma_2.0.docx", "wcag/2.1", "firmowy/2.0");

        Assert.True(template.IsValid);
        Assert.False(final.IsValid);
        Assert.True(
            final.Errors.Select(i => i.Code).Order(StringComparer.Ordinal).SequenceEqual([FinalDocumentCodes.SampleMark, FinalDocumentCodes.Variable, FinalDocumentCodes.VariantMarker]),
            Describe(final));
    }
}
