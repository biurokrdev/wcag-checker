# Krytyczność zgłoszeń i wskaźnik automatyczny

Dokument do akceptacji przez właściciela standardu. Opisuje dwie rzeczy, które biblioteka dodaje do wyniku walidacji
dokumentu Word i audytu skoroszytu Excel:

1. **krytyczność** każdego zgłoszenia: krytyczny / wysoki / średni / niski,
2. **wskaźnik automatyczny 0–100** ważony krytycznością, z rozbiciem, które tłumaczy liczbę.

Tabele „kod → krytyczność” na końcu są generowane z kodu (test `CriticalityDocTests`); część opisową utrzymuje się ręcznie.

## 1. Poziomy krytyczności

| Poziom | Kiedy | Waga we wskaźniku |
|---|---|---|
| **krytyczny** | Problem odcina od treści albo od obsługi (obraz bez tekstu alternatywnego, tabela bez nagłówków, brak języka albo tytułu dokumentu, tekst niewidoczny, kontrolka bez nazwy) albo psuje treść pisma (niedomknięty wariant). | 4 |
| **wysoki** | Poważna bariera, przy której treść pozostaje dostępna (za mały kontrast, pusty nagłówek, lista wpisana ręcznie), albo naruszenie wymaganej (WYMAGANE) reguły układu, typografii lub zapisu standardu firmowego. | 3 |
| **średni** | Zalecenie albo usterka, którą warto poprawić: każde ostrzeżenie. | 2 |
| **niski** | Informacja, dobra praktyka, sygnał o niskiej pewności. | 1 |

Wagi: krytyczny 4, wysoki 3, średni 2, niski 1 (stałe `Criticalities.*Weight` – jedno miejsce dla Worda i Excela).

Krytyczność nie zastępuje wagi zgłoszenia (błąd / ostrzeżenie / informacja), tylko ją uszczegóławia. Obowiązuje stała
zależność, pilnowana testami: **błąd jest krytyczny albo wysoki, ostrzeżenie – średnie, informacja – niska**
(w Excelu także „do weryfikacji” – niska).

## 2. Jak krytyczność wynika z danych

Krytyczność nie jest wpisana przy regule. Wynika z tego, co zgłoszenie już niesie; odstępstwa są w jednej tabeli wyjątków
na moduł.

### Dokument Word (`IssueCriticalities`, `src/D2.Wcag/Results/IssueCriticality.cs`)

Reguła domyślna:

| Zgłoszenie | Krytyczność |
|---|---|
| błąd przy kryterium WCAG poziomu A **albo** przy wymaganiu ze statusem WYMAGANE | krytyczny |
| pozostałe błędy (tylko kryteria AA albo bez kryterium) | wysoki |
| ostrzeżenie | średni |
| informacja | niski |

Kryteria WCAG kodu pochodzą z macierzy `WcagStandard.Criteria` (te same, które API zwraca w polu `criteria` zgłoszenia),
status – ze zgłoszenia (deskryptor reguły albo statusy standardu).

Tabela wyjątków (`IssueCriticalities.Exceptions`, kod → krytyczność + powód) dotyczy **wyłącznie błędów** i może wskazać
tylko poziom krytyczny albo wysoki. Powód istnienia tabeli: reguła domyślna oznaczyłaby jako krytyczny prawie każdy błąd
standardu pism firmowych 2.0 (wszystkie mają status WYMAGANE), więc poziom „krytyczny” przestałby cokolwiek mówić.
Przyjęta zasada przeglądu:

- **w dół, do „wysoki”**: wymagane reguły układu, typografii, wyglądu tabel, stopki i zapisu wariantów standardu 2.0;
  wymagane reguły standardów „Hierarchia treści” i „Formatowanie z Galerii stylów”; usterki struktury WCAG poziomu A,
  przy których treść pozostaje czytelna (pusty nagłówek, lista wpisana ręcznie, pojedyncze zepsute łącze, pusta komórka
  w istniejącym wierszu nagłówkowym);
- **w górę, do „krytyczny”**: biały tekst bez tła (`HIDDEN_TEXT_LOW_CONTRAST`) – kryterium ma poziom AA, ale tekst jest
  niewidoczny;
- **bez zmian (krytyczny z reguły domyślnej)**: brak tekstu alternatywnego, tabela bez wiersza nagłówkowego, niepoprawna
  struktura tabeli, brak tytułu, brak albo zły kod języka, nieczytelny plik, brak treści strukturalnej, niedomknięty
  albo przecięty wariant (`VARIANT_MARKER_UNBALANCED` – z takiego szablonu powstaje pismo o błędnej treści).

Do decyzji właściciela standardu:

- **Dane rejestrowe.** Brak danych rejestrowych albo dane w złym miejscu (`F20-REGISTRATION-DATA-PLACEMENT`) ma w regule
  status WARUNKOWE, czyli wagę informacji i krytyczność niską. Jeżeli brak danych rejestrowych ma być problemem
  krytycznym (wymóg prawny), trzeba zmienić status reguły na WYMAGANE – wtedy domyślnie będzie krytyczny. Tabela
  wyjątków celowo nie podnosi informacji do błędu.
- **Tytuł i autor z nazwą instytucji** (`TITLE_SUFFIX_INVALID`, `AUTHOR_NOT_INSTITUTION`, `TITLE_PHRASE_MISSING`) są
  błędami bez statusu WYMAGANE, więc mają poziom wysoki. Jeżeli to wymóg tożsamości, wystarczy wpis w tabeli wyjątków.

### Skoroszyt Excel (`XlsxCriticalities`, `src/D2.Wcag/Xlsx/XlsxCriticality.cs`)

Reguła domyślna:

| Zgłoszenie | Krytyczność |
|---|---|
| błąd (kontrola automatyczna) przy kryterium poziomu A | krytyczny |
| błąd przy kryterium poziomu AA | wysoki |
| ostrzeżenie (heurystyka o wysokiej pewności) | średni |
| do weryfikacji (heurystyka o niższej pewności) | niski |
| informacja, dobra praktyka spoza WCAG | niski |

„Do weryfikacji” jest niskie, a nie średnie, bo narzędzie samo nie przesądza, że problem istnieje: to sygnał do
obejrzenia. Gdyby miało poziom średni, niepewne trafienia stałyby na równi z prawdopodobnymi (ostrzeżeniami).

Waga zgłoszeń Excela już wynika z typu kontroli i poziomu kryterium, dlatego tabela wyjątków (`XlsxCriticalities.Exceptions`)
ma jeden wpis: wykres bez opisu alternatywnego (`XL-CHART-ALT`) jest wysoki, nie krytyczny, bo dane wykresu są zwykle
w komórkach arkusza.

### Nowe reguły

