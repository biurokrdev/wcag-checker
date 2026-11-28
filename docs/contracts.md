# Kontrakty wspólnego modułu (core) – rozbudowa audytora szablonów DOCX

Dokument wiążący dla wszystkich agentów. Po zakończeniu kroku core (tag `core-done`) kontraktu nie zmienia się samodzielnie – potrzebę zmiany zgłasza się orkiestratorowi.

Zasady nadrzędne: zero regresji (istniejące wyniki, raporty i eksporty identyczne poza celowymi zmianami A2), plik użytkownika nietykalny (eksport = nowa kopia), determinizm, polski interfejs i komunikaty, brak pushy i PR.

## 0. Stan wyjściowy (rozpoznanie)

- Biblioteka `src/D2.Wcag` (.NET 8, DocumentFormat.OpenXml 3.3.0, `TreatWarningsAsErrors`). Kontekst analizy: `DocxDocument` (partial: `Docx/DocxDocument.cs`, `Docx/DocxLocator.cs`). Reguła: `IDocumentRule.Check(DocxDocument) → IEnumerable<WcagIssue>`; standard to lista reguł w konstruktorze.
- Zgłoszenie: `WcagIssue(Code, Severity, Category, Message)` + `Standard`, `Locations`. Lokalizacja: `IssueLocation(Kind, Story, Index, SubIndex, Snippet)`, klucz np. `body:Run:12:3`; historie `body`, `header/{i}`, `footer/{i}`, `footnotes`, `endnotes`. API spłaszcza zgłoszenia do `FindingDto` (jedno wystąpienie = jedna pozycja).
- „Audyt 2.0” = standard `firmowy/2.0` (`Standards/CorporateStandard20.cs`, reguły w `Rules/Corporate20Rules.cs`). Profil domyślny: `wcag/2.1` + `firmowy/1.9`.
- `ResolveRun`/`ResolveParagraph` zwracają tylko wartości efektywne; nie znają kolorów motywu, stylów tabel, `lvlOverride`, poziomu listy ze stylu, semantyki toggle.
- API (`examples/api/D2.Wcag.Api`): `ReportStore` trzyma oryginalne bajty DOCX i odpowiedź przez 30 min pod `reportId`. Serializacja: tylko `JsonStringEnumConverter` (null jest dziś zapisywany jako `null`).
- UI (`examples/ui`, Angular 22, signals, Vitest): jeden komponent `features/document-check`. Panel „Struktura nagłówków” jest błędnie zagnieżdżony w `@if (r.wcag)` – znika, gdy nie wybrano `wcag/2.1`.
- Testy przed zmianami: 121 (biblioteka) + 29 (API) + 16 (UI), wszystkie zielone. Snapshotów brak.

## 1. Decyzje użytkownika (zaakceptowane)

### Case 1 – eksport z komentarzami
- Komentarz kotwiczony na granicach runów lub akapitu; runów nie dzielimy.
- Reguła `COMMENTS_PRESENT` zostaje bez zmian (kopia z komentarzami, sprawdzona ponownie, dostanie to zgłoszenie – opisać w raporcie końcowym).
- Autor `Audytor szablonów`, inicjały `AS`, data = data analizy (`StoredReport.CreatedAt`), nazwa pliku `<oryginalna_nazwa>_z_komentarzami.docx`.

### Case 2 – luki `firmowy/2.0` (wartości ze specyfikacji guidebooka 1.0)
1. **Dane rejestrowe**: czcionka SUN Me, Regular, 8 pt, kolor #696969, interlinia 1,5 – WYMAGANE. Blok rozpoznawany po dedykowanym stylu akapitu (lista nazw/identyfikatorów konfigurowalna), a gdy go brak – po treści: KRS / NIP / REGON / „kapitał zakładowy”. Blok może być poza stopką Worda („pseudostopka”). Poprawny blok nie może dostawać `BODY_TEXT_SIZE_MISMATCH` ani `LINE_SPACING_MISMATCH` (dziś dostaje – to błąd do naprawy).
2. **Mapowanie statusów**: WYMAGANE → błąd, REKOMENDOWANE → ostrzeżenie, WARUNKOWE → informacja, DO WERYFIKACJI → informacja. Jedna tabela (`SpecStatuses.Severity`) + test na całą tabelę. „ZALECANE” = REKOMENDOWANE.
3. **Warianty**: oba znaczenia. (a) Znaczniki w treści (rozdz. 14, G-14) – już są. (b) Układ dokumentu (rozdz. 4, G-05) wybierany parametrem standardu/profilu, bez automatycznego wykrywania; wartości: bez danych rejestrowych / z danymi rejestrowymi / strona tytułowa / pole adresowe. Brak wyboru = dzisiejsze heurystyki bez zmian. Wartości: odstęp nad H1 42,5 pt i pod 34 pt; pole adresowe: ok. 210 pt nad, 34 pt pod, H1 24 lub 32 pt, zwrot grzecznościowy 14 lub 16 pt; strona tytułowa: H1 32 pt, „Obowiązuje od” 12 pt, bez stopki z tytułem i numerem.
4. **Listy i tabele „z nadpisaniami”**: wymagania rozdz. 7 i 9 sprawdzane na wartościach efektywnych – także gdy zmienia je `lvlOverride`, poziom listy ze stylu, `tcBorders`, `tcPr`, styl tabeli (`tblStylePr`, wyrównanie pionowe, pogrubienie nagłówka). Listy: punktory tylko #FF6200 lub #000000, numery pogrubione. Tabele: krawędzie 1 pt #000000, nagłówki pogrubione, tekst do lewej, w pionie wyśrodkowany, wiersz nagłówka powtarzany, wiersze niedzielone, brak pustych komórek. Wcięcia list i odstępy H2–H5: „nie określono” – bez reguł.
5. **Tytuł i numer strony w 2.0**: brak tytułu/autora w metadanych, brak stopki, brak pola numeru strony (`PAGE`) i brak tytułu w stopce → błąd. Odstępstwo od dosłownego formatu `Strona: X z Y. Tytuł` → ostrzeżenie. Stopka: SUN Me Regular 8 pt, interlinia 1,2, #696969. Tytuł w metadanych: „[Tytuł]. Example Company S. A.”.
6. **Podniesienie wag tylko w `firmowy/2.0`**: marginesy i A4 (G-01), przeskok poziomu nagłówków (G-07), ukośnik zamiast `[lub]` (rozdz. 14) → błąd. Wyniki `firmowy/1.9` i `wcag/2.1` bez zmian (mechanizm: `LegacyStatuses`, pkt 5).
7. **Deduplikacja między standardami**: błąd z 2.0 nie może zostać połknięty przez ostrzeżenie z WCAG. Realizacja: waga wchodzi do klucza deduplikacji, więc przy różnych wagach zostają oba wpisy (ostrzeżenie WCAG i błąd 2.0). Wariant „wygrywa wyższa waga” odrzucony technicznie, bo zmieniłby raport kryteriów WCAG.
8. **Bez zmian wagi**: paleta kolorów (G-02), „WZÓR nie na każdej stronie” (G-16), tytuł tabeli – zostają ostrzeżeniami.

### Decyzja orkiestratora
Reguły A3 i A4 żyją w dwóch nowych standardach katalogu, poza profilem domyślnym: `style/1.0` („Formatowanie z Galerii stylów”) i `hierarchia/1.0` („Hierarchia treści”). Dzięki temu wyniki `firmowy/2.0` zmienia wyłącznie A2. Panel hierarchii w UI jest widoczny zawsze, niezależnie od wybranych standardów.

## 2. Kontrakt zgłoszenia (Finding)

### Biblioteka – `src/D2.Wcag/Results/`

```csharp
// SpecStatus.cs
public enum SpecStatus { Required, Recommended, Conditional, ToVerify }
public enum IssueScope { Range, Paragraph, Document, Styles, HeaderFooter, Section }

public static class SpecStatuses
{
    // JEDYNA tabela status → waga: Required→Error, Recommended→Warning, Conditional→Info, ToVerify→Info
    public static IssueSeverity Severity(SpecStatus status);
    public static string Label(SpecStatus status);   // „WYMAGANE”, „REKOMENDOWANE”, „WARUNKOWE”, „DO WERYFIKACJI”
}

/// Zakres znaków w tekście akapitu wg ParagraphTextMap (pkt 4), nie InnerText.
public readonly record struct TextRange(int Start, int Length);
public sealed record IssueDetail(string Property, string? Actual, string? Expected = null, string? Source = null);

// WcagIssue.cs – konstruktor pozycyjny bez zmian, dochodzą właściwości init
public sealed record WcagIssue(string Code, IssueSeverity Severity, IssueCategory Category, string Message)
{
    public string? Standard { get; init; }
    public IReadOnlyList<IssueLocation> Locations { get; init; } = [];
    public SpecStatus? Status { get; init; }      // null = reguła sprzed kontraktu
    public string? Title { get; init; }           // null → IssueLabels.Of(Code)
    public string? Fix { get; init; }             // instrukcja naprawy; null = jest w Message
    public IssueScope? Scope { get; init; }       // null → wyliczany (IssueScopes.Effective)
    public IReadOnlyList<IssueDetail> Details { get; init; } = [];
    public string? DedupGroup { get; init; }
}

public static class IssueScopes
{
    // jawny albo wyliczony: brak lokalizacji / Kind=Document → Document; historia header/footer → HeaderFooter;
    // Run albo Range != null → Range; reszta → Paragraph
    public static IssueScope Effective(WcagIssue issue, IssueLocation? location);
}

// IssueLocation.cs – sygnatura pozycyjna i Key bez zmian
public sealed record IssueLocation(LocationKind Kind, string Story, int Index, int? SubIndex, string Snippet)
{
    public TextRange? Range { get; init; }   // tylko Kind=Paragraph; Key go NIE zawiera
    public static bool TryParseKey(string key, out string story, out LocationKind kind, out int index, out int? subIndex);
}
```

