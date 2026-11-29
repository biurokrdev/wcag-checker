import { Component, ElementRef, HostListener, Injector, OnDestroy, OnInit, afterNextRender, computed, inject, signal, viewChild } from '@angular/core';
import { Observable, Subscription, finalize, map, of, switchMap, tap } from 'rxjs';
import { DEFAULT_DOCUMENT_KIND, DOCUMENT_KIND_HINT, DOCUMENT_KIND_OPTIONS, DocumentKind } from '../../core/document-kind';
import { saveBlob } from '../../core/download';
import { COMING_SOON_LABEL, DEFAULT_FILE_TYPE, FileTypeConfig, FileTypeId, WcagVersion, checkFile, fileTypeConfig } from '../../core/file-types';
import { LoadedFile, LocalFileReadError, LocalFileReader, isOfficeLockFileName } from '../../core/local-file-reader';
import {
  DEFAULT_PREPARE_SETTINGS,
  DEFAULT_WORD_ACTION,
  PREPARE_OPTIONS,
  PrepareOptionId,
  PrepareSettings,
  STYLE_GALLERY_ACTION_LABEL,
  STYLE_GALLERY_KIND_LABEL,
  StyleGalleryResult,
  WORD_ACTION_OPTIONS,
  WordAction,
  loadPrepareSettings,
  savePrepareSettings,
  styleGalleryBlob,
  styleGallerySummary,
} from '../../core/style-gallery';
import {
  MessageActionId,
  MessageContext,
  UserMessage,
  errorMessage,
  errorMessageAsync,
  fileReadMessage,
  fileRejectionMessage,
  dropManyFilesMessage,
  dropWithoutFileMessage,
  lockFileMessage,
  messageText,
  packageSignatureMessage,
  unexpectedMessage,
} from '../../core/user-messages';
import { AdjustedScore, WcagDocumentsService } from '../../core/wcag-documents.service';
import { WcagWorkbooksService } from '../../core/wcag-workbooks.service';
import {
  XLSX_CRITERION_STATUSES,
  XLSX_CRITERION_STATUS_LABEL,
  XLSX_DISCLAIMER,
  XLSX_SEVERITIES,
  XLSX_SEVERITY_PLURAL,
  XlsxReportFormat,
  XlsxValidationResult,
} from '../../core/xlsx-models';
import { CommentExportButton } from '../comment-export/comment-export-button';
import { FileTypePicker } from '../file-type/file-type-picker';
import { Notice } from '../notifications/notice';
import { XlsxChecklist } from '../xlsx-results/xlsx-checklist';
import { XlsxCriteria } from '../xlsx-results/xlsx-criteria';
import { XLSX_RESULTS_CSS_VARS } from '../xlsx-results/xlsx-results.colors';
import { DOCUMENT_CHECK_UPLOAD_COLORS } from './document-check.colors';
import {
  CHECK_STATUS_LABEL,
  CRITERION_COVERAGE_LABEL,
  CRITERION_STATUS_LABEL,
  CheckStatus,
  CriterionStatus,
  FindingPreview,
  issueLabel,
  Standard,
  SummarySection,
  ValidationResult,
} from '../../core/models';
import { RESULT_SEVERITY_CLASS, ResultFinding, ResultSeverity, ResultsViewModel, hierarchyIssueCountLabel } from '../../core/results-view-model';
import { HierarchyPanel } from '../results/hierarchy-panel';
import { CriticalityBadge } from '../score/criticality-badge';
import { ScoreBlock } from '../score/score-block';
import { RESULT_CRITICALITY_LABEL, RESULT_CRITICALITY_ORDER, RESULT_CRITICALITY_SHORT, ResultCriticality, resultCriticality } from '../../core/results-score';
import { wordResultsViewModel } from '../results/word-results.adapter';
import { XLSX_RESULT_SEVERITY, xlsxResultsViewModel } from '../results/xlsx-results.adapter';

export type ReportTab = 'summary' | 'standards' | 'checklist' | 'findings' | 'hierarchy';

// Próba sprawdzenia pliku: plik wybrany przez użytkownika, jego kopia w pamięci (po udanym odczycie), typ i liczba podejść.
interface PendingUpload {
  source: File;
  copy: File | null;
  type: FileTypeConfig;
  attempts: number;
  // Word: plik idzie do sprawdzenia albo po kopię z Galerią stylów (wybór z chwili wczytania pliku).
  action: WordAction;
}

// Problem z zawartością pliku rozpoznany w przeglądarce, niesiony strumieniem jak błąd odczytu albo usługi.
class FileProblem extends Error {
  constructor(readonly userMessage: UserMessage) {
    super(userMessage.title);
  }
}

// Kolejność zakładek raportu (strzałki, Home/End); „Checklista” (pytania do oceny ręcznej) jest tylko w raporcie Excela.
export const REPORT_TABS: readonly ReportTab[] = ['summary', 'standards', 'checklist', 'findings', 'hierarchy'];

// Identyfikator zakładki „Kryteria WCAG 2.1” na liście standardów (obok kluczy standardów z wyniku).
export const WCAG_CRITERIA_TAB = 'wcag-criteria';
export const WCAG_CRITERIA_NAME = 'WCAG 2.1 – kryteria';

// Excel: dwa bloki zakładki „Standardy”.
export const XLSX_WORKBOOK_TAB = 'xlsx-workbook';
export const XLSX_CRITERIA_TAB = 'xlsx-criteria';

// Pierwsza, domyślnie wybrana zakładka listy standardów: wszystkie standardy naraz, jeden pod drugim.
export const ALL_STANDARDS_TAB = 'all';

// Nad standardami sekcja „Typ pliku” (app-file-type-picker): Word działa jak dotąd, Excel ma własny standard
// (WCAG + wybór wersji) i własne teksty pola pliku, PDF jest niedostępny. Wybory są pamiętane osobno dla typu.
// Excel: plik sprawdzony w przeglądarce idzie do api/wcag-workbooks/validate z wybraną wersją WCAG; wynik – w tym samym
// raporcie co Word (adapter xlsx-results.adapter.ts); w „Podsumowaniu” Excel ma własne sekcje (liczby, kryteria,
// checklista, zastrzeżenie).
// Plik: po wybraniu jest wczytywany do pamięci (LocalFileReader) i do usługi idzie kopia z pamięci – dokument otwarty
// w Wordzie albo Excelu jest sprawdzany normalnie, a zapis w trakcie wysyłki jej nie przerywa. Problem z plikiem albo
// z usługą pokazuje komunikat przy polu pliku (app-notice, teksty z core/user-messages.ts): formularz zostaje, można od
// razu ponowić próbę albo wybrać inny plik. Wyjątek – Word i trzy odrzucenia pilnowane bramką regresji (plik inny niż
// DOCX, pusty, za duży): zostają w dawnym panelu „Nie udało się przetworzyć dokumentu.” z przyciskiem „Wróć”.
// Przebieg: wybór standardów i pliku DOCX (także przeciągnięciem) → analiza (API) → raport w trzech zakładkach
// (wzorzec WAI-ARIA Tabs: strzałki, Home/End, roving tabindex). Raport renderuje wspólny ResultsViewModel
// (core/results-view-model.ts) budowany adapterem formatu – Word i Excel używają tych samych bloków szablonu.
// „Podsumowanie”: bloki standardów z zwijanymi sekcjami i tabelą Status | Kontrola | Szczegóły, raport kryteriów WCAG.
// „Zgłoszenia”: po lewej lista wystąpień (każde osobno, po 30 na stronę), po prawej opis, weryfikacja ręczna
// i podgląd strony z zaznaczeniem dociągany po kliknięciu. Raport do pobrania jako DOCX ze stanem weryfikacji.
// „Hierarchia dokumentu”: app-hierarchy-panel (Word: drzewo treści, Excel: struktura skoroszytu, stany puste) i podgląd
// wskazanego miejsca; zakładka jest zawsze. Nawigacja między zakładkami przenosi fokus i ogłasza zmianę w regionie live:
// „Pokaż w zgłoszeniach” (z drzewa) → showFindingFromHierarchy, „Pokaż w hierarchii” (ze szczegółów) → showInHierarchy.
@Component({
  selector: 'app-document-check',
  imports: [HierarchyPanel, CommentExportButton, FileTypePicker, XlsxCriteria, XlsxChecklist, ScoreBlock, CriticalityBadge, Notice],
  templateUrl: './document-check.html',
  styleUrl: './document-check.scss',
})
export class DocumentCheck implements OnInit, OnDestroy {
  static readonly PAGE_SIZE = 30;
  private static readonly NO_PREVIEW = 'Podgląd jest niedostępny dla tego raportu. Wczytaj dokument ponownie, żeby go zobaczyć.';