Nowy kod nie wymaga żadnego wpisu: dostaje krytyczność z reguły domyślnej. Wpis w tabeli wyjątków dodaje się tylko wtedy,
gdy domyślny poziom jest nietrafny, zawsze z jednozdaniowym powodem. Po dodaniu reguły albo wyjątku tabele poniżej
regeneruje polecenie `UPDATE_SNAPSHOTS=1 dotnet test tests/D2.Wcag.Tests`; bez tego test `CriticalityDocTests` pada.

### Kolejność listy zgłoszeń

Kolejność zgłoszeń w wyniku się nie zmieniła: Word – waga (błędy, ostrzeżenia, informacje), kategoria, kod; Excel – waga,
miejsce, kod. Ponieważ krytyczność rośnie razem z wagą, lista jest już uporządkowana od najpoważniejszych; jedyna różnica
to przemieszanie poziomów krytycznego i wysokiego wśród błędów. Sortowania po krytyczności w obrębie błędów nie
wprowadzono, bo zmieniłoby numery wystąpień (`findings[].index`), po których działają podglądy, oznaczenia „zweryfikowano”
i eksport. To zmiana do rozważenia osobno.

## 3. Wskaźnik automatyczny

### Czym jest, a czym nie jest

Wskaźnik to liczba 0–100: **ważony udział kontroli automatycznych, które nie zgłosiły zastrzeżeń**. Nazwy:

- Word: „Wskaźnik zgodności z wybranymi standardami (automatyczny)”,
- Excel: „Wskaźnik automatyczny” (raport Excela nigdy nie używa słowa „zgodny”).

Przy każdej prezentacji wskaźnika (ekran, eksport DOCX/PDF, odpowiedź API) stoi zastrzeżenie:

> Wskaźnik automatyczny – nie potwierdza zgodności. Zgodność z WCAG wymaga spełnienia wszystkich kryteriów poziomu A i AA oraz oceny ręcznej.

Uzasadnienie zastrzeżenia:

- Zgodność z WCAG jest zero-jedynkowa dla każdego kryterium: strona albo dokument spełnia kryterium albo nie. Nie istnieje
  „zgodność w 80%”, a jedno niespełnione kryterium poziomu A lub AA oznacza brak zgodności.
- Automat sprawdza tylko część wymagań. Kontrole ręczne (sens tekstów alternatywnych, kolejność czytania, użycie koloru…)
  są poza wskaźnikiem, więc 100 oznacza wyłącznie „automat niczego nie zgłosił”.
- **Wskaźnik nie ma progu zaliczenia.** Zasłyszana reguła „audytorzy dopuszczają 20% niezgodności” nie ma potwierdzenia
  w WCAG ani w przepisach o dostępności cyfrowej i nie została tu zaimplementowana. Wskaźnik służy do porównania kolejnych
  wersji tego samego dokumentu i do ustalenia kolejności poprawek, nie do orzekania o zgodności.

### Wzór

```
wskaźnik = round(100 × Σ (waga × wynik) / Σ waga)
```

Suma po pozycjach policzonych; połówki zaokrąglane w górę. Dwa zabezpieczenia:

- brak policzonych pozycji → wartość `null`, na ekranie „brak danych” (nigdy 100),
- 100 jest zarezerwowane dla sytuacji bez ostrzeżeń i błędów: wynik, który z ostrzeżeniem albo błędem zaokrągliłby się
  do 100, to 99.

### Word: pozycjami są kontrole standardów

Pozycje to wiersze tabeli podsumowania (`IDocumentStandard.Checks`) każdego wybranego standardu.

| Stan kontroli | Wynik |
|---|---|
| bez zgłoszeń albo same informacje („Zatwierdzono”, „Informacja”) | 1 |
| tylko ostrzeżenia | 0,5 |
| błąd | 0 |
| ręczna weryfikacja | poza wskaźnikiem |

Waga kontroli to waga jej **krytyczności nominalnej**: najwyższej krytyczności, jaką mogą dać kody tej kontroli w tym
standardzie (waga i status nominalne kodu: deskryptor reguły → statusy standardu → waga nadawana przez regułę wbudowaną).
Przykład: kontrola „Tytuł dokumentu w metadanych” ma kody `TITLE_MISSING` (błąd, poziom A → krytyczny) i `TITLE_GENERIC`
(ostrzeżenie), więc waży 4; gdy zgłoszono tylko `TITLE_GENERIC`, wynik to 0,5.

Przypadki szczególne:

- standard bez zadeklarowanych kontroli (np. „Hierarchia treści”) jest liczony po kodach swoich reguł – każda reguła
  jest pozycją;
- zgłoszenie o kodzie spoza kontroli standardu (wiersz „Inne” w podsumowaniu) jest osobną pozycją, jeśli jest błędem albo
  ostrzeżeniem – żeby nie zniknęło ze wskaźnika; sama informacja (np. „Zalecane sprawdzenie ręczne”) pozycją nie jest;
- kod nieznany (własny standard bez deskryptora) jest ważony ostrożnie jak błąd;
- wskaźnik łączny to jedna pula kontroli wszystkich wybranych standardów, a nie średnia ze wskaźników standardów
  (standard z dwiema kontrolami nie waży tyle co standard z dwudziestoma).

Przykład – `samples/przyklad_pismo_niezgodne.docx`, standardy WCAG 2.1 + firmowy 2.0:

| Część | Policzone | Bez problemów | Ostrzeżenie | Błąd | Pominięte (ręczne) | Suma wag | Wskaźnik |
|---|---|---|---|---|---|---|---|
| WCAG 2.1 AA | 24 | 6 | 11 | 7 | 8 | 27 z 65 | 42 |
| Standard pism firmowych 2.0 | 23 | 1 | 5 | 17 | 6 | 9 z 68 | 13 |
| **Łącznie** | 47 | 7 | 16 | 24 | 14 | 36 z 133 | **27** |

Rachunek dla WCAG: 6 kontroli bez problemów ma wagi 4+2+2+1+4+1 = 14; 11 kontroli z ostrzeżeniem ma wagi
4+2+2+2+2+2+2+4+2+2+2 = 26, czyli 13 punktów; 7 kontroli z błędem (wagi 4+3+3+4+4+4+3 = 25) daje 0. Razem
(14 + 13) / (14 + 26 + 25) = 27/65 = 41,5 → 42. Łącznie 36/133 = 27,07 → 27. Sam WCAG 2.1: 42. Plik
`przyklad_pismo_zgodne.docx` w obu standardach: 100 (47 kontroli bez problemów, 14 ręcznych poza wskaźnikiem).

### Excel: pozycjami są kryteria WCAG profilu

