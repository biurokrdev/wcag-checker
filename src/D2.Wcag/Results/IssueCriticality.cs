using D2.Wcag.Rules.Hierarchy;
using D2.Wcag.Rules.StyleGallery;
using D2.Wcag.Standards;

namespace D2.Wcag;

/// <summary>
/// Krytyczność zgłoszenia względem standardu: jak bardzo problem przeszkadza odbiorcy albo narusza standard.
/// Wartości rosną z wagą problemu, więc da się je porównywać i brać maksimum.
/// </summary>
public enum IssueCriticality
{
    /// <summary>Niski: informacja albo dobra praktyka.</summary>
    Low,

    /// <summary>Średni: zalecenie albo usterka, którą warto poprawić.</summary>
    Medium,

    /// <summary>Wysoki: poważna bariera albo naruszenie wymaganej reguły układu.</summary>
    High,

    /// <summary>Krytyczny: odcina od treści albo narusza wymaganie tożsamości lub wymaganie prawne.</summary>
    Critical,
}

/// <summary>Wyjątek od reguły domyślnej: krytyczność błędu o danym kodzie i powód odstępstwa.</summary>
public sealed record CriticalityException(IssueCriticality Criticality, string Reason);

/// <summary>Etykiety i wagi poziomów krytyczności – jedno miejsce dla dokumentów Word i skoroszytów Excel.</summary>
public static class Criticalities
{
    /// <summary>Waga kontroli o krytyczności „krytyczny” we wskaźniku automatycznym.</summary>
    public const int CriticalWeight = 4;

    public const int HighWeight = 3;

    public const int MediumWeight = 2;

    public const int LowWeight = 1;

    /// <summary>Od najwyższej do najniższej – kolejność prezentacji liczników.</summary>
    public static IReadOnlyList<IssueCriticality> Descending { get; } =
        [IssueCriticality.Critical, IssueCriticality.High, IssueCriticality.Medium, IssueCriticality.Low];

    public static int Weight(IssueCriticality criticality) => criticality switch
    {
        IssueCriticality.Critical => CriticalWeight,
        IssueCriticality.High => HighWeight,
        IssueCriticality.Medium => MediumWeight,
        IssueCriticality.Low => LowWeight,
        _ => throw new ArgumentOutOfRangeException(nameof(criticality), criticality, "Nieznany poziom krytyczności."),
    };

    /// <summary>Etykieta po polsku: „krytyczny”, „wysoki”, „średni”, „niski”.</summary>
    public static string Label(IssueCriticality criticality) => criticality switch
    {
        IssueCriticality.Critical => "krytyczny",
        IssueCriticality.High => "wysoki",
        IssueCriticality.Medium => "średni",
        IssueCriticality.Low => "niski",
        _ => throw new ArgumentOutOfRangeException(nameof(criticality), criticality, "Nieznany poziom krytyczności."),
    };
}

/// <summary>Liczba zgłoszeń na każdym poziomie krytyczności.</summary>
public sealed record CriticalityCounts(int Critical, int High, int Medium, int Low)
{
    public static CriticalityCounts Of(IEnumerable<IssueCriticality> criticalities)
    {
        ArgumentNullException.ThrowIfNull(criticalities);
        int critical = 0, high = 0, medium = 0, low = 0;
        foreach (var criticality in criticalities)
        {
            switch (criticality)
            {
                case IssueCriticality.Critical:
                    critical++;
                    break;
                case IssueCriticality.High:
                    high++;
                    break;
                case IssueCriticality.Medium:
                    medium++;
                    break;
                default:
                    low++;
                    break;
            }
        }

        return new CriticalityCounts(critical, high, medium, low);
    }
}

