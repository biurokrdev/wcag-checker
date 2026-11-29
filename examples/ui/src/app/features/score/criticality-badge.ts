import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RESULT_CRITICALITY_LABEL, RESULT_CRITICALITY_SHORT, ResultCriticality } from '../../core/results-score';
import { SCORE_CSS_VARS } from './score.colors';

// Odznaka krytyczności zgłoszenia: krytyczny / wysoki / średni / niski. Poziom jest zawsze podany TEKSTEM (kolor tylko
// go wzmacnia); czytnik ekranu słyszy „krytyczność: wysoki”. Domyślnie odznaka pokazuje skrót (C, H, M, L), a pełną
// nazwę – podpowiedź po najechaniu (wiersz listy, kontrole standardów). Wariant „full” pokazuje pełną nazwę (liczniki
// w podsumowaniu – tam odznaki są legendą), a „long” także przedrostek „krytyczność:” (panel szczegółów).
@Component({
  selector: 'app-criticality-badge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="crit" [class.short]="short()" [attr.data-criticality]="level()" [style]="cssVars" [attr.title]="long() ? null : 'Krytyczność: ' + label()"
    >@if (short()) {<span aria-hidden="true">{{ letter() }}</span
      ><span class="visually-hidden"> krytyczność: {{ label() }}</span
      >} @else {<span [class.visually-hidden]="!long()">krytyczność: </span>{{ label() }}}</span
  >`,
  styleUrl: './criticality-badge.scss',
})
export class CriticalityBadge {
  readonly level = input.required<ResultCriticality>();
  readonly long = input(false);
  readonly full = input(false);

  protected readonly cssVars = SCORE_CSS_VARS;
  protected readonly label = computed(() => RESULT_CRITICALITY_LABEL[this.level()]);
  protected readonly letter = computed(() => RESULT_CRITICALITY_SHORT[this.level()]);
  protected readonly short = computed(() => !this.long() && !this.full());
}