| Status kryterium | Wynik |
|---|---|
| Brak wykrytych problemów | 1 |
| Do oceny ręcznej, a jest ostrzeżenie (heurystyka o wysokiej pewności) | 0,5 |
| Niespełnione | 0 |
| Do oceny ręcznej bez ostrzeżenia (także z samymi pozycjami „do weryfikacji”), Nie dotyczy, Zależy od programu | poza wskaźnikiem |

Waga: kryterium poziomu A – 4, poziomu AA – 3 (jak krytyczny i wysoki).

Dlaczego ostrzeżenie liczy się za 0,5, a „do weryfikacji” wcale: ostrzeżenie to prawdopodobny problem (pewność heurystyki
powyżej progu profilu), więc traktujemy je jak ostrzeżenie w Wordzie. „Do weryfikacji” to trafienie o niższej pewności –
narzędzie nie ma zdania, więc kryterium zachowuje się jak każde inne „Do oceny ręcznej”: nie podnosi i nie obniża
wskaźnika.

Przykład – `samples/przyklad_arkusz_niezgodny.xlsx`, profil WCAG 2.2 AA:

| Wynik | Kryteria | Wagi | Punkty |
|---|---|---|---|
| Niespełnione (0) | 1.1.1, 2.4.2, 4.1.2 | 4+4+4 = 12 | 0 |
| Ostrzeżenie (0,5) | 1.3.1, 1.4.1, 1.4.3, 1.4.11, 2.4.6, 3.3.1 | 4+4+3+3+3+4 = 21 | 10,5 |
| Brak wykrytych problemów (1) | – | 0 | 0 |
| Poza wskaźnikiem | 46 kryteriów | – | – |

Wskaźnik automatyczny: 10,5 / 33 = 31,8 → **32 na 100** (policzono 9 z 55 kryteriów). Plik
`przyklad_arkusz_zgodny.xlsx`: 100 na 100, ale policzono tylko 2 kryteria (1.4.1 i 2.4.2), a 53 są poza wskaźnikiem –
dlatego rozbicie „Jak to policzono” jest pokazywane razem z liczbą.

### Znane ograniczenia modelu

- Wskaźnik liczy kontrole, nie wystąpienia: jeden obraz bez opisu i sto obrazów bez opisu dają ten sam wynik kontroli.
- Im mniej kontroli automatycznych dało się wykonać, tym mniej mówi liczba (patrz arkusz „zgodny” wyżej).
- Standardy różnią się liczbą kontroli, więc dodanie standardu do profilu zmienia wskaźnik łączny także wtedy, gdy
  dokument się nie zmienił.

## 4. Gdzie to widać

- **Biblioteka**: `WcagIssue.Criticality`, `WcagValidationResult.CriticalityCounts` i `.Score`; `XlsxFinding.Criticality`,
  `XlsxAuditResult.CriticalityCounts` i `.Score` (`AutomaticScore` → `Parts` → `Items`).
- **API**: pola `criticality` / `criticalityLabel` przy zgłoszeniach i szczegółach podsumowania, liczniki `criticality`
  i obiekt `score` w odpowiedzi – patrz `docs/contracts.md` i `docs/xlsx-contracts.md`.
- **Eksport**: raport DOCX/PDF podaje wartość wskaźnika z zastrzeżeniem na stronie 1, rozbicie i sposób liczenia
  w załączniku B, a zgłoszenia jako karty w grupach według krytyczności (`docs/raport-uklad.md`); komentarze
  w dokumencie Word mają dopisek „poziom krytyczności: …”.
- **Ekran**: blok wskaźnika u góry zakładki „Podsumowanie”, liczniki krytyczności, odznaka krytyczności na liście
  i w szczegółach zgłoszenia (zawsze tekstem, nie samym kolorem).

<!-- BEGIN GENERATED: criticality (UPDATE_SNAPSHOTS=1 dotnet test) -->

## Tabele krytyczności (generowane)

„Waga” i „Status” to wartości nominalne kodu w danym standardzie (najwyższa waga, z jaką reguła go zgłasza). „Źródło”: *domyślna* – reguła wyprowadzania z danych; *wyjątek* – wpis w tabeli wyjątków (dotyczy tylko błędów). Ten sam kod zgłoszony z niższą wagą ma krytyczność z reguły domyślnej: ostrzeżenie – średni, informacja – niski.

### Dokumenty Word

#### WCAG 2.1 AA (dokument Word) (`wcag/2.1`)