- Zakres obejmujący kilka runów = `Kind=Paragraph` + `Range`.
- Zgłoszenia sekcyjne: lokalizacja pierwszego akapitu sekcji (`DocxDocument.LocateSection(n)`) + `Scope=Section`. Nie ma `LocationKind.Section`.

### API – `Contracts/ReportContracts.cs`
Parametry pozycyjne rekordów bez zmian; nowe pola to właściwości `init` z `[JsonIgnore(Condition = WhenWritingNull)]`:

- `LocationDto`: `TextRangeDto? Range`.
- `FindingDto`: `SpecStatus? Status`, `string? StatusLabel`, `string? Fix`, `IssueScope? Scope` (tylko jawny), `IReadOnlyList<FindingDetailDto>? Details` (null, gdy pusto).
- `FindingDetailDto(string Property, string Label, string? Actual, string? Expected, string? Source)`.
- `IssueDto`: opcjonalne `Status`, `Fix`.
- Tytuł: istniejące `Label` = `issue.Title ?? IssueLabels.Of(issue.Code)`.

**Nowe pola są pomijane, gdy null / puste** – dotychczasowe zgłoszenia dają identyczny JSON, więc snapshoty po kroku core mają pusty diff.

### UI – `core/models.ts` (całość dodaje core)

```ts
export type SpecStatus = 'Required' | 'Recommended' | 'Conditional' | 'ToVerify';
export const SPEC_STATUS_LABEL: Record<SpecStatus, string>;   // WYMAGANE / REKOMENDOWANE / WARUNKOWE / DO WERYFIKACJI
export type IssueScope = 'Range' | 'Paragraph' | 'Document' | 'Styles' | 'HeaderFooter' | 'Section';
export interface TextRange { start: number; length: number; }
export interface FindingDetail { property: string; label: string; actual: string | null; expected: string | null; source: string | null; }
// FindingLocation: + range?; Finding: + status?, statusLabel?, fix?, scope?, details?; Issue: + status?, fix?
// ValidationResult: + structure?: StructureNode[] | null
```

Enumy w PascalCase, jak wszystkie istniejące.

## 3. ResolvedParagraph – rozwiązany model akapitu

Osobna ścieżka; **`ResolveRun`/`ResolveParagraph` zostają nietknięte** (nowa ścieżka celowo różni się semantyką). Zabezpieczenie: test parytetu (`tests/D2.Wcag.Tests/Core/ResolverParityTests.cs`) – wartości o źródle innym niż styl tabeli, motyw i toggle muszą być równe starym `RunFormat`/`ParagraphFormat`.

Nowe pliki w `src/D2.Wcag/Docx/`: `DocxDocument.Resolved.cs`, `ResolvedFormat.cs`, `FormatProps.cs`, `ThemeColors.cs`, `NumberingResolver.cs`, `StyleInfo.cs`, `StyleDisplayNames.cs`.

```csharp
public enum ValueSource { BuiltIn, DocDefaults, TableStyle, ParagraphStyle, Numbering, CharacterStyle, Direct }

/// Value znormalizowane: kolor „RRGGBB” (motyw rozwiązany), rozmiary w pt (invariant), bool „1”/„0”.
/// Inherited = wartość bez warstwy bezpośredniej.
public sealed record ResolvedValue(string Property, string Value, ValueSource Source, string? SourceStyleId,
                                   string? Inherited, ValueSource? InheritedSource)
{
    public bool IsDirect => Source == ValueSource.Direct;
    public bool IsRedundant => IsDirect && string.Equals(Value, Inherited, StringComparison.OrdinalIgnoreCase);
}

public sealed class ResolvedFormat
{
    public IReadOnlyDictionary<string, ResolvedValue> Values { get; }
    public ResolvedValue? Get(string property);
    public string? Text(string property);
    public bool Flag(string property);
    public double? Number(string property);
}

/// Stabilne nazwy właściwości (używane w konfiguracji listy ignorowanych) i polskie etykiety.
public static class FormatProps
{
    public const string Bold = "b", Italic = "i", Caps = "caps", SmallCaps = "smallCaps", Strike = "strike",
        Underline = "u", Size = "sz", Color = "color", Highlight = "highlight", Shading = "shd", Font = "rFonts",
        Language = "lang", NoProof = "noProof", Spacing = "spacing", VertAlign = "vertAlign", RunStyle = "rStyle";
    public const string Alignment = "p.jc", LineSpacing = "p.spacing.line", LineRule = "p.spacing.lineRule",
        SpaceBefore = "p.spacing.before", SpaceAfter = "p.spacing.after", IndentLeft = "p.ind.left",
        IndentRight = "p.ind.right", FirstLine = "p.ind.firstLine", Hanging = "p.ind.hanging",
        KeepNext = "p.keepNext", KeepLines = "p.keepLines", PageBreakBefore = "p.pageBreakBefore",
        OutlineLevel = "p.outlineLvl", NumId = "p.numPr.numId", Ilvl = "p.numPr.ilvl",
        ParagraphShading = "p.shd", Style = "p.pStyle";
    public static string Label(string property);                 // „pogrubienie”, „rozmiar czcionki”
    public static string Display(string property, string value); // „12 pt”, „#FF6200”, „tak”
    // Dziecko rPr spoza słownika → klucz = nazwa lokalna elementu (np. „kern”); dziecko pPr spoza słownika →
    // „p.” + nazwa lokalna (np. „p.tabs”) – patrz pkt 11; żadna właściwość bezpośrednia nie ginie.
    public static bool IsToggle(string property);
    public static bool IsParagraphProperty(string property);   // klucz z prefiksem „p.”
}

public sealed class ResolvedRun
{
    public Run Element { get; }
    public int Index { get; }                 // = SubIndex z IssueLocation
    public IssueLocation Location { get; }
    public string Text { get; }
    public TextRange? Range { get; }          // pozycja w ParagraphTextMap; null dla runu bez tekstu
    public string? CharacterStyleId { get; }
    public ResolvedFormat Format { get; }
    public IReadOnlyList<ResolvedValue> Direct { get; }   // surowe, NIEfiltrowane
}

public sealed record ResolvedNumbering(int NumId, int Level, int? AbstractNumId, string? Format, string? LevelText,
    int? Start, bool FromStyle, bool HasLevelOverride, Level? LevelElement);

public sealed record TableContext(Table Table, int TableIndex, int Row, int Column, int CellIndex, bool HeaderRow,
    string? TableStyleId, int Depth);

public sealed class ResolvedParagraph
{
    public Paragraph Element { get; }
    public string Story { get; }
    public int Index { get; }                 // = IssueLocation.Index
    public IssueLocation Location { get; }
    public string? StyleId { get; }           // efektywny (z domyślnym akapitowym)
    public bool StyleIsExplicit { get; }
    public string? StyleName { get; }         // surowe w:name
    public string StyleDisplayName { get; }   // po polsku: „Nagłówek 1”, „Normalny”, „Akapit z listą”
    public ResolvedFormat Format { get; }     // właściwości akapitu (p.*)
    public ResolvedFormat MarkFormat { get; } // właściwości znakowe na poziomie akapitu
    public IReadOnlyList<ResolvedRun> Runs { get; }   // tylko runy WŁASNE akapitu
    public int? OutlineLevel { get; }         // 0–8; null = tekst podstawowy (także outlineLvl=9)
    public int? HeadingLevel { get; }         // = DocxDocument.HeadingLevel (zgodne z dzisiejszym Outline)
    public ResolvedNumbering? Numbering { get; }
    public TableContext? Table { get; }
    public bool InTextBox { get; }
    public bool InFallback { get; }           // przodek mc:Fallback → duplikat; nowe reguły pomijają
    public string Text { get; }
    public string Snippet { get; }
    public IReadOnlyList<ResolvedValue> Direct { get; }   // bezpośrednie akapitu, niefiltrowane
}

public sealed record StyleInfo(string Id, string? Name, string DisplayName, StyleValues Type, string? BasedOn,
    string? LinkedStyleId, bool IsDefault, bool IsCustom, bool InGallery /* w:qFormat */, bool SemiHidden,
    bool UnhideWhenUsed, int? UiPriority);

public sealed partial class DocxDocument
{
    public ResolvedParagraph Resolved(Paragraph paragraph);
    public ResolvedRun? Resolved(Run run);
    public IReadOnlyList<ResolvedParagraph> ResolvedParagraphs(string story = IssueLocation.BodyStory); // kolejność StoryIndex, cache
    public IReadOnlyList<StyleInfo> StyleInfos { get; }
    public StyleInfo? FindStyle(string styleId);
    public (ResolvedFormat Paragraph, ResolvedFormat Run) ResolveStyle(string styleId);
    public string? ResolveThemeColor(string themeColor, string? tint, string? shade);
    public ResolvedNumbering? ResolveNumbering(int numId, int level, bool fromStyle = false);
    public IReadOnlyList<ResolvedParagraph> FakeHeadingCandidates();   // wspólny detektor A3 + A4, cache
}
```

