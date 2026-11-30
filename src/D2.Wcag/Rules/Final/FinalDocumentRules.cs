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
    /// każdy nawias kwadratowy, którego treść zaczyna się słowem „wariant” albo „koniec wariantu” – bez numeru, z literą,
    /// z opisem („[Wariant 1: klient firmowy]”), bez spacji („[wariant1]”) – oraz „[lub]”, bo w dokumencie finalnym
    /// pozostałością jest każdy taki nawias. Treść po słowie „wariant” ma najwyżej 40 znaków.
    /// </summary>
    public static IEnumerable<TemplateMark> VariantMarkers(DocxDocument document, Paragraph paragraph)
    {
        var text = document.TextMap(paragraph).Text;
        return text.Contains('[', StringComparison.Ordinal)
            ? AnyMarker().Matches(text).Select(m => new TemplateMark(paragraph, m.Index, m.Length, m.Value))
            : [];
    }

    /// <summary>
    /// Zapisy zmienne <c>&lt;…&gt;</c>: dowolna treść do 60 znaków w nawiasach ostrych (luźniej niż wzorzec szablonu
    /// <see cref="Variants20Rule.Variable"/> – także ze spacją po nawiasie otwierającym), zawężona przez
    /// <see cref="IsPlaceholder"/>, żeby zwykła treść w nawiasach ostrych nie była błędem.
    /// </summary>
    public static IEnumerable<TemplateMark> Variables(DocxDocument document, Paragraph paragraph)
    {
        var text = document.TextMap(paragraph).Text;
        return text.Contains('<', StringComparison.Ordinal)
            ? AngleBrackets().Matches(text)
                .Where(m => IsPlaceholder(text, m.Index, m.Length))
                .Select(m => new TemplateMark(paragraph, m.Index, m.Length, m.Value))
            : [];
    }

    /// <summary>
    /// Czy dopasowanie <c>&lt;…&gt;</c> jest zapisem zmiennym, a nie zwykłą treścią. Pomijane są:
    /// nawias przylegający do litery lub cyfry („a&lt;b i c&gt;d”, „x&lt;y, y&gt;2”, „&lt;b&gt;tekst&lt;/b&gt;”);
    /// adres e-mail i adres WWW („Jan Kowalski &lt;jan@example.org&gt;”, „&lt;https://…&gt;”);
    /// przedział – para krótkich wartości po przecinku lub średniku („&lt;a, b&gt;”, „&lt;0, 10&gt;”, „&lt;0,5&gt;”);
    /// treść, która nie zaczyna się literą („&lt;5 i 10&gt;”, „&lt;/b&gt;”), z wyjątkiem samego wypełniacza
    /// („&lt;...&gt;”, „&lt;___&gt;”) i zmiennej numerowanej („&lt;1. imię&gt;”);
    /// zapis ze spacją przy nawiasie, jeśli wygląda na porównanie (<see cref="IsPaddedPlaceholder"/>).
    /// </summary>
    public static bool IsPlaceholder(string text, int index, int length)
    {
        var end = index + length;
        if ((index > 0 && char.IsLetterOrDigit(text[index - 1])) || (end < text.Length && char.IsLetterOrDigit(text[end])))
        {
            return false;
        }

        var raw = text.AsSpan(index + 1, length - 2);
        var inner = raw.Trim();
        if (inner.Length == 0)
        {
            return false;
        }

        if (IsFiller(inner))
        {
            return true;
        }

        if (inner.Contains('@') || inner.Contains("://", StringComparison.Ordinal)
            || inner.StartsWith("www.", StringComparison.OrdinalIgnoreCase) || inner.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (Interval().IsMatch(inner))
        {
            return false;
        }

        if (!char.IsLetter(inner[0]) && !NumberedVariable().IsMatch(inner))
        {
            return false;
        }

        return raw.Length == inner.Length || IsPaddedPlaceholder(text, index, end, inner);
    }

    // Sam wypełniacz: kropki, wielokropek lub podkreślenia („<...>”, „<…>”, „<___>”); pojedyncza kropka nim nie jest.
    private static bool IsFiller(ReadOnlySpan<char> inner) =>
        inner.IndexOfAnyExcept('.', '_', '…') < 0 && (inner.Length > 1 || inner[0] != '.');

    /// <summary>
    /// Zapis ze spacją przy nawiasie („&lt;kwota w zł &gt;”, „&lt; imię &gt;”) jest zmienną, gdy pierwsze i ostatnie słowo
    /// treści mają co najmniej dwie litery. Porównaniem pozostaje: treść z jednoliterowym wyrazem na brzegu
    /// („a &lt; b i c &gt; d”), treść zakończona spójnikiem („&lt;niższa niż 100 zł, ale &gt; 50 zł”) oraz treść ze
    /// spójnikiem, gdy nawiasy stoją jak operatory między wyrazami („saldo &lt; limit i obrót &gt; próg”).
    /// </summary>
    private static bool IsPaddedPlaceholder(string text, int index, int end, ReadOnlySpan<char> inner)
    {
        var words = inner.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (!IsWord(words[0]) || !IsWord(words[^1]) || Conjunctions.Contains(words[^1]))
        {
            return false;
        }

        var operators = char.IsWhiteSpace(text[index + 1]) && char.IsWhiteSpace(text[end - 2])
            && index > 1 && char.IsWhiteSpace(text[index - 1]) && char.IsLetterOrDigit(text[index - 2])
            && end + 1 < text.Length && char.IsWhiteSpace(text[end]) && char.IsLetterOrDigit(text[end + 1]);
        return !(operators && words.Any(Conjunctions.Contains));
    }

    private static bool IsWord(string token) => token.Length >= 2 && token.All(char.IsLetter);

    private static readonly HashSet<string> Conjunctions =
        new(["i", "a", "oraz", "lub", "albo", "ale", "and", "or"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Napis WZÓR – w dowolnej historii: akapit, którego jedyną treścią jest napis wielkimi literami, także rozstrzelony
    /// („W Z Ó R”), z ozdobnikami („- WZÓR -”) albo z dopiskiem („WZÓR DOKUMENTU”, „WZÓR PISMA”); w tabeli tylko wtedy,
    /// gdy jest jedyną treścią komórki; oraz akapit ze znakiem wodnym Worda (kształt VML z tekstem „WZÓR”).
    /// Rzeczownik „wzór” w zdaniu i tytuł w rodzaju „WZÓR UMOWY” nie są napisem WZÓR.
    /// </summary>
    public static IEnumerable<(Paragraph Paragraph, bool Watermark, string Text)> SampleMarks(DocxDocument document)
    {
        foreach (var paragraph in Paragraphs(document))
        {
            var text = paragraph.InnerText.Trim();
            if (text.Contains('W', StringComparison.Ordinal) && SampleMarkOnly().IsMatch(text))
            {
                var cell = paragraph.Ancestors<TableCell>().FirstOrDefault();
                if (cell is null || string.Equals(cell.InnerText.Trim(), text, StringComparison.Ordinal))
                {
                    yield return (paragraph, false, text);
                }
            }
            else if (paragraph.Descendants().Any(e => IsSampleWatermark(e) && ReferenceEquals(e.Ancestors<Paragraph>().FirstOrDefault(), paragraph)))
            {
                yield return (paragraph, true, SampleText);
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

    [GeneratedRegex(@"\[\s*(?:koniec\s+)?wariant\p{L}{0,2}(?!\p{L})[^\[\]]{0,40}\]|\[\s*lub\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex AnyMarker();

    [GeneratedRegex(@"<[^<>]{1,60}>")]
    private static partial Regex AngleBrackets();

    // Przedział: dwie krótkie wartości (liczba, ∞ albo oznaczenie do trzech liter) rozdzielone przecinkiem lub średnikiem.
    [GeneratedRegex(@"^(?:[+\-−]?(?:\d+(?:[.,]\d+)?|∞)|\p{L}{1,3}\d?)\s*[,;]\s*(?:[+\-−]?(?:\d+(?:[.,]\d+)?|∞)|\p{L}{1,3}\d?)$")]
    private static partial Regex Interval();

    // Zmienna numerowana: „1. imię”, „2) nazwisko”.
    [GeneratedRegex(@"^\d{1,2}[.)]\s*\p{L}{2}")]
    private static partial Regex NumberedVariable();

    // Sam napis WZÓR wielkimi literami (bez RegexOptions.IgnoreCase): rozstrzelony, z ozdobnikami, z dopiskiem.
    [GeneratedRegex(@"^[\s\p{P}\p{S}]*W\s*Z\s*Ó\s*R(?:\s+(?:DOKUMENTU|PISMA))?[\s\p{P}\p{S}]*$")]
    private static partial Regex SampleMarkOnly();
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
                marks.Select(m => document.Locate(m.Paragraph, m.Watermark ? "WZÓR (znak wodny)" : DocxDocument.Snippet(m.Text, 60))).ToList())];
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
