using System.Globalization;
using D2.Wcag.Api.Rendering;
using D2.Wcag.Standards;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace D2.Wcag.Api.Reports;

/// <summary>Fragment akapitu: tekst zwykły albo wyróżniony stylem znakowym „Pogrubienie”.</summary>
internal readonly record struct Part(string Text, bool Strong = false);

// Wspólny układ raportów do pobrania (Word i Excel) – opis w docs/raport-uklad.md. Dokument ma wygląd standardu pism
// firmowych 2.0 (czcionki, marginesy 12,7 mm, interlinia 1,2, typografia nagłówków, tabele 1 pt, stopka „Strona: X z Y.
// Tytuł”) i jest zbudowany tak, żeby sam przechodził walidator biblioteki: nagłówki i wyróżnienia przez style,
// prawdziwe listy, tabele z wierszem nagłówka, podpisem i opisem, obrazy z tekstem alternatywnym, język pl-PL.
internal sealed class ReportLayout
{
    public const string TextFont = CorporateStandard20.TextFont;
    public const string DisplayFont = CorporateStandard20.DisplayFont;

    /// <summary>Czcionka podstawiana, gdy na komputerze nie ma czcionek standardu (w:altName w tabeli czcionek).</summary>
    public const string FallbackFont = "Arial";

    /// <summary>Szerokość obszaru tekstu: A4 minus marginesy 2 × 12,7 mm, w twipach.</summary>
    public const int TextWidth = PageWidth - 2 * Margin;

    public const string Dash = "–";

    private const int PageWidth = 11906;
    private const int PageHeight = 16838;
    private const int Margin = 720;
    private const string Line12 = "288";
    private const string Black = "000000";
    private const string Orange = "FF6200";
    private const string Gray = "696969";
    private const string HeaderFill = "F2F2F2";
    private const int BulletNumId = 1;
    private const long EmuPerPixel = 9525;
    private const long MaxImageWidthEmu = 3_960_000; // 11 cm
    private const long MaxImageHeightEmu = 1_440_000; // 4 cm

    private readonly MainDocumentPart _main;
    private readonly Numbering _numbering;
    private int _nextNumId = BulletNumId + 1;
    private int _tables;
    private int _figures;
    private uint _drawingId;

    public ReportLayout(WordprocessingDocument package)
    {
        _main = package.AddMainDocumentPart();
        Body = new Body();
        _main.Document = new Document(Body);
        AddStyles();
        AddFonts();
        AddSettings();
        _numbering = AddNumbering();
    }

    public Body Body { get; }

    // ---- akapity

    public void Heading(int level, string text) =>
        Body.Append(new Paragraph(new ParagraphProperties(new ParagraphStyleId { Val = $"Nagwek{level}" }), Run(text)));

    public void Text(string text) => Body.Append(new Paragraph(Run(text)));

    public void Text(params Part[] parts) => Body.Append(Paragraph(null, parts));

    /// <summary>Akapit w stylu „Wynik”: zdanie werdyktu, wartość wskaźnika, zastrzeżenie.</summary>
    public void Lead(string text) => Body.Append(Styled("Wynik", text));

    /// <summary>Wiersz cech karty zgłoszenia (styl „Cechy zgłoszenia” z lewą krawędzią).</summary>
    public void Attributes(params Part[] parts) => Body.Append(Paragraph("Cechyzgoszenia", parts));

    /// <summary>„Etykieta: tekst” – etykieta stylem znakowym, tekst zwykły.</summary>
    public void Labeled(string label, string text) => Text(new Part(label + ": ", true), new Part(text));

    public void Bullets(IEnumerable<Part[]> items)
    {
        foreach (var item in items)
        {
            Body.Append(ListItem(BulletNumId, item));
        }
    }

    public void Bullets(IEnumerable<string> items) => Bullets(items.Select(i => new[] { new Part(i) }));

    /// <summary>Lista numerowana od 1 (każda lista ma własną numerację).</summary>
    public void Steps(IEnumerable<string> steps)
    {
        var numId = _nextNumId++;
        _numbering.Append(new NumberingInstance(
            new AbstractNumId { Val = 1 },
            new LevelOverride(new StartOverrideNumberingValue { Val = 1 }) { LevelIndex = 0 })
        {
            NumberID = numId,
        });
        foreach (var step in steps)
        {
            Body.Append(ListItem(numId, [new Part(step)]));
        }
    }

