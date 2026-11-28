using D2.Wcag.Standards;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace D2.Wcag.Docx;

/// <summary>
/// Wstawia do dokumentu Galerię stylów Standardu pism firmowych 2.0 – po jednym stylu na każdy element, którego
/// formatowanie opisuje guidebook: tekst podstawowy, nagłówki 1–5, tytuł strony tytułowej, zwrot grzecznościowy,
/// „Obowiązuje od”, lista punktowana i numerowana, nagłówek tabeli, nagłówek spisu treści, hiperłącze, dane rejestrowe,
/// napis WZÓR, stopka i styl tabeli. Dzięki temu dokument poprawia się wyborem stylu z Galerii, bez ręcznego ustawiania
/// czcionek, rozmiarów i kolorów. Zmienia wyłącznie definicje stylów (<c>word/styles.xml</c>) i definicje list
/// (<c>word/numbering.xml</c>); treści i formatowania nadanego ręcznie nie dotyka. Styl o tej samej nazwie i rodzaju dostaje definicję ze standardu
/// (identyfikator zostaje, więc tekst, który go używa, zmienia wygląd), brakujący jest dodawany. Style wbudowane,
/// których dokument nie definiuje, znikają z Galerii; style zdefiniowane w dokumencie zostają, jak były.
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

    // Zestaw stylów w kolejności Galerii. Nazwy stylów wbudowanych jak w pliku (w:name po angielsku); Id to identyfikator
    // nadawany nowemu stylowi (jak w polskim Wordzie), gdy dokument takiego stylu nie ma.
    private static readonly IReadOnlyList<Definition> Definitions =
    [
        new("Normal", "Normalny", StyleValues.Paragraph, Gallery: true, Priority: null, Custom: false,
            Paragraph: () => new StyleParagraphProperties(
                new SpacingBetweenLines { After = "120", Line = Line12, LineRule = LineSpacingRuleValues.Auto },
                new Justification { Val = JustificationValues.Left }),
            Run: () => RunProperties(CorporateStandard20.TextFont, bold: false, Black, "20")),
        Heading(1, CorporateStandard20.DisplayFont, "48", Orange, "850", "680"),
        Heading(2, CorporateStandard20.TextFont, "32", Black, "240", "120"),
        Heading(3, CorporateStandard20.TextFont, "28", Black, "200", "100"),
        Heading(4, CorporateStandard20.TextFont, "24", Black, "160", "80"),
        Heading(5, CorporateStandard20.TextFont, "20", Black, "120", "60"),
        // Strona tytułowa: H1 32 pt, zawsze pomarańczowy. Oparty na „Nagłówku 1”, więc jest nagłówkiem poziomu 1.
        new("Tytuł dokumentu", "Tytudokumentu", StyleValues.Paragraph, Gallery: true, Priority: 10, Custom: true,
            Paragraph: null,
            Run: () => new StyleRunProperties(new Color { Val = Orange }, new FontSize { Val = "64" }, new FontSizeComplexScript { Val = "64" }))
        {
            BasedOn = "heading 1",
            NextIsNormal = true,
        },
        // Zwrot grzecznościowy („Szanowni Państwo”) w piśmie z polem adresowym: 14 pt. Styl wbudowany Worda („Salutation”,
        // po polsku „Zwrot grzecznościowy”) – własny styl o tej nazwie Word przemianowałby na „…1”.
        new("Salutation", "Zwrotgrzecznociowy", StyleValues.Paragraph, Gallery: true, Priority: 20, Custom: false,
            Paragraph: () => new StyleParagraphProperties(new SpacingBetweenLines { Before = "240", After = "240", Line = Line12, LineRule = LineSpacingRuleValues.Auto }),
            Run: () => new StyleRunProperties(new FontSize { Val = "28" }, new FontSizeComplexScript { Val = "28" }))
        {
            NextIsNormal = true,
        },
        // Zapis „Obowiązuje od …” na stronie tytułowej: 12 pt.
        new("Obowiązuje od", "Obowizujeod", StyleValues.Paragraph, Gallery: true, Priority: 21, Custom: true,
            Paragraph: null,
            Run: () => new StyleRunProperties(new FontSize { Val = "24" }, new FontSizeComplexScript { Val = "24" }))
        {
            NextIsNormal = true,
        },
        // Listy: punktor pomarańczowy, numer „1)” pogrubiony – definicja listy idzie razem ze stylem.
        new("List Bullet", "Listapunktowana", StyleValues.Paragraph, Gallery: true, Priority: 30, Custom: false,
            Paragraph: () => new StyleParagraphProperties(new Indentation { Left = "360", Hanging = "360" }, new ContextualSpacing()),
            Run: null)
        {
            List = ListKind.Bullet,
        },
        new("List Number", "Listanumerowana", StyleValues.Paragraph, Gallery: true, Priority: 31, Custom: false,
            Paragraph: () => new StyleParagraphProperties(new Indentation { Left = "360", Hanging = "360" }, new ContextualSpacing()),
            Run: null)
        {
            List = ListKind.Number,
        },
        new("List Paragraph", "Akapitzlist", StyleValues.Paragraph, Gallery: true, Priority: 34, Custom: false,
            Paragraph: () => new StyleParagraphProperties(new Indentation { Left = "720" }, new ContextualSpacing()),
            Run: null),
        new("Nagłówek tabeli", "Nagwektabeli", StyleValues.Paragraph, Gallery: true, Priority: 38, Custom: true,
            Paragraph: () => new StyleParagraphProperties(
                new SpacingBetweenLines { After = "0", Line = Line12, LineRule = LineSpacingRuleValues.Auto },
                new Justification { Val = JustificationValues.Left }),
            Run: () => new StyleRunProperties(new Bold(), new BoldComplexScript())),
        // Nagłówek „Spis treści”: SUN Me pogrubiony 10 pt i nie jest nagłówkiem (nie trafia do własnego spisu).
        new("TOC Heading", "Nagwekspisutreci", StyleValues.Paragraph, Gallery: true, Priority: 39, Custom: false,
            Paragraph: () => new StyleParagraphProperties(
                new KeepNext(),
                new SpacingBetweenLines { Before = "240", After = "120", Line = Line12, LineRule = LineSpacingRuleValues.Auto }),
            Run: () => new StyleRunProperties(new Bold(), new BoldComplexScript()))
        {
            NextIsNormal = true,
        },
        new("Hyperlink", "Hipercze", StyleValues.Character, Gallery: true, Priority: 99, Custom: false,
            Paragraph: null,
            Run: () => new StyleRunProperties(new Color { Val = Violet }, new Underline { Val = UnderlineValues.Single })),
        new("Dane rejestrowe", "Danerejestrowe", StyleValues.Paragraph, Gallery: true, Priority: 40, Custom: true,
            Paragraph: () => new StyleParagraphProperties(
                new SpacingBetweenLines { Before = "60", After = "0", Line = Line15, LineRule = LineSpacingRuleValues.Auto }),
            Run: () => new StyleRunProperties(new Color { Val = Gray }, new FontSize { Val = "16" }, new FontSizeComplexScript { Val = "16" })),
        // Napis WZÓR w nagłówku strony szablonu: SUN Me pogrubiony 28 pt, czarny.
        new("Napis WZÓR", "NapisWZR", StyleValues.Paragraph, Gallery: true, Priority: 41, Custom: true,
            Paragraph: null,
            Run: () => new StyleRunProperties(new Bold(), new BoldComplexScript(), new Color { Val = Black }, new FontSize { Val = "56" }, new FontSizeComplexScript { Val = "56" })),
        // Stopka strony: styl jest w dokumencie, ale poza Galerią – tak jak w Wordzie (nadaje go sama stopka).
        new("footer", "Stopka", StyleValues.Paragraph, Gallery: false, Priority: 99, Custom: false,
            Paragraph: null,
            Run: () => new StyleRunProperties(new Color { Val = Gray }, new FontSize { Val = "16" }, new FontSizeComplexScript { Val = "16" })),
        new("Tabela standardowa", "Tabelastandardowa", StyleValues.Table, Gallery: true, Priority: 59, Custom: true,
            Paragraph: () => new StyleParagraphProperties(
                new SpacingBetweenLines { After = "0", Line = Line12, LineRule = LineSpacingRuleValues.Auto },
                new Justification { Val = JustificationValues.Left }),
            Run: null),
    ];

    /// <summary>Nazwy stylów (jak w pliku), które pisarz wstawia albo aktualizuje – w kolejności Galerii.</summary>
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
                entries = Merge(part.Styles, main);
                main.NumberingDefinitionsPart?.Numbering?.Save();
                HideLatentQuickStyles(part.Styles);
                part.Styles.Save();
            }

            return new StyleGalleryDocument(stream.ToArray(), entries);
        }
        catch (Exception ex) when (ex is not StyleGalleryException && DocxOpener.IsFormatError(ex))
        {
            throw new StyleGalleryException("Nie udało się odczytać pliku jako dokumentu Word (plik uszkodzony albo zabezpieczony hasłem).", ex);
        }
    }

    private static List<StyleGalleryEntry> Merge(Styles styles, MainDocumentPart main)
    {
        var entries = new List<StyleGalleryEntry>();

        // Styl podstawowy idzie pierwszy: pozostałe style akapitu opierają się na jego identyfikatorze w tym dokumencie
        // (ids: nazwa stylu zestawu → identyfikator, pod którym jest w dokumencie).
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var definition in Definitions)
        {
            var existing = Find(styles, definition);
            var style = Build(definition, ids);
            if (existing is null)
            {
                style.StyleId = UniqueId(styles, definition.Id);
                if (definition.Name == "Normal")
                {
                    style.Default = true;
                }

                styles.Append(style);
                entries.Add(Entry(style, definition, StyleGalleryAction.Added));
            }
            else
            {
                // Identyfikator, znacznik stylu domyślnego i powiązanie ze stylem znakowym zostają – odwołania z treści są ważne.
                style.StyleId = existing.StyleId?.Value;
                style.Default = existing.Default?.Value is true ? true : null;
                if (existing.Aliases is { } aliases)
                {
                    style.Aliases = (Aliases)aliases.CloneNode(true);
                }

                if (existing.LinkedStyle is { } link)
                {
                    style.LinkedStyle = (LinkedStyle)link.CloneNode(true);
                    SyncLinkedCharacterStyle(styles, link.Val?.Value, definition);
                }

                styles.ReplaceChild(style, existing);
                entries.Add(Entry(style, definition, StyleGalleryAction.Updated));
            }

            ids[definition.Name] = style.StyleId!.Value!;
            if (definition.List != ListKind.None)
            {
                // Styl listy wskazuje definicję listy, a definicja – styl (tak Word wiąże styl akapitu z numeracją).
                var paragraph = style.StyleParagraphProperties ??= new StyleParagraphProperties();
                paragraph.NumberingProperties = new NumberingProperties(new NumberingId { Val = EnsureNumbering(main, style.StyleId!.Value!, definition.List) });
            }
        }

        return entries;
    }

    // Definicja listy stylu: istniejąca (rozpoznana po stylu wpisanym w poziom 0) jest podmieniana w miejscu, żeby
    // ponowne użycie nie mnożyło definicji; brakująca dostaje kolejne wolne numery.
    private static int EnsureNumbering(MainDocumentPart main, string styleId, ListKind kind)
    {
        var part = main.NumberingDefinitionsPart ?? main.AddNewPart<NumberingDefinitionsPart>();
        var numbering = part.Numbering ??= new Numbering();

        var abstracts = numbering.Elements<AbstractNum>().ToList();
        var instances = numbering.Elements<NumberingInstance>().ToList();
        foreach (var candidate in abstracts)
        {
            if (candidate.Elements<Level>().FirstOrDefault()?.ParagraphStyleIdInLevel?.Val?.Value != styleId)
            {
                continue;
            }

            var instance = instances.FirstOrDefault(i => i.AbstractNumId?.Val?.Value == candidate.AbstractNumberId?.Value);
            if (instance?.NumberID?.Value is { } existingId)
            {
                var replacement = ListDefinition(kind, styleId);
                replacement.AbstractNumberId = candidate.AbstractNumberId!.Value;
                numbering.ReplaceChild(replacement, candidate);
                return existingId;
            }
        }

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
        if (instances.Count > 0)
        {
            numbering.InsertAfter(added, instances[^1]);
        }
        else
        {
            numbering.InsertAfter(added, definition);
        }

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

    // Style wbudowane, których dokument nie definiuje (Tytuł, Cytat, Bez odstępów…), Word sam pokazuje w Galerii –
    // o tym decydują „style utajone” (w:latentStyles). Wyłączenie ich znacznika Galerii zostawia w niej style standardu
    // i style zdefiniowane w dokumencie. Wyglądu niczego to nie zmienia.
    private static void HideLatentQuickStyles(Styles styles)
    {
        var latent = styles.LatentStyles;
        if (latent is null)
        {
            styles.LatentStyles = new LatentStyles
            {
                DefaultLockedState = false,
                DefaultUiPriority = 99,
                DefaultSemiHidden = false,
                DefaultUnhideWhenUsed = false,
                DefaultPrimaryStyle = false,
                Count = 376,
            };
            return;
        }

        latent.DefaultPrimaryStyle = false;
        foreach (var exception in latent.Elements<LatentStyleExceptionInfo>())
        {
            exception.PrimaryStyle = null;
        }
    }

    private static StyleGalleryEntry Entry(Style style, Definition definition, StyleGalleryAction action) => new(
        style.StyleId!.Value!,
        definition.Name,
        StyleDisplayNames.Of(definition.Name, style.StyleId!.Value!),
        definition.Type == StyleValues.Character ? StyleGalleryKind.Character
            : definition.Type == StyleValues.Table ? StyleGalleryKind.Table
            : StyleGalleryKind.Paragraph,
        definition.Gallery,
        action);

    // Styl o tej samej nazwie i rodzaju; dla tekstu podstawowego – także domyślny styl akapitu pod inną nazwą.
    private static Style? Find(Styles styles, Definition definition)
    {
        var candidates = styles.Elements<Style>().Where(s => (s.Type?.Value ?? StyleValues.Paragraph) == definition.Type).ToList();
        var byName = candidates.FirstOrDefault(s => string.Equals(s.StyleName?.Val?.Value, definition.Name, StringComparison.OrdinalIgnoreCase));
        return byName ?? (definition.Name == "Normal" ? candidates.FirstOrDefault(s => s.Default?.Value is true) : null);
    }

    private static string UniqueId(Styles styles, string wanted)
    {
        var used = styles.Elements<Style>().Select(s => s.StyleId?.Value).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var id = wanted;
        for (var n = 2; used.Contains(id); n++)
        {
            id = wanted + n;
        }

        return id;
    }

    // Kolejność elementów ustala schemat (właściwości typowane SDK wstawiają je we właściwe miejsce).
    private static Style Build(Definition definition, IReadOnlyDictionary<string, string> ids)
    {
        var normalId = ids.GetValueOrDefault("Normal", "");
        var style = new Style { Type = definition.Type, StyleName = new StyleName { Val = definition.Name } };
        if (definition.Custom)
        {
            style.CustomStyle = true;
        }

        if (definition.Type == StyleValues.Paragraph && definition.Name != "Normal")
        {
            style.BasedOn = new BasedOn { Val = definition.BasedOn is { } parent ? ids[parent] : normalId };
            if (definition.HeadingLevel is not null || definition.NextIsNormal)
            {
                style.NextParagraphStyle = new NextParagraphStyle { Val = normalId };
            }
        }

        if (definition.Priority is { } priority)
        {
            style.UIPriority = new UIPriority { Val = priority };
        }

        if (definition.Gallery)
        {
            style.PrimaryStyle = new PrimaryStyle();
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

    // Styl znakowy połączony ze stylem akapitu (np. „Nagłówek 1 Znak”) ma w Wordzie te same właściwości znaków.
    private static void SyncLinkedCharacterStyle(Styles styles, string? linkedId, Definition definition)
    {
        if (linkedId is null || definition.Run is null)
        {
            return;
        }

        var linked = styles.Elements<Style>().FirstOrDefault(s => s.StyleId?.Value == linkedId && s.Type?.Value == StyleValues.Character);
        if (linked is not null)
        {
            linked.StyleRunProperties = definition.Run();
        }
    }

    private static Definition Heading(int level, string font, string size, string color, string before, string after) =>
        new($"heading {level}", $"Nagwek{level}", StyleValues.Paragraph, Gallery: true, Priority: 9, Custom: false,
            Paragraph: () => new StyleParagraphProperties(
                new KeepNext(),
                new KeepLines(),
                new SpacingBetweenLines { Before = before, After = after, Line = Line12, LineRule = LineSpacingRuleValues.Auto },
                new OutlineLevel { Val = level - 1 }),
            Run: () => RunProperties(font, bold: true, color, size))
        {
            HeadingLevel = level,
        };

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
        string Id,
        StyleValues Type,
        bool Gallery,
        int? Priority,
        bool Custom,
        Func<StyleParagraphProperties>? Paragraph,
        Func<StyleRunProperties>? Run)
    {
        public int? HeadingLevel { get; init; }

        /// <summary>Nazwa stylu zestawu, na którym styl się opiera; <c>null</c> = tekst podstawowy.</summary>
        public string? BasedOn { get; init; }

        /// <summary>Po akapicie w tym stylu następny akapit wraca do tekstu podstawowego.</summary>
        public bool NextIsNormal { get; init; }

        public ListKind List { get; init; }
    }

    private enum ListKind
    {
        None,
        Bullet,
        Number,
    }
}
