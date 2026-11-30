using D2.Wcag.Standards;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace D2.Wcag.Docx;

/// <summary>
/// Dokłada do dokumentu style Standardu pism firmowych 2.0 – po jednym na każdy element, którego formatowanie opisuje
/// guidebook: tekst podstawowy, nagłówki 1–5, tytuł strony tytułowej, zwrot grzecznościowy, „Obowiązuje od”, lista
/// punktowana i numerowana, nagłówek tabeli, nagłówek spisu treści, hiperłącze, dane rejestrowe, stopka, napis WZÓR
/// i styl tabeli. Dzięki temu wytycznych nie trzeba przepisywać w każdym pliku: dokument poprawia się wyborem stylu
/// z Galerii stylów.
/// <para>
/// Operacja tylko dodaje. Style, które są w pliku, zostają dokładnie takie, jakie były (definicja, nazwa, miejsce
/// w Galerii), dlatego style standardu mają własne nazwy z przedrostkiem <see cref="Prefix"/> i nie opierają się na
/// żadnym stylu dokumentu – każdy ma pełną definicję. Styl o takiej nazwie, który już jest w pliku (np. po wcześniejszym
/// użyciu), nie jest ruszany. Treść i formatowanie nadane ręcznie zostają bez zmian.
/// </para>
/// </summary>
public sealed class WcagStyleGalleryWriter : IWcagStyleGalleryWriter
{
    private const string Line12 = "288"; // interlinia 1,2
    private const string Line15 = "360"; // interlinia 1,5 (dane rejestrowe)
    private const string Black = "000000";
    private const string Orange = "FF6200";
    private const string Gray = "696969";
    private const string Violet = "7724FF";

    /// <summary>Nazwa standardu, z którego pochodzą style (do komunikatów).</summary>
    public const string StandardName = "Standard pism firmowych 2.0";

    /// <summary>Przedrostek nazw stylów standardu – odróżnia je od stylów dokumentu o podobnych nazwach.</summary>
    public const string Prefix = "SUN";

    private const string Body = Prefix + " Tekst";

    // Zestaw stylów w kolejności Galerii (w:uiPriority rośnie, więc stoją na jej początku).
    private static readonly IReadOnlyList<Definition> Definitions =
    [
        Paragraph("Tekst", CorporateStandard20.TextFont, "20", Black),
        Heading(1, CorporateStandard20.DisplayFont, "48", Orange, "850", "680"),
        Heading(2, CorporateStandard20.TextFont, "32", Black, "240", "120"),
        Heading(3, CorporateStandard20.TextFont, "28", Black, "200", "100"),
        Heading(4, CorporateStandard20.TextFont, "24", Black, "160", "80"),
        Heading(5, CorporateStandard20.TextFont, "20", Black, "120", "60"),
        // Strona tytułowa: nagłówek poziomu 1 w rozmiarze 32 pt, zawsze pomarańczowy.
        Paragraph("Tytuł dokumentu", CorporateStandard20.DisplayFont, "64", Orange, bold: true, before: "850", after: "680", outline: 0, keepNext: true),
        // Zwrot grzecznościowy („Szanowni Państwo”) w piśmie z polem adresowym: 14 pt.
        Paragraph("Zwrot grzecznościowy", CorporateStandard20.TextFont, "28", Black, before: "240", after: "240"),
        // Zapis „Obowiązuje od …” na stronie tytułowej: 12 pt.
        Paragraph("Obowiązuje od", CorporateStandard20.TextFont, "24", Black),
        // Listy: punktor pomarańczowy, numer „1)” pogrubiony – definicja listy idzie razem ze stylem.
        Paragraph("Lista punktowana", CorporateStandard20.TextFont, "20", Black, after: "60", hanging: true) with { List = ListKind.Bullet, NextIsBody = false },
        Paragraph("Lista numerowana", CorporateStandard20.TextFont, "20", Black, after: "60", hanging: true) with { List = ListKind.Number, NextIsBody = false },
        Paragraph("Nagłówek tabeli", CorporateStandard20.TextFont, "20", Black, bold: true, after: "0") with { NextIsBody = false },
        // Nagłówek „Spis treści”: SUN Me pogrubiony 10 pt i nie jest nagłówkiem (nie trafia do własnego spisu).
        Paragraph("Nagłówek spisu treści", CorporateStandard20.TextFont, "20", Black, bold: true, before: "240", after: "120", keepNext: true),
        new(Prefix + " Hiperłącze", StyleValues.Character,
            Paragraph: null,
            Run: () => new StyleRunProperties(new Color { Val = Violet }, new Underline { Val = UnderlineValues.Single })),
        Paragraph("Dane rejestrowe", CorporateStandard20.TextFont, "16", Gray, before: "60", after: "0", line: Line15) with { NextIsBody = false },
        Paragraph("Stopka", CorporateStandard20.TextFont, "16", Gray, after: "0") with { NextIsBody = false },
        // Napis WZÓR w nagłówku strony szablonu: SUN Me pogrubiony 28 pt, czarny.
        Paragraph("Napis WZÓR", CorporateStandard20.TextFont, "56", Black, bold: true, after: "0") with { NextIsBody = false },
        new(Prefix + " Tabela", StyleValues.Table,
            Paragraph: () => new StyleParagraphProperties(
                new SpacingBetweenLines { After = "0", Line = Line12, LineRule = LineSpacingRuleValues.Auto },
                new Justification { Val = JustificationValues.Left }),
            Run: () => RunProperties(CorporateStandard20.TextFont, bold: false, Black, "20")),
    ];