Reguły składania (tylko nowa ścieżka):
- Kolejność warstw: BuiltIn → docDefaults → styl tabeli (pPr/rPr, potem `tblStylePr` wg `tblLook`/`cnfStyle`) → łańcuch stylu akapitu → rPr poziomu numeracji (tylko znak numeru) → łańcuch stylu znakowego → bezpośrednie.
- Toggle (`b, i, caps, smallCaps, strike, dstrike, vanish, emboss, imprint, outline, shadow`): XOR między poziomami stylów; formatowanie bezpośrednie bezwzględne.
- Kolor: `themeColor` wygrywa nad `val`; mapowanie przez `w:clrSchemeMapping` (settings) do `a:clrScheme`; `themeTint`/`themeShade` przez luminancję HSL (założenie do potwierdzenia fixturą).
- Numeracja: `numPr` bezpośrednie, potem z łańcucha stylu; `ilvl` ze stylu = `numPr/ilvl` stylu albo poziom `abstractNum` z `w:pStyle` równym stylowi; `numId=0` wyłącza; `numStyleLink`/`styleLink`; `lvlOverride` ma pierwszeństwo.
- Lista ignorowanych właściwości NIE jest w core – `Direct` zwraca wszystko, filtruje A3 (`StyleGalleryOptions.IgnoredProperties`, nazwy z `FormatProps`; `null` = wartości domyślne, bo bindowanie list z konfiguracji dokleja).
- `FakeHeadingCandidates()` powtarza kryteria `HeadingRules.LooksLikeFakeHeading` na nowej ścieżce; `HeadingRules` zostaje nietknięte.

## 4. Odwrotne wiązanie lokalizacji i mapa sekcji

Nowy plik `src/D2.Wcag/Docx/DocxDocument.Resolve.cs` + minimalna zmiana w `DocxLocator.cs`.

```csharp
public sealed partial class DocxDocument
{
    public OpenXmlElement? Resolve(IssueLocation location);   // Document → null
    public OpenXmlElement? Resolve(string key);
    public ParagraphTextMap TextMap(Paragraph paragraph);
    public IReadOnlyList<SectionInfo> Sections();
    public IReadOnlyList<StoryUsage> StoryUsages(string storyKey);   // puste = część osierocona albo body/przypisy
    public string DescribeStory(string storyKey);                    // „stopki (sekcja 1, strona: pierwsza)”
    public IssueLocation? LocateSection(int sectionIndex);
    public Paragraph? NoteReferenceParagraph(IssueLocation noteLocation);
}

public enum PageKind { Default, First, Even }
public sealed record SectionInfo(int Index, SectionProperties Properties, int FirstParagraphIndex, int LastParagraphIndex, bool TitlePage);
public sealed record StoryUsage(string Story, int Section, PageKind Page, bool Inherited, bool Active);

public sealed class ParagraphTextMap
{
    public string Text { get; }   // w:t runów własnych; w:tab → '\t', w:br/w:cr → '\n'
    public IReadOnlyList<(int RunIndex, Run Run, int Start, int Length)> Segments { get; }
    public (int FirstRun, int LastRun)? RunsCovering(TextRange range);
}
```

Mapa odwrotna powstaje przez **odwrócenie gotowych słowników `StoryIndex`** po `Build` – bez drugiej pętli numerującej, więc indeksy są zgodne z konstrukcji (także dla runów zagnieżdżonych i `mc:AlternateContent`). Pętli `Build` nie wolno zmieniać.

Testy `tests/D2.Wcag.Tests/Core/LocationRoundTripTests.cs`: `ReferenceEquals(Resolve(Locate(e).Key), e)` dla każdego elementu każdej historii; oraz dla każdej lokalizacji z wyniku walidacji `Resolve` na świeżo otwartej kopii tych samych bajtów daje element tego samego typu i tekstu.

### Reguły dla A1
1. Kopia powstaje z bajtów `StoredReport.Document` – tych samych, które walidowano.
2. **Wszystkie klucze rozwiązać do elementów przed pierwszą mutacją.** Po dodaniu `comments.xml` nie wołać `Locate`, `Resolve` ani `StoryKey`.
3. `Range` obejmuje dokładnie wskazane znaki: skrajne runy są dzielone na granicach zakresu (kawałki z tymi samymi atrybutami i `w:rPr`, tekst akapitu bez zmian). Cięcia zbiera się po rozwiązaniu wszystkich kluczy, a wykonuje przed ustaleniem kolejności i wstawieniem znaczników. Nie dzieli się runów w kontenerach, do których Word nie przyjmuje znaczników (zamknięta kontrolka treści, pole proste, usunięcie śledzone) – tam zakres obejmuje cały kontener. Tabela: zakres od pierwszego akapitu pierwszej komórki do ostatniego akapitu ostatniej.
4. Nagłówek/stopka: `StoryUsages(story)` → pierwszy `Active` → `Sections()[n].FirstParagraphIndex` → prefiks z `DescribeStory`. Część osierocona → komentarz bez miejsca (`CommentKind.Unplaced`) na pierwszym akapicie. Przypis → `NoteReferenceParagraph`.
5. Istniejące komentarze zachować; nowe identyfikatory od `max(id)+1`.
6. Kolejność komentarzy w jednym miejscu: wg wagi (malejąco), potem kodu; osobny komentarz na każde wystąpienie zgłoszenia – **także bez miejsca w treści** (komentarza zbiorczego nie ma; liczba komentarzy = liczba wystąpień, a przy braku zgłoszeń jeden komentarz „Brak uwag”).

## 5. Rejestr reguł i deduplikacja

Nowe pliki `src/D2.Wcag/Rules/RuleDescriptor.cs`, `Rules/Rule.cs`. Istniejących reguł nie przepisujemy.

```csharp
public sealed record RuleDescriptor(string Code, SpecStatus Status, IssueCategory Category, string Title, string Fix,
                                    IssueScope Scope = IssueScope.Paragraph)
{
    public string? SpecRef { get; init; }      // „G-11”, „rozdz. 7”
    public string? DedupGroup { get; init; }
    public IssueSeverity Severity => SpecStatuses.Severity(Status);
    public WcagIssue Issue(string message, params (string Name, string Value)[] fixArgs);   // Fix = szablon z {nazwa}
}

public interface IDescribedRule { IReadOnlyList<RuleDescriptor> Descriptors { get; } }

public sealed record RuleHit(string Message, IReadOnlyList<IssueLocation?> Locations)
{
    public IReadOnlyList<IssueDetail> Details { get; init; } = [];
    public IReadOnlyList<(string Name, string Value)> FixArgs { get; init; } = [];
}

/// Jedyny sposób dodania NOWEJ reguły: deskryptor + funkcja wykrywająca.
public sealed class Rule(RuleDescriptor descriptor, Func<DocxDocument, IEnumerable<RuleHit>> detect) : IDocumentRule, IDescribedRule;

public interface IDocumentStandard
{
    IReadOnlyList<RuleDescriptor> Descriptors => [];                 // DocumentStandard: zbiera z Rules.OfType<IDescribedRule>()
    IReadOnlyDictionary<string, SpecStatus> LegacyStatuses => ...;   // status dla ISTNIEJĄCYCH kodów bez przepisywania reguł
}
```

Stemplowanie w `WcagDocxValidator.Validate`, przed deduplikacją: `Standard = key`; gdy `Status is null` i `LegacyStatuses` zawiera kod → ustaw `Status` i `Severity = SpecStatuses.Severity(status)`; `Title`/`Fix`/`Scope`/`DedupGroup` uzupełniane z deskryptora, jeśli null. Pusta tabela nic nie zmienia.

Nowych kodów nie dopisuje się do `IssueCodes`/`IssueLabels`: tytuł niesie zgłoszenie, kody są stałymi w plikach agentów (`STY-DIRECT-REDUNDANT`, `HIER-SKIP` – z myślnikami).

**Deduplikacja**: klucz `(Code, Message, Severity, klucze lokalizacji + „@start+len” dla Range)`. Dla zgłoszeń z `DedupGroup` klucz to `(DedupGroup, lokalizacje)` i wygrywa pierwszy standard w profilu – tak `STY-FAKE-HEADING` i `HIER-FAKE` (grupa `"fake-heading"`, ten sam `FakeHeadingCandidates()`) się nie dublują. Istniejący `FAKE_HEADING` z WCAG nie ma grupy i zostaje bez zmian.

