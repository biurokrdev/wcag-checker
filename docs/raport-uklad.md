# Układ raportu do pobrania (Word i Excel)

Specyfikacja raportu, który użytkownik pobiera po sprawdzeniu pliku:

- dokument Word: `POST api/wcag-documents/reports/{id}/export?format=docx|pdf` – `examples/api/D2.Wcag.Api/Reports/ReportDocxWriter.cs`,
- skoroszyt Excel: `POST api/wcag-workbooks/reports/{id}/export?format=docx|pdf` – `examples/api/D2.Wcag.Api/Workbooks/WorkbookReportDocxWriter.cs`,
- części wspólne: `Reports/ReportLayout.cs` (style, tabele, listy, rysunki, stopka) i `Reports/ReportSections.cs` (strona 1, karty, legenda),
- PDF: `Reports/ReportPdfWriter.cs` rysuje ten sam DOCX rendererem schematu stron w trybie raportu.

Kontrakty API, nazwy plików (`<nazwa>_raport.docx|pdf`) i parametry eksportu (`verified`, `includePreviews`, `reviewer`, `checkedManual`) nie zależą od układu.

## 1. Zasady

1. Pierwsza strona wystarcza osobie, która czyta tylko ją: co sprawdzono, jaki jest wynik, ile jest do zrobienia i od czego zacząć.
2. Każda informacja jest w raporcie raz. Zgłoszenie opisuje karta; tabele wymagań odsyłają do kart numerami.
3. Wystąpienia tego samego problemu są w jednej karcie z listą miejsc. Żadne miejsce nie ginie: każde ma numer (jak na ekranie aplikacji), opis miejsca i stan sprawdzenia ręcznego.
4. Kolejność według krytyczności (krytyczny, wysoki, średni, niski), przy tej samej – według wagi i numeru.
5. Teksty z biblioteki (komunikaty, instrukcje naprawy, dowody, nazwy kontroli i kryteriów, pytania checklisty) są cytowane dosłownie. Instrukcja „1. … 2. …” jest dzielona na kroki listy numerowanej; numery wpisane w tekst znikają, treść kroków zostaje.
6. Raport nie stwierdza zgodności ani poprawności. Zdanie wyniku powstaje z liczb; słowa „poprawny”, „zgodny”, „spełnia” nie padają w zdaniach raportu. Wskaźnik automatyczny zawsze stoi razem z zastrzeżeniem.
7. Kody reguł: w raporcie Word nie ma ich wcale; w raporcie Excel są tylko w indeksie technicznym (załącznik C) i w cytowanych tekstach biblioteki (uzasadnienia macierzy, wskazówki checklisty).
8. Tabele tylko dla danych tabelarycznych, najwyżej pięć kolumn. Karta zgłoszenia to nagłówek, akapity i listy.

## 2. Kolejność rozdziałów

| Nagłówek | Raport Word | Raport Excel |
|---|---|---|
| H1 | Raport z automatycznej analizy dokumentu „plik” | Raport z automatycznej analizy dostępności skoroszytu „plik” |
| W skrócie | zdanie wyniku, wskaźnik z zastrzeżeniem, tabela „Sprawdzany plik”, tabela „Zgłoszenia według krytyczności” | zdanie podsumowania z biblioteki, zastrzeżenie, wskaźnik, te same tabele |
| Co poprawić w pierwszej kolejności | do pięciu kart o krytyczności wyższej niż niska | tak samo |
| Zgłoszenia | karty w grupach Krytyczne / Wysokie / Średnie / Niskie | tak samo |
| Do sprawdzenia przez człowieka | kontrole ręczne standardów i kryteria WCAG „do przeglądu” | checklista oceny ręcznej ze stanem „Odhaczono” |
| Wynik według wymagań / kryteriów | kontrole ze zgłoszeniami w każdym standardzie, stan kryteriów WCAG 2.1 | kryteria ze zgłoszeniami |
| Zgłoszenia według miejsca | według rodzaju elementu | według arkusza (najpierw cały skoroszyt) |
| Załącznik A | kontrole bez uwag | pełna macierz kryteriów z uzasadnieniami, kryteria zależne od oprogramowania |
| Załącznik B. Metoda i ograniczenia | metoda, dane dokumentu, rozbicie wskaźnika | zastrzeżenie, metoda, dane skoroszytu, rozbicie wskaźnika |
| Załącznik C. Legenda i słowniczek | legenda, słowniczek | legenda, słowniczek, indeks techniczny (kody reguł) |

## 3. Strona 1

