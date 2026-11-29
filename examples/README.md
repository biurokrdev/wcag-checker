# Walidacja dokumentu Word (WCAG + standard pism firmowych): przykładowa aplikacja

Przykład użycia biblioteki `D2.Wcag`: API .NET i jeden ekran w Angularze. Przebieg: (1) wybór standardów (WCAG 2.1 i wersja standardu pism firmowych: 1.9, 2.0, …) i wczytanie pliku DOCX, (2) analiza i ocena zgodności w bibliotece, (3) raport w dwóch zakładkach: **Podsumowanie** (tabela kontroli standardów „Status | Kontrola | Szczegóły” z sekcjami, raport kryteriów WCAG, automatyczna naprawa) i **Wyniki walidacji** (po lewej lista wystąpień, każde osobno, po 30 na stronę; po prawej opis wystąpienia i podgląd strony z miejscem zaznaczonym łososiową ramką, także w powiększeniu). Walidację i naprawę wykonuje biblioteka; aplikacja dokłada przyjmowanie plików, konfigurację, kontrakt JSON, schematyczny renderer stron i ekran.

```
examples/
├─ D2.Wcag.Examples.sln
├─ api/
│  ├─ D2.Wcag.Api/                    .NET 8, jeden projekt
│  │  ├─ Documents/                   WordDocument: format rozpoznawany po zawartości (ZIP z word/document.xml), limit rozmiaru
│  │  ├─ Validation/                  IDocumentCheckService + DocumentCheckService (wstrzykiwana do kontrolera): dokument + wybrane standardy → biblioteka → odpowiedź; podgląd wystąpienia
│  │  ├─ Rendering/                   SchematicDocxRenderer: schematyczny układ stron A4 (SkiaSharp) z prostokątem każdego elementu pod kluczami IssueLocation; IssuePreviewRenderer: łososiowa ramka i powiększenie
│  │  ├─ Reports/                     ReportStore: dokument i wynik w pamięci procesu (IMemoryCache, bez dysku i GCS); ReportDocxWriter: raport DOCX dokumentu Word; ReportLayout i ReportSections: wspólny układ raportów Word i Excel (docs/raport-uklad.md); ReportPdfWriter: ten sam raport jako PDF przez renderer stron w trybie raportu
│  │  ├─ Contracts/                   żądania i odpowiedzi JSON (enumy biblioteki: ValidationOutcome, IssueSeverity, IssueCategory)
│  │  ├─ Workbooks/                   audyt skoroszytów Excel (api/wcag-workbooks): serwis, kontrakty, magazyn raportów, raport DOCX
│  │  └─ Controllers/                 siedem endpointów; Program.cs: profil i wersje standardu firmowego z konfiguracji, AddD2Wcag, ReportStore, mapowanie błędów na ProblemDetails
│  └─ D2.Wcag.Api.Tests/              xUnit przez WebApplicationFactory na samples/przyklad.docx i DOCX generowanych w kodzie
└─ ui/                                Angular 22, jeden ekran
```

## Uruchomienie

```
cd examples/api
dotnet run --project D2.Wcag.Api          # http://localhost:5100, Swagger pod /swagger

cd examples/ui
npm install
npm start                                 # http://localhost:4310, /api idzie przez proxy do :5100
```

Do prób: `samples/przyklad.docx` (oczekiwane wyniki w `samples/README.md`).

## Konfiguracja (`appsettings.json`)

Sekcja `Wcag` jest bindowana na `D2.Wcag.WcagValidationProfile` (`services.Configure<WcagValidationProfile>(section)`), a jej podsekcja `CorporateStandards` na listę `D2.Wcag.Standards.CorporateStandard`; każdy wpis trafia do katalogu przez `AddDocumentStandard`, potem `AddD2Wcag()`.