Test `tests/D2.Wcag.Tests/Core/RuleDescriptorTests.cs`: kody deskryptorów unikalne, bez kolizji z `IssueCodes`, `Title` i `Fix` niepuste.

## 6. Zaczepy i własność plików (merge: core → A2 → A3 → A4 → A1)

### Kontrakt drzewa treści – `src/D2.Wcag/Results/StructureNode.cs` (zamrożony)

```csharp
public enum StructureNodeKind { Heading, Paragraphs, List, ListItem, Table }
public sealed record StructureNode(StructureNodeKind Kind, string Text)
{
    public string? Key { get; init; }       // IssueLocation.Key pierwszego elementu węzła
    public int? Level { get; init; }        // nagłówek 1–9, lista ilvl 0–8
    public int Count { get; init; } = 1;    // Paragraphs: liczba akapitów; Table: wiersze
    public string? Label { get; init; }     // numer/punktor, „3 × 4”
    public string? StyleName { get; init; }
    public IReadOnlyList<StructureNode> Children { get; init; } = [];
}
```

`WcagValidationResult.Structure` i `ValidationResponse.Structure` (pomijane w JSON, gdy puste). Istniejącego `Outline`/`OutlineEntryDto` nie wolno rozszerzać (test porównuje je równością rekordu).

### Zaczepy przygotowane przez core

| Zaczep | Plik (właściciel po core) | Zaślepka core |
|---|---|---|
| Standard A3 | `src/D2.Wcag/Standards/StyleGalleryStandard.cs`, `StyleGalleryOptions.cs` (A3) | puste `Rules`, `Checks` |
| Standard A4 | `src/D2.Wcag/Standards/HierarchyStandard.cs` (A4) | puste |
| Drzewo treści | `src/D2.Wcag/Structure/ContentStructure.cs` (A4): `internal static IReadOnlyList<StructureNode> Build(DocxDocument)` | zwraca `[]` |
| Podgląd po kluczu | `GET reports/{id}/locations/preview?key=` (core) | pełny |
| Eksport z komentarzami – API | `examples/api/D2.Wcag.Api/Comments/CommentExportFeature.cs` (A1): `AddCommentExport(this IServiceCollection)` wołane z `Program.cs` | puste |
| Konfiguracja A3 | `Program.cs` + `appsettings.json` (`Wcag:StyleGallery`) | core |
| UI: panel hierarchii | `examples/ui/src/app/features/content-tree/content-tree.{ts,html,scss,spec.ts}` (A4) | dzisiejsza lista outline (`data-testid="outline"`), wyjęta z `@if (r.wcag)` |
| UI: przycisk | `features/comment-export/comment-export-button.{ts,html,scss,spec.ts}` + `core/comment-export.service.ts` (A1) | nic nie renderuje |
| UI: wspólne | `core/download.ts` (`saveBlob`), `core/models.ts` | core |
| UI: szczegóły zgłoszenia | `document-check.html` – warunkowe bloki status / „Jak naprawić” / tabela właściwości | core |
| Testy: builder | `DocxBuilder` → `partial`; csproj testów API include `DocxBuilder*.cs` | core |

Core osadza w `document-check.html`:
- `<app-content-tree [nodes]="r.structure ?? []" [outline]="r.outline" [findings]="findings()" (locate)="locate($event)" />` między `.report-head` a `.tabs`,
- `<app-comment-export-button [reportId]="r.reportId" [fileName]="r.document.fileName" />` w `.title-actions`.

`locate(key)` w `document-check.ts` (core): jeśli jest zgłoszenie z tym kluczem – przełącza zakładkę i wybiera je; inaczej pobiera podgląd po kluczu.

### Kto czego dotyka

**Zamrożone po core dla wszystkich**
- biblioteka: `WcagIssue.cs`, `IssueLocation.cs`, `IssueLabels.cs`, `WcagValidationResult.cs`, `WcagDocxValidator.cs`, `DocxDocument*.cs`, `DocxLocator.cs`, `IDocumentStandard.cs`, `StandardCatalog.cs`, `WcagStandard.cs`, wszystkie `Rules/*.cs` WCAG i `CorporateRules.cs`;
- API: `ReportContracts.cs`, `Responses.cs`, `Requests.cs`, `WcagDocumentsController.cs`, `DocumentCheckService.cs`, `IDocumentCheckService.cs`, `Program.cs`, `ReportStore.cs`;
- UI: `models.ts`, `wcag-documents.service.ts`, `document-check.*`;
- testy: `DocxBuilder.cs`, `tests/Shared/*`, `tests/D2.Wcag.Fixtures/*` (poza własną fixturą agenta, patrz niżej).

**A2**: `Rules/Corporate20Rules.cs`, `Standards/CorporateStandard20.cs`, `Fixes/Corporate20Fixes.cs`, `tests/D2.Wcag.Tests/CorporateStandard20Tests.cs`; nowe `Rules/Corporate20/*.cs`, `tests/D2.Wcag.Tests/Corporate20/*.cs`, `DocxBuilder.Corporate20.cs`; fixtura `audit20-gaps`; snapshoty `*__firmowy20*`, `*__wcag+firmowy20*`; `samples/TemplateGenerator/*` i `samples/szablon_pisma_2.0.docx`, jeśli wzorzec ma dalej przechodzić; README (tabela 2.0). „Brak tytułu” i „brak numeru strony”: dołożyć istniejące klasy `MetadataRules`/`PageNumberRules` do listy reguł 2.0 bez ich edycji (wagi przez `LegacyStatuses`).

**A3**: `StyleGalleryStandard.cs`, `StyleGalleryOptions.cs`, `Rules/Style/*.cs`, `tests/D2.Wcag.Tests/Style/*.cs`, `DocxBuilder.Style.cs`, fixtura `direct-formatting`, snapshoty `*__style*`.

**A4**: `HierarchyStandard.cs`, `Structure/ContentStructure.cs`, `Rules/Hierarchy/*.cs`, `features/content-tree/*`, `tests/D2.Wcag.Tests/Hierarchy/*.cs`, `DocxBuilder.Hierarchy.cs`, fixtura `hierarchy-broken`, snapshoty `*__hierarchia*`, `*.structure.json`. Poziom nagłówka w drzewie i `HIER-*`: `HeadingLevel` (zgodny z licznikiem nagłówków i istniejącymi zgłoszeniami).

**A1**: `src/D2.Wcag/Comments/*.cs`, `examples/api/D2.Wcag.Api/Comments/*` (własny `CommentedDocumentController.cs`, `[HttpPost("reports/{reportId}/commented-document")]` pod tym samym prefiksem trasy), `examples/api/D2.Wcag.Api.Tests/CommentExportApiTests.cs`, `tests/D2.Wcag.Tests/Comments/*.cs`, `features/comment-export/*`, `core/comment-export.service.ts`, fixtura `edge`, snapshoty `*.comments.txt`.

Snapshotów nie scala się ręcznie: przy konflikcie `UPDATE_SNAPSHOTS=1 dotnet test`, potem przegląd `git diff tests/snapshots`.

## 7. Fixtury

Projekt `tests/D2.Wcag.Fixtures/D2.Wcag.Fixtures.csproj` (net8.0, referencja do `src/D2.Wcag`), w obu solucjach, referowany przez oba projekty testowe.

- `FixtureCatalog.cs`: `public static IReadOnlyList<(string Name, Func<byte[]> Build)> All`.
- `FixtureDocx.cs`: helper z jawnymi identyfikatorami relacji (`AddNewPart<T>("rId7")`).
- Po jednym pliku na fixturę: `clean` (0 zgłoszeń w `firmowy/2.0`), `direct-formatting`, `hierarchy-broken`, `audit20-gaps`, `edge` (istniejące komentarze; 2 sekcje ze stopkami default/first/even; tabela ze stylem tabeli; pole tekstowe w `mc:AlternateContent`; przypis; fraza rozbita na 3 runy; kolor motywu z tintem).
- Pliki `tests/fixtures/*.docx` są commitowane jako binaria. Testy `tests/D2.Wcag.Tests/Core/FixtureTests.cs`: `Fixtures_AreUpToDate` (generator kontra plik: zbiór wpisów ZIP i bajty każdej części), `Fixtures_BuildTwice_SameParts`.
- Regeneracja: `UPDATE_FIXTURES=1 dotnet test tests/D2.Wcag.Tests --filter Fixtures` (`eng/update-fixtures.ps1`).
- Dostępność: `<None Include="…\tests\fixtures\*.docx" Link="fixtures\%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />` w obu projektach testowych.
- `.gitattributes`: `*.docx binary`, `tests/snapshots/** text eol=lf`.

## 8. Snapshoty

Bez nowych zależności. `tests/Shared/Snapshot.cs` (linkowany do obu projektów testowych): `Snapshot.Match(relativePath, actual)` i `Snapshot.Json(value)` (wcięcia, enumy jako nazwy, `WhenWritingNull`, końce `\n`). Rozbieżność: test pada i zapisuje `*.received.*` (w `.gitignore`). Akceptacja: `UPDATE_SNAPSHOTS=1`, potem przegląd `git diff tests/snapshots`.