    // ---- tabela

    /// <summary>
    /// Tabela z podpisem „Tabela N. …” (akapit nad tabelą i właściwość tabeli), opisem, powtarzanym wierszem nagłówka
    /// i wierszami niedzielonymi między strony. Szerokości kolumn są proporcjami – tabela zajmuje całą szerokość tekstu.
    /// Znak nowego wiersza w komórce rozdziela akapity.
    /// </summary>
    public void Table(string caption, string description, string[] headers, IReadOnlyList<string[]> rows, int[] proportions)
    {
        var title = $"Tabela {++_tables}. {caption}";
        Body.Append(Styled("Legenda", title));

        var total = proportions.Sum();
        var widths = proportions.Select(p => (int)Math.Round((double)TextWidth * p / total)).ToArray();
        var table = new Table(new TableProperties(
            new TableStyle { Val = "Tabelastandardowa" },
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new TableLayout { Type = TableLayoutValues.Fixed },
            new TableLook { Val = "04A0", FirstRow = true, LastRow = false, FirstColumn = false, LastColumn = false, NoHorizontalBand = true, NoVerticalBand = true },
            new TableCaption { Val = title },
            new TableDescription { Val = description }));
        table.Append(new TableGrid(widths.Select(w => new GridColumn { Width = Number(w) })));

        var header = new TableRow(new TableRowProperties(new CantSplit(), new TableHeader()));
        for (var i = 0; i < headers.Length; i++)
        {
            header.Append(Cell(headers[i], widths[i], header: true));
        }

        table.Append(header);
        foreach (var row in rows)
        {
            var tableRow = new TableRow(new TableRowProperties(new CantSplit()));
            for (var i = 0; i < row.Length; i++)
            {
                tableRow.Append(Cell(row[i], widths[i], header: false));
            }

            table.Append(tableRow);
        }

        Body.Append(table);
        // Odstęp po tabeli (Word wymaga też akapitu między dwiema tabelami).
        Body.Append(Styled("Odstp", ""));
    }

    // ---- rysunek