    /// <summary>Nazwy stylów, które pisarz dokłada – w kolejności Galerii.</summary>
    public static IReadOnlyList<string> StyleNames { get; } = Definitions.Select(d => d.Name).ToList();

    public StyleGalleryDocument Apply(byte[] docx)
    {
        ArgumentNullException.ThrowIfNull(docx);
        if (docx.Length == 0)
        {
            throw new StyleGalleryException("Plik jest pusty.");
        }

        using var stream = new MemoryStream();
        stream.Write(docx, 0, docx.Length);
        stream.Position = 0;

        try
        {
            List<StyleGalleryEntry> entries;
            using (var package = WordprocessingDocument.Open(stream, true))
            {
                if (package.DocumentType != WordprocessingDocumentType.Document)
                {
                    throw new StyleGalleryException(
                        "Galerię stylów można dodać tylko do dokumentu Word (*.docx) – nie do szablonu ani pliku z makrami. Zapisz plik w Wordzie jako „Dokument programu Word (*.docx)” i wczytaj go ponownie.");
                }

                if (package.StrictRelationshipFound)
                {
                    throw new StyleGalleryException(
                        "Plik jest zapisany w formacie Strict Open XML. Zapisz go w Wordzie jako „Dokument programu Word (*.docx)” i wczytaj ponownie.");
                }

                var main = package.MainDocumentPart ?? throw new StyleGalleryException("Plik nie zawiera treści dokumentu Word.");
                var part = main.StyleDefinitionsPart ?? main.AddNewPart<StyleDefinitionsPart>();
                part.Styles ??= new Styles();
                entries = Add(part.Styles, main);
                part.Styles.Save();
                main.NumberingDefinitionsPart?.Numbering?.Save();
            }

            return new StyleGalleryDocument(stream.ToArray(), entries);
        }
        catch (Exception ex) when (ex is not StyleGalleryException && DocxOpener.IsFormatError(ex))
        {
            throw new StyleGalleryException("Nie udało się odczytać pliku jako dokumentu Word (plik uszkodzony albo zabezpieczony hasłem).", ex);
        }
    }

    // Tylko dopisuje: styl o tej nazwie i rodzaju, który już jest w pliku, zostaje nietknięty.
    private static List<StyleGalleryEntry> Add(Styles styles, MainDocumentPart main)
    {
        var entries = new List<StyleGalleryEntry>();
        var bodyId = "";
        var priority = 1;
        foreach (var definition in Definitions)
        {
            var existing = styles.Elements<Style>().FirstOrDefault(s =>
                (s.Type?.Value ?? StyleValues.Paragraph) == definition.Type
                && string.Equals(s.StyleName?.Val?.Value, definition.Name, StringComparison.OrdinalIgnoreCase));
            var style = existing;
            if (style is null)
            {
                style = Build(definition, priority, bodyId);
                style.StyleId = UniqueId(styles, definition.Name);
                if (definition.List != ListKind.None)
                {
                    // Styl listy wskazuje definicję listy, a definicja – styl (tak Word wiąże styl akapitu z numeracją).
                    style.StyleParagraphProperties!.NumberingProperties =
                        new NumberingProperties(new NumberingId { Val = AddNumbering(main, style.StyleId!.Value!, definition.List) });
                }

                styles.Append(style);
            }

            priority++;
            if (definition.Name == Body)
            {
                bodyId = style.StyleId!.Value!;
            }

            entries.Add(new StyleGalleryEntry(
                style.StyleId!.Value!,
                definition.Name,
                definition.Name,
                definition.Type == StyleValues.Character ? StyleGalleryKind.Character
                    : definition.Type == StyleValues.Table ? StyleGalleryKind.Table
                    : StyleGalleryKind.Paragraph,
                InGallery: existing is null || existing.PrimaryStyle is not null,
                existing is null ? StyleGalleryAction.Added : StyleGalleryAction.Existing));
        }

        return entries;
    }