Zakres: 3 sample + 5 fixtur × profile `wcag`, `firmowy19`, `firmowy20`, `wcag+firmowy19`, `wcag+firmowy20` (po core także `style`, `hierarchia`).

- `tests/snapshots/lib/{doc}__{profil}.json` – projekcja `WcagValidationResult` (outcome, summary, standards, document, outline, issues z code/severity/category/standard/message/locations{key, snippet}; nowe pola tylko gdy niepuste).
- `tests/snapshots/lib/{doc}.structure.json` – drzewo (od A4).
- `tests/snapshots/api/{doc}__{profil}.validate.json` – odpowiedź API, `reportId` → `"<id>"`.
- `tests/snapshots/api/standards.json`.
- `tests/snapshots/api/{doc}__{profil}.report.txt` – eksport DOCX jako tekst akapitów i komórek; wiersz „Data analizy” → `<data>`; liczba obrazów; właściwości pakietu bez `Created`.
- PDF: tylko nagłówek `%PDF-` i liczba stron przy `IncludePreviews=false`.
- Poza snapshotem: rastry, geometria ramek, podglądy (zależne od czcionek systemu).

**Baseline (fixtury + snapshoty) to osobny, pierwszy commit na niezmienionym kodzie produkcyjnym.** Kryterium ukończenia core: `git diff <baseline> -- tests/snapshots` pokazuje wyłącznie `api/standards.json` i nowe pliki `*__style*` / `*__hierarchia*`.

## 9. Kolejność kroków core

1. Baseline: projekt fixtur, `tests/fixtures/*.docx`, `Snapshot.cs`, testy snapshotowe i fixtur, csproj/solucje, `.gitattributes`, `.gitignore`, `eng/update-fixtures.ps1` → commit.
2. Kontrakt zgłoszenia (pkt 2) – diff snapshotów pusty.
3. Rejestr i walidator (pkt 5) – diff pusty.
4. Wiązanie odwrotne i sekcje (pkt 4).
5. Resolver (pkt 3).
6. Zaczepy biblioteki i API (pkt 6) – dozwolony diff: `standards.json` i nowe profile; `StandardsTests.cs:101` 3 → 5.
7. Zaczepy UI – wszystkie dotychczasowe testy zielone + test „struktura widoczna bez wcag”.
8. Tag `core-done`.

## 10. Znane ryzyka

- Kolejność części pakietu po mutacji (reguła 2 dla A1).
- `SchematicDocxRenderer` numeruje treść stopek własną pętlą – podgląd stopki z zagnieżdżoną treścią może wskazać inny run niż `Resolve`; core tego nie naprawia.
- Podwójne zgłoszenia `HIER-SKIP` kontra `HEADING_LEVEL_SKIPPED` oraz `HIER-FAKE`/`STY-FAKE-HEADING` kontra `FAKE_HEADING`, gdy wybrano też `wcag/2.1` – scalanie z kodami WCAG zmieniłoby istniejące wyniki, więc zostają oba; opisać w raporcie końcowym.
- Style tabel i tint/shade to najsłabiej potwierdzona część resolvera.
- Akapity z `mc:Choice` i `mc:Fallback` są liczone oba – nowe reguły pomijają `InFallback`.

## 11. Stan po core (tag `core-done`) – doprecyzowania i odstępstwa

Sygnatury z pkt 2–6 są zaimplementowane jak wyżej. Różnice i dodatki (wszystkie addytywne, poza pierwszym punktem):

**Odstępstwo**
- `FormatProps`: dziecko `w:pPr` spoza słownika ma klucz `p.` + nazwa lokalna (`p.tabs`, `p.contextualSpacing`), a nie samą nazwę lokalną. Powód: wszystkie właściwości akapitowe mają wspólny prefiks, więc jedna płaska lista ignorowanych (`StyleGalleryOptions.IgnoredProperties`) jest jednoznaczna, a `w:spacing`/`w:shd` akapitu nie mylą się ze znakowymi. Dzieci `w:rPr` bez zmian (nazwa lokalna). Atrybuty spoza słownika: `p.spacing.<atrybut>`, `p.ind.<atrybut>`; `w:rFonts` bez czcionki ascii/hAnsi → `rFonts.hint`, `w:lang` bez `w:val` → `lang.other`.

**Doprecyzowania wartości**
- `p.spacing.line` jest w punktach (`line`/20, np. 288 → `14.4`), rodzaj w `p.spacing.lineRule` (`auto`/`exact`/`atLeast`). Mnożnik interlinii (1,2; 1,5) daje `ResolvedParagraph.LineSpacing` (null dla exact/atLeast).
- Wartości wbudowane (`ValueSource.BuiltIn`) istnieją dla podstawowych właściwości (np. `b=0`, `sz=10`, `color=auto`, `u=none`, `p.jc=left`, `p.spacing.before=0`, `p.outlineLvl=9`), więc formatowanie bezpośrednie równe wartości domyślnej Worda też jest `IsRedundant`. `p.pStyle` ma wartość wbudowaną = domyślny styl akapitowy.
- `ResolvedValue.Inherited` dla wartości niebezpośredniej = `Value`; dla bezpośredniej bez odpowiednika w stylach = `null`.
- Toggle: w obrębie jednego łańcucha `basedOn` późniejszy styl nadpisuje wcześniejszy; XOR działa między poziomami (styl tabeli, styl akapitu, styl znakowy). Przełącznik włączony w docDefaults obowiązuje zawsze. Wyłączenie (`val=0`) w stylu nie wyłącza wartości z wcześniejszego poziomu.
- Styl tabeli: brak `w:tblLook` = tylko `wholeTable` (bez formatowania warunkowego); `w:cnfStyle` (akapitu, komórki, wiersza) ma pierwszeństwo przed położeniem komórki. Tabela bez `w:tblStyle` dostaje domyślny styl tabeli, jeśli jest.
- Poziom numeracji: `w:pPr` poziomu (wcięcia) wchodzi do `Format` akapitu ze źródłem `Numbering`, po łańcuchu stylu akapitu.
- `FakeHeadingCandidates()` pomija akapity `InFallback`; „nie na liście” = `p.numPr.numId` > 0 (jak stara reguła, także gdy instancji brak w numbering.xml).
- `Sections()`/`StoryUsage.Section`/`SectionInfo.Index` są numerowane od 0; `DescribeStory` pisze „sekcja 1” (od 1), w dopełniaczu: „stopki (sekcja 1, strona: pierwsza)”, „stopki (sekcja 2, strony: parzyste)”, „nagłówka strony (sekcja 1, strony: wszystkie | nieparzyste)”, „stopki (nieużywanej w żadnej sekcji)”, „treści dokumentu”, „przypisów dolnych”.
- `ParagraphTextMap.Segments` zawiera wszystkie runy własne, także bez tekstu (długość 0); `RunsCovering` bierze pod uwagę tylko runy z tekstem.
- Deduplikacja po `DedupGroup` wymaga identycznej listy wystąpień: `STY-FAKE-HEADING` i `HIER-FAKE` muszą zgłaszać **jedno zgłoszenie na kandydata** (jedno wystąpienie = `candidate.Location`), inaczej się nie scalą.

**Dodatki (nie zmieniają sygnatur z kontraktu)**
- `ResolvedParagraph.LineSpacing`, `ResolvedParagraph.NumberingSymbolFormat` (format znaku numeru/punktora: ustawienia domyślne, styl akapitu, znak akapitu, `w:rPr` poziomu ze źródłem `Numbering`).
- `IDocumentStandard.LegacyFixes` (`IReadOnlyDictionary<string, string>`, domyślnie pusty; `DocumentStandard.LegacyFixes` wirtualny) – instrukcja naprawy dla ISTNIEJĄCYCH kodów bez przepisywania reguł, obok `LegacyStatuses`. Stemplowanie w `WcagDocxValidator`: po statusie, gdy `Fix is null` i tabela zawiera kod → ustaw `Fix`; wagi, tytułu, zakresu, komunikatu i klucza deduplikacji nie zmienia. Deskryptor dla starego kodu się do tego nie nadaje (nadpisałby tytuł i zakres, a test rejestru zabrania kolizji z `IssueCodes`). Używa go `firmowy/2.0` (`LegacyFixes20`): każde zgłoszenie tego standardu ma `Fix`; `wcag/2.1` i `firmowy/1.9` mają tabelę pustą. Przy profilu łączonym zgłoszenie scalone z WCAG (ten sam kod, komunikat, waga i wystąpienia) zostaje wpisem WCAG, czyli bez `Fix`.
- `DocxDocument.TableStyleProperties(TableCell cell, string localName)` – elementy `tcPr`/`tblPr`/`trPr`/`pPr`/`rPr` ze stylu tabeli i pasujących `w:tblStylePr`, od najsłabszego do najsilniejszego (dla A2: wyrównanie pionowe i krawędzie ze stylu tabeli).
- `FormatProps.ParagraphPrefix`, `IsToggle`, `IsParagraphProperty`; `RuleHit(string message, params IssueLocation?[] locations)`; `Rule.Descriptor`.
- Właściwości `ResolvedParagraph` są `init` (obiekt tworzy tylko biblioteka); `IssueLocation.TryParseKey` przyjmuje `string?`.
- API: `LocationDto.ToLocation()`, `ReportBuilder.LabelOf(issue)`, `StructureNodeDto(Kind, Text, Count, Children)` + opcjonalne `Key`/`Level`/`Label`/`StyleName`, `IDocumentCheckService.PreviewLocation(reportId, key)` (400 dla złego klucza albo braku elementu, 404 dla wygasłego raportu). `StyleGalleryStandard` jest rejestrowany w `Program.cs` przez DI z `IOptions<StyleGalleryOptions>` (sekcja `Wcag:StyleGallery`).
- UI: `ISSUE_SCOPE_LABEL`, `StructureNode`/`StructureNodeKind` w `models.ts`, `WcagDocumentsService.previewLocation`, blok „Miejsce w dokumencie” (`data-testid="location-preview"`) pod panelem struktury dla klucza bez zgłoszenia. `core/comment-export.service.ts` nie istnieje – tworzy go A1.