| Kod | Zgłoszenie | Waga | Status | Kryteria WCAG | Krytyczność | Źródło | Uzasadnienie |
|---|---|---|---|---|---|---|---|
| `INVALID_DOCUMENT` | Nieczytelny plik DOCX | błąd | – | 4.1.1 (A) | **krytyczny** | domyślna | Błąd przy kryterium WCAG poziomu A. |
| `TITLE_MISSING` | Brak tytułu dokumentu | błąd | – | 2.4.2 (A) | **krytyczny** | domyślna | Błąd przy kryterium WCAG poziomu A. |
| `TITLE_GENERIC` | Tytuł dokumentu nic nie mówi | ostrzeżenie | – | 2.4.2 (A) | **średni** | domyślna | Ostrzeżenie. |
| `AUTHOR_MISSING` | Brak autora dokumentu | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `LANGUAGE_MISSING` | Brak języka dokumentu | błąd | – | 3.1.1 (A) | **krytyczny** | domyślna | Błąd przy kryterium WCAG poziomu A. |
| `LANGUAGE_INVALID` | Niepoprawny kod języka | błąd | – | 3.1.1 (A) | **krytyczny** | domyślna | Błąd przy kryterium WCAG poziomu A. |
| `TRACKED_CHANGES_PRESENT` | Nieprzyjęte zmiany śledzone | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `COMMENTS_PRESENT` | Komentarze w dokumencie | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `DOCUMENT_MISSING_SECTIONS` | Brak ustawień sekcji | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `FOOTER_MISSING` | Brak stopki i nagłówka strony | ostrzeżenie | – | 2.4.5 (AA) | **średni** | domyślna | Ostrzeżenie. |
| `PAGE_NUMBERS_MISSING` | Brak numeru strony | ostrzeżenie | – | 2.4.5 (AA) | **średni** | domyślna | Ostrzeżenie. |
| `TOC_MISSING` | Brak spisu treści | informacja | – | 2.4.5 (AA) | **niski** | domyślna | Informacja. |
| `EMPTY_HEADING` | Pusty nagłówek | błąd | – | 1.3.1 (A), 2.4.6 (AA) | **wysoki** | wyjątek | Pusty nagłówek myli nawigację po nagłówkach, ale nie odcina od żadnej treści. |
| `HEADING_LEVEL_SKIPPED` | Pominięty poziom nagłówka | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `HEADING_TOO_LONG` | Za długi nagłówek | ostrzeżenie | – | 1.3.1 (A), 2.4.6 (AA) | **średni** | domyślna | Ostrzeżenie. |
| `CONTENT_BEFORE_HEADING` | Treść przed pierwszym nagłówkiem | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `UNCLEAR_READING_ORDER` | Brak nagłówków w dokumencie | ostrzeżenie | – | 1.3.2 (A) | **średni** | domyślna | Ostrzeżenie. |
| `FAKE_HEADING` | Nagłówek zrobiony formatowaniem | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `FLOATING_ELEMENTS_PRESENT` | Elementy pływające poza kolejnością odczytu | ostrzeżenie | – | 1.3.2 (A) | **średni** | domyślna | Ostrzeżenie. |
| `UNSTRUCTURED_CONTENT` | Brak treści strukturalnej | błąd | – | 1.3.1 (A) | **krytyczny** | domyślna | Błąd przy kryterium WCAG poziomu A. |
| `MANUAL_TABS` | Układ zrobiony tabulatorami | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `REPEATED_BLANKS` | Odstępy zrobione pustymi znakami | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `LIST_MISSING_SEMANTIC` | Lista zrobiona ręcznie | błąd | – | 1.3.1 (A) | **wysoki** | wyjątek | Lista wpisana ręcznie traci strukturę, ale jej tekst pozostaje w pełni czytelny. |
| `HIDDEN_TEXT_LOW_CONTRAST` | Biały tekst bez tła | błąd | – | 1.4.3 (AA) | **krytyczny** | wyjątek | Biały tekst bez tła jest niewidoczny – treść jest niedostępna dla wszystkich widzących odbiorców. |
| `TEXT_LOW_CONTRAST` | Za mały kontrast tekstu | błąd | – | 1.4.3 (AA) | **wysoki** | domyślna | Błąd przy kryterium WCAG poziomu AA. |
| `CAPS_TEXT_PRESENT` | Tekst wielkimi literami | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `JUSTIFIED_TEXT` | Tekst wyjustowany | informacja | – | 1.4.8 (AAA) | **niski** | domyślna | Informacja. |
| `IMAGE_MISSING_ALT_TEXT` | Obraz bez tekstu alternatywnego | błąd | – | 1.1.1 (A) | **krytyczny** | domyślna | Błąd przy kryterium WCAG poziomu A. |
| `IMAGE_ALT_TEXT_PLACEHOLDER` | Tymczasowy tekst alternatywny obrazu | ostrzeżenie | – | 1.1.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `TABLE_MISSING_HEADERS` | Tabela bez wiersza nagłówkowego | błąd | – | 1.3.1 (A) | **krytyczny** | domyślna | Błąd przy kryterium WCAG poziomu A. |
| `TABLE_HEADER_CELL_EMPTY` | Pusta komórka w nagłówku tabeli | błąd | – | 1.3.1 (A) | **wysoki** | wyjątek | Wiersz nagłówkowy istnieje; brakuje opisu jednej kolumny, a nie całej struktury tabeli. |
| `TABLE_STRUCTURE_INVALID` | Niepoprawna struktura tabeli | błąd | – | 1.3.1 (A) | **krytyczny** | domyślna | Błąd przy kryterium WCAG poziomu A. |
| `TABLE_IRREGULAR` | Nierówna liczba kolumn w tabeli | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `TABLE_MERGED_CELLS` | Scalone komórki w tabeli | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `TABLE_CAPTION_MISSING` | Tabela bez podpisu | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `NESTED_TABLE` | Tabela zagnieżdżona w tabeli | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `TABLE_LAYOUT_SUSPECTED` | Tabela użyta do układu strony | ostrzeżenie | – | 1.3.1 (A) | **średni** | domyślna | Ostrzeżenie. |
| `INVALID_HYPERLINK` | Nieopisowe lub zepsute łącze | błąd | – | 2.4.4 (A) | **wysoki** | wyjątek | Dotyczy pojedynczego łącza; pozostała treść dokumentu jest dostępna. |
| `HYPERLINK_AMBIGUOUS` | Ten sam tekst łącza do różnych miejsc | ostrzeżenie | – | 2.4.4 (A) | **średni** | domyślna | Ostrzeżenie. |
| `FORM_FIELD_LABEL_MISSING` | Pole formularza bez etykiety | ostrzeżenie | – | 2.4.6 (AA), 3.3.2 (A), 4.1.2 (A) | **średni** | domyślna | Ostrzeżenie. |

Kody według krytyczności: krytyczny: 9, wysoki: 5, średni: 24, niski: 2.

Kontrole do wskaźnika automatycznego (waga = krytyczność nominalna kontroli):

| Kontrola | Krytyczność nominalna | Waga |
|---|---|---|
| Poprawność pliku DOCX | krytyczny | 4 |
| Tytuł dokumentu w metadanych | krytyczny | 4 |
| Autor w metadanych | średni | 2 |
| Język dokumentu | krytyczny | 4 |
| Wersja ostateczna (bez zmian śledzonych i komentarzy) | średni | 2 |
| Sekcje i ustawienia strony | średni | 2 |
| Numer strony w stopce albo nagłówku | średni | 2 |
| Spis treści w długim dokumencie | niski | 1 |
| Hierarchia nagłówków | wysoki | 3 |
| Nagłówki jako style, nie formatowanie | średni | 2 |
| Kolejność odczytu (elementy pływające, pola tekstowe) | średni | 2 |
| Treść strukturalna | krytyczny | 4 |
| Układ bez tabulatorów i pustych znaków | średni | 2 |
| Listy jako listy | wysoki | 3 |
| Kontrast tekstu z tłem | krytyczny | 4 |
| Tekst bez długich ciągów wielkich liter | średni | 2 |
| Wyrównanie do lewej (zalecenie) | niski | 1 |
| Tekst alternatywny obrazów | krytyczny | 4 |
| Wiersz nagłówkowy tabel | krytyczny | 4 |
| Regularna siatka bez scaleń | krytyczny | 4 |
| Podpis tabeli | średni | 2 |
| Bez tabel zagnieżdżonych i tabel układu | średni | 2 |
| Opisowe i jednoznaczne łącza | wysoki | 3 |
| Etykiety pól formularza | średni | 2 |
| 1.3.3 Właściwości zmysłowe | – | poza wskaźnikiem (weryfikacja ręczna) |
| 1.4.1 Użycie koloru | – | poza wskaźnikiem (weryfikacja ręczna) |
| 1.4.5 Obrazy tekstu | – | poza wskaźnikiem (weryfikacja ręczna) |
| 1.4.10 Dopasowanie do ekranu | – | poza wskaźnikiem (weryfikacja ręczna) |
| 3.1.2 Język części | – | poza wskaźnikiem (weryfikacja ręczna) |
| Treść tekstów alternatywnych | – | poza wskaźnikiem (weryfikacja ręczna) |
| Sens tekstów łączy | – | poza wskaźnikiem (weryfikacja ręczna) |
| Logiczna kolejność treści | – | poza wskaźnikiem (weryfikacja ręczna) |

