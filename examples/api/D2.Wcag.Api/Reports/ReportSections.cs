using System.Globalization;
using System.Text.RegularExpressions;
using D2.Wcag.Api.Contracts;
using D2.Wcag.Api.Rendering;

namespace D2.Wcag.Api.Reports;

/// <summary>Jedno miejsce zgłoszenia: numer z listy wyników, opis miejsca, opcjonalny opis własny miejsca i stan sprawdzenia ręcznego.</summary>
internal sealed record ReportPlace(int Number, string Where, string? Detail = null, bool Checked = false)
{
    /// <summary>Grupa w tabeli „Zgłoszenia według miejsca” (rodzaj elementu); null = opis miejsca.</summary>
    public string? Group { get; init; }
}

/// <summary>Wycinek podglądu do karty: obraz, tekst alternatywny i podpis.</summary>
internal sealed record ReportFigure(PreviewImage Image, string AltText, string Caption);

/// <summary>
/// Karta zgłoszenia: jeden problem (reguła, waga, komunikat) ze wszystkimi miejscami. <see cref="SeverityRank"/> rośnie
/// z wagą (błąd najwyżej) – do kolejności przy tej samej krytyczności.
/// </summary>
internal sealed record ReportCard(
    IssueCriticality Criticality,
    string Severity,
    int SeverityRank,
    string Title,
    string Requirement,
    IReadOnlyList<string> What,
    IReadOnlyList<ReportPlace> Places,
    string? Fix)
{
    /// <summary>Dodatkowa cecha w wierszu cech, np. „Rodzaj kontroli: …”.</summary>
    public (string Label, string Value)? Extra { get; init; }

    /// <summary>Wycinki podglądu miejsc karty (w kolejności miejsc), liczone dopiero przy zapisie karty.</summary>
    public Func<IReadOnlyList<ReportFigure>>? Figures { get; init; }

    public string Numbers => ReportSections.Numbers(Places.Select(p => p.Number));
}

// Części wspólne raportów Word i Excel: strona 1 (liczby, pierwszeństwo), karty zgłoszeń, legenda i słowniczek.
internal static partial class ReportSections
{
    public const string FindingsHeading = "Zgłoszenia";
    public const string ManualHeading = "Do sprawdzenia przez człowieka";
    public const string PrioritiesHeading = "Co poprawić w pierwszej kolejności";
    public const string CheckedLabel = "sprawdzono ręcznie";
    public const string PdfNote =
        "Wersja PDF tego raportu powstaje z uproszczonego układu stron i jest PDF bez znaczników struktury – "
        + "dla czytnika ekranu przeznaczona jest wersja DOCX.";

    private const int PriorityCount = 5;

    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static readonly IssueCriticality[] Levels = [IssueCriticality.Critical, IssueCriticality.High, IssueCriticality.Medium, IssueCriticality.Low];

    // ---- liczby i odmiana

