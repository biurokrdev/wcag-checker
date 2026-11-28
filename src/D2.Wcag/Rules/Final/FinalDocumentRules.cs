using System.Text.RegularExpressions;
using D2.Wcag.Docx;
using D2.Wcag.Standards;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;

namespace D2.Wcag.Rules;

/// <summary>Jedno oznaczenie szablonu znalezione w tekście akapitu: zakres znaków według <see cref="ParagraphTextMap"/>.</summary>
internal readonly record struct TemplateMark(Paragraph Paragraph, int Start, int Length, string Text);

/// <summary>
/// Wyszukiwanie oznaczeń szablonu w dokumencie finalnym. Przeszukiwane są wszystkie historie: treść, nagłówki
/// i stopki stron, przypisy; tekst akapitu to tekst jego runów (znacznik rozbity formatowaniem na kilka runów też
/// jest znajdowany).
/// </summary>
internal static partial class TemplateLeftovers
{
    public const string SampleText = "WZÓR";

    public static IEnumerable<Paragraph> Paragraphs(DocxDocument document) =>
        document.Stories().SelectMany(s => s.Root.Descendants<Paragraph>());

    /// <summary>
    /// Znaczniki wariantów. Zapis jest rozpoznawany luźniej niż w szablonie (tam obowiązuje dokładna postać z numerem):
    /// także bez numeru i z dodatkowymi spacjami, bo w dokumencie finalnym pozostałością jest każdy taki nawias.
    /// </summary>
    public static IEnumerable<TemplateMark> VariantMarkers(DocxDocument document, Paragraph paragraph)
    {
        var text = document.TextMap(paragraph).Text;
        return text.Contains('[', StringComparison.Ordinal)
            ? AnyMarker().Matches(text).Select(m => new TemplateMark(paragraph, m.Index, m.Length, m.Value))
            : [];
    }

    /// <summary>
    /// Zapisy zmienne <c>&lt;…&gt;</c>: ten sam wzorzec co w szablonie (<see cref="Variants20Rule.Variable"/>),
    /// zawężony przez <see cref="IsPlaceholder"/>, żeby zwykła treść w nawiasach ostrych nie była błędem.
    /// </summary>
    public static IEnumerable<TemplateMark> Variables(DocxDocument document, Paragraph paragraph)
    {
        var text = document.TextMap(paragraph).Text;
        return text.Contains('<', StringComparison.Ordinal)
            ? Variants20Rule.Variable().Matches(text)
                .Where(m => IsPlaceholder(text, m.Index, m.Length))
                .Select(m => new TemplateMark(paragraph, m.Index, m.Length, m.Value))
            : [];
    }

