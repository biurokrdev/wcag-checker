using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using static D2.Wcag.Fixtures.FixtureDocx;

namespace D2.Wcag.Fixtures;

// Fixtury rodzaju dokumentu „dokument finalny” (WcagDocumentKind.Final).
//
// „final-clean”: gotowe pismo z danymi – ta sama budowa co „clean”, ale bez wariantów, zapisów zmiennych i napisu
// WZÓR; 0 zgłoszeń w profilu firmowy/2.0 jako dokument finalny. Zawiera treść, która zapisem zmiennym NIE jest:
// adres e-mail i adres WWW w nawiasach ostrych oraz nierówności matematyczne. (Sprawdzony jako szablon ma
// VARIABLE_COLOR_MISMATCH: reguła szablonu bierze każde <…> za zapis zmienny – to dotychczasowe zachowanie.)
//
// „final-leftovers”: to samo pismo wypełnione tylko częściowo. Pozostałości szablonu (jako dokument finalny – błędy):
//  - napis WZÓR w nagłówku strony (domyślny nagłówek fixtur) i drugi w treści,
//  - znaczniki [wariant 1], [lub], [koniec wariantu 1] w jednym akapicie oraz [wariant 2] … [koniec wariantu 2]
//    w osobnych akapitach; znacznik „[koniec wariantu 2]” rozbity na dwa runy,
//  - zapisy zmienne <imię i nazwisko>, <numer umowy>, <data zawarcia umowy> (treść) i <tytuł dokumentu> (stopka),
//  - wstawiona wartość „PLN” pozostawiona w stylu „Zapis zmienny” (#0000FF) i dopisek dla autora szablonu w stylu
//    „Znacznik wariantu” (#AB0066) – kolory oznaczeń szablonu (tylko firmowy/2.0),
//  - adres e-mail w nawiasach ostrych i nierówność – nie są zgłaszane.
// Jako szablon ten plik ma w firmowy/2.0 zgłoszenia G-16 (WZÓR w treści w innym stylu niż wzorcowy) – to oczekiwane.
public static class FinalDocumentFixtures
{
    private const string LetterTitle = "Potwierdzenie zawarcia umowy";

    public static byte[] BuildClean() => new FixtureDocx { DocumentTitle = LetterTitle, WithSampleMark = false, Content = CleanContent }.Build();

    public static byte[] BuildLeftovers() => new FixtureDocx
    {
        DocumentTitle = LetterTitle,
        WithFooter = false,
        Content = LeftoversContent,
        Sections = (docx, main, headerId, _) => Section(
            headerId,
            AddFooter(main, docx.NextId(), new Paragraph(
                new ParagraphProperties(new ParagraphStyleId { Val = "Stopka" }),
                Text("Strona: "),
                new DocumentFormat.OpenXml.Wordprocessing.SimpleField(Text("1")) { Instruction = " PAGE " },
                Text(" z "),
                new DocumentFormat.OpenXml.Wordprocessing.SimpleField(Text("1")) { Instruction = " NUMPAGES " },
                Text(". Potwierdzenie <tytuł dokumentu>"))),
            docx.MarginTwips),
    }.Build();

    private static void CleanContent(FixtureDocx docx, MainDocumentPart main, Body body)
    {
        body.Append(Heading(1, docx.DocumentTitle));
        body.Append(Para("Szanowna Pani Anno Nowak,"));
        body.Append(Para("potwierdzamy zawarcie umowy o prowadzenie konta osobistego. Poniżej znajdują się najważniejsze dane umowy i wykaz opłat."));

        body.Append(Heading(2, "Dane umowy"));
        body.Append(Para("Umowa nr 2026/04/001234 z dnia 14 kwietnia 2026 r. obowiązuje do odwołania. Kwota jest podana w walucie PLN."));
        body.Append(Para("Promocja obowiązuje, gdy saldo < 5000 zł i liczba transakcji > 3 w miesiącu."));

        body.Append(Heading(2, "Wykaz opłat"));
        body.Append(Para("Tabela 1. Opłaty i prowizje w złotych."));
        body.Append(StandardTable(
            "Opłaty i prowizje", "Nazwa opłaty i jej wysokość w złotych; ostatni wiersz pokazuje pozycję bez opłaty.", [6000, 4466],
            ["Rodzaj opłaty", "Kwota"], ["Prowadzenie konta", "0 zł"], ["Karta debetowa", "5 zł miesięcznie"], ["Przelew natychmiastowy", "Brak danych"]));

        body.Append(Heading(2, "Dalsze kroki"));
        body.Append(Para("Aby aktywować konto:"));
        body.Append(ListItem(NumberedNumId, "Zaloguj się do bankowości internetowej."));
        body.Append(ListItem(NumberedNumId, "Potwierdź dane kodem SMS."));
        body.Append(ListItem(NumberedNumId, "Ustaw limity transakcji."));

        body.Append(Heading(3, "Dokumenty do pobrania"));
        body.Append(Para(Text("Pełne warunki opisuje "), docx.Link(main, "Regulamin konta osobistego (PDF)", "https://www.example.org/regulamin-konta.pdf"), Text(".")));

        body.Append(Heading(3, "Kontakt"));
        body.Append(Para("W razie pytań napisz do doradcy: Jan Kowalski <jan.kowalski@example.org> albo skorzystaj z formularza <https://www.example.org/kontakt>."));
        body.Append(Para("Z poważaniem, Jan Kowalski."));
    }

    private static void LeftoversContent(FixtureDocx docx, MainDocumentPart main, Body body)
    {
        body.Append(Heading(1, docx.DocumentTitle));
        body.Append(Para("WZÓR"));
        body.Append(Para(
            Text("Szanowna "), Marker("[wariant 1]"), Text(" Pani "), Marker("[lub]"), Text(" Pan "), Marker("[koniec wariantu 1]"),
            Text(" "), Variable("<imię i nazwisko>"), Text(",")));
        body.Append(Para("potwierdzamy zawarcie umowy o prowadzenie konta osobistego. Poniżej znajdują się najważniejsze dane umowy."));

        body.Append(Heading(2, "Dane umowy"));
        body.Append(Para(
            Text("Umowa nr "), Variable("<numer umowy>"), Text(" z dnia "), Variable("<data zawarcia umowy>"),
            Text(" obowiązuje do odwołania. Kwota jest podana w walucie "), Variable("PLN"), Text(".")));
        body.Append(Para("Promocja obowiązuje, gdy saldo < 5000 zł i liczba transakcji > 3 w miesiącu."));

        body.Append(Para(Marker("[wariant 2]")));
        body.Append(Para(Text("Do umowy dołączono kartę debetową. "), Marker("Akapit tylko dla klientów z kartą.")));
        body.Append(Para(Marker("[koniec "), Marker("wariantu 2]")));

        body.Append(Heading(2, "Kontakt"));
        body.Append(Para("W razie pytań napisz do doradcy: Jan Kowalski <jan.kowalski@example.org>."));
        body.Append(Para("Z poważaniem, Jan Kowalski."));
    }
}
