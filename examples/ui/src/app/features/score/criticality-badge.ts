import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { RESULT_CRITICALITY_LABEL, ResultCriticality } from '../../core/results-score';
import { SCORE_CSS_VARS } from './score.colors';

// Odznaka krytyczności zgłoszenia: krytyczny / wysoki / średni / niski. Poziom jest zawsze podany TEKSTEM (kolor tylko
// go wzmacnia); czytnik ekranu słyszy „krytyczność: wysoki”. Wariant „long” pokazuje przedrostek także wzrokowo
// (panel szczegółów), wariant krótki ma go tylko dla czytników (wiersz listy, liczniki).
@Component({
  selector: 'app-criticality-badge',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="crit" [attr.data-criticality]="level()" [style]="cssVars" [attr.title]="long() ? null : 'Krytyczność: ' + label()"
    ><span [class.visually-hidden]="!long()">krytyczność: </span>{{ label() }}</span
  >`,
  styleUrl: './criticality-badge.scss',
})
export class CriticalityBadge {
  readonly level = input.required<ResultCriticality>();
  readonly long = input(false);

  protected readonly cssVars = SCORE_CSS_VARS;
  protected readonly label = computed(() => RESULT_CRITICALITY_LABEL[this.level()]);
}