    /// <summary>
    /// Czy dopasowanie <c>&lt;…&gt;</c> jest zapisem zmiennym, a nie zwykłą treścią. Pomijane są:
    /// adres e-mail i adres WWW w nawiasach ostrych („Jan Kowalski &lt;jan@example.org&gt;”, „&lt;https://…&gt;”);
    /// zapis matematyczny – treść nie zaczyna się literą („&lt;5 i &gt;”), kończy się spacją („&lt;b i c &gt; d”)
    /// albo nawias przylega do litery lub cyfry („a&lt;b i c&gt;d”, „x&lt;y, y&gt;2”).
    /// </summary>
    public static bool IsPlaceholder(string text, int index, int length)
    {
        var inner = text.AsSpan(index + 1, length - 2);
        if (inner.Length == 0 || !char.IsLetter(inner[0]) || char.IsWhiteSpace(inner[^1]))
        {
            return false;
        }

        if (inner.Contains('@') || inner.Contains("://", StringComparison.Ordinal)
            || inner.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || inner.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var end = index + length;
        return !(index > 0 && char.IsLetterOrDigit(text[index - 1])) && !(end < text.Length && char.IsLetterOrDigit(text[end]));
    }

    /// <summary>
    /// Napis WZÓR: akapit o treści dokładnie „WZÓR” poza tabelą (jak w regule szablonu) albo akapit ze znakiem wodnym
    /// Worda (kształt VML z tekstem „WZÓR”) – w dowolnej historii.
    /// </summary>
    public static IEnumerable<(Paragraph Paragraph, bool Watermark)> SampleMarks(DocxDocument document)
    {
        foreach (var paragraph in Paragraphs(document))
        {
            if (string.Equals(paragraph.InnerText.Trim(), SampleText, StringComparison.Ordinal))
            {
                if (!paragraph.Ancestors<TableCell>().Any())
                {
                    yield return (paragraph, false);
                }
            }
            else if (paragraph.Descendants().Any(e => IsSampleWatermark(e) && ReferenceEquals(e.Ancestors<Paragraph>().FirstOrDefault(), paragraph)))
            {
                yield return (paragraph, true);
            }
        }
    }

    private static bool IsSampleWatermark(OpenXmlElement element) =>
        element.LocalName == "textpath"
        && element.GetAttributes().Any(a => a.LocalName == "string" && string.Equals(a.Value?.Trim(), SampleText, StringComparison.Ordinal));

    public static IssueLocation? Locate(DocxDocument document, TemplateMark mark) =>
        document.Locate(mark.Paragraph, DocxDocument.Snippet(mark.Text, 60)) is { } location
            ? location with { Range = new TextRange(mark.Start, mark.Length) }
            : null;

    [GeneratedRegex(@"\[\s*(?:koniec\s+)?wariant\p{L}*(?:\s+\d+(?:\.\d+)*)?\s*\]|\[\s*lub\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex AnyMarker();
}

/// <summary>
/// Reguły dokumentu finalnego: w gotowym piśmie nie może zostać nic z szablonu. Działają tylko dla
/// <see cref="WcagDocumentKind.Final"/> – w standardzie pism firmowych 2.0 (zamiast reguł G-14 i G-16) albo, gdy tego
/// standardu nie wybrano, w dołączanym samoczynnie zestawie <see cref="FinalDocumentStandard"/>.
/// </summary>
public static class FinalDocumentRules
{
    private const string TemplateHint = "Jeśli to jednak szablon, sprawdź plik jako „Szablon”.";

    private static readonly RuleDescriptor VariantMarkerDescriptor = new(
        FinalDocumentCodes.VariantMarker, SpecStatus.Required, IssueCategory.Text,
        "Znacznik wariantu w dokumencie finalnym",
        "1. Odszukaj wskazany znacznik ([wariant N], [koniec wariantu N] albo [lub]). "
        + "2. Zostaw tylko ten wariant treści, który dotyczy adresata, a pozostałe warianty usuń razem z ich treścią. "
        + "3. Usuń same znaczniki. "
        + "4. " + TemplateHint,
        IssueScope.Range)
    {
        SpecRef = "rozdz. 14 (dokument finalny)",
    };

    private static readonly RuleDescriptor VariableDescriptor = new(
        FinalDocumentCodes.Variable, SpecStatus.Required, IssueCategory.Text,
        "Niewypełniony zapis zmienny w dokumencie finalnym",
        "1. Odszukaj wskazany zapis zmienny (<…>). "
        + "2. Zastąp go właściwą wartością razem z nawiasami ostrymi, np. „<imię i nazwisko>” → „Anna Nowak”. "
        + "3. Wstawionej wartości nadaj kolor zwykłego tekstu. "
        + "4. " + TemplateHint,
        IssueScope.Range)
    {
        SpecRef = "rozdz. 14 (dokument finalny)",
    };

    private static readonly RuleDescriptor SampleMarkDescriptor = new(
        FinalDocumentCodes.SampleMark, SpecStatus.Required, IssueCategory.Quality,
        "Napis WZÓR w dokumencie finalnym",
        "1. Odszukaj napis WZÓR: w treści albo w nagłówku strony (Wstawianie → Nagłówek → Edytuj nagłówek), a znak wodny w Projektowanie → Znak wodny. "
        + "2. Usuń napis; znak wodny usuń poleceniem Projektowanie → Znak wodny → Usuń znak wodny. "
        + "3. Sprawdź nagłówek pierwszej strony i stron parzystych, jeśli dokument ich używa. "
        + "4. Jeśli to jednak wzór dokumentu, sprawdź plik jako „Szablon”.")
    {
        SpecRef = "rozdz. 15 (dokument finalny)",
    };

    private static readonly RuleDescriptor TemplateColorDescriptor = new(
        FinalDocumentCodes.TemplateColor, SpecStatus.Required, IssueCategory.Text,
        "Kolor oznaczeń szablonu w dokumencie finalnym",
        "1. Zaznacz wskazany fragment tekstu. "
        + "2. Jeśli to komentarz albo podpowiedź dla autora szablonu, usuń go. "
        + "3. Jeśli to wstawiona wartość, nadaj jej styl zwykłego tekstu (Narzędzia główne → Style) albo kolor 000000. "
        + "4. " + TemplateHint,
        IssueScope.Range)
    {
        SpecRef = "rozdz. 2 i 14 (dokument finalny)",
    };

    /// <summary>Pozostawione znaczniki wariantów; każdy znacznik to osobne wystąpienie z zakresem znaków w akapicie.</summary>
    public static IDocumentRule VariantMarkers() => new Rule(VariantMarkerDescriptor, document =>
    {
        var marks = TemplateLeftovers.Paragraphs(document).SelectMany(p => TemplateLeftovers.VariantMarkers(document, p)).ToList();
        return marks.Count == 0
            ? []
            : [new RuleHit(
                $"Dokument finalny zawiera {Polish.Count(marks.Count, "znacznik wariantu", "znaczniki wariantów", "znaczników wariantów")} ([wariant N], [koniec wariantu N], [lub]); w gotowym piśmie zostaje tylko jeden, wybrany wariant treści, bez znaczników.",
                marks.Select(m => TemplateLeftovers.Locate(document, m)).ToList())];
    });

    /// <summary>Niewypełnione zapisy zmienne; każdy zapis to osobne wystąpienie z zakresem znaków w akapicie.</summary>
    public static IDocumentRule Variables() => new Rule(VariableDescriptor, document =>
    {
        var marks = TemplateLeftovers.Paragraphs(document).SelectMany(p => TemplateLeftovers.Variables(document, p)).ToList();
        return marks.Count == 0
            ? []
            : [new RuleHit(
                $"Dokument finalny zawiera {Polish.Count(marks.Count, "niewypełniony zapis zmienny", "niewypełnione zapisy zmienne", "niewypełnionych zapisów zmiennych")} (<…>); w gotowym piśmie każdy zapis zmienny jest zastąpiony wartością.",
                marks.Select(m => TemplateLeftovers.Locate(document, m)).ToList())];
    });

    /// <summary>Pozostawiony napis WZÓR (akapit albo znak wodny); jedno wystąpienie na akapit.</summary>
    public static IDocumentRule SampleMark() => new Rule(SampleMarkDescriptor, document =>
    {
        var marks = TemplateLeftovers.SampleMarks(document).ToList();
        return marks.Count == 0
            ? []
            : [new RuleHit(
                "Dokument finalny zawiera napis WZÓR; oznacza on wzór dokumentu, więc w gotowym piśmie nie może go być.",
                marks.Select(m => document.Locate(m.Paragraph, m.Watermark ? "WZÓR (znak wodny)" : TemplateLeftovers.SampleText)).ToList())];
    });

    /// <summary>
    /// Standard pism firmowych 2.0: tekst w kolorze zapisu zmiennego (#0000FF) albo znacznika wariantu i komentarza
    /// (#AB0066), poza samymi znacznikami i zapisami zmiennymi (te zgłaszają osobne reguły) oraz poza łączami
    /// (kolor łącza sprawdza reguła łączy).
    /// </summary>
    public static IDocumentRule TemplateColors() => new Rule(TemplateColorDescriptor, document =>
    {
        var wrong = new List<IssueLocation?>();
        foreach (var paragraph in TemplateLeftovers.Paragraphs(document))
        {
            List<TemplateMark>? marks = null;
            foreach (var segment in document.TextMap(paragraph).Segments)
            {
                if (string.IsNullOrWhiteSpace(segment.Run.InnerText) || segment.Run.Ancestors<Hyperlink>().Any())
                {
                    continue;
                }

                var color = Spec20.Color(document.ResolveRun(segment.Run));
                if (color is not (Spec20.Blue or Spec20.Fuchsia))
                {
                    continue;
                }

                marks ??= [.. TemplateLeftovers.VariantMarkers(document, paragraph), .. TemplateLeftovers.Variables(document, paragraph)];
                if (marks.Any(m => segment.Start >= m.Start && segment.Start + segment.Length <= m.Start + m.Length))
                {
                    continue;
                }

                wrong.Add(document.Locate(segment.Run, $"{DocxDocument.Snippet(segment.Run.InnerText, 40)} (#{color})"));
            }
        }

        return wrong.Count == 0
            ? []
            : [new RuleHit(
                $"{Polish.Count(wrong.Count, "fragment tekstu ma", "fragmenty tekstu mają", "fragmentów tekstu ma")} kolor zarezerwowany dla oznaczeń szablonu (#{Spec20.Blue} – zapis zmienny, #{Spec20.Fuchsia} – znacznik wariantu i komentarz); w dokumencie finalnym tych kolorów się nie używa.",
                wrong)];
    });

    /// <summary>Deskryptory wszystkich reguł dokumentu finalnego (dla tabel krytyczności i wskaźnika).</summary>
    public static IReadOnlyList<RuleDescriptor> Descriptors => [VariantMarkerDescriptor, VariableDescriptor, SampleMarkDescriptor, TemplateColorDescriptor];

    /// <summary>Reguły niezależne od standardu: znaczniki wariantów, zapisy zmienne, napis WZÓR.</summary>
    public static IReadOnlyList<IDocumentRule> Leftovers() => [VariantMarkers(), Variables(), SampleMark()];

    /// <summary>Wiersze tabeli podsumowania dla <see cref="Leftovers"/>.</summary>
    public static IReadOnlyList<StandardCheck> LeftoverChecks(string section = FinalDocumentStandard.Section) =>
    [
        new("final-variants", section, "Bez znaczników wariantów ([wariant N], [koniec wariantu N], [lub])", [FinalDocumentCodes.VariantMarker]),
        new("final-variables", section, "Bez niewypełnionych zapisów zmiennych (<…>)", [FinalDocumentCodes.Variable]),
        new("final-sample-mark", section, "Bez napisu WZÓR", [FinalDocumentCodes.SampleMark]),
    ];

    /// <summary>Czy zestaw reguł wykrywa już pozostałości szablonu (wtedy zestaw samoczynny nie jest dołączany).</summary>
    internal static bool Covers(IEnumerable<IDocumentRule> rules) =>
        rules.OfType<IDescribedRule>().SelectMany(r => r.Descriptors).Any(d => d.Code == FinalDocumentCodes.VariantMarker);
}
