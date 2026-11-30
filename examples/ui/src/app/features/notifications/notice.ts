import { Component, computed, input, output } from '@angular/core';
import { MESSAGE_SEVERITY_LABEL, MessageActionId, UserMessage } from '../../core/user-messages';
import { NOTICE_COLORS, NOTICE_SEVERITY_COLORS } from './notice.colors';

// Komunikat przy miejscu, którego dotyczy („chmurka” przy polu pliku, w sekcji standardów): niemodalny, zostaje na ekranie
// do zamknięcia albo do następnej próby – nie znika sam (WCAG 2.2.1). Budowa: ikona + tytuł + przyczyna + następny krok,
// zwijane „Szczegóły techniczne”, akcje i przycisk zamknięcia.
// Dostępność:
//  - błąd ma role="alert", ostrzeżenie i informacja role="status"; regionem jest sam tekst (tytuł, przyczyna, krok),
//    a przyciski leżą poza nim, żeby czytnik nie odczytywał ich etykiet jako części komunikatu;
//  - waga nie jest oddana samym kolorem: każda ma inny kształt ikony i słowo („Błąd:”) czytane przed tytułem;
//  - komponent nie przenosi fokusu; Escape (fokus wewnątrz komunikatu) i przycisk „Zamknij komunikat” zgłaszają
//    zamknięcie, a ekran decyduje, dokąd wraca fokus. Escape z pola, którego komunikat dotyczy (fokus poza
//    komunikatem), obsługuje ekran – np. przycisk „Wybierz plik” w document-check (onPickEscape);
//  - animacja wejścia jest wyłączona przy prefers-reduced-motion.
// Kolory: notice.colors.ts (zmienne --nt-* na elemencie komponentu), kontrast liczony w notice.colors.spec.ts.
@Component({
  selector: 'app-notice',
  templateUrl: './notice.html',
  styleUrl: './notice.scss',
  host: {
    '[attr.data-severity]': 'message().severity',
    '[attr.data-code]': 'message().code',
    '[style.--nt-bg]': 'colors[palette().bg]',
    '[style.--nt-accent]': 'colors[palette().accent]',
    '[style.--nt-text]': 'colors.text',
    '[style.--nt-detail]': 'colors.detail',
    '[style.--nt-button]': 'colors.button',
    '[style.--nt-on-button]': 'colors.onButton',
    '[style.--nt-button-secondary]': 'colors.buttonSecondary',
    '(keydown.escape)': 'onEscape($event)',
  },
})
export class Notice {
  readonly message = input.required<UserMessage>();
  // Identyfikator (i data-testid) regionu z tekstem – do aria-describedby pola, którego komunikat dotyczy.
  readonly messageId = input<string | null>(null);
  readonly dismissible = input(true);

  readonly action = output<MessageActionId>();
  readonly dismissed = output<void>();

  protected readonly colors = NOTICE_COLORS;
  protected readonly palette = computed(() => NOTICE_SEVERITY_COLORS[this.message().severity]);
  protected readonly role = computed(() => (this.message().severity === 'error' ? 'alert' : 'status'));
  protected readonly severityLabel = computed(() => MESSAGE_SEVERITY_LABEL[this.message().severity]);

  protected onEscape(event: Event): void {
    if (!this.dismissible()) return;
    event.stopPropagation();
    this.dismissed.emit();
  }
}