    public static string N(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>„1 problem”, „3 problemy”, „5 problemów”.</summary>
    public static string Count(int n, string one, string few, string many)
    {
        var mod10 = n % 10;
        var mod100 = n % 100;
        var word = n == 1 ? one : mod10 is >= 2 and <= 4 && mod100 is < 12 or > 14 ? few : many;
        return $"{N(n)} {word}";
    }

    public static string Date(DateTimeOffset created) => created.ToLocalTime().ToString("d MMMM yyyy 'r., godz.' HH:mm", Polish);

    /// <summary>Numery miejsc zwięźle: „34–37”, „3, 81”, „5”.</summary>
    public static string Numbers(IEnumerable<int> numbers)
    {
        var sorted = numbers.Distinct().Order().ToList();
        var parts = new List<string>();
        for (var i = 0; i < sorted.Count;)
        {
            var j = i;
            while (j + 1 < sorted.Count && sorted[j + 1] == sorted[j] + 1)
            {
                j++;
            }

            parts.Add(j == i ? N(sorted[i]) : j == i + 1 ? $"{N(sorted[i])}, {N(sorted[j])}" : $"{N(sorted[i])}–{N(sorted[j])}");
            i = j + 1;
        }

        return string.Join(", ", parts);
    }

    public static string Sentence(string text)
    {
        var trimmed = text.TrimEnd();
        return trimmed.Length == 0 || trimmed[^1] is '.' or '!' or '?' or '…' ? trimmed : trimmed + ".";
    }

    /// <summary>Kolejność kart: krytyczność, waga, liczba miejsc, numer pierwszego miejsca.</summary>
    public static IReadOnlyList<ReportCard> Ordered(IEnumerable<ReportCard> cards) => cards
        .OrderByDescending(c => c.Criticality)
        .ThenByDescending(c => c.SeverityRank)
        .ThenBy(c => c.Places.Min(p => p.Number))
        .ToList();

    // ---- strona 1

    /// <summary>Liczba zgłoszeń (kart) i miejsc na każdym poziomie krytyczności; informacja też jest zgłoszeniem, ale nie „problemem”.</summary>
    public static void CriticalityTable(ReportLayout layout, IReadOnlyList<ReportCard> cards, string fileNoun)
    {
        var rows = Levels.Select(level =>
        {
            var group = cards.Where(c => c.Criticality == level).ToList();
            var severities = group.Select(c => c.Severity).Distinct(StringComparer.Ordinal).ToList();
            return new[]
            {
                Criticalities.Label(level),
                severities.Count == 0 ? ReportLayout.Dash : string.Join(", ", severities),
                N(group.Count),
                N(group.Sum(c => c.Places.Count)),
            };
        }).ToList();
        rows.Add(["Razem", ReportLayout.Dash, N(cards.Count), N(cards.Sum(c => c.Places.Count))]);
        layout.Table(
            "Zgłoszenia według krytyczności",
            $"Liczba zgłoszeń i liczba miejsc w {fileNoun} na poziomach krytyczności: krytyczny, wysoki, średni i niski, z wierszem sumy.",
            ["Krytyczność", "Waga", "Zgłoszenia", "Miejsca"], rows, [3, 5, 2, 2]);
    }

    /// <summary>Do pięciu najważniejszych kart, każda jednym wierszem z numerem zgłoszenia i pierwszym miejscem.</summary>
    public static void Priorities(ReportLayout layout, IReadOnlyList<ReportCard> ordered)
    {
        layout.Heading(2, PrioritiesHeading);
        // Informacje i sygnały o niskiej krytyczności nie są „do poprawienia w pierwszej kolejności”.
        var top = ordered.Where(c => c.Criticality > IssueCriticality.Low).Take(PriorityCount).ToList();
        if (top.Count == 0)
        {
            layout.Text(ordered.Count == 0
                ? $"Kontrole automatyczne nic nie zgłosiły. Zacznij od rozdziału „{ManualHeading}”."
                : $"Kontrole automatyczne zgłosiły tylko pozycje o niskiej krytyczności. Przejrzyj je w rozdziale „{FindingsHeading}”, a potem przejdź do rozdziału „{ManualHeading}”.");
            return;
        }

        layout.Steps(top.Select(c =>
        {
            var first = c.Places[0].Where;
            var where = c.Places.Count == 1 ? first : $"{first} i {Count(c.Places.Count - 1, "inne miejsce", "inne miejsca", "innych miejsc")}";
            return $"{c.Title} – {where} (zgłoszenie nr {c.Numbers}, poziom {Criticalities.Label(c.Criticality)}).";
        }));
        var rest = ordered.Count - top.Count;
        if (rest > 0)
        {
            layout.Text($"Pozostałe zgłoszenia ({N(rest)}) opisuje rozdział „{FindingsHeading}”.");
        }
    }

    // ---- karty

    public static void Cards(ReportLayout layout, IReadOnlyList<ReportCard> ordered, string intro, string emptyText)
    {
        layout.Heading(2, FindingsHeading);
        if (ordered.Count == 0)
        {
            layout.Text(emptyText);
            return;
        }

        layout.Text(intro);
        foreach (var level in Levels)
        {
            var group = ordered.Where(c => c.Criticality == level).ToList();
            if (group.Count == 0)
            {
                continue;
            }

            layout.Heading(3, $"{GroupName(level)} ({N(group.Count)})");
            foreach (var card in group)
            {
                Card(layout, card);
            }
        }
    }

    private static string GroupName(IssueCriticality level) => level switch
    {
        IssueCriticality.Critical => "Krytyczne",
        IssueCriticality.High => "Wysokie",
        IssueCriticality.Medium => "Średnie",
        _ => "Niskie",
    };

    private static void Card(ReportLayout layout, ReportCard card)
    {
        layout.Heading(4, $"Nr {card.Numbers}. {card.Title}");

        var attributes = new List<Part>
        {
            new("Krytyczność: ", true), new(Criticalities.Label(card.Criticality) + ". "),
            new("Waga: ", true), new(card.Severity + ". "),
            new("Miejsc: ", true), new(N(card.Places.Count) + ". "),
        };
        if (card.Extra is { } extra)
        {
            attributes.Add(new Part(extra.Label + ": ", true));
            attributes.Add(new Part(Sentence(extra.Value) + " "));
        }

        attributes.Add(new Part("Wymaganie: ", true));
        attributes.Add(new Part(Sentence(card.Requirement)));
        layout.Attributes([.. attributes]);

        for (var i = 0; i < card.What.Count; i++)
        {
            if (i == 0)
            {
                layout.Labeled("Co jest nie tak", card.What[i]);
            }
            else
            {
                layout.Text(card.What[i]);
            }
        }

        if (card.Places.Count == 1)
        {
            layout.Labeled("Gdzie", PlaceText(card.Places[0], withNumber: false));
        }
        else
        {
            layout.Text(new Part("Gdzie: ", true), new Part(Count(card.Places.Count, "miejsce", "miejsca", "miejsc") + "."));
            layout.Bullets(card.Places.Select(p => PlaceText(p, withNumber: true)));
        }

        if (!string.IsNullOrWhiteSpace(card.Fix))
        {
            var (intro, steps) = SplitSteps(card.Fix);
            if (steps.Count >= 2)
            {
                layout.Text(new Part("Jak naprawić: ", true), new Part(intro.Length > 0 ? Sentence(intro) : Count(steps.Count, "krok", "kroki", "kroków") + "."));
                layout.Steps(steps);
            }
            else
            {
                layout.Labeled("Jak naprawić", card.Fix.Trim());
            }
        }

        foreach (var figure in card.Figures?.Invoke() ?? [])
        {
            layout.Figure(figure.Image, figure.AltText, figure.Caption);
        }
    }

    private static string PlaceText(ReportPlace place, bool withNumber)
    {
        var text = (withNumber ? $"Nr {N(place.Number)} – " : "") + place.Where;
        if (place.Checked)
        {
            text += $" ({CheckedLabel})";
        }

        return place.Detail is null ? Sentence(text) : $"{Sentence(text)} {place.Detail}";
    }

    /// <summary>
    /// Instrukcja „1. … 2. … 3. …” jako kroki listy numerowanej (bez numerów wpisanych w tekst). Wynik bez kroków,
    /// gdy numery nie idą po kolei od 1 – wtedy instrukcja zostaje jednym akapitem.
    /// </summary>
    public static (string Intro, IReadOnlyList<string> Steps) SplitSteps(string fix)
    {
        var matches = StepNumber().Matches(fix);
        var expected = 1;
        var starts = new List<Match>();
        foreach (Match match in matches)
        {
            if (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) == expected)
            {
                starts.Add(match);
                expected++;
            }
        }

        if (starts.Count < 2)
        {
            return ("", []);
        }

        var steps = new List<string>();
        for (var i = 0; i < starts.Count; i++)
        {
            var from = starts[i].Index + starts[i].Length;
            var to = i + 1 < starts.Count ? starts[i + 1].Index : fix.Length;
            steps.Add(fix[from..to].Trim());
        }

        return (fix[..starts[0].Index].Trim(), steps);
    }