Suma wag kontroli automatycznych: 65 (24 kontroli; poza wskaźnikiem: 8).

#### Standard pism firmowych 1.9 (`firmowy/1.9`)

| Kod | Zgłoszenie | Waga | Status | Kryteria WCAG | Krytyczność | Źródło | Uzasadnienie |
|---|---|---|---|---|---|---|---|
| `TITLE_PHRASE_MISSING` | Tytuł bez wymaganej nazwy instytucji | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `AUTHOR_PHRASE_MISSING` | Autor bez wymaganej nazwy instytucji | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `MARGINS_MISSING` | Brak marginesów strony | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `INVALID_MARGINS` | Marginesy inne niż wymagane | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |

Kody według krytyczności: krytyczny: 0, wysoki: 1, średni: 3, niski: 0.

Kontrole do wskaźnika automatycznego (waga = krytyczność nominalna kontroli):

| Kontrola | Krytyczność nominalna | Waga |
|---|---|---|
| Fraza „SUN Example Company S. A.” w tytule i autorze | wysoki | 3 |
| Marginesy 36 pt | średni | 2 |

Suma wag kontroli automatycznych: 5 (2 kontroli; poza wskaźnikiem: 0).

#### Standard pism firmowych 2.0 (`firmowy/2.0`)

| Kod | Zgłoszenie | Waga | Status | Kryteria WCAG | Krytyczność | Źródło | Uzasadnienie |
|---|---|---|---|---|---|---|---|
| `PAGE_FORMAT_NOT_A4` | Strona inna niż A4 | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła układu strony (G-01); nie wpływa na dostęp do treści. |
| `MARGINS_MISSING` | Brak marginesów strony | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła układu strony (G-01); nie wpływa na dostęp do treści. |
| `INVALID_MARGINS` | Marginesy inne niż wymagane | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła układu strony (G-01); nie wpływa na dostęp do treści. |
| `JUSTIFICATION_FORBIDDEN` | Tekst wyjustowany zamiast do lewej | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła składu (G-04); justowanie utrudnia czytanie, ale nie odcina od treści. |
| `FONT_FAMILY_MISMATCH` | Niedozwolona rodzina czcionki | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła typografii (rozdz. 1); treść pozostaje czytelna. |
| `FONT_WEIGHT_IN_FAMILY_NAME` | Grubość czcionki zapisana w nazwie rodziny | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagany sposób zapisu czcionki (rozdz. 1); bez wpływu na odbiór treści. |
| `LINE_SPACING_MISMATCH` | Interlinia inna niż 1,2 | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła typografii (rozdz. 1); treść pozostaje czytelna. |
| `TEXT_COLOR_NOT_ALLOWED` | Kolor tekstu spoza palety | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `TEXT_COLOR_USAGE_MISMATCH` | Kolor z palety użyty niezgodnie z przeznaczeniem | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `HEADING_STYLE_MISMATCH` | Nagłówek niezgodny z typografią standardu | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `BODY_TEXT_SIZE_MISMATCH` | Rozmiar tekstu podstawowego spoza standardu | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `LINK_STYLE_MISMATCH` | Łącze w niewłaściwym stylu | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `HEADING_SPACING_MISMATCH` | Odstępy wokół H1 inne niż w standardzie | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `F20-LAYOUT-H1-SIZE` | Rozmiar H1 niezgodny z układem dokumentu | ostrzeżenie | REKOMENDOWANE | – | **średni** | domyślna | Ostrzeżenie. |
| `F20-LAYOUT-EFFECTIVE-DATE-SIZE` | „Obowiązuje od” w rozmiarze innym niż 12 pt | ostrzeżenie | REKOMENDOWANE | – | **średni** | domyślna | Ostrzeżenie. |
| `F20-REGISTRATION-DATA-PLACEMENT` | Dane rejestrowe niezgodne z układem dokumentu | informacja | WARUNKOWE | – | **niski** | domyślna | Informacja. |
| `TOC_REQUIRED` | Brak wymaganego spisu treści | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `TOC_HEADING_IN_TOC` | Nagłówek „Spis treści” w samym spisie | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła spisu treści (rozdz. 6); spis nadal działa. |
| `TOC_HEADING_STYLE_MISMATCH` | Nagłówek spisu treści w złym stylu | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła typografii spisu treści (rozdz. 6). |
| `LIST_BULLET_COLOR_MISMATCH` | Punktor w niedozwolonym kolorze | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `LIST_NUMBER_NOT_BOLD` | Numer listy bez pogrubienia | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `HEADING_LEVEL_SKIPPED` | Pominięty poziom nagłówka | błąd | WYMAGANE | 1.3.1 (A) | **wysoki** | wyjątek | Przeskok poziomu utrudnia nawigację po nagłówkach, ale treść pozostaje dostępna (w WCAG to ostrzeżenie). |
| `TABLE_MISSING_HEADERS` | Tabela bez wiersza nagłówkowego | błąd | WYMAGANE | 1.3.1 (A) | **krytyczny** | domyślna | Błąd: status WYMAGANE i kryterium WCAG poziomu A. |
| `TABLE_EMPTY_CELL` | Pusta komórka tabeli | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła tabel (G-08); pusta komórka dezorientuje, ale dane tabeli są dostępne. |
| `TABLE_ROW_CAN_SPLIT` | Wiersz tabeli może dzielić się między strony | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła tabel (G-08); dotyczy podziału na strony, nie dostępu do danych. |
| `TABLE_BORDER_MISMATCH` | Krawędzie tabeli inne niż 1 pt czarne | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła wyglądu tabel (G-09). |
| `TABLE_HEADER_NOT_BOLD` | Nagłówek tabeli bez pogrubienia | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła wyglądu tabel (G-09); wiersz nagłówkowy jest oznaczony w strukturze. |
| `TABLE_ALIGNMENT_MISMATCH` | Wyrównanie w tabeli niezgodne ze standardem | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła wyglądu tabel (G-09). |
| `TABLE_TITLE_MISSING` | Tabela bez tytułu w tekście alternatywnym | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `TABLE_DESCRIPTION_MISSING` | Tabela bez opisu w tekście alternatywnym | informacja | – | – | **niski** | domyślna | Informacja. |
| `BRAND_IMAGE_MISMATCH` | Logo lub symbol niezgodny z guidebookiem | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `FOOTER_STYLE_MISMATCH` | Stopka niezgodna ze stylem | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `FOOTER_TITLE_MISSING` | Stopka bez tytułu dokumentu | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagany element stopki (G-11); treść dokumentu pozostaje dostępna. |
| `TITLE_PAGE_FOOTER_PRESENT` | Stopka na stronie tytułowej | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `F20-FOOTER-MISSING` | Brak stopki | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagany element układu (G-11); treść dokumentu pozostaje dostępna. |
| `F20-FOOTER-PAGE-NUMBER-MISSING` | Brak pola numeru strony w stopce | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagany element stopki (G-11); treść dokumentu pozostaje dostępna. |
| `F20-FOOTER-FORMAT` | Stopka w innej postaci niż „Strona: X z Y. Tytuł” | ostrzeżenie | REKOMENDOWANE | – | **średni** | domyślna | Ostrzeżenie. |
| `F20-REGISTRATION-DATA-FORMAT` | Dane rejestrowe w niewłaściwym formacie | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagany format bloku danych rejestrowych (rozdz. 10); dane są obecne i czytelne. |
| `TITLE_MISSING` | Brak tytułu dokumentu | błąd | WYMAGANE | 2.4.2 (A) | **krytyczny** | domyślna | Błąd: status WYMAGANE i kryterium WCAG poziomu A. |
| `TITLE_GENERIC` | Tytuł dokumentu nic nie mówi | ostrzeżenie | – | 2.4.2 (A) | **średni** | domyślna | Ostrzeżenie. |
| `TITLE_SUFFIX_INVALID` | Tytuł bez dopisku z nazwą banku | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `AUTHOR_MISSING` | Brak autora dokumentu | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagane metadane (G-12); brak autora nie utrudnia odczytu treści (w WCAG to ostrzeżenie). |
| `AUTHOR_NOT_INSTITUTION` | Autor inny niż nazwa banku | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `LANGUAGE_MISSING` | Brak języka dokumentu | błąd | WYMAGANE | 3.1.1 (A) | **krytyczny** | domyślna | Błąd: status WYMAGANE i kryterium WCAG poziomu A. |
| `LANGUAGE_INVALID` | Niepoprawny kod języka | błąd | WYMAGANE | 3.1.1 (A) | **krytyczny** | domyślna | Błąd: status WYMAGANE i kryterium WCAG poziomu A. |
| `VARIANT_MARKER_UNBALANCED` | Niedomknięty lub przecięty wariant | błąd | WYMAGANE | – | **krytyczny** | domyślna | Błąd: status WYMAGANE. |
| `VARIANT_MARKER_COLOR_MISMATCH` | Znacznik wariantu w złym kolorze | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagane oznaczenie kolorem (G-14); wariant pozostaje poprawny składniowo. |
| `VARIABLE_COLOR_MISMATCH` | Zapis zmienny w złym kolorze | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagane oznaczenie kolorem (G-14); zapis zmienny pozostaje poprawny składniowo. |
| `VARIANT_INFLECTION_SHORTCUT` | Skrót fleksyjny w wariancie | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła redakcyjna wariantów (G-14); treść pozostaje zrozumiała. |
| `VARIANT_SLASH_ALTERNATIVE` | Alternatywa z ukośnikiem zamiast [lub] | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła redakcyjna wariantów (rozdz. 14); treść pozostaje zrozumiała. |
| `SAMPLE_MARK_STYLE_MISMATCH` | Napis WZÓR w złym stylu | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `SAMPLE_MARK_NOT_ON_EVERY_PAGE` | Napis WZÓR nie na każdej stronie | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |

Kody według krytyczności: krytyczny: 5, wysoki: 32, średni: 13, niski: 2.

Kontrole do wskaźnika automatycznego (waga = krytyczność nominalna kontroli):

| Kontrola | Krytyczność nominalna | Waga |
|---|---|---|
| G-01 A4 210 × 297 mm, marginesy 12,7 mm | wysoki | 3 |
| G-04 Wyrównanie do lewej, bez justowania | wysoki | 3 |
| Czcionka SUN Me (H1: SUN Display), grubość osobno | wysoki | 3 |
| Interlinia 1,2 | wysoki | 3 |
| G-02 Kolory tylko z palety, użyte zgodnie z przeznaczeniem | średni | 2 |
| G-03 Style H1–H5 zgodne z tabelą typografii | wysoki | 3 |
| Tekst podstawowy 10 pt (12/14 pt warunkowo) | wysoki | 3 |
| Łącza #7724FF z podkreśleniem | wysoki | 3 |
| G-05 Odstępy H1: 42,5 pt nad, 34 pt pod; układ dokumentu | średni | 2 |
| G-06 Automatyczny spis treści powyżej 9 stron | średni | 2 |
| Nagłówek „Spis treści” poza spisem, SUN Me Bold 10 pt | wysoki | 3 |
| Punktory #FF6200/#000000, numery pogrubione | wysoki | 3 |
| G-07 Hierarchia nagłówków: start od H1, bez przeskoków | wysoki | 3 |
| G-08 Wiersz nagłówkowy powtarzany, bez pustych komórek, wiersze niepodzielne | krytyczny | 4 |
| G-09 Krawędzie 1 pt #000000, nagłówki Bold, lewo/środek w pionie | wysoki | 3 |
| Tytuł i opis tabeli w tekście alternatywnym | średni | 2 |
| G-10 Logo 44 × 10 mm i symbol 22 × 22 mm z tekstem alternatywnym z guidebooka | średni | 2 |
| G-11 Stopka SUN Me 8 pt #696969 interlinia 1,2, numer i tytuł („Strona: X z Y. Tytuł”), bez stopki na stronie tytułowej | wysoki | 3 |
| Dane rejestrowe SUN Me 8 pt #696969, interlinia 1,5 | wysoki | 3 |
| G-12 Title „[Tytuł]. Bank”, Author = bank | krytyczny | 4 |
| G-13 Język dokumentu ustawiony | krytyczny | 4 |
| G-14 Warianty zagnieżdżone i domknięte, kolory znaczników, [lub] zamiast ukośnika | krytyczny | 4 |
| G-16 Napis WZÓR na każdej stronie, SUN Me Bold 28 pt | wysoki | 3 |
| G-07 Hierarchia tagów w wygenerowanym PDF | – | poza wskaźnikiem (weryfikacja ręczna) |
| G-10 Alt text ikon i QR zależny od kontekstu, dekoracje wyłączone | – | poza wskaźnikiem (weryfikacja ręczna) |
| G-13 Znaczniki językowe fragmentów w innym języku | – | poza wskaźnikiem (weryfikacja ręczna) |
| G-15 Sygnatura (SUN Me 8 pt, 270°, prawy dolny róg) i SIGNOTEK | – | poza wskaźnikiem (weryfikacja ręczna) |
| Wariant układu (dane rejestrowe, strona tytułowa, pole adresowe) | – | poza wskaźnikiem (weryfikacja ręczna) |
| Pola podpisów, separatory i kontrolki formularza | – | poza wskaźnikiem (weryfikacja ręczna) |