| Klucz | Znaczenie |
|---|---|
| `Standards` | klucze standardów stosowane, gdy żądanie nie wskaże innych; w `appsettings.json`: `wcag/2.1`, `firmowy/2.0` |
| `Selection` | zasady wyboru standardów w aplikacji. `Hidden`: standardy, których lista wyboru (`GET standards`) nie pokazuje – w `appsettings.json` `firmowy/1.9`, `style/1.0`, `hierarchia/1.0`; żądanie nadal może je wskazać wprost. `Implied[]`: standard (`Standard`) dołączany sam, gdy wśród wybranych jest standard o identyfikatorze z `When` – „Formatowanie z Galerii stylów” (`style/1.0`) zawsze przy standardzie pism firmowych, „Hierarchia treści” (`hierarchia/1.0`) zawsze przy standardzie firmowym albo WCAG. `Enabled: false` wyłącza obie zasady |
| `DefaultLanguage` | język wpisywany przy naprawie, gdy dokument go nie ma (domyślnie `pl-PL`) |
| `CorporateStandards[]` | kolejne wersje standardu pism firmowych opisane parametrami, bez zmian w kodzie: `Version`, `Name`, `Confirmed`, `Note`, `RequiredMetadataPhrase`, `RequiredMarginPt`, `MarginTolerancePt`, `EnforceA4Format`, `RequiredFontName`, `MinFontSizePt` (`null` wyłącza regułę). Ten sam `Version` co wbudowany (1.9) podmienia wbudowaną definicję. Domyślnie pusta lista; przykład wpisu poniżej |
| `Corporate20` | parametry standardu `firmowy/2.0` (bindowane na `D2.Wcag.Standards.CorporateStandard20Options`): `Layout` – układ dokumentu (`WithoutRegistrationData`, `WithRegistrationData`, `TitlePage`, `AddressField`; `null` = bez wyboru, dotychczasowe heurystyki), `Institution` – nazwa instytucji w tytule i autorze (`null` = „Example Company S. A.”), `RegistrationDataStyles` – style akapitu z danymi rejestrowymi (`null` = lista domyślna). Brak sekcji = standard wbudowany bez zmian. Układu nie wybiera się na ekranie |
| `StyleGallery` | parametry standardu `style/1.0` (bindowane na `D2.Wcag.Standards.StyleGalleryOptions`): `IgnoredProperties`, `AllowedStylesOutsideGallery`, `IncludeTables`, `IncludeHeadersAndFooters` i statusy reguł – opis w głównym README |
| `Cors:Origins` | adresy ekranu (domyślnie `http://localhost:4310`) |
| `Reports:LifetimeMinutes`, `Reports:MaxTotalMegabytes` | jak długo od ostatniego użycia (podgląd wystąpienia, pobranie raportu albo kopii z komentarzami odnawiają czas) i ile dokumentów API trzyma w pamięci na potrzeby podglądów wystąpień (domyślnie 480 min, 256 MB; gdy brakuje miejsca, wypadają raporty najdawniej używane); nic nie trafia na dysk ani do GCS |

Parametry WCAG (`CapsTextMinLetters`, `SuggestManualCheck`) zmienia się w kodzie, rejestrując `new WcagStandard(options)` przez `AddDocumentStandard` pod tym samym kluczem `wcag/2.1`.

## API

### `GET /api/wcag-documents/standards`

Standardy do wyboru na ekranie i domyślny zestaw API. Standardy ukryte (`Wcag:Selection:Hidden`) nie są zwracane; dołączane same (`Wcag:Selection:Implied`) dochodzą przy sprawdzaniu i są widoczne w wyniku (`standards[]`):

```json
{
  "standards": [
    { "key": "wcag/2.1", "id": "wcag", "version": "2.1", "name": "WCAG 2.1 AA (dokument Word)", "confirmed": true, "note": null },
    { "key": "firmowy/2.0", "id": "firmowy", "version": "2.0", "name": "Standard pism firmowych 2.0", "confirmed": true, "note": null }
  ],
  "default": [ "wcag/2.1", "firmowy/2.0" ]
}
```

### `GET /api/wcag-documents/wcag-criteria`

Macierz pokrycia kryteriów WCAG 2.1 (`id`, `name`, `level`, `coverage`: `Automatic` / `Partial` / `Manual`, `codes`, `note`), do raportu zgodności: które kryteria wynik bez zgłoszeń potwierdza, a które trzeba sprawdzić ręcznie.

### `POST /api/wcag-documents/validate` (`multipart/form-data`)

| Pole | Wartość |
|---|---|
| `file` | DOCX do 20 MB; format rozpoznawany po zawartości, nie po nazwie |
| `standards` | klucz „id/wersja”, pole powtarzane; pusto = domyślne z konfiguracji |
| `documentKind` | rodzaj dokumentu: `template` (szablon, domyślnie) albo `final` (dokument finalny – pozostałości szablonu są błędami `FIN-…`); inna wartość = `400` „Nieznany rodzaj dokumentu.”. Odpowiedź powtarza pole `documentKind` tylko wtedy, gdy żądanie je podało; eksport kopia z komentarzami ma wtedy wiersz „Rodzaj dokumentu: …”, a eksport raportu podaje rodzaj zawsze (bez pola: „szablon (domyślnie)”) (docs/contracts.md, pkt 13) |