**Snapshoty i fixtury**
- Profile: `wcag`, `firmowy19`, `firmowy20`, `wcag+firmowy19`, `wcag+firmowy20`, `style`, `hierarchia` (lista w `tests/Shared/Snapshot.cs`, `SnapshotCases.Profiles`).
- `api/{doc}__{profil}.report.txt`: eksport z `IncludePreviews=false`; ostatnia linia `PDF: %PDF-, strony: N` (liczba stron schematu zależy od czcionek systemu – przy pracy na innej maszynie może wymagać `UPDATE_SNAPSHOTS=1`).
- `lib/{doc}.structure.json` nie istnieje – dodaje go A4; projekcja `lib/*.json` wypisuje `structure` dopiero, gdy drzewo jest niepuste.
- Fixtury budują się przez `FixtureDocx` (jawne `rId`, `Normalize` pakietu); kolejność stopek w `edge`: `footer/0` domyślna sekcji 1, `footer/1` pierwsza strona, `footer/2` strony parzyste, `footer/3` domyślna sekcji 2.

## 12. Krytyczność zgłoszeń i wskaźnik automatyczny

Pełny opis reguł, tabela wyjątków, wzór i przykłady: [`docs/criticality.md`](criticality.md). Tu tylko kontrakt.

### Biblioteka

- `IssueCriticality { Low, Medium, High, Critical }` (rosnąco – da się porównywać); etykiety i wagi w jednym miejscu:
  `Criticalities.Label` („krytyczny”, „wysoki”, „średni”, „niski”), `Criticalities.Weight` (4, 3, 2, 1).
- `WcagIssue.Criticality` – wyliczana: `IssueCriticalities.Of(kod, waga, status)` = wyjątek z `IssueCriticalities.Exceptions`
  (tylko dla błędu) albo reguła domyślna `IssueCriticalities.Default(waga, status, poziomy WCAG kodu)`. Zgłoszenie nie
  przechowuje krytyczności – nowa reguła niczego nie ustawia.
- `IssueCriticalities.Nominal(standard, kod)` / `NominalCriticality(standard, kod)` – najwyższa waga i krytyczność, jaką kod
  może dać w standardzie (deskryptor → `LegacyStatuses` → `BuiltInSeverities`; kod nieznany = błąd). Reguły włączane
  parametrem standardu (układ dokumentu 2.0) są w `IssueCriticalities.OptionalDescriptors`.
- `WcagValidationResult.CriticalityCounts` (`CriticalityCounts(Critical, High, Medium, Low)`) i `.Score`
  (`AutomaticScore`; `null`, gdy dokumentu nie odczytano).
- `AutomaticScore(Label, Parts)` → `Value` (0–100 albo `null` = brak danych), `Totals`; `ScorePart(Key, Name, Items)` →
  `Value`, `Totals`; `ScoreItem(Id, Name, Weight, Outcome)` + `Criticality` / `Level`, `Credit`;
  `ScoreOutcome { Passed, Warned, Failed, Excluded }`; `ScoreTotals(Counted, Passed, Warned, Failed, Excluded, WeightTotal, WeightEarned)`.
  Stałe: `AutomaticScore.Disclaimer`, `WordLabel`, `ExcelLabel`, `PassedCredit` = 1, `WarnedCredit` = 0,5, `FailedCredit` = 0.
- `StandardScores.For(standardy, zgłoszenia)` – wskaźnik Worda po kontrolach standardów; walidator woła go sam.
- Kolejność `Issues` bez zmian (waga, kategoria, kod).

### API – `api/wcag-documents` (pola addytywne)

| Gdzie | Pole | Wartość |
|---|---|---|
| `findings[]` | `criticality`, `criticalityLabel` | `Critical` / `High` / `Medium` / `Low` i etykieta po polsku |
| `issues[]`, `wcag.criteria[].issues[]` | `criticality` | jak wyżej |
| `summaryTable[].rows[].details[]` | `criticality`, `criticalityLabel` | krytyczność zgłoszenia w wierszu kontroli |
| odpowiedź | `criticality` | `{ critical, high, medium, low }` – liczba zgłoszeń (jak `counts`, nie wystąpień) |
| odpowiedź | `score` | wskaźnik automatyczny, patrz niżej |

`score` (`ScoreDto`, `Contracts/ScoreContracts.cs`, wspólny z `api/wcag-workbooks`):

```json
{
  "label": "Wskaźnik zgodności z wybranymi standardami (automatyczny)",
  "value": 27,
  "valueText": "27 na 100",
  "disclaimer": "Wskaźnik automatyczny – nie potwierdza zgodności. Zgodność z WCAG wymaga spełnienia wszystkich kryteriów poziomu A i AA oraz oceny ręcznej.",
  "formula": "Wskaźnik = 100 × (suma wag kontroli pomnożonych przez wynik) / (suma wag kontroli). …",
  "weights": { "critical": 4, "high": 3, "medium": 2, "low": 1, "passed": 1, "warned": 0.5, "failed": 0 },
  "totals": { "counted": 47, "passed": 7, "warned": 16, "failed": 24, "excluded": 14, "weightTotal": 133, "weightEarned": 36 },
  "parts": [
    {
      "key": "wcag/2.1", "name": "WCAG 2.1 AA (dokument Word)", "value": 42, "valueText": "42 na 100",
      "totals": { "counted": 24, "passed": 6, "warned": 11, "failed": 7, "excluded": 8, "weightTotal": 65, "weightEarned": 27 },
      "items": [
        { "id": "title", "name": "Tytuł dokumentu w metadanych", "weight": 4, "outcome": "Warned", "outcomeLabel": "ostrzeżenie", "credit": 0.5, "criticality": "Critical", "criticalityLabel": "krytyczny" }
      ]
    }
  ]
}
```

- `value` jest pomijane, gdy nie policzono żadnej pozycji („brak danych”; `valueText` jest zawsze). Nigdy 100 „z braku danych”.
- `disclaimer` jest częścią kontraktu: klient pokazuje go przy każdej prezentacji `value`. Wskaźnik nie jest stopniem
  zgodności z WCAG i nie ma progu zaliczenia.
- `parts[].items[]` to wiersze `summaryTable` tego standardu (to samo `id`) z wynikiem `Passed` / `Warned` / `Failed`
  albo `Excluded` (kontrola ręczna); test `ScoreApiTests` pilnuje zgodności ze statusem wiersza.

### Eksport

- Raport DOCX/PDF ma układ opisany w `docs/raport-uklad.md` (wspólny dla Word i Excel; wcześniejszy układ z sekcją
  „Wskaźnik automatyczny” przed „Podsumowaniem kontroli” i kolumną „Krytyczność” w tabeli wystąpień już nie obowiązuje).
  Na stronie 1, w rozdziale „W skrócie”, stoją kolejno: wartość wskaźnika („{etykieta}: {wartość}.”), **zdanie pokrycia**
  (`ScoreLabels.Coverage`: „Policzono 47 z 61 kontroli; 14 wymaga sprawdzenia przez człowieka.”, w Excelu „Policzono 2 z 55
  kryteriów; 53 wymagają oceny ręcznej, nie dotyczą tego pliku albo zależą od programu.”) i zastrzeżenie; dalej tabela
  „Zgłoszenia według krytyczności” (kolumny: Krytyczność, Waga, Zgłoszenia, Miejsca). Krytyczność jest cechą karty
  zgłoszenia, a rozbicie wskaźnika („Jak to policzono”, tabela standardów albo kryteriów) jest w załączniku B.
  Raport nadal przechodzi własną walidację (`ReportLayoutTests`, `ExportApiTests`).
- Komentarze w dokumencie: wiersz tytułu kończy się „  ·  poziom krytyczności: …”.

### UI

- `core/score-models.ts` (pola API), `core/results-score.ts` (model widoku: `ResultCriticality`, `ResultScore`),
  `ResultFinding.criticality`, `ResultsSummary.criticalityCounts` i `.score` – wypełniają oba adaptery; `null`, gdy API
  pól nie podało (raport wygląda wtedy jak wcześniej).