  private readonly api = inject(WcagDocumentsService);
  private readonly workbooks = inject(WcagWorkbooksService);
  private readonly reader = inject(LocalFileReader);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  protected readonly criterionStatusLabel = CRITERION_STATUS_LABEL;
  protected readonly coverageLabel = CRITERION_COVERAGE_LABEL;
  protected readonly checkStatusLabel = CHECK_STATUS_LABEL;
  protected readonly issueLabel = issueLabel;
  protected readonly resultCriticality = resultCriticality;
  protected readonly comingSoonLabel = COMING_SOON_LABEL;
  protected readonly xlsxDisclaimer = XLSX_DISCLAIMER;
  // Kolory sekcji Excela w „Podsumowaniu” (macierz kryteriów, checklista, komunikaty, zastrzeżenie) jako zmienne --xr-*.
  protected readonly xlsxCssVars = XLSX_RESULTS_CSS_VARS;
  // Kolory strefy pliku poza ścieżką Word (kontrast tekstu, obramowania i fokusu) jako zmienne CSS --dc-*; Word zostaje bez zmian.
  protected readonly uploadStyle = [
    `--dc-drop-text: ${DOCUMENT_CHECK_UPLOAD_COLORS.dropText}`,
    `--dc-drop-border: ${DOCUMENT_CHECK_UPLOAD_COLORS.dropBorder}`,
    `--dc-drop-active-bg: ${DOCUMENT_CHECK_UPLOAD_COLORS.dropActiveBg}`,
    `--dc-focus: ${DOCUMENT_CHECK_UPLOAD_COLORS.focus}`,
  ].join('; ');

  protected readonly catalog = signal<Standard[]>([]);
  // Nieudane pobranie listy standardów: komunikat z akcją „Spróbuj ponownie” w sekcji „Standardy”.
  protected readonly catalogError = signal<UserMessage | null>(null);
  protected readonly selected = signal<string[]>([]);
  protected readonly dragging = signal(false);

  // Typ pliku. Stan jest trzymany osobno dla typu: „selected” to standardy Word (z katalogu API) i nie zmienia się
  // przy przełączaniu, „wcagVersion” to wersja WCAG dla Excela – dlatego Word → Excel → Word przywraca wybory.
  protected readonly fileType = signal<FileTypeId>(DEFAULT_FILE_TYPE);
  protected readonly typeConfig = computed(() => fileTypeConfig(this.fileType()));
  protected readonly isWord = computed(() => this.fileType() === 'docx');
  protected readonly usesCatalog = computed(() => this.typeConfig().standards.kind === 'api-catalog');
  protected readonly fixedStandards = computed(() => {
    const standards = this.typeConfig().standards;
    return standards.kind === 'fixed' ? standards : null;
  });
  protected readonly wcagVersion = signal<WcagVersion>(DocumentCheck.defaultWcagVersion());
  // Rodzaj dokumentu Word (szablon / dokument finalny). Jak wybór standardów: zostaje po zmianie typu pliku
  // i po „Zakończ” – nie jest częścią wyniku, więc reset() go nie rusza.
  protected readonly documentKind = signal<DocumentKind>(DEFAULT_DOCUMENT_KIND);
  protected readonly documentKinds = DOCUMENT_KIND_OPTIONS;
  protected readonly documentKindHint = DOCUMENT_KIND_HINT;

  // Co zrobić z plikiem Word: sprawdzić (domyślnie) albo przygotować kopię z Galerią stylów Standardu pism 2.0.
  // Jak rodzaj dokumentu: wybór zostaje po zmianie typu pliku i po zakończeniu – reset() go nie rusza.
  protected readonly wordAction = signal<WordAction>(DEFAULT_WORD_ACTION);
  protected readonly wordActions = WORD_ACTION_OPTIONS;
  protected readonly wordActionHint = computed(() => WORD_ACTION_OPTIONS.find((a) => a.id === this.wordAction())!.hint);
  // Tryb „Galeria stylów”: tylko Word; standardy i rodzaj dokumentu nie mają wtedy znaczenia i znikają z formularza.
  protected readonly galleryMode = computed(() => this.isWord() && this.wordAction() === 'gallery');
  // Gotowa kopia z Galerią stylów (plik w pamięci przeglądarki do pobrania przyciskiem „Pobierz plik”).
  protected readonly galleryResult = signal<StyleGalleryResult | null>(null);
  protected readonly gallerySummary = computed(() => {
    const g = this.galleryResult();
    return g ? styleGallerySummary(g) : '';
  });
  // Ustawienia (Word): nazwa firmy – także dla sprawdzania – oraz zakres przygotowania dokumentu. Pamiętane w przeglądarce.
  protected readonly settings = signal<PrepareSettings>(loadPrepareSettings());
  protected readonly prepareOptions = PREPARE_OPTIONS;
  // Ustawienia to odstępstwa od domyślnych: panel jest zwinięty i otwiera go przycisk przy nagłówku sekcji.
  protected readonly settingsOpen = signal(false);
  protected readonly settingsChanged = computed(() => {
    const s = this.settings();
    return (Object.keys(DEFAULT_PREPARE_SETTINGS) as (keyof PrepareSettings)[]).some((key) => s[key] !== DEFAULT_PREPARE_SETTINGS[key]);
  });
  protected readonly galleryKindLabel = STYLE_GALLERY_KIND_LABEL;
  protected readonly galleryActionLabel = STYLE_GALLERY_ACTION_LABEL;

  // Komunikat przy polu pliku (formularz zostaje widoczny): problem z plikiem albo z usługą sprawdzania, Word i Excel.
  protected readonly fileError = signal<UserMessage | null>(null);
  // Tekst stałego regionu aria-live (zmiana listy standardów, przebieg audytu Excel).
  protected readonly liveMessage = signal('');
  // Word nie ma identyfikatora podpowiedzi strefy (DOM bez zmian), więc przycisk opisuje tylko komunikat, gdy jest.
  protected readonly pickDescribedBy = computed(() => {
    if (this.isWord()) return this.fileError() ? 'file-error' : null;
    return this.fileError() ? 'upload-hint file-error' : 'upload-hint';
  });

  private readonly fileInput = viewChild<ElementRef<HTMLInputElement>>('fileInput');
  private readonly pickButton = viewChild<ElementRef<HTMLButtonElement>>('pickButton');
  private readonly hierarchyPanel = viewChild(HierarchyPanel);
  private readonly reportTitle = viewChild<ElementRef<HTMLElement>>('reportTitle');
  private readonly galleryTitle = viewChild<ElementRef<HTMLElement>>('galleryTitle');
  private readonly settingsTitle = viewChild<ElementRef<HTMLElement>>('settingsTitle');
  private readonly settingsToggle = viewChild<ElementRef<HTMLButtonElement>>('settingsToggle');