```
curl -F "file=@samples/przyklad.docx" -F standards=wcag/2.1 -F standards=firmowy/2.0 http://localhost:5100/api/wcag-documents/validate
```

Pola ustawień (opcjonalne) żądania `validate`, te same co w `prepare` – przygotowanie wpisuje je do dokumentu, sprawdzanie porównuje z dokumentem (standard pism firmowych 2.0):

- `institution` – nazwa firmy, z którą porównywane są tytuł i autor, zamiast nazwy z konfiguracji (przy wielu spółkach nazwa różni się między dokumentami);
- `title` – oczekiwany tytuł dokumentu (z dopiskiem firmy albo bez); inny tytuł w pliku = błąd `TITLE_NOT_EXPECTED`;
- `footerText` – tekst, który ma być w stopce strony; brak = ostrzeżenie `FOOTER_TEXT_MISSING` (porównanie bez rozróżniania wielkości liter i odstępów).

Puste pole = bez tej kontroli: bez ustawień wynik (zgłoszenia, podsumowanie, wskaźnik) jest taki sam jak dotąd.

### `GET /api/wcag-documents/reports/{reportId}/findings/{index}/preview`

Podgląd jednego wystąpienia (`findings[index]` z wyniku walidacji) z raportu trzymanego w pamięci API: `page`, `pageCount`, `widthPx`, `heightPx`, `pageDataUri` (strona schematu JPEG z łososiową ramką wokół każdego prostokąta elementu, jako data URI), `zoomDataUri` (powiększony wycinek wokół pierwszej ramki; `null` dla zgłoszeń dotyczących całego dokumentu), `frames[]` (ramki w px) i `note`. `404` „Raport wygasł.” po upływie `Reports:LifetimeMinutes` od ostatniego użycia raportu, `400` dla pozycji spoza listy.

Schemat strony liczy aplikacja (akapity łamane w obszarze tekstu A4 z marginesami z sekcji, tabele jako siatka, obrazy jako ramki, nagłówek i stopka, przypisy na osobnej stronie). Nie odwzorowuje wiernie Worda, ale każdy element dostaje prostokąt pod tymi samymi numerami co `IssueLocation`, więc zaznaczenie trafia dokładnie w element, także w pojedynczą spację.

### `POST /api/wcag-documents/reports/{reportId}/score` (`application/json`, treść opcjonalna)

Wskaźnik i liczniki krytyczności raportu po odliczeniu wystąpień, które człowiek oznaczył w aplikacji jako zweryfikowane: `{ "verified": [indeksy z findings] }`. Zweryfikowane wystąpienie nie liczy się już jako błąd ani ostrzeżenie – kontrola, której wszystkie błędy zweryfikowano, liczy się jak kontrola bez zastrzeżeń (wagi kontroli i kontrole ręczne zostają bez zmian); zgłoszenie znika z licznika krytyczności, gdy zweryfikowano wszystkie jego wystąpienia. Odpowiedź: `verified` (liczba uwzględnionych wystąpień), `criticality`, `score` (jak w `validate`). Bez listy – wartości z raportu. Tę samą listę przyjmują `export` (pole `verified`: wskaźnik, zdanie wyniku, tabela krytyczności i priorytety raportu nie obejmują zweryfikowanych miejsc, raport mówi o tym wprost) oraz `commented-document` (treść opcjonalna `{ "verified": [...] }`: komentarz takiego wystąpienia zaczyna się od „Zweryfikowano ręcznie – ”).

Skoroszyty Excel mają ten sam punkt pod `api/wcag-workbooks/reports/{reportId}/score` (treść opcjonalna `{ "checkedManual": [id pytań checklisty], "verified": [indeksy z findings] }`; te same pola przyjmuje `export`): kryterium „do oceny ręcznej”, którego wszystkie pytania checklisty odhaczono i które nie ma już błędów ani ostrzeżeń, wchodzi do wskaźnika jako spełnione, a zgłoszenia zweryfikowane nie liczą się jako błąd ani ostrzeżenie. Kryteria „nie dotyczy” i „zależy od programu” zostają poza wskaźnikiem; pole `formula` dopisuje, ile odhaczeń i weryfikacji uwzględniono. Na ekranie checklista ma własną zakładkę „Ręczna ocena (odhaczone z wszystkich)”.

### `POST /api/wcag-documents/reports/{reportId}/export?format=docx|pdf` (`application/json`)

```json
{ "verified": [3, 7], "includePreviews": true, "reviewer": "Anna Nowak" }
```