- `features/score/`: `app-score-block` (blok u góry zakładki „Podsumowanie”: liczba, pasek `role="meter"` z
  `aria-valuetext`, zdanie pokrycia, zastrzeżenie, liczniki, wiersze standardów, `<details>` „Jak to policzono”) i `app-criticality-badge`
  (odznaka z tekstem; lista wyników, szczegóły, podsumowanie). Kolory w `score.colors.ts`, kontrast w `score.colors.spec.ts`.
- **Pokrycie wskaźnika** (`ResultScore.coverage`, `scoreCoverage` w `core/results-score.ts`, `data-testid="score-coverage"`):
  zawsze widoczne zdanie bezpośrednio pod wartością i paskiem, przed zastrzeżeniem – bez rozwijania „Jak to policzono”.
  Powstaje z `score.totals`: „Policzono {counted} z {counted + excluded} kontroli; {excluded} wymaga sprawdzenia przez
  człowieka.” (Word – pominięte są kontrole ręczne) albo „Policzono {counted} z {counted + excluded} kryteriów; {excluded}
  wymaga oceny ręcznej, nie dotyczy tego pliku albo zależy od programu.” (Excel – pominięte są kryteria o takich statusach);
  orzeczenie odmienia się z liczbą („1 wymaga”, „3 wymagają”, „14 wymaga”), a bez pozycji pominiętych zdanie kończy się
  po liczbie („Policzono 61 z 61 kontroli.”). Zdanie jest też opisem paska (`aria-describedby`), więc czytnik ekranu
  odczyta je razem z wartością; `aria-valuetext` zostaje „{wartość} na 100”. To samo zdanie buduje API w raporcie
  (`ScoreLabels.Coverage`) – oba miejsca mają testy na te same przykłady.

### Snapshoty

Snapshoty wyników (`tests/snapshots/lib/*.json`, `xlsx/*.json`, `api/*.validate.json`) i komentarzy
(`lib/*.comments.txt`) zmieniły się wyłącznie o nowe pola (`criticality`, `criticalityLabel`, `criticalityCounts`,
`score`) i dopisek w komentarzach; żadne zgłoszenie nie doszło, nie znikło i nie zmieniło miejsca. Sprawdza to
`eng/snapshot-additive-check.py <repo> <ref-bazowy>` (np. `python eng/snapshot-additive-check.py . 892385e`): porównuje
każdy taki plik z wersją bazową po usunięciu nowych pól i kończy się kodem 0, gdy wszystkie są identyczne (1, gdy
którykolwiek się różni albo został usunięty). Skrypt osobno, bez wpływu na kod wyjścia, wypisuje:

- **raporty** `api/*.report.txt` – „układ raportu zmieniony celowo”: tekst raportu do pobrania ma nowy układ
  (`docs/raport-uklad.md`), więc porównanie „po usunięciu nowych pól” go nie dotyczy; treści raportu pilnują
  `ReportLayoutTests` (kompletność zgłoszeń i miejsc, kolejność rozdziałów, sformułowania) i same snapshoty;
- **pliki nowe** – nieobecne w wersji bazowej (`lib/final/*`, `api/final/*`, `api/renderer/*`), więc nie ma ich z czym porównać.

## 13. Rodzaj dokumentu: szablon albo dokument finalny

Decyzja użytkownika: sprawdzany plik jest **szablonem** (może zawierać warianty, zapisy zmienne i napis WZÓR – wszystko działa jak dotąd) albo **dokumentem finalnym** z danymi – wtedy pozostałości szablonu są **błędami**.

### Biblioteka

- `WcagDocumentKind { Template, Final }` (`src/D2.Wcag/Model/WcagDocumentKind.cs`), `WcagDocumentKinds.Label` („szablon”, „dokument finalny”), `Value`/`TryParse` (`template`, `final`).
- `WcagValidationProfile.DocumentKind` (domyślnie `Template`; bindowalne z konfiguracji, np. `Wcag:DocumentKind`), `WithDocumentKind(kind)`; `WithStandards` zachowuje rodzaj.
- `WcagValidationResult.DocumentKind` – rodzaj, dla którego wykonano sprawdzenie (także dla pliku nieczytelnego). Naprawa (`WcagDocxFixer`) waliduje przed i po tym samym profilem, więc `Before`/`After` mają ten sam rodzaj.
- `IDocumentStandard.RulesFor(kind)` i `ChecksFor(kind)` (metody domyślne interfejsu = `Rules`/`Checks`; `DocumentStandard` ma je jako wirtualne). Walidator uruchamia `RulesFor(profile.DocumentKind)`. Dla `Template` każdy wbudowany standard zwraca dokładnie `Rules` i `Checks`, więc **wynik szablonu jest bajt w bajt taki jak przed zmianą** (snapshoty `tests/snapshots/lib/*.json` i `tests/snapshots/api/*` bez zmian). `Descriptors` standardu opisują rejestr szablonu – reguł dokumentu finalnego w nim nie ma.
- `CommentOptions.DocumentKind` (`null` = nie podawaj): pierwszy komentarz kopii zaczyna się wierszem „Rodzaj dokumentu: …”. `Annotate(docx, result, …)` podaje sam tylko dokument finalny (snapshoty komentarzy szablonu bez zmian).

### Reguły pominięte w dokumencie finalnym (`firmowy/2.0`)

| Reguła | Kody |
|---|---|
| `Variants20Rule` (G-14, rozdz. 14) | `VARIANT_MARKER_UNBALANCED`, `VARIANT_MARKER_COLOR_MISMATCH`, `VARIABLE_COLOR_MISMATCH`, `VARIANT_INFLECTION_SHORTCUT`, `VARIANT_SLASH_ALTERNATIVE` |
| `SampleMark20Rule` (G-16, rozdz. 15) | `SAMPLE_MARK_STYLE_MISMATCH`, `SAMPLE_MARK_NOT_ON_EVERY_PAGE` |

Innych pojęć „tylko dla szablonu” reguły nie mają: `wcag/2.1`, `firmowy/1.9`, `hierarchia/1.0` nie znają wariantów ani zmiennych, a `style/1.0` tylko dopuszcza style „Zapis zmienny” i „Znacznik wariantu” jak każdy inny styl z Galerii (bez reguły do wyłączenia). Paleta 2.0 (`TEXT_COLOR_NOT_ALLOWED`, `TEXT_COLOR_USAGE_MISMATCH`) i typografia nagłówków dalej dopuszczają #0000FF i #AB0066 – w dokumencie finalnym kolory te zgłasza osobna reguła (niżej).

### Reguły dodane w dokumencie finalnym

Wszystkie: status WYMAGANE → błąd, tytuł i instrukcja naprawy w deskryptorze (`src/D2.Wcag/Rules/Final/FinalDocumentRules.cs`, kody w `FinalDocumentCodes`), bez kryteriów WCAG (`WcagStandard.CriteriaFor` puste), bez naprawy automatycznej.

| Kod | Tytuł | Wystąpienie | Tabela podsumowania |
|---|---|---|---|
| `FIN-VARIANT-MARKER` | Znacznik wariantu w dokumencie finalnym | akapit + zakres znaków znacznika (`Range`), każdy znacznik osobno | `final-variants` |
| `FIN-VARIABLE` | Niewypełniony zapis zmienny w dokumencie finalnym | akapit + zakres znaków `<…>` | `final-variables` |
| `FIN-SAMPLE-MARK` | Napis WZÓR w dokumencie finalnym | akapit (treść, nagłówek strony) albo akapit ze znakiem wodnym | `final-sample-mark` |
| `F20-FINAL-TEMPLATE-COLOR` (tylko `firmowy/2.0`) | Kolor oznaczeń szablonu w dokumencie finalnym | fragment tekstu (run) w kolorze #0000FF albo #AB0066 | `final-template-colors` |

Zasady wykrywania (wszystkie historie: treść, nagłówki i stopki, przypisy; tekst akapitu według `ParagraphTextMap`, więc znacznik rozbity formatowaniem na kilka runów też jest znajdowany):