/// <summary>
/// Krytyczność zgłoszeń dokumentu Word. Domyślnie WYNIKA Z DANYCH zgłoszenia (<see cref="Default"/>): waga, status
/// wymagania w specyfikacji i poziom kryteriów WCAG przypisanych do kodu. Odstępstwa są w jednej tabeli
/// <see cref="Exceptions"/> (kod → krytyczność + powód) i dotyczą wyłącznie zgłoszeń o wadze błędu: ostrzeżenie ma
/// zawsze poziom średni, informacja – niski, a błąd nigdy nie schodzi poniżej wysokiego. Pełna tabela dla wszystkich
/// kodów: <c>docs/criticality.md</c> (generowana z tego pliku i pilnowana testem).
/// </summary>
public static class IssueCriticalities
{
    /// <summary>
    /// Reguła domyślna: błąd przy kryterium WCAG poziomu A albo przy wymaganiu ze statusem WYMAGANE → krytyczny;
    /// pozostałe błędy (tylko kryteria AA albo bez kryterium) → wysoki; ostrzeżenie → średni; informacja → niski.
    /// </summary>
    public static IssueCriticality Default(IssueSeverity severity, SpecStatus? status, IEnumerable<string> wcagLevels)
    {
        ArgumentNullException.ThrowIfNull(wcagLevels);
        return severity switch
        {
            IssueSeverity.Error => status == SpecStatus.Required || wcagLevels.Contains("A", StringComparer.Ordinal)
                ? IssueCriticality.Critical
                : IssueCriticality.High,
            IssueSeverity.Warning => IssueCriticality.Medium,
            _ => IssueCriticality.Low,
        };
    }

    /// <summary>Krytyczność zgłoszenia o danym kodzie, wadze i statusie: wyjątek (tylko dla błędu) albo reguła domyślna.</summary>
    public static IssueCriticality Of(string code, IssueSeverity severity, SpecStatus? status)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (severity == IssueSeverity.Error && ExceptionTable.TryGetValue(code, out var exception))
        {
            return exception.Criticality;
        }