  protected readonly busy = signal(false);
  protected readonly stage = signal('');
  protected readonly error = signal<string | null>(null);
  protected readonly result = signal<ValidationResult | null>(null);
  // Wynik audytu skoroszytu Excel (raport: adapter xlsxResultsViewModel).
  protected readonly xlsxResult = signal<XlsxValidationResult | null>(null);
  // Excel: odhaczone pozycje checklisty oceny ręcznej. Stan trzyma ekran (nie komponent checklisty), więc przetrwa
  // przełączanie zakładek; trafia do eksportu raportu (checkedManual). Od nowa dla każdego wyniku.
  protected readonly checkedManual = signal<ReadonlySet<string>>(new Set());

  // Raport: zakładka, strona listy wystąpień, zaznaczone wystąpienie i jego podgląd.
  protected readonly tab = signal<ReportTab>('summary');
  protected readonly page = signal(1);
  protected readonly selectedFinding = signal<ResultFinding | null>(null);
  protected readonly preview = signal<FindingPreview | null>(null);
  protected readonly previewBusy = signal(false);
  protected readonly previewError = signal<string | null>(null);

  // Podgląd miejsca wskazanego w drzewie treści Word (wybór węzła w zakładce hierarchii).
  protected readonly locationKey = signal<string | null>(null);
  protected readonly locationPreview = signal<FindingPreview | null>(null);
  protected readonly locationBusy = signal(false);
  protected readonly locationError = signal<string | null>(null);

  // Weryfikacja ręczna: indeksy wystąpień oznaczonych przyciskiem; pamiętane w przeglądarce per raport.
  protected readonly verified = signal<ReadonlySet<number>>(new Set());
  // Format trwającego eksportu (Word: zawsze docx); null – nic się nie pobiera.
  protected readonly exporting = signal<XlsxReportFormat | null>(null);
  protected readonly exportError = signal<string | null>(null);

  protected readonly formVisible = computed(
    () => !this.busy() && this.error() === null && this.result() === null && this.xlsxResult() === null && this.galleryResult() === null,
  );

  // Word wymaga co najmniej jednego standardu z katalogu; typ ze stałą listą ma standard zaznaczony na stałe.
  // Tryb „Galeria stylów” nie korzysta ze standardów, więc ich brak nie blokuje pola pliku.
  protected readonly canSelectFile = computed(() => !this.usesCatalog() || this.galleryMode() || this.selected().length > 0);

  // Wspólny model widoku raportu: Word – adapter wordResultsViewModel, Excel – xlsxResultsViewModel.
  protected readonly vm = computed<ResultsViewModel | null>(() => {
    const r = this.result();
    if (r) {
      // Wskaźnik i liczniki bez zgłoszeń zweryfikowanych ręcznie (przeliczone przez usługę) zastępują te z wyniku.
      const adjusted = this.adjustedScore();
      return wordResultsViewModel(adjusted ? { ...r, score: adjusted.score ?? null, criticality: adjusted.criticality } : r);
    }
    const x = this.xlsxResult();
    if (!x) return null;
    // Excel: wskaźnik z odhaczonymi pytaniami checklisty i bez zgłoszeń zweryfikowanych (przeliczony przez usługę).
    const adjusted = this.adjustedScore();
    return xlsxResultsViewModel(adjusted ? { ...x, score: adjusted.score ?? null, criticality: adjusted.criticality } : x);
  });

  protected readonly findings = computed(() => this.vm()?.findings ?? []);
  // Zgłoszenia Word w surowej postaci – dla drzewa treści, które przypisuje je do akapitów.
  protected readonly wordFindings = computed(() => this.result()?.findings ?? []);

  // Etykieta zakładki „Hierarchia dokumentu”: licznik problemów tylko, gdy hierarchię przeanalizowano.
  protected readonly hierarchyCount = computed(() => {
    const h = this.vm()?.hierarchy;
    // Zero problemów nie jest informacją wartą miejsca na zakładce – licznik pojawia się dopiero od jednego.
    return h && h.status === 'ok' && h.issues.length > 0 ? hierarchyIssueCountLabel(h.issues.length) : null;
  });

  // „Pokaż w hierarchii” ma sens tylko, gdy zakładka pokazuje drzewo.
  protected readonly hierarchyBrowsable = computed(() => {
    const status = this.vm()?.hierarchy.status;
    return status === 'ok' || status === 'not-analyzed';
  });

  protected readonly verifiedList = computed(() => [...this.verified()].sort((a, b) => a - b));
  // Word: wskaźnik przeliczony bez zweryfikowanych zgłoszeń; null = wskaźnik z wyniku sprawdzania.
  private readonly adjustedScore = signal<AdjustedScore | null>(null);
  private scoreRequest: Subscription | null = null;

  protected readonly verifiedCount = computed(() => this.findings().filter((f) => this.verified().has(f.index)).length);

  // Filtry listy zgłoszeń: tekst (tytuł, komunikat, kod, fragment, miejsce), krytyczność i stan weryfikacji.
  protected readonly criticalityLevels = RESULT_CRITICALITY_ORDER;
  protected readonly criticalityLabel = RESULT_CRITICALITY_LABEL;
  protected readonly criticalityShort = RESULT_CRITICALITY_SHORT;
  // Listy filtrów są schowane pod ikoną filtra przy wyszukiwarce; ikona jest wyróżniona, gdy któraś z list filtruje.
  protected readonly filtersOpen = signal(false);
  protected readonly selectFilterActive = computed(() => this.filterKind() !== '' || this.filterCriticality() !== '' || this.filterState() !== 'all');
  protected readonly filterText = signal('');
  // Rodzaj zgłoszenia = kod reguły (np. tylko „Obraz bez tekstu alternatywnego”); pusty = wszystkie.
  protected readonly filterKind = signal('');
  // Rodzaje obecne w wyniku, alfabetycznie, z liczbą wystąpień.
  protected readonly findingKinds = computed(() => {
    const kinds = new Map<string, { code: string; title: string; count: number }>();
    for (const f of this.findings()) {
      const kind = kinds.get(f.code);
      if (kind) kind.count++;
      else kinds.set(f.code, { code: f.code, title: f.title, count: 1 });
    }
    return [...kinds.values()].sort((a, b) => a.title.localeCompare(b.title, 'pl'));
  });
  protected readonly filterCriticality = signal<ResultCriticality | ''>('');
  protected readonly filterState = signal<'all' | 'open' | 'verified'>('all');
  protected readonly filterActive = computed(
    () => this.filterText().trim() !== '' || this.filterKind() !== '' || this.filterCriticality() !== '' || this.filterState() !== 'all',
  );

  // Lista po filtrach, w kolejności wyniku; stronicowanie i „Poprzedni / Następny” chodzą po niej.
  protected readonly visibleFindings = computed(() => {
    const all = this.findings();
    if (!this.filterActive()) return all;
    const words = this.filterText().toLocaleLowerCase('pl').split(/\s+/).filter(Boolean);
    const kind = this.filterKind();
    const level = this.filterCriticality();
    const state = this.filterState();
    const verified = this.verified();
    return all.filter((f) => {
      if (kind !== '' && f.code !== kind) return false;
      if (level !== '' && f.criticality !== level) return false;
      if (state !== 'all' && verified.has(f.index) !== (state === 'verified')) return false;
      if (words.length === 0) return true;
      const text = `${f.title} ${f.message} ${f.code} ${f.listSnippet} ${f.locationLabel}`.toLocaleLowerCase('pl');
      return words.every((w) => text.includes(w));
    });
  });