Suma wag kontroli automatycznych: 68 (23 kontroli; poza wskaźnikiem: 6).

#### Formatowanie z Galerii stylów (`style/1.0`)

| Kod | Zgłoszenie | Waga | Status | Kryteria WCAG | Krytyczność | Źródło | Uzasadnienie |
|---|---|---|---|---|---|---|---|
| `STY-DIRECT-OVERRIDE` | Formatowanie ręczne inne niż w stylu | błąd | WYMAGANE | – | **wysoki** | wyjątek | Wymagana reguła formatowania stylami; nie wpływa na dostęp do treści. |
| `STY-DIRECT-REDUNDANT` | Formatowanie ręczne takie samo jak w stylu | ostrzeżenie | REKOMENDOWANE | – | **średni** | domyślna | Ostrzeżenie. |
| `STY-FAKE-HEADING` | Akapit udaje nagłówek | błąd | WYMAGANE | – | **wysoki** | wyjątek | Fałszywy nagłówek nie trafia do nawigacji, ale jego tekst pozostaje czytelny. |
| `STY-NOT-IN-GALLERY` | Styl spoza Galerii stylów | ostrzeżenie | REKOMENDOWANE | – | **średni** | domyślna | Ostrzeżenie. |
| `STY-DUPLICATE` | Kopia stylu | ostrzeżenie | REKOMENDOWANE | – | **średni** | domyślna | Ostrzeżenie. |

Kody według krytyczności: krytyczny: 0, wysoki: 2, średni: 3, niski: 0.

Kontrole do wskaźnika automatycznego (waga = krytyczność nominalna kontroli):

| Kontrola | Krytyczność nominalna | Waga |
|---|---|---|
| Brak formatowania ręcznego innego niż w stylu | wysoki | 3 |
| Brak formatowania ręcznego powtarzającego styl | średni | 2 |
| Nagłówki mają styl nagłówka, a nie tylko wygląd | wysoki | 3 |
| Użyte style są w Galerii stylów | średni | 2 |
| Brak kopii stylów po wklejeniu z innego dokumentu | średni | 2 |

Suma wag kontroli automatycznych: 12 (5 kontroli; poza wskaźnikiem: 0).

#### Hierarchia treści (`hierarchia/1.0`)

| Kod | Zgłoszenie | Waga | Status | Kryteria WCAG | Krytyczność | Źródło | Uzasadnienie |
|---|---|---|---|---|---|---|---|
| `HIER-SKIP` | Przeskok poziomu nagłówka | błąd | WYMAGANE | – | **wysoki** | wyjątek | Przeskok poziomu utrudnia nawigację po nagłówkach, ale treść pozostaje dostępna. |
| `HIER-NO-PARENT` | Treść albo nagłówek bez nagłówka nadrzędnego | błąd | WYMAGANE | – | **wysoki** | wyjątek | Treść poza strukturą nagłówków jest trudniejsza do znalezienia, ale dostępna. |
| `HIER-EMPTY` | Pusty nagłówek | błąd | WYMAGANE | – | **wysoki** | wyjątek | Pusty nagłówek myli nawigację po nagłówkach, ale nie odcina od żadnej treści. |
| `HIER-FAKE` | Fałszywy nagłówek | błąd | WYMAGANE | – | **wysoki** | wyjątek | Fałszywy nagłówek nie trafia do nawigacji, ale jego tekst pozostaje czytelny. |
| `HIER-LIST-SKIP` | Skok poziomu listy | ostrzeżenie | REKOMENDOWANE | – | **średni** | domyślna | Ostrzeżenie. |
| `HIER-NUM-MISMATCH` | Numer nagłówka niezgodny z poziomem | ostrzeżenie | REKOMENDOWANE | – | **średni** | domyślna | Ostrzeżenie. |

Kody według krytyczności: krytyczny: 0, wysoki: 4, średni: 2, niski: 0.

Kontrole do wskaźnika automatycznego (waga = krytyczność nominalna kontroli):

| Kontrola | Krytyczność nominalna | Waga |
|---|---|---|
| Przeskok poziomu nagłówka | wysoki | 3 |
| Treść albo nagłówek bez nagłówka nadrzędnego | wysoki | 3 |
| Pusty nagłówek | wysoki | 3 |
| Fałszywy nagłówek | wysoki | 3 |
| Skok poziomu listy | średni | 2 |
| Numer nagłówka niezgodny z poziomem | średni | 2 |

Suma wag kontroli automatycznych: 16 (6 kontroli; poza wskaźnikiem: 0).

#### Kody poza kontrolami standardów wbudowanych

Kody zgłaszane tylko przy włączonych parametrach standardu (np. własna wersja standardu firmowego) albo poza kontrolami podsumowania; bez statusu specyfikacji.

| Kod | Zgłoszenie | Waga | Status | Kryteria WCAG | Krytyczność | Źródło | Uzasadnienie |
|---|---|---|---|---|---|---|---|
| `UNEXPECTED_FONT` | Czcionka inna niż wymagana | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `FONT_TOO_SMALL` | Za mała czcionka | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `TITLE_NOT_EXPECTED` | Tytuł inny niż podany w ustawieniach | błąd | – | – | **wysoki** | domyślna | Błąd bez statusu WYMAGANE i bez kryterium poziomu A. |
| `FOOTER_TEXT_MISSING` | Stopka bez tekstu podanego w ustawieniach | ostrzeżenie | – | – | **średni** | domyślna | Ostrzeżenie. |
| `MANUAL_CHECK_SUGGESTED` | Zalecane sprawdzenie ręczne | informacja | – | – | **niski** | domyślna | Informacja. |

Wiersze Word łącznie (kod × standard): krytyczny: 14, wysoki: 44, średni: 45, niski: 4. Wyjątków w tabeli: 36.

### Skoroszyty Excel

Waga zgłoszenia Excela wynika z typu kontroli: automatyczna przy kryterium A/AA – błąd; heurystyka – ostrzeżenie (wysoka pewność) albo „do weryfikacji” (niższa pewność); dobra praktyka i informacja – informacja. Wiersz pokazuje typ z deskryptora reguły; trafienie reguły automatycznej zgłoszone wyjątkowo jako heurystyka (np. część przypadków XL-TITLE, XL-CONTRAST, XL-ALT-MISSING) ma wagę ostrzeżenia albo „do weryfikacji”, czyli krytyczność średnią albo niską.