    [GeneratedRegex(@"(?<![\w.,])(\d{1,2})\.\s+(?=\S)")]
    private static partial Regex StepNumber();

    // ---- wskaźnik

    /// <summary>
    /// Wartość wskaźnika, bezpośrednio pod nią pokrycie (ile pozycji policzono, ile pominięto) i zastrzeżenie –
    /// wartość i zastrzeżenie dosłownie z odpowiedzi API, pokrycie z jej liczników.
    /// </summary>
    public static void ScoreBlock(ReportLayout layout, ScoreDto? score, bool excel)
    {
        if (score is null)
        {
            return;
        }

        layout.Lead($"{score.Label}: {score.ValueText}.");
        layout.Text(ScoreLabels.Coverage(score.Totals, excel));
        layout.Text(score.Disclaimer);
    }

    // ---- legenda i słowniczek

    public static void Legend(ReportLayout layout, bool excel)
    {
        static Part[] Term(string term, string meaning) => [new Part(term + " – ", true), new Part(meaning)];

        layout.Heading(3, "Legenda");
        layout.Text(new Part("Krytyczność ", true), new Part("mówi, jak pilna jest poprawka."));
        layout.Bullets(
        [
            Term("krytyczny", "problem odcina od treści albo od obsługi, np. obraz bez tekstu alternatywnego, tabela bez nagłówków, brak języka albo tytułu."),
            Term("wysoki", "poważna bariera, przy której treść pozostaje dostępna, albo naruszenie wymaganej reguły standardu."),
            Term("średni", "zalecenie albo usterka, którą warto poprawić: każde ostrzeżenie."),
            Term("niski", excel ? "informacja, dobra praktyka albo sygnał „do weryfikacji”, którego narzędzie samo nie przesądza." : "informacja albo dobra praktyka."),
        ]);
        layout.Text(new Part("Waga ", true), new Part("mówi, jak pewne jest zgłoszenie."));
        var severities = new List<Part[]>
        {
            Term("błąd", "kontrola automatyczna stwierdziła naruszenie wymagania."),
            Term("ostrzeżenie", excel ? "możliwy problem wykryty z dużą pewnością; wymaga potwierdzenia przez człowieka." : "zalecenie albo usterka, która nie jest naruszeniem wymagania."),
        };
        if (excel)
        {
            severities.Add(Term("do weryfikacji", "możliwy problem wykryty z mniejszą pewnością; trzeba obejrzeć wskazane miejsce."));
        }

        severities.Add(Term("informacja", "wiadomość bez oceny, np. dobra praktyka."));
        layout.Bullets(severities);
        layout.Text(new Part("Problem i miejsce. ", true), new Part("Problem to jedno zgłoszenie reguły; miejsce to jedno wystąpienie problemu w pliku. Jeden problem może mieć wiele miejsc."));

        layout.Heading(3, "Słowniczek");
        var terms = new List<(string Term, string Meaning)>
        {
            ("Czytnik ekranu", "program, który odczytuje treść na głos osobom niewidomym i słabowidzącym."),
            ("Tekst alternatywny", "opis obrazu, wykresu albo kształtu odczytywany przez czytnik ekranu zamiast grafiki."),
            ("Kontrast", "różnica jasności tekstu i tła; przy zbyt małej tekst jest nieczytelny dla osób słabowidzących."),
            ("Kryterium WCAG", "pojedyncze wymaganie standardu dostępności WCAG; ma numer, np. 1.1.1, i poziom."),
            ("Poziom A i AA", "poziomy wymagań WCAG; przepisy o dostępności cyfrowej wymagają spełnienia obu."),
        };
        if (excel)
        {
            terms.Add(("Wiersz nagłówka tabeli", "pierwszy wiersz Tabeli Excela z nazwami kolumn; czytnik ekranu odczytuje je przy komórkach."));
            terms.Add(("Heurystyka", "kontrola, która rozpoznaje prawdopodobny problem po cechach pliku; jej wynik potwierdza człowiek."));
        }
        else
        {
            terms.Add(("Styl nagłówka", "styl „Nagłówek 1”, „Nagłówek 2”… w Wordzie; dzięki niemu czytnik ekranu zna strukturę dokumentu."));
            terms.Add(("Wiersz nagłówkowy tabeli", "pierwszy wiersz oznaczony w Wordzie jako nagłówek; czytnik ekranu odczytuje go przy komórkach."));
            terms.Add(("Wariant", "fragment szablonu pisma w nawiasach kwadratowych, wybierany przy tworzeniu pisma."));
        }

        layout.Bullets(terms.Select(t => new[] { new Part(t.Term + " – ", true), new Part(t.Meaning) }));
    }
}