  private readonly reportTabs = computed(() => REPORT_TABS.filter((t) => t !== 'checklist' || this.xlsxResult() !== null));

  protected readonly pageCount = computed(() => Math.max(1, Math.ceil(this.visibleFindings().length / DocumentCheck.PAGE_SIZE)));

  protected readonly pageFindings = computed(() => {
    const start = (this.page() - 1) * DocumentCheck.PAGE_SIZE;
    return this.visibleFindings().slice(start, start + DocumentCheck.PAGE_SIZE);
  });

  // Sekcje podsumowania pogrupowane po standardzie, w kolejności z wyniku.
  protected readonly summaryByStandard = computed(() => {
    const groups: { standard: string; name: string; sections: SummarySection[] }[] = [];
    for (const section of this.result()?.summaryTable ?? []) {
      let group = groups.find((g) => g.standard === section.standard);
      if (!group) {
        // Zakładka „Standardy”: kontrole WCAG i macierz kryteriów WCAG mają nazwy, które je odróżniają
        // („WCAG 2.1 – kontrole” / „WCAG 2.1 – kryteria”); pozostałe standardy – nazwę z wyniku.
        const name = section.standard.startsWith('wcag/') ? `WCAG ${section.standard.slice(5)} – kontrole` : section.standardName;
        group = { standard: section.standard, name, sections: [] };
        groups.push(group);
      }
      group.sections.push(section);
    }
    return groups;
  });

  // Zakładka „Standardy”: jeden standard naraz; po standardach z wyniku stoi macierz „Kryteria WCAG 2.1”, gdy jest.
  protected readonly xlsxWorkbookTab = XLSX_WORKBOOK_TAB;
  protected readonly xlsxCriteriaTab = XLSX_CRITERIA_TAB;
  protected readonly xlsxWorkbookName = computed(() => `WCAG ${this.xlsxResult()?.profile.wcagVersion ?? ''} – zgłoszenia`);
  protected readonly xlsxCriteriaName = computed(() => `WCAG ${this.xlsxResult()?.profile.wcagVersion ?? ''} – kryteria`);
  protected readonly wcagCriteriaTab = WCAG_CRITERIA_TAB;
  protected readonly wcagCriteriaName = WCAG_CRITERIA_NAME;
  protected readonly standardTab = signal<string | null>(null);
  protected readonly standardTabs = computed(() => {
    const tabs = this.summaryByStandard().map((g) => ({ id: g.standard, name: g.name }));
    if (this.result()?.wcag) tabs.push({ id: WCAG_CRITERIA_TAB, name: WCAG_CRITERIA_NAME });
    // Excel: te same dwa widoki co w Wordzie – zgłoszenia skoroszytu i macierz kryteriów z checklistą.
    if (this.xlsxResult()) {
      tabs.push({ id: XLSX_WORKBOOK_TAB, name: this.xlsxWorkbookName() }, { id: XLSX_CRITERIA_TAB, name: this.xlsxCriteriaName() });
    }
    if (tabs.length > 1) tabs.unshift({ id: ALL_STANDARDS_TAB, name: 'Wszystkie' });
    return tabs;
  });
  protected readonly activeStandardIndex = computed(() => Math.max(0, this.standardTabs().findIndex((t) => t.id === this.standardTab())));
  protected readonly activeStandard = computed(() => this.standardTabs()[this.activeStandardIndex()]?.id ?? null);

  // Czy blok standardu (albo kryteriów WCAG) jest widoczny: wybrany albo „Wszystkie”.
  protected standardShown(id: string): boolean {
    const active = this.activeStandard();
    return active === id || active === ALL_STANDARDS_TAB;
  }

  // Excel, „Podsumowanie”: liczby zgłoszeń według wagi (odznaki jak na liście zgłoszeń).
  protected readonly xlsxCounts = computed(() => {
    const counts = this.vm()?.summary.counts;
    if (!counts || !this.xlsxResult()) return [];
    return XLSX_SEVERITIES.map((s) => ({ severity: XLSX_RESULT_SEVERITY[s], label: XLSX_SEVERITY_PLURAL[s], count: counts[XLSX_RESULT_SEVERITY[s]] }));
  });

  // Excel: liczby kryteriów według stanu w pasku sekcji „Stan kryteriów” (jak liczby w paskach sekcji Word).
  protected readonly xlsxCriteriaSummary = computed(() => {
    const criteria = this.xlsxResult()?.criteria ?? [];
    return XLSX_CRITERION_STATUSES.map((status) => ({ status, n: criteria.filter((c) => c.status === status).length }))
      .filter((s) => s.n > 0)
      .map((s) => `${XLSX_CRITERION_STATUS_LABEL[s.status].toLocaleLowerCase('pl')}: ${s.n}`)
      .join(', ');
  });

  // Ostatnia nieudana próba (plik z dysku i – gdy odczyt się udał – jego kopia w pamięci) dla akcji „Spróbuj ponownie”.
  private pending: PendingUpload | null = null;

  private request?: Subscription;
  private catalogRequest?: Subscription;
  private previewRequest?: Subscription;
  private locationRequest?: Subscription;
  private exportRequest?: Subscription;

  ngOnInit(): void {
    this.loadCatalog();
  }

  // Lista standardów Word z API; wywoływane też akcją „Spróbuj ponownie” komunikatu o nieudanym pobraniu.
  protected loadCatalog(): void {
    this.catalogError.set(null);
    this.catalogRequest?.unsubscribe();
    this.catalogRequest = this.api.standards().subscribe({
      next: (c) => {
        this.catalog.set(c.standards);
        this.selected.set(c.default.filter((key) => c.standards.some((s) => s.key === key)));
      },
      error: (e) => this.catalogError.set(errorMessage(e, { kind: 'docx', operation: 'catalog' })),
    });
  }

  ngOnDestroy(): void {
    this.request?.unsubscribe();
    this.catalogRequest?.unsubscribe();
    this.previewRequest?.unsubscribe();
    this.locationRequest?.unsubscribe();
    this.exportRequest?.unsubscribe();
  }

  protected isSelected(key: string): boolean {
    return this.selected().includes(key);
  }

  // Kolejność zaznaczenia = kolejność w katalogu, żeby żądanie było deterministyczne.
  protected toggle(key: string, checked: boolean): void {
    const keys = this.catalog().map((s) => s.key);
    const next = new Set(this.selected());
    if (checked) next.add(key);
    else next.delete(key);
    this.selected.set(keys.filter((k) => next.has(k)));
  }

  // Zmiana typu pliku. Kafelki są częścią formularza, a formularz znika na czas analizy, błędu i raportu,
  // więc typu nie da się zmienić w trakcie analizy ani przy otwartym raporcie – na ekranie może być wtedy tylko
  // komunikat przy polu, który dotyczył poprzedniego typu i znika.
  protected onFileTypeChange(next: FileTypeId): void {
    const target = fileTypeConfig(next);
    if (next === this.fileType() || !target.enabled || this.busy()) return;

    this.fileError.set(null);
    this.pending = null;
    this.xlsxResult.set(null);
    this.dragging.set(false);
    this.fileType.set(next);
    this.liveMessage.set(`Pokazano standardy dla plików ${target.liveName}.`);
  }

  protected openFilePicker(): void {
    this.fileInput()?.nativeElement.click();
  }

  protected onFileSelected(event: Event): void {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    input.value = '';
    if (file) this.handleFile(file);
  }

  protected onDragOver(event: DragEvent): void {
    event.preventDefault();
    if (this.canSelectFile()) this.dragging.set(true);
  }

  protected onDrop(event: DragEvent): void {
    event.preventDefault();
    // Upuszczenie obsłużone na strefie – obsługa na poziomie dokumentu (niżej) ma je pominąć.
    event.stopPropagation();
    this.dragging.set(false);
    this.takeDropped(event);
  }