Raport z automatycznej analizy do pobrania – układ w [docs/raport-uklad.md](../docs/raport-uklad.md). Strona 1: zdanie wyniku zbudowane z liczb (raport nie pisze „poprawny”, „zgodny” ani „spełnia”), wskaźnik automatyczny z zastrzeżeniem, tabela „Sprawdzany plik” (plik, rodzaj dokumentu, standardy, data, stan sprawdzenia ręcznego z nazwiskiem z `reviewer`), tabela „Zgłoszenia według krytyczności” (problemy i miejsca) i lista „Co poprawić w pierwszej kolejności”. Dalej: „Zgłoszenia” – karty w grupach Krytyczne / Wysokie / Średnie / Niskie, jedna karta na problem ze wszystkimi miejscami (numery jak na ekranie; miejsca z `verified` mają dopisek „sprawdzono ręcznie”), instrukcja naprawy jako lista numerowana i jeden wycinek schematu strony w karcie (gdy `includePreviews`, najwyżej 100); „Do sprawdzenia przez człowieka”; „Wynik według wymagań” (kontrole ze zgłoszeniami i stan kryteriów WCAG 2.1 z numerami zgłoszeń); „Zgłoszenia według miejsca”; załączniki A–C (kontrole bez uwag, metoda i rozbicie wskaźnika, legenda i słowniczek). Raport nie zawiera kodów reguł. `docx` ma wygląd standardu pism firmowych 2.0 (czcionki standardu z zamiennikiem Arial, marginesy 12,7 mm, tabele 1 pt, stopka „Strona: X z Y. Tytuł”, tytuł i autor z nazwą instytucji z `Wcag:Corporate20:Institution`) i sam przechodzi walidator biblioteki dla `wcag/2.1`, `hierarchia/1.0`, `style/1.0` i `firmowy/2.0` – poza regułami standardu 2.0, które reagują na cytowaną treść: znaczniki wariantów i dane rejestrowe (test `ReportLayoutTests`). `pdf` to ten sam dokument narysowany przez schematyczny renderer stron w trybie raportu (tekst zostaje tekstem; PDF bez znaczników struktury). `404` po wygaśnięciu raportu, `400` dla innego formatu.

### `POST /api/wcag-documents/fix` (`multipart/form-data`)

| Pole | Wartość |
|---|---|
| `file`, `standards`, `documentKind` | jak wyżej; naprawy pochodzą z tych samych standardów co reguły, a wyniki `before` i `after` są liczone dla podanego rodzaju dokumentu |
| `title`, `author`, `language` | opcjonalne; wpisywane do metadanych, gdy dokument ich nie ma (bez `title` tytułem staje się nazwa pliku; bez `language` język z profilu) |

Odpowiedź: `fileName` (nazwa poprawionego pliku), `changed`, `applied[]` (co zmieniono), `before` i `after` (wyniki jak z `validate`), `documentBase64` (poprawiony DOCX).

### `POST /api/wcag-documents/fix/file`

Te same pola co `fix`; odpowiedzią jest sam poprawiony plik (`application/vnd.openxmlformats-officedocument.wordprocessingml.document`, `Content-Disposition` z nazwą), liczba napraw w nagłówku `X-Applied-Fixes`.

```
curl -F "file=@samples/przyklad.docx" -F "title=Regulamin" -o poprawiony.docx -D - http://localhost:5100/api/wcag-documents/fix/file
```

### `POST /api/wcag-documents/prepare` (`multipart/form-data`)

„Przygotuj dokument”: kopia dokumentu Word `.docx` z tym, czego wymaga każdy plik, żeby nie powtarzać tego ręcznie. Każda zmiana jest osobną decyzją – polem żądania; bez pól wyboru plik wraca bez zmian:

| Pole | Znaczenie |
|---|---|
| `file` | dokument `.docx` |
| `institution` | nazwa firmy (spółki): autor dokumentu i dopisek w tytule; puste = `Wcag:Corporate20:Institution` |
| `title` | tytuł dokumentu wpisywany do właściwości pliku (z `metadata`); pusty = tytuł z pliku albo z jego nazwy |
| `footerText` | tekst dopisywany na początku stopki strony (z `footer`), np. nazwa spółki i adres |
| `gallery` | `true`: style Standardu pism firmowych 2.0 dołożone do Galerii stylów (jak w `style-gallery`; style z pliku zostają bez zmian) |
| `metadata` | `true`: tytuł z dopiskiem firmy, autor = firma, język dokumentu |
| `footer` | `true`: stopka z numerem strony, gdy jej brakuje, i tekst z `footerText` |
| `margins` | `true`: marginesy ze standardu |
| `justification` | `true`: wyrównanie do lewej zamiast wyjustowania |
| `tableHeaders` | `true`: pierwszy wiersz tabeli bez nagłówka oznaczony jako nagłówkowy |
| `tableRows` | `true`: wiersze tabel niedzielone między strony |
| `emptyHeadings` | `true`: styl nagłówka zdjęty z pustych akapitów |
| `lists` | `true`: akapity z ręcznym wypunktowaniem zamienione na listę |
| `altText` | `true`: tymczasowy tekst alternatywny („Obraz N”) dla obrazów bez opisu |

