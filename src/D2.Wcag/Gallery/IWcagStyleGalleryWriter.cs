namespace D2.Wcag.Docx;

/// <summary>
/// Przygotowuje kopię dokumentu Word z dołożonymi stylami Standardu pism firmowych 2.0 w Galerii stylów. Tylko dodaje:
/// style, które są w pliku, treść i formatowanie nadane ręcznie zostają bez zmian.
/// </summary>
public interface IWcagStyleGalleryWriter
{
    /// <summary>Kopia dokumentu z zestawem stylów standardu. Bajty wejściowe nie są zmieniane.</summary>
    /// <exception cref="StyleGalleryException">Pliku nie da się uzupełnić o Galerię stylów (komunikat po polsku).</exception>
    StyleGalleryDocument Apply(byte[] docx);
}

/// <summary>Co stało się ze stylem: dodany albo był już w pliku (wtedy zostaje bez zmian).</summary>
public enum StyleGalleryAction
{
    Added,
    Existing,
}

/// <summary>Rodzaj stylu: akapitu, znakowy albo tabeli.</summary>
public enum StyleGalleryKind
{
    Paragraph,
    Character,
    Table,
}

/// <summary>
/// Jeden styl zestawu w kopii dokumentu: identyfikator w pliku, nazwa jak w pliku (<c>w:name</c>), nazwa pokazywana
/// w Wordzie, rodzaj, czy jest pokazywany w Galerii stylów, oraz co się z nim stało.
/// </summary>
public sealed record StyleGalleryEntry(string StyleId, string Name, string DisplayName, StyleGalleryKind Kind, bool InGallery, StyleGalleryAction Action);

/// <summary>Kopia dokumentu z Galerią stylów i lista stylów zestawu (w kolejności Galerii).</summary>
public sealed record StyleGalleryDocument(byte[] Content, IReadOnlyList<StyleGalleryEntry> Styles)
{
    public int Added => Styles.Count(s => s.Action == StyleGalleryAction.Added);

    public int Existing => Styles.Count(s => s.Action == StyleGalleryAction.Existing);
}

/// <summary>
/// Kopii z Galerią stylów nie da się przygotować: plik pusty, uszkodzony, zaszyfrowany, szablon albo dokument z makrami.
/// Komunikat jest po polsku i nadaje się do pokazania użytkownikowi.
/// </summary>
public sealed class StyleGalleryException : Exception
{
    public StyleGalleryException(string message)
        : base(message)
    {
    }

    public StyleGalleryException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