- **Zdanie wyniku (Word)** (`ReportDocxWriter.VerdictLead`) – z liczby zgłoszeń według wagi. „Problemami” są tylko błędy i ostrzeżenia; informacja jest zgłoszeniem, ale nie problemem. Liczby „razem” są takie jak w wierszu „Razem” tabeli „Zgłoszenia według krytyczności”. Warianty:
  - są błędy, bez informacji: „Kontrole automatyczne wykryły 5 problemów w 12 miejscach (błędy: 3, ostrzeżenia: 2, informacje: 0).”;
  - są błędy i informacje: „Kontrole automatyczne wykryły 3 problemy (błędy: 2, ostrzeżenia: 1) i przekazały 1 informację – razem 4 zgłoszenia w 9 miejscach.”;
  - tylko ostrzeżenia: „Kontrole automatyczne nie wykryły błędów; zgłosiły 2 ostrzeżenia w 3 miejscach.”;
  - ostrzeżenia i informacje: „Kontrole automatyczne nie wykryły błędów; zgłosiły 1 ostrzeżenie i 1 informację – razem 2 zgłoszenia w 2 miejscach.”;
  - tylko informacje: „Kontrole automatyczne nie wykryły błędów ani ostrzeżeń. Przekazały 1 informację.”;
  - nic: „Kontrole automatyczne nie zgłosiły żadnych pozycji.”

  Pod nim: ile jest problemów krytycznych i wysokich oraz ile pozycji musi sprawdzić człowiek.
- **Zdanie wyniku (Excel)** – zdanie `summary` z biblioteki, dosłownie, a pod nim zastrzeżenie „Wynik automatyczny nie potwierdza zgodności z WCAG.”
- **Problem i miejsce** – „problem” to jedno zgłoszenie reguły (jedna karta), „miejsce” to jedno wystąpienie. Obie liczby są zawsze nazwane.
- **Wskaźnik** – „{etykieta}: {wartość}.”, bezpośrednio pod nim **zdanie pokrycia** z liczników odpowiedzi API (`ScoreLabels.Coverage`), a pod nim zastrzeżenie z odpowiedzi API. Pokrycie mówi, z ilu pozycji policzono wartość: „Policzono 47 z 61 kontroli; 14 wymaga sprawdzenia przez człowieka.” (Word), „Policzono 2 z 55 kryteriów; 53 wymagają oceny ręcznej, nie dotyczą tego pliku albo zależą od programu.” (Excel; bez słów sugerujących zgodność). Gdy nic nie pominięto: „Policzono 61 z 61 kontroli.” Rozbicie i sposób liczenia są w załączniku B.
- **Sprawdzany plik** – plik, rodzaj dokumentu (Word: „szablon” albo „dokument finalny”; żądanie bez pola `documentKind` to szablon, bez dopisku), standardy albo profil, data analizy, stan sprawdzenia ręcznego (z nazwiskiem osoby sprawdzającej, gdy podano).
- **Zgłoszenia według krytyczności** – dla każdego poziomu: wagi, liczba zgłoszeń (kolumna „Zgłoszenia” – także informacje, dlatego nie „Problemy”), liczba miejsc; wiersz „Razem”.
- **Co poprawić w pierwszej kolejności** – lista numerowana: tytuł zgłoszenia, pierwsze miejsce (i liczba pozostałych), numer zgłoszenia i poziom. Bez zgłoszeń: odesłanie do rozdziału „Do sprawdzenia przez człowieka”.

## 4. Karta zgłoszenia

```
Nr 34–37. Lista zrobiona ręcznie                                   (nagłówek 4)
▌ Krytyczność: wysoki. Waga: błąd. Miejsc: 4. Wymaganie: WCAG 2.1 AA (dokument Word);
▌ kryterium WCAG 1.3.1 Informacje i relacje (A).
Co jest nie tak: komunikat zgłoszenia.
Gdzie: 4 miejsca.
  • Nr 34 – akapit: „1. Zakres współpracy” (sprawdzono ręcznie).
  • Nr 35 – …
Jak naprawić: 3 kroki.
  1. …
  2. …
[wycinek schematu strony]
Rysunek 12. Miejsce nr 34 na schemacie strony 1 z 3: akapit: „1. Zakres współpracy”.
[wycinek schematu strony]
Rysunek 13. Miejsce nr 35 …
```

- **Word** – jedna karta to kolejne wystąpienia tego samego zgłoszenia (ten sam kod, standard, waga i komunikat). „Wymaganie”: nazwa standardu, kryteria WCAG zgłoszenia i status wymagania w standardzie. Właściwości zgłoszenia (jest / powinno być) są osobnymi akapitami pod komunikatem.
- **Excel** – jedna karta to zgłoszenia tej samej reguły o tej samej wadze, krytyczności, kryteriach i instrukcji. Gdy komunikaty miejsc się różnią, każdy stoi przy swoim miejscu razem z dowodem („Dowód: …”) i dopiskiem „+N kolejnych wystąpień…”. Wiersz cech ma dodatkowo „Rodzaj kontroli” z pewnością heurystyki.
- **Wycinki** – tylko w raporcie Word i tylko gdy `includePreviews`: **jeden dla każdego miejsca** karty, które da się wskazać na schemacie strony (w kolejności miejsc, także pusty akapit); zgłoszenia dotyczące całego dokumentu wycinka nie mają. Limit bezpieczeństwa: 1000 wycinków w raporcie (pominięte są wtedy wymienione liczbą w załączniku o metodzie). Rozmiar do 11 × 4 cm, tekst alternatywny i podpis „Rysunek N. Miejsce nr …”.
- Miejsce dotyczące całego pliku to „cały dokument” albo „Skoroszyt”.