Odpowiedź: `fileName` (`<nazwa>_przygotowany.docx`), `standard`, `institution` (nazwa faktycznie użyta), `added`, `existing`, `styles[]` (bez `gallery`: zera i pusta lista), `changes[]` (jedno zdanie na zmianę; pusto, gdy plik miał już wszystko) i `documentBase64`. Dokument nie jest sprawdzany i nic nie zostaje w pamięci API; ponowne przygotowanie tego samego pliku niczego nie dubluje. Błędy jak w `style-gallery`.

### `POST /api/wcag-documents/style-gallery` (`multipart/form-data`)

Pole `file` – dokument Word `.docx`. Zwraca kopię dokumentu z dołożonymi stylami Standardu pism firmowych 2.0 („SUN …”) w Galerii stylów; style, które są w pliku, treść i formatowanie zostają bez zmian. Dokument nie jest sprawdzany i nic nie zostaje w pamięci API. Odpowiedź: `fileName` (`<nazwa>_galeria_stylow.docx`), `standard`, `added`, `existing`, `styles[]` (`name`, `kind`: `Paragraph` / `Character` / `Table`, `inGallery`, `action`: `Added` – dodany / `Existing` – był już w pliku) i `documentBase64`. `400` „Nie można przyjąć pliku.” (pusty, za duży, nie DOCX), `422` „Nie można przygotować pliku z Galerią stylów.” (szablon, plik z makrami, Strict Open XML, plik uszkodzony).

### `POST /api/wcag-documents/style-gallery/file`

To samo żądanie, w odpowiedzi od razu plik `.docx`; liczba stylów dodanych i tych, które już były w pliku, w nagłówkach `X-Styles-Added` i `X-Styles-Existing`.

### Odpowiedzi

| Kod | Kiedy |
|---|---|
| `200` + wynik | dokument sprawdzony; werdykt (także negatywny) jest w polu `status` |
| `400` | brak pliku, plik pusty lub za duży, nie jest DOCX, nieznany klucz standardu (szczegół wymienia znane) |
| `422` | plik wygląda na DOCX, ale nie da się go otworzyć (uszkodzony, zaszyfrowany) |

Błędy techniczne to `ProblemDetails` z polskim tytułem; nigdy nie udają wyniku walidacji.

### Wynik

```json
{
  "status": "Invalid",
  "summary": "6 błędów, 6 ostrzeżeń, 1 informacja.",
  "standards": [
    { "key": "wcag/2.1", "id": "wcag", "version": "2.1", "name": "WCAG 2.1 (dokument Word)", "confirmed": true, "note": null },
    { "key": "firmowy/1.9", "id": "firmowy", "version": "1.9", "name": "Standard pism firmowych 1.9", "confirmed": true, "note": null }
  ],
  "document": { "fileName": "przyklad.docx", "title": null, "author": "Jan Nowak", "language": "pl-PL", "paragraphs": 13, "headings": 0, "tables": 1, "images": 2 },
  "counts": { "errors": 6, "warnings": 6, "infos": 1 },
  "issues": [
    { "code": "IMAGE_MISSING_ALT_TEXT", "severity": "Error", "category": "Images", "message": "Obraz nr 2 („Obraz 1”) nie ma tekstu alternatywnego.", "standard": "wcag/2.1", "fixable": true },
    { "code": "INVALID_HYPERLINK", "severity": "Error", "category": "Hyperlinks", "message": "Hiperłącze nr 1 ma jako tekst sam adres „www.example.org”: czytnik ekranu odczyta go znak po znaku – zamiast adresu wpisz opis, dokąd prowadzi łącze (np. tytuł strony).", "standard": "wcag/2.1", "fixable": false },
    { "code": "INVALID_MARGINS", "severity": "Warning", "category": "Quality", "message": "Margines górny ma 70,9 pt, a wymagane jest 36 pt.", "standard": "firmowy/1.9", "fixable": true },
    { "code": "MANUAL_CHECK_SUGGESTED", "severity": "Info", "category": "Document", "message": "Zalecane jest ręczne sprawdzenie dostępności w Wordzie …", "standard": "wcag/2.1", "fixable": false }
  ],
  "outline": [ { "level": 1, "text": "Wstęp" }, { "level": 2, "text": "Zakres" } ],
  "wcag": { "summary": "2 kryteria spełnione, 3 niespełnione, 13 do przeglądu ręcznego.", "passed": 2, "failed": 3, "needsReview": 13, "notChecked": 0, "noFailures": false,
            "criteria": [ { "id": "2.4.2", "name": "Tytuł strony", "level": "A", "coverage": "Automatic", "status": "Failed", "codes": ["TITLE_MISSING", "TITLE_GENERIC"], "note": "…", "issues": [ { "code": "TITLE_MISSING", "…": "…" } ] } ] }
}
```