  // Plik przeciągany nad stroną poza strefą: bez tego przeglądarka po upuszczeniu otworzyłaby go albo pobrała,
  // zamiast przekazać aplikacji.
  @HostListener('document:dragover', ['$event'])
  protected onDocumentDragOver(event: DragEvent): void {
    if (event.dataTransfer?.types?.includes('Files')) event.preventDefault();
  }

  // Upuszczenie obok strefy też się liczy, dopóki widać formularz wczytania; przy otwartym raporcie jest ignorowane.
  @HostListener('document:drop', ['$event'])
  protected onDocumentDrop(event: DragEvent): void {
    if (!event.dataTransfer?.types?.includes('Files')) return;
    event.preventDefault();
    this.dragging.set(false);
    if (this.fileInput()) this.takeDropped(event);
  }

  // Co upuszczono: jeden plik idzie do sprawdzenia; brak pliku (tekst, łącze, dokument przeciągnięty z okna programu,
  // folder) i kilka plików naraz dostają własny komunikat zamiast ciszy.
  private takeDropped(event: DragEvent): void {
    if (this.busy() || !this.canSelectFile()) return;
    const transfer = event.dataTransfer;
    const files = Array.from(transfer?.files ?? []);
    const folder = Array.from(transfer?.items ?? []).some((item) => item.kind === 'file' && item.webkitGetAsEntry?.()?.isDirectory === true);
    const kind = this.typeConfig().id;
    if (files.length === 0 || folder) {
      this.rejectDrop(dropWithoutFileMessage({ kind }));
      return;
    }
    if (files.length > 1) {
      this.rejectDrop(dropManyFilesMessage(files.length));
      return;
    }
    this.handleFile(files[0]);
  }

  private rejectDrop(message: UserMessage): void {
    this.reset();
    this.fileError.set(null);
    this.pending = null;
    this.showFileProblem(message, false);
  }

  // ------------------------------------------------------------ raport

  // Wejście w „Zgłoszenia” bez zaznaczenia wybiera pierwszą pozycję, żeby panel szczegółów nie był pusty.
  protected showTab(tab: ReportTab): void {
    this.tab.set(tab);
    if (tab !== 'hierarchy') this.closeLocation();
    const first = this.visibleFindings()[0];
    if (tab === 'findings' && !this.selectedFinding() && first) {
      this.page.set(1);
      this.select(first);
    }
  }

  // Klawiatura listy zakładek (WAI-ARIA Tabs, aktywacja automatyczna): ←/→ cyklicznie, Home/End skrajne.
  protected onTabKey(event: KeyboardEvent): void {
    const tabs = this.reportTabs();
    const next = DocumentCheck.nextTab(event, tabs.indexOf(this.tab()), tabs.length);
    if (next === null) return;
    this.showTab(tabs[next]);
    this.focusTab(tabs[next]);
  }

  // Ta sama klawiatura dla listy standardów w zakładce „Standardy”.
  protected onStandardKey(event: KeyboardEvent): void {
    const tabs = this.standardTabs();
    const next = DocumentCheck.nextTab(event, this.activeStandardIndex(), tabs.length);
    if (next === null) return;
    this.standardTab.set(tabs[next].id);
    this.host.nativeElement.querySelector<HTMLElement>(`#standard-tab-${next}`)?.focus();
  }

  // Indeks zakładki po naciśnięciu klawisza (←/→ cyklicznie, Home/End skrajne) albo null dla innych klawiszy.
  private static nextTab(event: KeyboardEvent, current: number, count: number): number | null {
    let next: number;
    switch (event.key) {
      case 'ArrowRight':
        next = (current + 1) % count;
        break;
      case 'ArrowLeft':
        next = (current - 1 + count) % count;
        break;
      case 'Home':
        next = 0;
        break;
      case 'End':
        next = count - 1;
        break;
      default:
        return null;
    }
    event.preventDefault();
    return next;
  }

  // Fokus na przycisku zakładki (przyciski są zawsze w DOM).
  protected focusTab(tab: ReportTab): void {
    this.host.nativeElement.querySelector<HTMLElement>(`#report-tab-${tab}`)?.focus();
  }

  protected goToPage(page: number): void {
    this.page.set(Math.min(Math.max(1, page), this.pageCount()));
  }

  // Kliknięcie wystąpienia: opis od razu, podgląd dociągany z API po identyfikatorze raportu.
  protected select(finding: ResultFinding): void {
    this.selectedFinding.set(finding);
    this.preview.set(null);
    this.previewError.set(null);
    this.previewRequest?.unsubscribe();
    if (!finding.hasPreview) return;

    const reportId = this.result()?.reportId;
    if (!reportId) {
      this.previewError.set(DocumentCheck.NO_PREVIEW);
      return;
    }

    this.previewBusy.set(true);
    this.previewRequest = this.api
      .preview(reportId, finding.index)
      .pipe(finalize(() => this.previewBusy.set(false)))
      .subscribe({
        next: (p) => this.preview.set(p),
        error: (e) => this.previewError.set(messageText(errorMessage(e, { kind: 'docx', operation: 'preview' }))),
      });
  }