| Kod | Zgłoszenie | Typ kontroli | Kryteria WCAG | Waga | Krytyczność | Źródło | Uzasadnienie |
|---|---|---|---|---|---|---|---|
| `XL-ALT-MISSING` | Obiekt bez tekstu alternatywnego | automatyczna | 1.1.1 (A) | błąd | **krytyczny** | domyślna | Błąd przy kryterium poziomu A. |
| `XL-ALT-POOR` | Tekst alternatywny nie opisuje obiektu | heurystyka | 1.1.1 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-BLANK-LAYOUT` | Puste wiersze lub kolumny rozdzielają dane | heurystyka | 1.3.1 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-CHART-ALT` | Wykres bez opisu alternatywnego | automatyczna | 1.1.1 (A) | błąd | **wysoki** | wyjątek | Dane wykresu są zwykle dostępne w komórkach arkusza; brak opisu utrudnia odbiór, ale nie odcina od informacji. |
| `XL-CHART-COLOR` | Serie wykresu rozróżnione wyłącznie kolorem | heurystyka | 1.4.1 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-CHART-CONTRAST` | Za niski kontrast serii wykresu | heurystyka | 1.4.11 (AA) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-CHART-TITLE` | Wykres bez tytułu lub tytułów osi | automatyczna | – | informacja | **niski** | domyślna | Informacja albo dobra praktyka spoza WCAG. |
| `XL-CHART-TITLE-POOR` | Tytuł wykresu nie opisuje jego treści | heurystyka | 2.4.6 (AA) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-COLOR-ONLY` | Informacja może być przekazywana wyłącznie kolorem | heurystyka | 1.4.1 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-CONTRAST` | Za niski kontrast tekstu względem tła komórki | automatyczna | 1.4.3 (AA) | błąd | **wysoki** | domyślna | Błąd przy kryterium poziomu AA. |
| `XL-CONTRAST-CF` | Za niski kontrast tekstu po zadziałaniu formatowania warunkowego | heurystyka | 1.4.3 (AA) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-CONTROL` | Kontrolka bez nazwy | automatyczna | 4.1.2 (A) | błąd | **krytyczny** | domyślna | Błąd przy kryterium poziomu A. |
| `XL-DV-ERROR` | Walidacja danych bez własnego komunikatu o błędzie | heurystyka | 3.3.3 (AA) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-DV-ERROR-TEXT` | Komunikat o błędzie walidacji danych nie opisuje błędu | heurystyka | 3.3.1 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-DV-INPUT` | Pole z walidacją danych bez komunikatu wejściowego i etykiety | heurystyka | 3.3.2 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-FIELD-LABEL` | Pole do wypełnienia bez etykiety | heurystyka | 3.3.2 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-HIDDEN` | Ukryta treść w skoroszycie | automatyczna | – | informacja | **niski** | domyślna | Informacja albo dobra praktyka spoza WCAG. |
| `XL-LANG` | Brak informacji o języku skoroszytu we właściwościach dokumentu | heurystyka | 3.1.1 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-LINK-TEXT` | Tekst łącza nie wskazuje celu | heurystyka | 2.4.4 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-LINK-URL` | Tekst łącza jest surowym adresem | automatyczna | – | informacja | **niski** | domyślna | Informacja albo dobra praktyka spoza WCAG. |
| `XL-MACROS` | Skoroszyt zawiera makra | automatyczna | – | informacja | **niski** | domyślna | Informacja albo dobra praktyka spoza WCAG. |
| `XL-MERGED` | Scalone komórki w obszarze danych | heurystyka | 1.3.1 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-SENSORY` | Tekst odwołuje się do koloru, położenia lub kształtu | heurystyka | 1.3.3 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-SHEET-NAME` | Nazwa arkusza nie opisuje jego zawartości | heurystyka | 2.4.6 (AA) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-START-A1` | Treść arkusza nie zaczyna się w okolicy komórki A1 | automatyczna | – | informacja | **niski** | domyślna | Informacja albo dobra praktyka spoza WCAG. |
| `XL-TABLE-HEADER` | Tabela nie ma wiersza nagłówka | heurystyka | 1.3.1 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-TABLE-HEADER-NAME` | Nagłówki kolumn tabeli mają nazwy domyślne | heurystyka | 2.4.6 (AA) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-TABLE-MISSING` | Dane z wierszem nagłówkowym nie są zdefiniowane jako tabela | heurystyka | 1.3.1 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-TEXT-IN-IMAGE` | Obraz może zawierać tekst | ocena ręczna | 1.4.5 (AA) | – | – | – | Pozycja checklisty, nie zgłoszenie – bez krytyczności. |
| `XL-TEXTBOX` | Treść w polu tekstowym poza siatką komórek | heurystyka | 1.3.2 (A) | ostrzeżenie albo do weryfikacji | **średni** albo **niski** | domyślna | Wysoka pewność (ostrzeżenie) – średni; niższa pewność (do weryfikacji) – niski. |
| `XL-TITLE` | Brak opisowego tytułu skoroszytu we właściwościach dokumentu | automatyczna | 2.4.2 (A) | błąd | **krytyczny** | domyślna | Błąd przy kryterium poziomu A. |

Kody Excel według krytyczności: krytyczny: 3, wysoki: 2, średni: 0, niski: 5; heurystyki (średni albo niski, zależnie od pewności): 20; pozycje checklisty bez krytyczności: 1. Wyjątków w tabeli: 1.

<!-- END GENERATED: criticality -->

## Reguły dokumentu finalnego (rodzaj „dokument finalny”)

Te reguły działają tylko wtedy, gdy plik sprawdzono jako dokument finalny, dlatego nie ma ich w tabelach generowanych z rejestru szablonu powyżej.

| Kod | Zgłoszenie | Krytyczność | Skąd |
|---|---|---|---|
| `FIN-VARIANT-MARKER` | Znacznik wariantu w dokumencie finalnym | krytyczny | reguła domyślna: błąd o statusie WYMAGANE – pismo z niewybranym wariantem nie powinno wyjść do adresata |
| `FIN-VARIABLE` | Niewypełniony zapis zmienny w dokumencie finalnym | krytyczny | reguła domyślna: jak wyżej – brakuje danych w treści |
| `FIN-SAMPLE-MARK` | Napis WZÓR w dokumencie finalnym | krytyczny | reguła domyślna: dokument oznaczony jako wzór nie jest dokumentem finalnym |
| `F20-FINAL-TEMPLATE-COLOR` | Kolor oznaczeń szablonu w dokumencie finalnym | wysoki | wyjątek: wymóg wyglądu, treść pozostaje czytelna |