    /// <summary>Wycinek podglądu w jednym rozmiarze (do 11 × 4 cm) z tekstem alternatywnym i podpisem „Rysunek N. …”.</summary>
    public void Figure(PreviewImage image, string altText, string caption)
    {
        var part = _main.AddImagePart(ImagePartType.Jpeg);
        part.FeedData(new MemoryStream(image.Jpeg));
        var relationshipId = _main.GetIdOfPart(part);

        var widthEmu = image.Width * EmuPerPixel;
        var heightEmu = image.Height * EmuPerPixel;
        var scale = Math.Min(1d, Math.Min((double)MaxImageWidthEmu / widthEmu, (double)MaxImageHeightEmu / heightEmu));
        widthEmu = (long)(widthEmu * scale);
        heightEmu = (long)(heightEmu * scale);

        var id = ++_drawingId;
        var name = $"Wycinek {++_figures}";
        var inline = new DW.Inline(
            new DW.Extent { Cx = widthEmu, Cy = heightEmu },
            new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
            new DW.DocProperties { Id = id, Name = name, Description = altText },
            new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
            new A.Graphic(new A.GraphicData(new PIC.Picture(
                new PIC.NonVisualPictureProperties(new PIC.NonVisualDrawingProperties { Id = id, Name = name }, new PIC.NonVisualPictureDrawingProperties()),
                new PIC.BlipFill(new A.Blip { Embed = relationshipId }, new A.Stretch(new A.FillRectangle())),
                new PIC.ShapeProperties(
                    new A.Transform2D(new A.Offset { X = 0L, Y = 0L }, new A.Extents { Cx = widthEmu, Cy = heightEmu }),
                    new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
            {
                Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture",
            }))
        {
            DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U,
        };

        Body.Append(new Paragraph(new ParagraphProperties(new ParagraphStyleId { Val = "Rysunek" }), new Run(new Drawing(inline))));
        Body.Append(Styled("Legenda", $"Rysunek {_figures}. {caption}"));
    }

    // ---- zakończenie: stopka, sekcja, metadane

    /// <summary>
    /// Stopka „Strona: X z Y. {tytuł}” (pola PAGE i NUMPAGES), po niej opcjonalny dopisek (zastrzeżenie raportu Excel),
    /// sekcja A4 z marginesami 12,7 mm i właściwości pakietu.
    /// </summary>
    public void Finish(WordprocessingDocument package, string title, string author, DateTime createdUtc, string? footerNote = null)
    {
        var footer = _main.AddNewPart<FooterPart>();
        var paragraph = new Paragraph(
            new ParagraphProperties(new ParagraphStyleId { Val = "Stopka" }),
            Run("Strona: "),
            new SimpleField(Run("1")) { Instruction = " PAGE " },
            Run(" z "),
            new SimpleField(Run("1")) { Instruction = " NUMPAGES " },
            Run($". {title}"));
        if (footerNote is not null)
        {
            paragraph.Append(Run(" " + footerNote));
        }

        footer.Footer = new Footer(paragraph);

        Body.Append(new SectionProperties(
            new FooterReference { Type = HeaderFooterValues.Default, Id = _main.GetIdOfPart(footer) },
            new PageSize { Width = PageWidth, Height = PageHeight },
            new PageMargin { Top = Margin, Bottom = Margin, Left = Margin, Right = Margin, Header = 340U, Footer = 340U, Gutter = 0U }));

        package.PackageProperties.Title = title;
        package.PackageProperties.Creator = author;
        package.PackageProperties.Language = "pl-PL";
        package.PackageProperties.Created = createdUtc;
    }

    // ---- elementy

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static Run Run(string text) => new(new Text(text) { Space = SpaceProcessingModeValues.Preserve });

    private static Run Run(Part part)
    {
        var run = Run(part.Text);
        if (part.Strong)
        {
            run.PrependChild(new RunProperties(new RunStyle { Val = "Pogrubienie" }));
        }

        return run;
    }

    private static Paragraph Styled(string styleId, string text)
    {
        var paragraph = new Paragraph(new ParagraphProperties(new ParagraphStyleId { Val = styleId }));
        if (text.Length > 0)
        {
            paragraph.Append(Run(text));
        }

        return paragraph;
    }

    private static Paragraph Paragraph(string? styleId, IEnumerable<Part> parts)
    {
        var paragraph = new Paragraph();
        if (styleId is not null)
        {
            paragraph.Append(new ParagraphProperties(new ParagraphStyleId { Val = styleId }));
        }

        foreach (var part in parts.Where(p => p.Text.Length > 0))
        {
            paragraph.Append(Run(part));
        }

        return paragraph;
    }

    private static Paragraph ListItem(int numId, IEnumerable<Part> parts)
    {
        var paragraph = new Paragraph(new ParagraphProperties(
            new ParagraphStyleId { Val = "Akapitzlist" },
            new NumberingProperties(new NumberingLevelReference { Val = 0 }, new NumberingId { Val = numId })));
        foreach (var part in parts.Where(p => p.Text.Length > 0))
        {
            paragraph.Append(Run(part));
        }

        return paragraph;
    }

    private static TableCell Cell(string text, int width, bool header)
    {
        var properties = new TableCellProperties(new TableCellWidth { Width = Number(width), Type = TableWidthUnitValues.Dxa });
        if (header)
        {
            properties.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = HeaderFill, Color = "auto" });
        }

        properties.Append(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center });

        var cell = new TableCell(properties);
        foreach (var line in (text.Trim().Length == 0 ? Dash : text).Split('\n'))
        {
            cell.Append(new Paragraph(Run(new Part(line, header))));
        }

        return cell;
    }

    // ---- części pakietu

    private static RunFonts Fonts(string name) => new() { Ascii = name, HighAnsi = name, ComplexScript = name, EastAsia = name };