  // „Pokaż w zgłoszeniach” z zakładki hierarchii: zakładka wyników, właściwa strona listy, zaznaczone wystąpienie;
  // po renderze fokus na pozycji listy, a region live ogłasza, co pokazano.
  protected showFindingFromHierarchy(index: number): void {
    const finding = this.findings()[index];
    if (!finding) return;
    this.closeLocation();
    this.tab.set('findings');
    // Filtry mogłyby ukryć wskazane zgłoszenie – wracamy do pełnej listy.
    this.clearFilters();
    this.page.set(Math.floor(finding.index / DocumentCheck.PAGE_SIZE) + 1);
    this.select(finding);
    this.liveMessage.set(`Pokazano wynik walidacji: ${finding.title}, pozycja ${finding.index + 1} z ${this.findings().length}.`);
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>(`[data-testid="finding-${finding.index}"]`)?.focus(), {
      injector: this.injector,
    });
  }

  // „Pokaż w hierarchii” ze szczegółów zgłoszenia: zakładka hierarchii, odsłonięty węzeł z fokusem (drzewo przenosi fokus
  // po renderze) i ogłoszenie. Gdy węzła nie ma – fokus na panelu zakładki i komunikat.
  protected showInHierarchy(finding: ResultFinding): void {
    const ref = finding.hierarchyRef;
    if (!ref) return;
    this.showTab('hierarchy');
    const panel = this.hierarchyPanel();
    if (panel?.reveal(ref)) {
      const place = panel.describe(ref);
      this.liveMessage.set(`Pokazano w hierarchii dokumentu: ${finding.title}.${place ? ` Miejsce: ${place}` : ''}`);
      return;
    }

    this.liveMessage.set(`Nie znaleziono miejsca zgłoszenia „${finding.title}” w hierarchii dokumentu.`);
    afterNextRender(() => this.host.nativeElement.querySelector<HTMLElement>('#report-panel-hierarchy')?.focus(), { injector: this.injector });
  }

  // Wybór węzła drzewa treści Word: podgląd samego miejsca pod drzewem (zakładka hierarchii zostaje otwarta).
  protected previewPlace(key: string): void {
    // Podgląd miejsca ma tylko Word (API dokumentów); Excel nawiguje wyłącznie przyciskiem „Pokaż w zgłoszeniach”.
    if (this.vm()?.format !== 'docx') return;
    this.locationRequest?.unsubscribe();
    this.tab.set('hierarchy');
    this.locationKey.set(key);
    this.locationPreview.set(null);
    this.locationError.set(null);

    const reportId = this.result()?.reportId;
    if (!reportId) {
      this.locationError.set(DocumentCheck.NO_PREVIEW);
      return;
    }

    this.locationBusy.set(true);
    this.locationRequest = this.api
      .previewLocation(reportId, key)
      .pipe(finalize(() => this.locationBusy.set(false)))
      .subscribe({
        next: (p) => this.locationPreview.set(p),
        error: (e) => this.locationError.set(messageText(errorMessage(e, { kind: 'docx', operation: 'preview' }))),
      });
  }

  protected closeLocation(): void {
    this.locationRequest?.unsubscribe();
    this.locationKey.set(null);
    this.locationPreview.set(null);
    this.locationError.set(null);
    this.locationBusy.set(false);
  }

  protected hasPrevious(): boolean {
    return this.neighbour(-1) !== null;
  }

  protected hasNext(): boolean {
    return this.neighbour(1) !== null;
  }

  // Sąsiad zaznaczonego zgłoszenia na liście po filtrach (zaznaczone mogło z niej właśnie zniknąć, np. po weryfikacji
  // przy filtrze „Do przejrzenia” – wtedy liczy się jego miejsce w kolejności wyniku).
  private neighbour(offset: -1 | 1): ResultFinding | null {
    const current = this.selectedFinding();
    if (!current) return null;
    const visible = this.visibleFindings();
    return (offset === 1 ? visible.find((f) => f.index > current.index) : visible.filter((f) => f.index < current.index).at(-1)) ?? null;
  }

  protected setFilterText(value: string): void {
    this.filterText.set(value);
    this.page.set(1);
  }

  protected setFilterKind(value: string): void {
    this.filterKind.set(value);
    this.page.set(1);
  }

  protected setFilterCriticality(value: string): void {
    this.filterCriticality.set(RESULT_CRITICALITY_ORDER.find((level) => level === value) ?? '');
    this.page.set(1);
  }

  protected setFilterState(value: string): void {
    this.filterState.set(value === 'open' || value === 'verified' ? value : 'all');
    this.page.set(1);
  }

  protected clearFilters(): void {
    this.filterText.set('');
    this.filterKind.set('');
    this.filterCriticality.set('');
    this.filterState.set('all');
    this.page.set(1);
  }

  protected selectedVerified(): boolean {
    const current = this.selectedFinding();
    return current !== null && this.verified().has(current.index);
  }

  protected toggleSelectedVerified(): void {
    const current = this.selectedFinding();
    if (current) this.toggleVerified(current);
  }

  // Poprzedni / następny po całej liście; strona listy przełącza się za zaznaczeniem.
  protected selectPrevious(): void {
    this.selectByOffset(-1);
  }

  protected selectNext(): void {
    this.selectByOffset(1);
  }

  private selectByOffset(offset: number): void {
    const current = this.selectedFinding();
    if (!current) return;
    const target = this.neighbour(offset < 0 ? -1 : 1);
    if (!target) return;
    this.page.set(Math.floor(this.visibleFindings().indexOf(target) / DocumentCheck.PAGE_SIZE) + 1);
    this.select(target);
  }

  protected isVerified(finding: ResultFinding): boolean {
    return this.verified().has(finding.index);
  }

  // Dedykowany przycisk: oznacza wystąpienie jako zweryfikowane (albo cofa), stan trafia do eksportu raportu.
  protected toggleVerified(finding: ResultFinding): void {
    const next = new Set(this.verified());
    if (next.has(finding.index)) next.delete(finding.index);
    else next.add(finding.index);
    this.verified.set(next);
    this.persistVerified();
    this.refreshScore();
  }

  // Odhaczenie pytania checklisty (Excel): stan idzie do raportu i do wskaźnika.
  protected setCheckedManual(checked: ReadonlySet<string>): void {
    this.checkedManual.set(checked);
    this.refreshScore();
  }

  protected readonly checkedManualCount = computed(() => (this.xlsxResult()?.manualChecks ?? []).filter((c) => this.checkedManual().has(c.id)).length);

  // Praca człowieka zmienia wskaźnik: zweryfikowane zgłoszenie nie liczy się już jako błąd ani ostrzeżenie, a w Excelu
  // kryterium, którego wszystkie pytania checklisty odhaczono, liczy się jako spełnione. Przelicza to usługa; bez
  // weryfikacji i odhaczeń zostaje wskaźnik z wyniku.
  private refreshScore(): void {
    this.scoreRequest?.unsubscribe();
    this.scoreRequest = null;
    const verified = this.verifiedList();
    const x = this.xlsxResult();
    let request: Observable<AdjustedScore> | null = null;
    if (x?.reportId) {
      const checkedManual = x.manualChecks.filter((c) => this.checkedManual().has(c.id)).map((c) => c.id);
      if (checkedManual.length > 0 || verified.length > 0) request = this.workbooks.score(x.reportId, { checkedManual, ...(verified.length > 0 ? { verified } : {}) });
    } else {
      const reportId = this.result()?.reportId;
      if (reportId && verified.length > 0) request = this.api.score(reportId, verified);
    }
    if (!request) {
      this.adjustedScore.set(null);
      return;
    }
    this.scoreRequest = request.subscribe({
      next: (adjusted) => this.adjustedScore.set(adjusted),
      // Raport wygasł albo usługa nie odpowiada: zostaje ostatni znany wskaźnik.
      error: () => undefined,
    });
  }

  // Raport do pobrania: Word – DOCX z listą zweryfikowanych wystąpień; Excel – DOCX albo PDF z odhaczonymi pozycjami
  // checklisty. Plik leci z API i jest zapisywany w przeglądarce.
  protected exportReport(format: XlsxReportFormat = 'docx'): void {
    if (this.xlsxResult()) {
      this.exportWorkbook(format);
      return;
    }
    const reportId = this.result()?.reportId;
    if (!reportId || this.exporting()) return;

    this.exporting.set('docx');
    this.exportError.set(null);
    this.api
      .export(reportId, { verified: [...this.verified()].sort((a, b) => a - b), includePreviews: true, reviewer: null }, 'docx')
      .pipe(finalize(() => this.exporting.set(null)))
      .subscribe({
        next: (blob) => saveBlob(blob, `${this.result()!.document.fileName.replace(/\.docx$/i, '')}_raport.docx`),
        // Treść błędu przychodzi jako Blob (żądanie oczekuje pliku), stąd odczyt asynchroniczny.
        error: (e: unknown) => void errorMessageAsync(e, { kind: 'docx', operation: 'export' }).then((m) => this.exportError.set(`Nie udało się pobrać raportu. ${messageText(m)}`)),
      });
  }

  // Excel: raport z wyniku trzymanego w API, z odhaczonymi pozycjami checklisty w kolejności checklisty. Nazwa pliku
  // z Content-Disposition albo z nazwy skoroszytu („budzet.xlsx” → „budzet_raport.pdf”). API eksportu skoroszytu nie
  // przyjmuje stanu „Zweryfikowany” – ten zostaje w przeglądarce (licznik w nagłówku, localStorage per raport).
  // Błąd – w tym samym miejscu co błąd eksportu Word (role="alert"); pobranie ogłasza stały region live.
  private exportWorkbook(format: XlsxReportFormat): void {
    const x = this.xlsxResult();
    if (!x?.reportId || this.exporting()) return;

    const checkedManual = x.manualChecks.filter((c) => this.checkedManual().has(c.id)).map((c) => c.id);
    this.exporting.set(format);
    this.exportError.set(null);
    this.liveMessage.set('');
    this.exportRequest?.unsubscribe();
    this.exportRequest = this.workbooks
      .export(x.reportId, format, { checkedManual, ...(this.verifiedList().length > 0 ? { verified: this.verifiedList() } : {}) }, x.file.fileName)
      .pipe(finalize(() => this.exporting.set(null)))
      .subscribe({
        next: (file) => {
          saveBlob(file.blob, file.fileName);
          this.liveMessage.set(`Pobrano raport ${file.fileName}.`);
        },
        error: (e: unknown) => this.exportError.set(`Nie udało się pobrać raportu. ${e instanceof Error ? e.message : messageText(unexpectedMessage())}`),
      });
  }

  // „Zakończ”: wynik od nowa, wybór standardów zostaje. Excel: formularz wraca z tym samym typem i wersją WCAG,
  // a fokus – na „Wybierz plik” (przycisk „Zakończ” znika razem z raportem, fokus nie może spaść na body).
  protected next(): void {
    // Po pliku z Galerią stylów fokus wraca na „Wybierz plik”, jak po raporcie Excel (przycisk znika razem z panelem).
    const workbook = this.xlsxResult() !== null || this.galleryResult() !== null;
    this.reset();
    if (workbook) {
      this.liveMessage.set('');
      this.focusPickButton();
    }
  }

  protected setSetting(key: 'institution' | 'title' | 'footerText', value: string): void {
    this.settings.update((s) => ({ ...s, [key]: value }));
    savePrepareSettings(this.settings());
  }

  // Przycisk „Ustawienia…” znika po otwarciu, więc fokus idzie na nagłówek panelu, a po „Ukryj” wraca na przycisk.
  protected openSettings(): void {
    this.settingsOpen.set(true);
    afterNextRender(() => this.settingsTitle()?.nativeElement.focus(), { injector: this.injector });
  }

  protected closeSettings(): void {
    this.settingsOpen.set(false);
    afterNextRender(() => this.settingsToggle()?.nativeElement.focus(), { injector: this.injector });
  }

  protected resetSettings(): void {
    this.settings.set({ ...DEFAULT_PREPARE_SETTINGS });
    savePrepareSettings(this.settings());
  }

  protected toggleOption(id: PrepareOptionId, checked: boolean): void {
    this.settings.update((s) => ({ ...s, [id]: checked }));
    savePrepareSettings(this.settings());
  }

  // „Sprawdź przygotowany plik”: kopia z pamięci przeglądarki idzie do zwykłego sprawdzania (wybrane standardy, ta sama
  // nazwa firmy) – raport pokazuje, co zostało do zrobienia ręcznie.
  protected checkPrepared(): void {
    const g = this.galleryResult();
    if (!g) return;
    const file = new File([styleGalleryBlob(g)], g.fileName, { type: styleGalleryBlob(g).type });
    this.analyse({ source: file, copy: file, type: fileTypeConfig('docx'), attempts: 0, action: 'check' });
  }

  // „Pobierz plik”: przygotowana kopia jest już w pamięci przeglądarki – zapis nie wymaga kolejnego żądania.
  protected downloadGallery(): void {
    const g = this.galleryResult();
    if (g) saveBlob(styleGalleryBlob(g), g.fileName);
  }

  // „Wróć” z panelu odrzucenia pliku Word: znika komunikat, wraca formularz.
  protected back(): void {
    this.request?.unsubscribe();
    this.busy.set(false);
    this.error.set(null);
  }

  // ------------------------------------------------------------ prezentacja

  protected severityClass(severity: ResultSeverity): string {
    return RESULT_SEVERITY_CLASS[severity];
  }

  protected checkStatusClass(status: CheckStatus): string {
    switch (status) {
      case 'Passed':
        return 'status-ok';
      case 'Error':
        return 'status-bad';
      case 'Warning':
        return 'status-warn';
      case 'Info':
        return 'status-info';
      default:
        return 'status-manual';
    }
  }

  protected criterionStatusClass(status: CriterionStatus): string {
    switch (status) {
      case 'Passed':
        return 'status-ok';
      case 'Failed':
        return 'status-bad';
      case 'NeedsReview':
        return 'status-warn';
      default:
        return 'muted';
    }
  }

  // Liczby w pasku sekcji: ile kontroli z błędem, ile ostrzeżeń, ile do ręcznej weryfikacji.
  protected sectionSummary(section: SummarySection): string {
    const count = (status: CheckStatus) => section.rows.filter((r) => r.status === status).length;
    const parts: string[] = [];
    if (count('Error') > 0) parts.push(`błędy: ${count('Error')}`);
    if (count('Warning') > 0) parts.push(`ostrzeżenia: ${count('Warning')}`);
    if (count('ManualReview') > 0) parts.push(`ręcznie: ${count('ManualReview')}`);
    return parts.length > 0 ? parts.join(', ') : 'bez zastrzeżeń';
  }

  // ------------------------------------------------------------ wewnętrzne

  // Plik wybrany w polu albo upuszczony na strefę. Kolejność: plik blokady Office (po nazwie) → rozszerzenie, pusty,
  // rozmiar (checkFile) → wczytanie do pamięci → rozpoznanie kontenera OLE (hasło, stary format) → usługa sprawdzania.
  private handleFile(file: File): void {
    if (this.busy()) return;

    const type = this.typeConfig();
    this.reset();
    this.fileError.set(null);
    this.pending = null;

    if (isOfficeLockFileName(file.name)) {
      this.showFileProblem(lockFileMessage({ kind: type.id, fileName: file.name }), false);
      return;
    }

    const check = checkFile(file, type);
    if (!check.ok) {
      // Word: te trzy odrzucenia zostają w dawnym panelu z „Wróć” (bramka regresji document-check.word-gate.spec.ts).
      if (type.id === 'docx') this.error.set(check.message);
      else this.showFileProblem(fileRejectionMessage({ reason: check.reason, type, fileName: file.name, sizeBytes: file.size }), false);
      // Plik usunięty albo przeniesiony po wybraniu przeglądarka zgłasza jako plik o rozmiarze 0 – próba odczytu odróżnia
      // go od naprawdę pustego i podmienia komunikat „pusty” na właściwy.
      if (check.reason === 'empty') this.explainEmptyFile(file, type);
      return;
    }
    this.analyse({ source: file, copy: null, type, attempts: 0, action: type.id === 'docx' ? this.wordAction() : DEFAULT_WORD_ACTION });
  }

  // Wczytanie pliku do pamięci i wysłanie kopii do usługi. „Spróbuj ponownie” wraca tu z tym samym plikiem: po nieudanym
  // odczycie czyta go jeszcze raz (blokada mogła zniknąć), po błędzie usługi wysyła kopię, która już jest w pamięci.
  // Na czas analizy formularz znika („Analiza dokumentu…” / „Analiza skoroszytu…”).
  // Ogłoszenia Excel: początek – tylko stały region live (tekst „stage” nie jest regionem live), koniec – tylko fokus na
  // nagłówku raportu (h2.report-title z tabindex="-1" wyłącznie dla Excela). Formularz z przyciskiem „Wybierz plik”, na
  // którym był fokus, znika – bez przeniesienia fokus spadłby na body, a czytnik nie dowiedziałby się o wyniku.
  // Niepowodzenie (Word i Excel): formularz wraca, komunikat przy polu pliku ma role="alert", fokus wraca na „Wybierz plik”
  // (opisany komunikatem).
  private analyse(upload: PendingUpload): void {
    const { type } = upload;
    const xlsx = type.id === 'xlsx';
    const gallery = upload.action === 'gallery';
    const ctx: MessageContext = { kind: type.id, fileName: upload.source.name, operation: gallery ? 'gallery' : 'validate' };
    upload.attempts++;
    this.reset();
    this.fileError.set(null);
    this.pending = upload;
    this.busy.set(true);
    this.stage.set(gallery ? 'Przygotowanie dokumentu…' : xlsx ? 'Analiza skoroszytu…' : 'Analiza dokumentu…');
    if (xlsx) this.liveMessage.set(`Analiza skoroszytu ${upload.source.name}…`);

    const content: Observable<File> = upload.copy ? of(upload.copy) : this.reader.read(upload.source).pipe(map((loaded) => DocumentCheck.inspect(loaded, ctx)));
    this.request = content
      .pipe(
        tap((copy) => (upload.copy = copy)),
        switchMap((file): Observable<XlsxValidationResult | ValidationResult | StyleGalleryResult> =>
          gallery
            ? this.api.prepare(file, this.settings())
            : xlsx
              ? this.workbooks.validate(file, this.wcagVersion())
              : this.api.validate(file, this.selected(), this.documentKind(), this.settings()),
        ),
        finalize(() => this.busy.set(false)),
      )
      .subscribe({
        next: (r) => {
          this.pending = null;
          if (gallery) this.showGalleryResult(r as StyleGalleryResult);
          else if (xlsx) this.showWorkbookResult(r as XlsxValidationResult);
          else this.showDocumentResult(r as ValidationResult);
        },
        error: (e: unknown) => this.showFileProblem(this.uploadProblem(e, ctx, upload)),
      });
  }

  private showDocumentResult(r: ValidationResult): void {
    this.adjustedScore.set(null);
    this.result.set(r);
    this.verified.set(this.restoreVerified(r.reportId));
    this.refreshScore();
  }

  // Formularz z przyciskiem „Wybierz plik” znika – fokus idzie na nagłówek panelu, który ogłasza, że plik jest gotowy.
  private showGalleryResult(r: StyleGalleryResult): void {
    this.galleryResult.set(r);
    afterNextRender(() => this.galleryTitle()?.nativeElement.focus(), { injector: this.injector });
  }

  private showWorkbookResult(r: XlsxValidationResult): void {
    this.adjustedScore.set(null);
    this.xlsxResult.set(r);
    this.verified.set(this.restoreVerified(r.reportId ?? null));
    this.refreshScore();
    // Wynik ogłasza fokus przeniesiony na nagłówek raportu – drugi komunikat w regionie live dublowałby to
    // ogłoszenie, więc region jest tylko czyszczony.
    this.liveMessage.set('');
    afterNextRender(() => this.reportTitle()?.nativeElement.focus(), { injector: this.injector });
  }

  // Kopia w pamięci pozwala zajrzeć w pierwsze bajty: plik .docx/.xlsx będący kontenerem OLE jest zaszyfrowany hasłem
  // albo zapisany w starym formacie – komunikat pojawia się bez wysyłania pliku.
  private static inspect(loaded: LoadedFile, ctx: MessageContext): File {
    if (loaded.signature !== 'other') throw new FileProblem(packageSignatureMessage(loaded.signature, ctx));
    return loaded.file;
  }

  private uploadProblem(error: unknown, ctx: MessageContext, upload: PendingUpload): UserMessage {
    if (error instanceof FileProblem) return error.userMessage;
    if (error instanceof LocalFileReadError) return fileReadMessage(error, ctx, upload.attempts > 1);
    return errorMessage(error, ctx);
  }

  // Komunikat przy polu pliku; formularz jest (albo zaraz będzie) widoczny. Po analizie formularz dopiero wraca na ekran,
  // więc fokus trafia na „Wybierz plik”; przy odrzuceniu od razu po wyborze zostaje tam, gdzie był.
  private showFileProblem(message: UserMessage, restoreFocus = true): void {
    this.error.set(null);
    this.fileError.set(message);
    this.liveMessage.set('');
    if (restoreFocus) this.focusPickButton();
  }

  private explainEmptyFile(file: File, type: FileTypeConfig): void {
    file.arrayBuffer().then(
      () => undefined,
      (e: unknown) => {
        // Użytkownik mógł już zamknąć komunikat albo wybrać inny plik – wtedy nic nie podmieniamy.
        const stillShown = type.id === 'docx' ? this.error() !== null : this.fileError()?.code === 'empty';
        if (!stillShown || this.busy()) return;
        const name = (e as { name?: string } | null)?.name || 'Error';
        const failure = new LocalFileReadError(name === 'NotFoundError' ? 'missing' : 'unreadable', file.name, name);
        this.pending = { source: file, copy: null, type, attempts: 1, action: type.id === 'docx' ? this.wordAction() : DEFAULT_WORD_ACTION };
        this.showFileProblem(fileReadMessage(failure, { kind: type.id, fileName: file.name }));
      },
    );
  }

  // Akcje komunikatu przy polu pliku.
  protected onFileErrorAction(action: MessageActionId): void {
    if (action === 'pick') {
      this.openFilePicker();
      return;
    }
    const upload = this.pending;
    if (upload && !this.busy()) this.analyse(upload);
  }

  // Escape na przycisku „Wybierz plik”: po błędzie fokus stoi właśnie tu (nie w komunikacie), a komunikat opisuje ten
  // przycisk (aria-describedby) – Escape zamyka więc komunikat także stąd. Fokus zostaje na przycisku. Bez komunikatu
  // klawisz nie jest obsługiwany (zdarzenie biegnie dalej).
  protected onPickEscape(event: Event): void {
    if (!this.fileError()) return;
    event.preventDefault();
    event.stopPropagation();
    this.dismissFileError();
  }

  // Zamknięcie komunikatu (przycisk albo Escape): fokus wraca na „Wybierz plik”, żeby nie spadł na body.
  protected dismissFileError(): void {
    this.fileError.set(null);
    this.pending = null;
    this.pickButton()?.nativeElement.focus();
  }

  // Fokus na „Wybierz plik” po ponownym wyrenderowaniu formularza.
  private focusPickButton(): void {
    afterNextRender(() => this.pickButton()?.nativeElement.focus(), { injector: this.injector });
  }

  private static defaultWcagVersion(): WcagVersion {
    const standards = fileTypeConfig('xlsx').standards;
    return standards.kind === 'fixed' ? standards.defaultVersion : '2.2';
  }

  private reset(): void {
    this.request?.unsubscribe();
    this.previewRequest?.unsubscribe();
    this.busy.set(false);
    this.error.set(null);
    this.result.set(null);
    this.xlsxResult.set(null);
    this.galleryResult.set(null);
    this.tab.set('summary');
    this.standardTab.set(null);
    this.clearFilters();
    this.filtersOpen.set(false);
    this.page.set(1);
    this.selectedFinding.set(null);
    this.preview.set(null);
    this.previewError.set(null);
    this.previewBusy.set(false);
    this.closeLocation();
    this.verified.set(new Set());
    this.scoreRequest?.unsubscribe();
    this.scoreRequest = null;
    this.adjustedScore.set(null);
    this.checkedManual.set(new Set());
    this.exportRequest?.unsubscribe();
    this.exporting.set(null);
    this.exportError.set(null);
  }

  // Weryfikacja Word i Excel: ten sam mechanizm, klucz to identyfikator raportu z modelu widoku.
  private persistVerified(): void {
    const reportId = this.vm()?.reportId;
    if (!reportId) return;
    try {
      localStorage.setItem(`wcag-verified:${reportId}`, JSON.stringify([...this.verified()]));
    } catch {
      // Brak localStorage (tryb prywatny) nie przeszkadza w pracy; stan zostaje w pamięci ekranu.
    }
  }

  private restoreVerified(reportId: string | null): ReadonlySet<number> {
    if (!reportId) return new Set();
    try {
      const raw = localStorage.getItem(`wcag-verified:${reportId}`);
      return new Set(raw ? (JSON.parse(raw) as number[]) : []);
    } catch {
      return new Set();
    }
  }
}