    // Identyfikator jak w Wordzie: nazwa bez spacji i znaków spoza ASCII; przy kolizji dostaje kolejny numer.
    private static string UniqueId(Styles styles, string name)
    {
        var wanted = new string(name.Where(c => c < 128 && char.IsLetterOrDigit(c)).ToArray());
        var used = styles.Elements<Style>().Select(s => s.StyleId?.Value).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var id = wanted;
        for (var n = 2; used.Contains(id); n++)
        {
            id = wanted + n;
        }

        return id;
    }

    // Kolejność elementów ustala schemat (właściwości typowane SDK wstawiają je we właściwe miejsce).
    private static Style Build(Definition definition, int priority, string bodyId)
    {
        var style = new Style
        {
            Type = definition.Type,
            CustomStyle = true,
            StyleName = new StyleName { Val = definition.Name },
            UIPriority = new UIPriority { Val = priority },
            PrimaryStyle = new PrimaryStyle(),
        };

        if (definition.NextIsBody && definition.Type == StyleValues.Paragraph && definition.Name != Body && bodyId.Length > 0)
        {
            style.NextParagraphStyle = new NextParagraphStyle { Val = bodyId };
        }

        if (definition.Paragraph?.Invoke() is { } paragraph)
        {
            style.StyleParagraphProperties = paragraph;
        }

        if (definition.Run?.Invoke() is { } run)
        {
            style.StyleRunProperties = run;
        }

        if (definition.Type == StyleValues.Table)
        {
            style.StyleTableProperties = TableProperties();
            style.StyleTableCellProperties = new StyleTableCellProperties(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center });
        }

