namespace D2.Wcag.Docx;

/// <summary>Ustawienia zapisu komentarzy: podpis i data. Te same wejścia i te same opcje dają ten sam plik.</summary>
public sealed record CommentOptions
{
    public const string DefaultAuthor = "Audytor szablonów";

    public const string DefaultInitials = "AS";

    /// <summary>Autor komentarzy widoczny w Wordzie.</summary>
    public string Author { get; init; } = DefaultAuthor;

    public string Initials { get; init; } = DefaultInitials;

    /// <summary>Data komentarzy – data analizy dokumentu, nie chwila eksportu (zapisywana w UTC z dokładnością do sekundy).</summary>
    public required DateTimeOffset Date { get; init; }

    /// <summary>
    /// Nazwy standardów, według których sprawdzono dokument; trafiają do komentarza „Brak uwag”, gdy nie ma zgłoszeń.
    /// <c>null</c> = z wyniku walidacji (<see cref="WcagValidationResult.Standards"/>), o ile go podano.
    /// </summary>
    public IReadOnlyList<string>? StandardNames { get; init; }

    /// <summary>
    /// Rodzaj dokumentu do podania w komentarzach: pierwszy komentarz kopii zaczyna się wtedy wierszem
    /// „Rodzaj dokumentu: szablon.” albo „Rodzaj dokumentu: dokument finalny.”. <c>null</c> = bez tego wiersza;
    /// przy zapisie z wyniku walidacji dokument finalny (<see cref="WcagValidationResult.DocumentKind"/>) jest podawany sam.
    /// </summary>
    public WcagDocumentKind? DocumentKind { get; init; }
}

/// <summary>Rodzaj dopisanego komentarza.</summary>
public enum CommentKind
{
    /// <summary>Jedno wystąpienie zgłoszenia, zakotwiczone w treści.</summary>
    Occurrence,

    /// <summary>
    /// Jedno zgłoszenie bez miejsca w treści (metadane, style, nieużywana stopka, miejsce nie do wskazania): osobny
    /// komentarz na pierwszym akapicie dokumentu.
    /// </summary>
    Unplaced,

    /// <summary>Jedyny komentarz dokumentu bez zgłoszeń („Brak uwag”).</summary>
    NoIssues,
}

/// <summary>
/// Komentarz dopisany do kopii dokumentu – jeden na każde wystąpienie zgłoszenia. <paramref name="Code"/> jest ustawiony
/// dla <see cref="CommentKind.Occurrence"/> i <see cref="CommentKind.Unplaced"/>, <paramref name="LocationKey"/> – gdy
/// wystąpienie ma miejsce (klucz ze zgłoszenia, np. <c>footer/1:Paragraph:0</c> – kotwica może leżeć gdzie indziej,
/// np. w treści sekcji). <paramref name="Text"/>: akapity komentarza rozdzielone znakiem nowego wiersza.
/// </summary>
public sealed record WrittenComment(int Id, CommentKind Kind, string? Code, string? LocationKey, string Text);

/// <summary>Kopia dokumentu z komentarzami i lista komentarzy, które dopisano (w kolejności identyfikatorów).</summary>
public sealed class CommentedDocument
{
    internal CommentedDocument(byte[] content, IReadOnlyList<WrittenComment> comments, int unplacedIssues, string fileExtension, string mediaType)
    {
        FileExtension = fileExtension;
        MediaType = mediaType;
        Content = content;
        Comments = comments;
        UnplacedIssues = unplacedIssues;
    }

    /// <summary>Nowy pakiet DOCX; bajty wejściowe pozostają nietknięte.</summary>
    public byte[] Content { get; }

    /// <summary>
    /// Rozszerzenie, pod którym trzeba zapisać kopię: takie jak typ oryginału (<c>.docx</c>, <c>.dotx</c>,
    /// <c>.docm</c>, <c>.dotm</c>) – Word nie otwiera szablonu ani pliku z makrami pod rozszerzeniem <c>.docx</c>.
    /// </summary>
    public string FileExtension { get; }

    /// <summary>Typ MIME kopii, zgodny z <see cref="FileExtension"/>.</summary>
    public string MediaType { get; }

    public IReadOnlyList<WrittenComment> Comments { get; }

    /// <summary>Ile komentarzy stoi na pierwszym akapicie, bo ich zgłoszenie nie ma miejsca w treści (<see cref="CommentKind.Unplaced"/>).</summary>
    public int UnplacedIssues { get; }
}

/// <summary>
/// Kopii z komentarzami nie da się przygotować: plik pusty, uszkodzony, zaszyfrowany, szablon albo dokument z makrami,
/// dokument bez akapitów. Komunikat jest po polsku i nadaje się do pokazania użytkownikowi.
/// </summary>
public sealed class CommentExportException : Exception
{
    public CommentExportException(string message)
        : base(message)
    {
    }

    public CommentExportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