| Pole | Znaczenie |
|---|---|
| `status` | `Valid` albo `Invalid`: niepoprawny, gdy jest choć jeden błąd; ostrzeżenia i informacje nie zmieniają werdyktu |
| `standards[]` | według czego sprawdzono; `confirmed: false` = wersja robocza, parametry do potwierdzenia (ekran pokazuje plakietkę) |
| `issues[]` | `code` (stały, lista w [README biblioteki](../README.md#zgłoszenia)), `label` (nazwa po polsku), `severity` (`Error`, `Warning`, `Info`), `category`, `message` po polsku, `standard` (klucz), `fixable` (czy `fix` z tymi standardami to usunie) |
| `document` | metadane i liczniki z dokumentu |
| `outline` | nagłówki w kolejności występowania, do pokazania struktury |
| `wcag` | raport zgodności z WCAG 2.1 (`summary`, `passed`, `failed`, `needsReview`, `notChecked`, `noFailures`, `criteria[]` ze stanem `Passed` / `Failed` / `NeedsReview` / `NotChecked` i zgłoszeniami kryterium); `null`, gdy `wcag/2.1` nie był wśród standardów |
| `reportId` | identyfikator raportu w pamięci API do podglądów wystąpień |
| `summaryTable[]` | tabela podsumowania: `standard`, `standardName`, `section`, `rows[]` (`id`, `name`, `status`: `Passed` / `Error` / `Warning` / `Info` / `ManualReview`, `details[]` z `code`, `message`, `occurrences`, `note`) |
| `findings[]` | każde wystąpienie zgłoszenia osobno: `index`, `code`, `label` (nazwa po polsku z `IssueLabels`), `severity`, `category`, `standard`, `message`, `fixable`, `criteria[]`, `location` (`key`, `kind`, `story`, `index`, `subIndex`, `snippet`; `null` = cały dokument), `occurrence`/`occurrenceCount` |

### Audyt skoroszytów Excel – `api/wcag-workbooks`

Osobny kontroler (`Controllers/WcagWorkbooksController.cs`) i katalog `Workbooks/` (serwis, kontrakty, magazyn raportów, zapis raportu DOCX); ścieżka Word się nie zmienia. Raport nigdy nie stwierdza zgodności: najmocniejsze zdanie to „Nie wykryto automatycznie niezgodności. N kryteriów wymaga oceny ręcznej (w całości lub w części).”, a `disclaimer` zawsze brzmi „Wynik automatyczny nie potwierdza zgodności z WCAG”. Raport do pobrania ma układ wspólny z raportem Word ([docs/raport-uklad.md](../docs/raport-uklad.md)): strona 1 ze zdaniem podsumowania, zastrzeżeniem, wskaźnikiem i listą „Co poprawić w pierwszej kolejności”, karty zgłoszeń według krytyczności, checklista, kryteria ze zgłoszeniami, zgłoszenia według arkusza oraz załączniki (pełna macierz kryteriów, metoda, legenda z indeksem kodów reguł); zastrzeżenie stoi też w stopce każdej strony.

| Endpoint | Opis |
|---|---|
| `POST validate` (`multipart/form-data`: `file`, `wcagVersion` = `2.2` domyślnie albo `2.1`) | audyt `.xlsx` / `.xlsm` do 20 MB, rozpoznanie po zawartości. Odpowiedź: `reportId`, `file`, `profile`, `summary`, `disclaimer`, `counts` (`errors`, `warnings`, `needsReview`, `info`, `manualChecks`), `workbook`, `findings[]` (waga i typ kontroli z etykietą, `wcag[]` z nazwą i adresem Understanding WCAG, `location` z `display` w notacji Excela, `evidence[]`, `bestPractice`, `moreCount`), `manualChecks[]`, `criteria[]` (status, uzasadnienie, `softwareDependent`), `sheets[]` |
| `GET criteria?version=2.2` | katalog kryteriów A i AA z zastosowaniem do arkuszy, bez pliku |
| `POST reports/{reportId}/export?format=docx\|pdf` (JSON opcjonalny: `{ "checkedManual": [ids] }`) | raport `<nazwa>_raport.docx` / `.pdf` (DOCX przechodzi walidator biblioteki dla `wcag/2.1`, `hierarchia/1.0`, `style/1.0` i `firmowy/2.0` – test `ReportLayoutTests`; PDF przez `ReportPdfWriter.FromDocx`); 404 po wygaśnięciu raportu |

Odrzucenia (`ProblemDetails`): `400` – plik pusty / za duży (teksty jak dla Word), dokument Word („Wybrano typ pliku Excel, a przesłany plik to dokument Word (.docx). Dodaj plik .xlsx albo zmień typ pliku na Word.”), inny format („Format nieobsługiwany: …”), nieznana wersja WCAG; `422` – skoroszyt zaszyfrowany, uszkodzony, przekraczający limity (np. bomba ZIP) albo czas analizy.

```
curl -F "file=@tests/fixtures/xlsx/structure.xlsx" -F wcagVersion=2.2 http://localhost:5100/api/wcag-workbooks/validate
```

## Frontend

Jeden ekran w stylu produkcyjnego walidatora (pomarańczowy tytuł, indygo etykiety, białe karty sekcji), w trzech krokach.

1. **Wczytanie**: lista standardów z katalogu API (domyślne zaznaczone, wersje robocze oznaczone; bez zaznaczenia nie da się wybrać pliku) i plik DOCX: strefa „Przeciągnij i upuść tutaj” albo „⊕ Wybierz plik”. Analiza startuje od razu. Nad standardami jest sekcja „Typ pliku” z kafelkami Word (domyślny) / Excel / PDF („Dostępne niebawem”, niewybieralny); konfiguracja typów w `src/app/core/file-types.ts`. Word działa jak opisano wyżej. Excel pokazuje zamiast standardów Word jedną wymaganą pozycję „WCAG (arkusz Excel)” z wyborem wersji (2.2 AA domyślnie / 2.1 AA) i pole „Plik arkusza (*.xlsx)”; plik niezgodny z typem nie jest wysyłany (komunikat przy polu), a poprawny `.xlsx` idzie do `api/wcag-workbooks/validate` z wybraną wersją („Analiza skoroszytu…”). Odrzucenie z serwera (np. dokument Word zapisany jako `.xlsx`, plik zaszyfrowany) pojawia się przy polu pliku, formularz zostaje, fokus wraca na „Wybierz plik”.
   **Raport Excel** (`src/app/features/xlsx-results/`, `app-xlsx-report`): nagłówek „Raport: {plik}” (dostaje fokus) z profilem, liczbami błędów / ostrzeżeń / do weryfikacji / informacji i zdaniem z API; „Pobierz raport (docx)”, „(pdf)” i „Sprawdź kolejny”; zgłoszenia z miejscem w notacji Excela, wagą (znak + tekst), typem kontroli, kryterium z łączem do Understanding WCAG (nowa karta), dowodem, instrukcją naprawy i „+N kolejnych”, grupowane po arkuszu (najpierw „Skoroszyt”) albo po kryterium, dobre praktyki osobno z etykietą „dobra praktyka, nie wymóg WCAG”, po 20 z „Pokaż kolejne”; macierz kryteriów z czterema statusami (znak + tekst; „Brak wykrytych problemów” neutralnie szary, nie zielony) i oznaczeniem zależnych od oprogramowania; checklista oceny ręcznej z licznikiem „Odhaczono X z N” (nie zmienia statusów, trafia do eksportu); stała stopka „Wynik automatyczny nie potwierdza zgodności z WCAG”. Kolory widoku są w `xlsx-report.colors.ts` z testem kontrastu.
2. **Analiza**: API waliduje wybranymi standardami i zapamiętuje dokument w pamięci na czas podglądów.
3. **Raport** z werdyktem jednym zdaniem, faktami (standardy, dokument), przyciskami „Pobierz raport (docx)” i „Sprawdź kolejny” obok siebie oraz zakładkami:
   - **Podsumowanie**: wskaźnik automatyczny i liczniki zgłoszeń według krytyczności.
   - **Standardy** (tylko Word): zakładki drugiego poziomu – pierwsza, domyślnie wybrana „Wszystkie” (wszystkie bloki jeden pod drugim), potem po jednej na każdy standard (jeden standard naraz, bez przewijania przez pozostałe) i na końcu „WCAG 2.1 – kryteria” (kontrole WCAG noszą tu nazwę „WCAG 2.1 – kontrole”, żeby oba widoki się nie myliły). Dla wybranego standardu blok z pomarańczowym paskiem (jak „Standard WCAG”; kliknięcie paska zwija i rozwija blok), a w nim zawsze rozwinięte sekcje z szarym paskiem tytułu i liczbą błędów/ostrzeżeń/kontroli ręcznych (WCAG: Dokument, Struktura, Tekst, Obrazy, Tabele, Łącza, Formularze, Weryfikacja ręczna; standard firmowy: jedna sekcja). Każda sekcja to tabela „Status | Kontrola | Szczegóły”: status jako kolorowe słowo `Zatwierdzono` / `Błąd` / `Ostrzeżenie` / `Informacja` / `Ręczna weryfikacja`, szczegóły jako „Kod X – komunikat (n wystąpień)”. Osobny blok „WCAG 2.1 – kryteria” z tabelą kryteriów i strukturą nagłówków.
   - **Zgłoszenia**: po lewej lista wystąpień (numer, waga, krytyczność skrótem C / H / M / L z pełną nazwą w podpowiedzi, kod, numer wystąpienia, fragment tekstu), po 30 na stronę ze stronicowaniem; kliknięcie zaznacza wiersz. Po prawej szczegóły w sekcjach z etykietami „Opis”, „Jak naprawić”, „Informacje” i „Podgląd”: komunikat, standard, kryteria WCAG, kategoria, miejsce (rodzaj elementu, historia, fragment, numer wystąpienia), stan weryfikacji z małym przyciskiem „Oznacz jako zweryfikowane” / „Cofnij weryfikację”, a pod nim podgląd dociągany z API: powiększony wycinek i cała strona schematu z łososiową ramką dokładnie wokół elementu. Zweryfikowane pozycje mają zielony znacznik na liście; licznik w zakładce maleje z każdą weryfikacją („Zgłoszenia (1680 z 1681)”). Nad listą, pod nagłówkiem „Lista zgłoszeń”, jest wyszukiwarka (tytuł, komunikat, kod, fragment, miejsce), a ikona filtra obok niej pokazuje filtry: rodzaj zgłoszenia (np. tylko „Obraz bez tekstu alternatywnego”, z liczbą wystąpień), krytyczność i stan weryfikacji; stronicowanie i „Poprzedni / Następny” chodzą po przefiltrowanej liście; stan jest pamiętany w przeglądarce per raport i trafia do raportu DOCX.

**Przygotuj dokument** (tylko Word): w sekcji „Co zrobić z plikiem” wybór „Przygotuj dokument” chowa standardy i rodzaj dokumentu. Ustawienia są schowane pod przyciskiem „Ustawienia…” przy nagłówku sekcji (to odstępstwa od domyślnych) i mają w obu trybach te same trzy pola – nazwę firmy, tytuł dokumentu i tekst stopki: przygotowanie wpisuje je do dokumentu, sprawdzanie porównuje z dokumentem (pola `institution`, `title`, `footerText` żądania `validate`). W trybie przygotowania dochodzą pola wyboru – każda zmiana osobno, nic nie jest robione bez zaznaczenia: Galeria stylów, metadane i stopka (domyślnie zaznaczone) oraz marginesy, wyrównanie do lewej, wiersz nagłówkowy tabel, niepodzielne wiersze, puste nagłówki, listy i tymczasowy tekst alternatywny (domyślnie odznaczone); ustawienia poza tytułem są pamiętane w przeglądarce. Wczytany plik idzie do `prepare`, a po chwili pojawia się panel „Dokument jest przygotowany” z przyciskami „Pobierz plik” i „Sprawdź przygotowany plik” (zwykły raport dla kopii – co zostało do poprawienia ręcznie), listą zmian i tabelą stylów (gdy zaznaczono Galerię). Odmowa (np. szablon `.dotx`) pokazuje się jako komunikat przy polu pliku.

Automatyczna naprawa i raport PDF są dostępne w API (`fix`, `export?format=pdf`), ale ekran ich nie pokazuje.

## Testy

```
dotnet test examples/D2.Wcag.Examples.sln     # API, kilka sekund
cd examples/ui && npm test                    # komponenty (Vitest + jsdom, axe-core; limit czasu testu w vitest-base.config.ts)
```