    private void AddStyles()
    {
        static Style Custom(string id, string name, StyleParagraphProperties? paragraph, StyleRunProperties? run)
        {
            var style = new Style(new StyleName { Val = name }, new BasedOn { Val = "Normalny" }, new PrimaryStyle()) { Type = StyleValues.Paragraph, StyleId = id, CustomStyle = true };
            if (paragraph is not null)
            {
                style.Append(paragraph);
            }

            if (run is not null)
            {
                style.Append(run);
            }

            return style;
        }

        var styles = new Styles(
            new DocDefaults(
                new RunPropertiesDefault(new RunPropertiesBaseStyle(
                    Fonts(TextFont),
                    new Color { Val = Black },
                    new FontSize { Val = "20" },
                    new FontSizeComplexScript { Val = "20" },
                    new Languages { Val = "pl-PL", EastAsia = "pl-PL", Bidi = "ar-SA" })),
                new ParagraphPropertiesDefault(new ParagraphPropertiesBaseStyle(
                    new SpacingBetweenLines { After = "120", Line = Line12, LineRule = LineSpacingRuleValues.Auto },
                    new Justification { Val = JustificationValues.Left }))),
            new Style(new StyleName { Val = "Normal" }, new PrimaryStyle()) { Type = StyleValues.Paragraph, StyleId = "Normalny", Default = true },
            HeadingStyle(1, DisplayFont, "48", "850", "680"),
            HeadingStyle(2, TextFont, "32", "360", "120"),
            HeadingStyle(3, TextFont, "28", "280", "100"),
            HeadingStyle(4, TextFont, "24", "240", "60"),
            new Style(
                new StyleName { Val = "footer" },
                new BasedOn { Val = "Normalny" },
                new StyleParagraphProperties(new SpacingBetweenLines { After = "0", Line = Line12, LineRule = LineSpacingRuleValues.Auto }),
                new StyleRunProperties(new Color { Val = Gray }, new FontSize { Val = "16" }, new FontSizeComplexScript { Val = "16" }))
            {
                Type = StyleValues.Paragraph,
                StyleId = "Stopka",
            },
            new Style(
                new StyleName { Val = "List Paragraph" },
                new BasedOn { Val = "Normalny" },
                new PrimaryStyle(),
                new StyleParagraphProperties(new SpacingBetweenLines { After = "60", Line = Line12, LineRule = LineSpacingRuleValues.Auto }))
            {
                Type = StyleValues.Paragraph,
                StyleId = "Akapitzlist",
            },
            new Style(
                new StyleName { Val = "caption" },
                new BasedOn { Val = "Normalny" },
                new PrimaryStyle(),
                new StyleParagraphProperties(new KeepNext(), new SpacingBetweenLines { Before = "120", After = "60", Line = Line12, LineRule = LineSpacingRuleValues.Auto }))
            {
                Type = StyleValues.Paragraph,
                StyleId = "Legenda",
            },
            Custom("Wynik", "Wynik", new StyleParagraphProperties(new KeepLines()), new StyleRunProperties(new Bold(), new BoldComplexScript())),
            Custom("Cechyzgoszenia", "Cechy zgłoszenia",
                new StyleParagraphProperties(
                    new KeepNext(),
                    new ParagraphBorders(new LeftBorder { Val = BorderValues.Single, Size = 24U, Space = 6U, Color = Black }),
                    new SpacingBetweenLines { After = "120", Line = Line12, LineRule = LineSpacingRuleValues.Auto },
                    new Indentation { Left = "170" }),
                null),
            Custom("Rysunek", "Rysunek", new StyleParagraphProperties(new KeepNext(), new SpacingBetweenLines { Before = "60", After = "0", Line = Line12, LineRule = LineSpacingRuleValues.Auto }), null),
            // Akapit rozdzielający po tabeli: bez tekstu, wysokość 4 pt.
            Custom("Odstp", "Odstęp", new StyleParagraphProperties(new SpacingBetweenLines { After = "0", Line = Line12, LineRule = LineSpacingRuleValues.Auto }),
                new StyleRunProperties(new FontSize { Val = "8" }, new FontSizeComplexScript { Val = "8" })),
            new Style(new StyleName { Val = "Strong" }, new PrimaryStyle(), new StyleRunProperties(new Bold(), new BoldComplexScript())) { Type = StyleValues.Character, StyleId = "Pogrubienie" },
            TableStyle());

        _main.AddNewPart<StyleDefinitionsPart>().Styles = styles;
    }