## 5. Wygląd

Raport ma wygląd standardu pism firmowych 2.0 (`CorporateStandard20`):

| Element | Ustawienie |
|---|---|
| Strona | A4, marginesy 12,7 mm |
| Tekst | SUN Me 10 pt, czarny, do lewej, interlinia 1,2 |
| Nagłówki | H1 SUN Display Bold 24 pt (42,5 pt nad, 34 pt pod); H2 16 pt, H3 14 pt, H4 12 pt SUN Me Bold; wszystkie czarne |
| Wyróżnienia | style „Wynik” (akapit) i „Pogrubienie” (znak), bez formatowania ręcznego |
| Karta | wiersz cech w stylu „Cechy zgłoszenia” z lewą krawędzią 3 pt |
| Listy | punktory #FF6200, numery kroków pogrubione |
| Tabele | krawędzie 1 pt czarne, nagłówek pogrubiony na tle #F2F2F2, wiersz nagłówka powtarzany, wiersze niedzielone, podpis „Tabela N. …” i opis |
| Stopka | SUN Me 8 pt #696969: „Strona: X z Y. {tytuł raportu}”; w raporcie Excel dalej zastrzeżenie |
| Metadane | tytuł „Raport z automatycznej analizy…: {plik}. {instytucja}”, autor = instytucja (`Wcag:Corporate20:Institution`), język pl-PL |

Czcionki: nazwy ze standardu z zamiennikiem Arial w tabeli czcionek (`w:altName`). Word bez czcionek firmowych rysuje raport Arialem. LibreOffice zamiennika nie stosuje i dobiera własne czcionki (pogrubienia wychodzą szersze) – układ zostaje ten sam. PDF z API rysuje Arialem.

Kolor nie niesie informacji: krytyczność i waga są zawsze podane słowem. Pomarańcz #FF6200 (kontrast 3,0:1) nie jest kolorem tekstu – tylko punktorów.

## 6. Samokontrola

Raport DOCX przechodzi walidator biblioteki (test `ReportLayoutTests`, próbki z `samples/` i fixtury):

- `wcag/2.1`, `hierarchia/1.0`, `style/1.0` – bez błędów i ostrzeżeń,
- `firmowy/2.0` – bez błędów i ostrzeżeń poza regułami, które reagują na **cytowaną treść**:
  - znaczniki wariantów (`VARIANT_MARKER_UNBALANCED`, `VARIANT_MARKER_COLOR_MISMATCH`, `VARIABLE_COLOR_MISMATCH`, `VARIANT_INFLECTION_SHORTCUT`, `VARIANT_SLASH_ALTERNATIVE`) – raport cytuje fragmenty pisma i nazwy zgłoszeń z nawiasami kwadratowymi,
  - format danych rejestrowych (`F20-REGISTRATION-DATA-FORMAT`) – cytowana instrukcja naprawy wymienia KRS, NIP i REGON, więc akapit wygląda jak blok danych rejestrowych.

Cytatów raport nie zmienia, dlatego te zgłoszenia są udokumentowanym wyjątkiem. Informacje walidatora (zalecane sprawdzenie ręczne, brak spisu treści w długim dokumencie) pozostają.

## 7. PDF

PDF powstaje z tego samego DOCX przez `SchematicDocxRenderer` w trybie raportu (`reportMode`): numery list numerowanych, tło komórek nagłówka, powtarzany wiersz nagłówka tabeli, odstępy nagłówków ze stylu, akapit „trzymany z następnym” nie zostaje sam na dole strony, lewa krawędź wiersza cech, stopka z numerem i liczbą stron łamana na wiersze.

Tryb raportu jest włączany tylko w eksporcie. Podglądy dokumentów użytkownika rysują się jak wcześniej – pilnuje tego snapshot geometrii `tests/snapshots/api/renderer/*.geometry.txt` (`RendererGeometryTests`).

Ograniczenie: PDF nie ma znaczników struktury ani języka. Raport mówi o tym w załączniku B i wskazuje wersję DOCX jako przeznaczoną dla czytnika ekranu.

## 8. Testy

- `ReportLayoutTests` – samokontrola dla czterech standardów, kompletność (każde miejsce w dokładnie jednej karcie; komunikaty, instrukcje, dowody, miejsca, kontrole i kryteria w treści), kolejność rozdziałów i strona 1, liczby zgodne z licznikami API, brak deklaracji zgodności w obu raportach, brak kodów w raporcie Word, budowa tabel, jeden wycinek na kartę, układ PDF w obszarze strony.
- `ExportApiTests`, `WorkbookExportApiTests`, `ScoreApiTests`, `DocumentKindApiTests` – eksport, zastrzeżenia, checklista, wskaźnik i rodzaj dokumentu w raporcie.
- `SnapshotApiTests` – tekst raportu Word dla próbek i fixtur: `tests/snapshots/api/*.report.txt` i `api/final/*.report.txt` (data analizy zastąpiona znacznikiem).
- `RendererGeometryTests` – geometria podglądów dokumentów.