        return style;
    }

    // Nowa definicja listy z kolejnymi wolnymi numerami; istniejących definicji nie rusza.
    private static int AddNumbering(MainDocumentPart main, string styleId, ListKind kind)
    {
        var part = main.NumberingDefinitionsPart ?? main.AddNewPart<NumberingDefinitionsPart>();
        var numbering = part.Numbering ??= new Numbering();
        var abstracts = numbering.Elements<AbstractNum>().ToList();
        var instances = numbering.Elements<NumberingInstance>().ToList();

        var definition = ListDefinition(kind, styleId);
        definition.AbstractNumberId = abstracts.Select(a => a.AbstractNumberId?.Value ?? -1).DefaultIfEmpty(-1).Max() + 1;
        var numberId = instances.Select(i => i.NumberID?.Value ?? 0).DefaultIfEmpty(0).Max() + 1;

        // Schemat: wszystkie definicje (abstractNum) stoją przed egzemplarzami list (num).
        if (abstracts.Count > 0)
        {
            numbering.InsertAfter(definition, abstracts[^1]);
        }
        else if (instances.Count > 0)
        {
            numbering.InsertBefore(definition, instances[0]);
        }
        else
        {
            numbering.Append(definition);
        }

        var added = new NumberingInstance(new AbstractNumId { Val = definition.AbstractNumberId.Value }) { NumberID = numberId };
        numbering.InsertAfter(added, instances.Count > 0 ? instances[^1] : definition);
        return numberId;
    }

    // Punktor „•” w #FF6200 albo numer „1)” pogrubiony, wcięcie 0,63 cm z wysunięciem.
    private static AbstractNum ListDefinition(ListKind kind, string styleId)
    {
        var bullet = kind == ListKind.Bullet;
        var symbol = bullet
            ? new NumberingSymbolRunProperties(
                new RunFonts { Ascii = CorporateStandard20.TextFont, HighAnsi = CorporateStandard20.TextFont, ComplexScript = CorporateStandard20.TextFont },
                new Color { Val = Orange })
            : new NumberingSymbolRunProperties(new Bold(), new BoldComplexScript(), new Color { Val = Black });

        return new AbstractNum(
            new MultiLevelType { Val = MultiLevelValues.SingleLevel },
            new Level(
                new StartNumberingValue { Val = 1 },
                new NumberingFormat { Val = bullet ? NumberFormatValues.Bullet : NumberFormatValues.Decimal },
                new ParagraphStyleIdInLevel { Val = styleId },
                new LevelText { Val = bullet ? "•" : "%1)" },
                new LevelJustification { Val = LevelJustificationValues.Left },
                new PreviousParagraphProperties(new Indentation { Left = "360", Hanging = "360" }),
                symbol)
            {
                LevelIndex = 0,
            });
    }

    private static Definition Heading(int level, string font, string size, string color, string before, string after) =>
        Paragraph($"Nagłówek {level}", font, size, color, bold: true, before: before, after: after, outline: level - 1, keepNext: true);

    // Styl akapitu z pełną definicją (czcionka, rozmiar, kolor, odstępy, interlinia, wyrównanie do lewej): nie opiera się
    // na żadnym stylu dokumentu, więc wygląda tak samo w każdym pliku.
    private static Definition Paragraph(
        string name, string font, string size, string color, bool bold = false, string before = "0", string after = "120",
        string line = Line12, int? outline = null, bool keepNext = false, bool hanging = false) =>
        new(Prefix + " " + name, StyleValues.Paragraph,
            Paragraph: () =>
            {
                var properties = new StyleParagraphProperties();
                if (keepNext)
                {
                    properties.Append(new KeepNext(), new KeepLines());
                }

                properties.Append(new SpacingBetweenLines { Before = before, After = after, Line = line, LineRule = LineSpacingRuleValues.Auto });
                if (hanging)
                {
                    properties.Append(new Indentation { Left = "360", Hanging = "360" }, new ContextualSpacing());
                }

                properties.Append(new Justification { Val = JustificationValues.Left });
                if (outline is { } level)
                {
                    properties.Append(new OutlineLevel { Val = level });
                }

                return properties;
            },
            Run: () => RunProperties(font, bold, color, size));

    private static StyleRunProperties RunProperties(string font, bool bold, string color, string halfPoints)
    {
        var properties = new StyleRunProperties(new RunFonts { Ascii = font, HighAnsi = font, EastAsia = font, ComplexScript = font });
        if (bold)
        {
            properties.Append(new Bold(), new BoldComplexScript());
        }

        properties.Append(new Color { Val = color }, new FontSize { Val = halfPoints }, new FontSizeComplexScript { Val = halfPoints });
        return properties;
    }

    // Krawędzie pojedyncze 1 pt (sz=8) czarne, marginesy komórek jak w szablonie pisma.
    private static StyleTableProperties TableProperties()
    {
        static T Border<T>()
            where T : BorderType, new() => new() { Val = BorderValues.Single, Size = 8U, Space = 0U, Color = Black };

        return new StyleTableProperties(
            new TableBorders(
                Border<TopBorder>(), Border<LeftBorder>(), Border<BottomBorder>(),
                Border<RightBorder>(), Border<InsideHorizontalBorder>(), Border<InsideVerticalBorder>()),
            new TableCellMarginDefault(
                new TopMargin { Width = "57", Type = TableWidthUnitValues.Dxa },
                new TableCellLeftMargin { Width = 85, Type = TableWidthValues.Dxa },
                new BottomMargin { Width = "57", Type = TableWidthUnitValues.Dxa },
                new TableCellRightMargin { Width = 85, Type = TableWidthValues.Dxa }));
    }

    private sealed record Definition(
        string Name,
        StyleValues Type,
        Func<StyleParagraphProperties>? Paragraph,
        Func<StyleRunProperties>? Run)
    {
        /// <summary>Po akapicie w tym stylu następny akapit wraca do tekstu podstawowego standardu.</summary>
        public bool NextIsBody { get; init; } = true;

        public ListKind List { get; init; }
    }

    private enum ListKind
    {
        None,
        Bullet,
        Number,
    }
}