        return Default(severity, status, WcagLevels(code));
    }

    public static IssueCriticality Of(WcagIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);
        return Of(issue.Code, issue.Severity, issue.Status);
    }

    /// <summary>Poziomy (A, AA, AAA) kryteriów WCAG 2.1 przypisanych do kodu w macierzy <see cref="WcagStandard.Criteria"/>.</summary>
    public static IReadOnlyList<string> WcagLevels(string code) =>
        WcagStandard.CriteriaFor(code).Select(c => c.Level).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>Tabela wyjątków: kod → krytyczność błędu i powód. Jedyne miejsce odstępstw od <see cref="Default"/>.</summary>
    public static IReadOnlyDictionary<string, CriticalityException> Exceptions => ExceptionTable;

    private static CriticalityException High(string reason) => new(IssueCriticality.High, reason);

    private static CriticalityException Critical(string reason) => new(IssueCriticality.Critical, reason);

    // Zasada przeglądu: „krytyczny” zostaje dla problemów, które odcinają od treści (brak tekstu alternatywnego, tabela
    // bez nagłówków, brak języka i tytułu, tekst niewidoczny) albo psują treść pisma (niedomknięty wariant). Wymagane
    // reguły układu i typografii standardów firmowych oraz usterki struktury, które utrudniają, ale nie uniemożliwiają
    // odczytu, są „wysokie” – inaczej prawie każdy błąd standardu 2.0 byłby krytyczny i poziom nic by nie mówił.
    private static readonly Dictionary<string, CriticalityException> ExceptionTable = new(StringComparer.Ordinal)
    {
        // ---- WCAG: kryterium poziomu A, ale treść pozostaje dostępna.
        [IssueCodes.EmptyHeading] = High("Pusty nagłówek myli nawigację po nagłówkach, ale nie odcina od żadnej treści."),
        [IssueCodes.ListMissingSemantic] = High("Lista wpisana ręcznie traci strukturę, ale jej tekst pozostaje w pełni czytelny."),
        [IssueCodes.InvalidHyperlink] = High("Dotyczy pojedynczego łącza; pozostała treść dokumentu jest dostępna."),
        [IssueCodes.TableHeaderCellEmpty] = High("Wiersz nagłówkowy istnieje; brakuje opisu jednej kolumny, a nie całej struktury tabeli."),

        // ---- WCAG: kryterium poziomu AA, ale treść jest nieczytelna dla każdego.
        [IssueCodes.HiddenTextLowContrast] = Critical("Biały tekst bez tła jest niewidoczny – treść jest niedostępna dla wszystkich widzących odbiorców."),

        // ---- Standard pism firmowych 2.0: wymagane (WYMAGANE) reguły układu, typografii i zapisu – nie blokują odczytu treści.
        [IssueCodes.PageFormatNotA4] = High("Wymagana reguła układu strony (G-01); nie wpływa na dostęp do treści."),
        [IssueCodes.MarginsMissing] = High("Wymagana reguła układu strony (G-01); nie wpływa na dostęp do treści."),
        [IssueCodes.InvalidMargins] = High("Wymagana reguła układu strony (G-01); nie wpływa na dostęp do treści."),
        [IssueCodes.JustificationForbidden] = High("Wymagana reguła składu (G-04); justowanie utrudnia czytanie, ale nie odcina od treści."),
        [IssueCodes.FontFamilyMismatch] = High("Wymagana reguła typografii (rozdz. 1); treść pozostaje czytelna."),
        [IssueCodes.FontWeightInFamilyName] = High("Wymagany sposób zapisu czcionki (rozdz. 1); bez wpływu na odbiór treści."),
        [IssueCodes.LineSpacingMismatch] = High("Wymagana reguła typografii (rozdz. 1); treść pozostaje czytelna."),
        [IssueCodes.HeadingLevelSkipped] = High("Przeskok poziomu utrudnia nawigację po nagłówkach, ale treść pozostaje dostępna (w WCAG to ostrzeżenie)."),
        [IssueCodes.TocHeadingInToc] = High("Wymagana reguła spisu treści (rozdz. 6); spis nadal działa."),
        [IssueCodes.TocHeadingStyleMismatch] = High("Wymagana reguła typografii spisu treści (rozdz. 6)."),
        [IssueCodes.TableEmptyCell] = High("Wymagana reguła tabel (G-08); pusta komórka dezorientuje, ale dane tabeli są dostępne."),
        [IssueCodes.TableRowCanSplit] = High("Wymagana reguła tabel (G-08); dotyczy podziału na strony, nie dostępu do danych."),
        [IssueCodes.TableBorderMismatch] = High("Wymagana reguła wyglądu tabel (G-09)."),
        [IssueCodes.TableHeaderNotBold] = High("Wymagana reguła wyglądu tabel (G-09); wiersz nagłówkowy jest oznaczony w strukturze."),
        [IssueCodes.TableAlignmentMismatch] = High("Wymagana reguła wyglądu tabel (G-09)."),
        [IssueCodes.VariantMarkerColorMismatch] = High("Wymagane oznaczenie kolorem (G-14); wariant pozostaje poprawny składniowo."),
        [IssueCodes.VariableColorMismatch] = High("Wymagane oznaczenie kolorem (G-14); zapis zmienny pozostaje poprawny składniowo."),
        [IssueCodes.VariantInflectionShortcut] = High("Wymagana reguła redakcyjna wariantów (G-14); treść pozostaje zrozumiała."),
        [IssueCodes.VariantSlashAlternative] = High("Wymagana reguła redakcyjna wariantów (rozdz. 14); treść pozostaje zrozumiała."),
        [IssueCodes.AuthorMissing] = High("Wymagane metadane (G-12); brak autora nie utrudnia odczytu treści (w WCAG to ostrzeżenie)."),
        [IssueCodes.FooterTitleMissing] = High("Wymagany element stopki (G-11); treść dokumentu pozostaje dostępna."),
        [Corporate20Codes.RegistrationDataFormat] = High("Wymagany format bloku danych rejestrowych (rozdz. 10); dane są obecne i czytelne."),
        [Corporate20Codes.FooterMissing] = High("Wymagany element układu (G-11); treść dokumentu pozostaje dostępna."),
        [Corporate20Codes.FooterPageNumberMissing] = High("Wymagany element stopki (G-11); treść dokumentu pozostaje dostępna."),

        // ---- Hierarchia treści 1.0 i Galeria stylów 1.0: wymagane reguły struktury i formatowania.
        [HierarchyCodes.Skip] = High("Przeskok poziomu utrudnia nawigację po nagłówkach, ale treść pozostaje dostępna."),
        [HierarchyCodes.NoParent] = High("Treść poza strukturą nagłówków jest trudniejsza do znalezienia, ale dostępna."),
        [HierarchyCodes.Empty] = High("Pusty nagłówek myli nawigację po nagłówkach, ale nie odcina od żadnej treści."),
        [HierarchyCodes.Fake] = High("Fałszywy nagłówek nie trafia do nawigacji, ale jego tekst pozostaje czytelny."),
        [StyleCodes.FakeHeading] = High("Fałszywy nagłówek nie trafia do nawigacji, ale jego tekst pozostaje czytelny."),
        [StyleCodes.DirectOverride] = High("Wymagana reguła formatowania stylami; nie wpływa na dostęp do treści."),
        [FinalDocumentCodes.TemplateColor] = High("Kolor oznaczeń szablonu w dokumencie finalnym to wymóg wyglądu; treść pozostaje czytelna. Pozostawione znaczniki, zmienne i napis WZÓR zostają krytyczne."),
    };

    // ---- krytyczność nominalna: najwyższa, jaką kod może dać w danym standardzie (do wag kontroli we wskaźniku).

    /// <summary>Najwyższa krytyczność, jaką kod może dać w standardzie (waga i status nominalne z <see cref="Nominal"/>).</summary>
    public static IssueCriticality NominalCriticality(IDocumentStandard standard, string code)
    {
        var (severity, status) = Nominal(standard, code);
        return Of(code, severity, status);
    }

    /// <summary>
    /// Najwyższa waga, z jaką kod jest zgłaszany w standardzie, i jego status: z deskryptora reguły, ze statusów standardu
    /// dla istniejących kodów (<see cref="IDocumentStandard.LegacyStatuses"/>), a dla pozostałych kodów wbudowanych z tabeli
    /// wag reguł (<see cref="BuiltInSeverities"/>). Kod nieznany (np. z własnego standardu bez deskryptora) jest liczony
    /// ostrożnie jak błąd.
    /// </summary>
    public static (IssueSeverity Severity, SpecStatus? Status) Nominal(IDocumentStandard standard, string code)
    {
        ArgumentNullException.ThrowIfNull(standard);
        ArgumentNullException.ThrowIfNull(code);
        var descriptor = standard.Descriptors.FirstOrDefault(d => string.Equals(d.Code, code, StringComparison.Ordinal))
            ?? OptionalDescriptors.FirstOrDefault(d => string.Equals(d.Code, code, StringComparison.Ordinal));
        if (descriptor is not null)
        {
            return (descriptor.Severity, descriptor.Status);
        }

        if (standard.LegacyStatuses.TryGetValue(code, out var status))
        {
            return (SpecStatuses.Severity(status), status);
        }

        return (RuleSeverities.TryGetValue(code, out var severity) ? severity : IssueSeverity.Error, null);
    }

    /// <summary>
    /// Deskryptory reguł wbudowanych, które standard włącza dopiero parametrem (układ dokumentu w standardzie 2.0): ich kody
    /// są w kontrolach standardu także wtedy, gdy reguła nie działa, więc status musi być znany bez niej.
    /// </summary>
    public static IReadOnlyList<Rules.RuleDescriptor> OptionalDescriptors { get; } =
    [
        Rules.Layout20Rules.HeadingSizeDescriptor,
        Rules.Layout20Rules.EffectiveDateDescriptor,
        Rules.Layout20Rules.RegistrationPlacementDescriptor,
        // Reguły dokumentu finalnego (działają tylko przy rodzaju „dokument finalny”).
        .. Rules.FinalDocumentRules.Descriptors,
    ];

    /// <summary>Wagi nadawane przez reguły wbudowane kodom bez statusu specyfikacji (najwyższa, gdy reguła ma warianty).</summary>
    public static IReadOnlyDictionary<string, IssueSeverity> BuiltInSeverities => RuleSeverities;

    private static readonly Dictionary<string, IssueSeverity> RuleSeverities = BuildRuleSeverities();

    private static Dictionary<string, IssueSeverity> BuildRuleSeverities()
    {
        var table = new Dictionary<string, IssueSeverity>(StringComparer.Ordinal);
        void Add(IssueSeverity severity, params string[] codes)
        {
            foreach (var code in codes)
            {
                table.Add(code, severity);
            }
        }

        Add(IssueSeverity.Error,
            IssueCodes.InvalidDocument, IssueCodes.ImageMissingAltText, IssueCodes.EmptyHeading, IssueCodes.ListMissingSemantic,
            IssueCodes.InvalidHyperlink, IssueCodes.HiddenTextLowContrast, IssueCodes.TextLowContrast, IssueCodes.TitleMissing,
            IssueCodes.LanguageMissing, IssueCodes.LanguageInvalid, IssueCodes.UnstructuredContent, IssueCodes.TableStructureInvalid,
            IssueCodes.TableHeaderCellEmpty, IssueCodes.TableMissingHeaders, IssueCodes.TitlePhraseMissing,
            IssueCodes.JustificationForbidden, IssueCodes.FontFamilyMismatch, IssueCodes.FontWeightInFamilyName,
            IssueCodes.LineSpacingMismatch, IssueCodes.BodyTextSizeMismatch, IssueCodes.HeadingStyleMismatch,
            IssueCodes.LinkStyleMismatch, IssueCodes.FooterStyleMismatch, IssueCodes.TocHeadingInToc,
            IssueCodes.TocHeadingStyleMismatch, IssueCodes.ListBulletColorMismatch, IssueCodes.TableEmptyCell,
            IssueCodes.TableRowCanSplit, IssueCodes.TableBorderMismatch, IssueCodes.TableHeaderNotBold,
            IssueCodes.TableAlignmentMismatch, IssueCodes.TitleSuffixInvalid, IssueCodes.AuthorNotInstitution, IssueCodes.TitleNotExpected,
            IssueCodes.VariantMarkerUnbalanced, IssueCodes.VariantMarkerColorMismatch, IssueCodes.VariableColorMismatch,
            IssueCodes.VariantInflectionShortcut, IssueCodes.SampleMarkStyleMismatch);
        Add(IssueSeverity.Warning,
            IssueCodes.ImageAltTextPlaceholder, IssueCodes.ContentBeforeHeading, IssueCodes.HeadingLevelSkipped,
            IssueCodes.HeadingTooLong, IssueCodes.FakeHeading, IssueCodes.TableMergedCells, IssueCodes.RepeatedBlanks,
            IssueCodes.TitleGeneric, IssueCodes.TableLayoutSuspected, IssueCodes.HyperlinkAmbiguous,
            IssueCodes.TrackedChangesPresent, IssueCodes.CommentsPresent, IssueCodes.TableIrregular,
            IssueCodes.TableCaptionMissing, IssueCodes.NestedTable, IssueCodes.CapsTextPresent, IssueCodes.ManualTabs,
            IssueCodes.DocumentMissingSections, IssueCodes.FloatingElementsPresent, IssueCodes.UnclearReadingOrder,
            IssueCodes.FooterMissing, IssueCodes.PageNumbersMissing, IssueCodes.AuthorMissing, IssueCodes.AuthorPhraseMissing, IssueCodes.FooterTextMissing,
            IssueCodes.FormFieldLabelMissing, IssueCodes.MarginsMissing, IssueCodes.InvalidMargins, IssueCodes.PageFormatNotA4,
            IssueCodes.UnexpectedFont, IssueCodes.FontTooSmall, IssueCodes.TextColorNotAllowed,
            IssueCodes.HeadingSpacingMismatch, IssueCodes.FooterTitleMissing, IssueCodes.TocRequired,
            IssueCodes.ListNumberNotBold, IssueCodes.TableTitleMissing, IssueCodes.VariantSlashAlternative,
            IssueCodes.SampleMarkNotOnEveryPage, IssueCodes.TextColorUsageMismatch, IssueCodes.TitlePageFooterPresent,
            IssueCodes.BrandImageMismatch);
        Add(IssueSeverity.Info,
            IssueCodes.TocMissing, IssueCodes.JustifiedText, IssueCodes.TableDescriptionMissing, IssueCodes.ManualCheckSuggested);
        return table;
    }
}