    private static Style HeadingStyle(int level, string font, string size, string before, string after) => new(
        new StyleName { Val = $"heading {level}" },
        new BasedOn { Val = "Normalny" },
        new NextParagraphStyle { Val = "Normalny" },
        new PrimaryStyle(),
        new StyleParagraphProperties(
            new KeepNext(),
            new KeepLines(),
            new SpacingBetweenLines { Before = before, After = after, Line = Line12, LineRule = LineSpacingRuleValues.Auto },
            new OutlineLevel { Val = level - 1 }),
        new StyleRunProperties(Fonts(font), new Bold(), new BoldComplexScript(), new Color { Val = Black }, new FontSize { Val = size }, new FontSizeComplexScript { Val = size }))
    {
        Type = StyleValues.Paragraph,
        StyleId = $"Nagwek{level}",
    };

    // Styl tabeli standardu 2.0: krawędzie pojedyncze 1 pt czarne, komórki wyśrodkowane w pionie, tekst do lewej.
    private static Style TableStyle()
    {
        static T Border<T>() where T : BorderType, new() => new() { Val = BorderValues.Single, Size = 8U, Space = 0U, Color = Black };

        return new Style(
            new StyleName { Val = "Tabela standardowa" },
            new PrimaryStyle(),
            new StyleParagraphProperties(new SpacingBetweenLines { After = "0", Line = Line12, LineRule = LineSpacingRuleValues.Auto }, new Justification { Val = JustificationValues.Left }),
            new StyleTableProperties(
                new TableBorders(
                    Border<TopBorder>(), Border<LeftBorder>(), Border<BottomBorder>(),
                    Border<RightBorder>(), Border<InsideHorizontalBorder>(), Border<InsideVerticalBorder>()),
                new TableCellMarginDefault(
                    new TopMargin { Width = "57", Type = TableWidthUnitValues.Dxa },
                    new TableCellLeftMargin { Width = 85, Type = TableWidthValues.Dxa },
                    new BottomMargin { Width = "57", Type = TableWidthUnitValues.Dxa },
                    new TableCellRightMargin { Width = 85, Type = TableWidthValues.Dxa })),
            new StyleTableCellProperties(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }))
        {
            Type = StyleValues.Table,
            StyleId = "Tabelastandardowa",
        };
    }

    // Czcionki standardu z zamiennikiem: bez nich Word i LibreOffice podstawiają Arial, a nie przypadkową czcionkę.
    private void AddFonts()
    {
        static Font Font(string name) => new(new AltName { Val = FallbackFont }, new FontFamily { Val = FontFamilyValues.Swiss }, new Pitch { Val = FontPitchValues.Variable }) { Name = name };

        _main.AddNewPart<FontTablePart>().Fonts = new Fonts(Font(TextFont), Font(DisplayFont));
    }

    private void AddSettings() =>
        _main.AddNewPart<DocumentSettingsPart>().Settings = new Settings(
            new DefaultTabStop { Val = 708 },
            new CharacterSpacingControl { Val = CharacterSpacingValues.DoNotCompress },
            new ThemeFontLanguages { Val = "pl-PL" });

    // Punktory #FF6200, numery kroków pogrubione (wymagania list standardu 2.0).
    private Numbering AddNumbering()
    {
        static Level Level(NumberFormatValues format, string text, NumberingSymbolRunProperties symbol) => new(
            new StartNumberingValue { Val = 1 },
            new NumberingFormat { Val = format },
            new LevelText { Val = text },
            new LevelJustification { Val = LevelJustificationValues.Left },
            new PreviousParagraphProperties(new Indentation { Left = "454", Hanging = "284" }),
            symbol)
        {
            LevelIndex = 0,
        };

        var numbering = new Numbering(
            new AbstractNum(
                new MultiLevelType { Val = MultiLevelValues.SingleLevel },
                Level(NumberFormatValues.Bullet, "•", new NumberingSymbolRunProperties(Fonts(TextFont), new Color { Val = Orange })))
            { AbstractNumberId = 0 },
            new AbstractNum(
                new MultiLevelType { Val = MultiLevelValues.SingleLevel },
                Level(NumberFormatValues.Decimal, "%1.", new NumberingSymbolRunProperties(new Bold(), new Color { Val = Black })))
            { AbstractNumberId = 1 },
            new NumberingInstance(new AbstractNumId { Val = 0 }) { NumberID = BulletNumId });
        _main.AddNewPart<NumberingDefinitionsPart>().Numbering = numbering;
        return numbering;
    }
}
