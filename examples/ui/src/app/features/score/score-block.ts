import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { RESULT_CRITICALITIES, ResultCriticality, ResultScore, formatWeight } from '../../core/results-score';
import { CriticalityBadge } from './criticality-badge';
import { SCORE_CSS_VARS } from './score.colors';

let nextId = 0;

// Blok wskaźnika automatycznego u góry zakładki „Podsumowanie” – ten sam dla Word i Excel. Pokazuje liczbę 0–100
// (tekstem i paskiem role="meter" z aria-valuetext), bezpośrednio pod nią zawsze widoczne zdanie pokrycia („Policzono
// 2 z 55 kryteriów; …” – także opis paska przez aria-describedby) i zastrzeżenie, potem liczniki krytyczności, wiersze
// standardów i zwijane „Jak to policzono” z rozbiciem. Bez progu „zaliczenia”: pasek ma neutralny kolor, a brak
// policzonych pozycji to „brak danych”, nie 100.
@Component({
  selector: 'app-score-block',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CriticalityBadge],
  templateUrl: './score-block.html',
  styleUrl: './score-block.scss',
})
export class ScoreBlock {
  readonly score = input<ResultScore | null>(null);
  readonly counts = input<Record<ResultCriticality, number> | null>(null);

  protected readonly cssVars = SCORE_CSS_VARS;
  protected readonly levels = RESULT_CRITICALITIES;
  protected readonly formatWeight = formatWeight;
  protected readonly headingId = `score-heading-${nextId++}`;

  // Punkty pozycji: waga × mnożnik (np. 4 × 0,5 = 2).
  protected points(weight: number, credit: number): string {
    return formatWeight(weight * credit);
  }
}