- **Znaczniki wariantów**: każdy nawias kwadratowy, którego treść zaczyna się słowem „wariant” albo „koniec wariantu” (wzorzec `\[\s*(?:koniec\s+)?wariant\p{L}{0,2}(?!\p{L})[^\[\]]{0,40}\]`), oraz `[lub]` – bez rozróżniania wielkości liter. Luźniej niż w szablonie, bo w dokumencie finalnym pozostałością jest każdy taki nawias: z numerem (`[wariant 1]`, `[WARIANT 2.1]`, `[koniec wariantu 1.2]`), bez numeru (`[wariant]`), z literą lub liczbą rzymską (`[Wariant A]`, `[wariant 1a]`, `[wariant I]`, `[koniec wariantu A]`), z dopiskiem (`[wariant nr 3]`, `[Wariant 1: klient firmowy]`), bez spacji (`[wariant1]`), z dodatkowymi spacjami (`[ lub ]`, `[Wariant 3 ]`). Treść po słowie „wariant” ma najwyżej 40 znaków – dłuższe zdanie w nawiasie nie jest znacznikiem. Inne nawiasy kwadratowe (`[1]`, `[zob. regulamin]`, `[sic]`, `[wariantowość]`) nie są zgłaszane. **Ograniczenie**: `[lub]` w zwykłym zdaniu („zaznacz pole [lub] zostaw je puste”) i znacznik przytoczony w cudzysłowie („[wariant 1]”) też są zgłaszane – kontekstu nie da się rozpoznać automatycznie.
- **Zapisy zmienne**: dowolna treść do 60 znaków w nawiasach ostrych (`<[^<>]{1,60}>`, luźniej niż wzorzec szablonu `Variants20Rule.Variable` – także ze spacjami wewnątrz nawiasów), zawężona przez `TemplateLeftovers.IsPlaceholder`, żeby zwykła treść nie była błędem. Zgłaszane: `<imię i nazwisko>`, `<NIP>`, `<data: dd.mm.rrrr>`, sam wypełniacz (`<...>`, `<…>`, `<___>`), zmienna numerowana (`<1. imię>`, `<2) nazwisko>`), zapis ze spacją przy nawiasie (`<kwota w zł >`, `< imię >`). Pomijane:
  - nawias przylegający do litery lub cyfry – zapis matematyczny i znaczniki HTML (`a<b i c>d`, `x<y, y>2`, `<b>pogrubiony</b>`, `<niższa niż 100 zł, ale >50 zł`); skutek uboczny: zapis zmienny przyklejony do litery (`nr<numer>`) nie zostanie zgłoszony;
  - adres e-mail i adres WWW (`<jan@example.org>`, `<https://…>`, `<www.…>`, `<mailto:…>`);
  - przedział – para krótkich wartości (liczba, ∞ albo oznaczenie do trzech liter) rozdzielona przecinkiem lub średnikiem (`<a, b>`, `<0, 10>`, `<0,5>`, `<-5; 5>`);
  - treść, która nie zaczyna się literą i nie jest wypełniaczem ani zmienną numerowaną (`<5 i 10>`, `<5% i >`, `</b>`, `<1.5 mln>`, `saldo < 5000 zł i obrót >`);
  - zapis ze spacją przy nawiasie, który wygląda na porównanie: pierwsze lub ostatnie słowo treści ma jedną literę albo nie jest wyrazem (`a < b i c > d`, `a <b i c > d`), treść kończy się spójnikiem (`<niższa niż 100 zł, ale > 50 zł`) albo zawiera spójnik, a oba nawiasy stoją ze spacjami między wyrazami jak operatory (`saldo < limit i obrót > próg`).

  **Ograniczenie**: nazwa klawisza albo inny pojedynczy wyraz w nawiasach ostrych (`naciśnij <Enter>`) jest nie do odróżnienia od zapisu zmiennego i jest zgłaszany. Inne sposoby oznaczania pól («Imię», `{imię}`, `[data]`, `……`, `____`) nie są zapisem zmiennym standardu i nie są wykrywane.
- **Napis WZÓR** (w dowolnej historii): akapit, którego jedyną treścią jest napis **wielkimi literami** – „WZÓR”, rozstrzelony („W Z Ó R”), z ozdobnikami (znaki interpunkcyjne i symbole: „- WZÓR -”, „*** WZÓR ***”, „(WZÓR)”) albo z dopiskiem „WZÓR DOKUMENTU” / „WZÓR PISMA”; w tabeli tylko wtedy, gdy napis jest jedyną treścią komórki; oraz znak wodny Worda (kształt VML `v:textpath string="WZÓR"`). Nie są zgłaszane: rzeczownik „wzór” w zdaniu i akapit „Wzór” (małe litery), „WZÓR UMOWY” i podobne tytuły (np. załącznika), napis WZÓR w komórce z inną treścią. Wystąpienie niesie faktyczną treść akapitu (np. „- WZÓR -”).
- **Kolory oznaczeń szablonu**: tekst w kolorze zapisu zmiennego albo znacznika i komentarza, np. wstawiona wartość, której nie przywrócono koloru; pomijane są same znaczniki i zapisy zmienne (zgłoszone wyżej) oraz łącza (`LINK_STYLE_MISMATCH`).

### Gdzie reguły działają (decyzja)

- **`firmowy/2.0` w profilu**: reguły należą do tego standardu (`RulesFor(Final)` = `Rules` bez `Variants20Rule` i `SampleMark20Rule`, plus cztery reguły wyżej). W tabeli podsumowania sekcję „Warianty i oznaczenia” (G-14, G-16) zastępuje sekcja „Dokument finalny”.
- **Bez `firmowy/2.0`**: walidator sam dołącza na końcu zestaw `dokument-finalny/1.0` („Dokument finalny: pozostałości szablonu”, `FinalDocumentStandard`) z trzema regułami `FIN-…`. Uzasadnienie: deklaracja „dokument finalny” dotyczy pliku, nie standardu – przy domyślnym zestawie `wcag/2.1 + firmowy/1.9` wybór rodzaju nie może być bez skutku. Zgłoszenia nie są przypisywane do WCAG ani do standardu 1.9 (nie wymyślamy kryteriów); zestawu nie ma w `StandardCatalog` ani w `GET standards`, więc nie da się go wybrać ani odznaczyć, a kod integrujący znajdzie go przez `FinalDocumentStandard.Find(key)`. Reguła kolorów zostaje tylko w 2.0, bo znaczenie #0000FF i #AB0066 definiuje paleta guidebooka.
- Warunek dołączenia: żaden wybrany standard nie zgłasza `FIN-VARIANT-MARKER` w `RulesFor(Final)` – własny standard może więc przejąć te kontrole, dodając `FinalDocumentRules.Leftovers()`.

### API

- `POST api/wcag-documents/validate`, `fix`, `fix/file`: opcjonalne pole formularza `documentKind` = `template` | `final` (bez rozróżniania wielkości liter). Brak pola albo pusta wartość = szablon. Inna wartość → `400` ProblemDetails, tytuł „Nieznany rodzaj dokumentu.”, szczegóły z listą dozwolonych wartości.
- Odpowiedź (`ValidationResponse`, także `before`/`after` naprawy): `documentKind` = `"template"` albo `"final"`. Pole jest **pomijane, gdy żądanie go nie podało** (jak pozostałe pola dodane po pierwszym kontrakcie) – odpowiedź na dotychczasowe żądanie się nie zmienia. Rodzaj inny niż szablon jest podawany zawsze (np. `Final` ustawiony w konfiguracji).
- `summaryTable` powstaje z `ChecksFor(rodzaj)`; zestaw `dokument-finalny/1.0` ma w niej własną sekcję „Dokument finalny”.
- Raport w pamięci (`StoredReport.Response`) niesie rodzaj. Eksport raportu (DOCX/PDF) ma w tabeli „Sprawdzany plik” na stronie 1 wiersz „Rodzaj dokumentu”: „szablon” albo „dokument finalny”; odpowiedź bez `documentKind` to szablon – bez dopisku „(domyślnie)”, bo ekran wysyła pole tylko dla dokumentu finalnego, a zawsze pokazuje zaznaczoną opcję (układ raportu: `docs/raport-uklad.md`). Kopia z komentarzami zaczyna pierwszy komentarz wierszem „Rodzaj dokumentu: …” tylko wtedy, gdy odpowiedź ma `documentKind`.

### UI

- Formularz Word: sekcja „Rodzaj dokumentu” (między „Standardy” a „Plik szablonu”) – `fieldset` z legendą, dwa pola wyboru: „Szablon (może zawierać warianty i zmienne)” (domyślnie) i „Dokument finalny (z danymi)”, pod nimi zdanie wyjaśnienia powiązane przez `aria-describedby`. Excel sekcji nie ma.
- Pole `documentKind` idzie w żądaniu **tylko dla dokumentu finalnego**: żądanie szablonu ma te same pola co wcześniej (bramka regresji `document-check.word-gate.spec.ts`, wzorzec bez zmian). Raport eksportowany z ekranu dla szablonu podaje rodzaj jako „szablon” – tak samo jak dla żądania z `documentKind=template`.
- Wybór zostaje po zmianie typu pliku i po „Zakończ”. Nagłówek raportu na ekranie podaje „Rodzaj dokumentu: szablon / dokument finalny” (`ResultsSummary.facts`, `data-testid="document-kind-line"`).

### Testy

- Biblioteka: `tests/D2.Wcag.Tests/Final/*` (reguły, fałszywe trafienia, zestaw samoczynny, rejestr standardu 2.0, pliki z `samples/`), fixtury `final-clean` i `final-leftovers`, snapshoty `tests/snapshots/lib/final/{doc}__{profil}.json` (z polem `documentKind`).
- API: `DocumentKindApiTests`, snapshoty `tests/snapshots/api/final/*`.
- UI: `document-check.document-kind.spec.ts`, `word-results.adapter.spec.ts`; e2e `examples/ui/e2e/document-kind.spec.ts`.
