import { SCORE_COLORS, SCORE_CONTRAST_PAIRS, SCORE_CSS_VARS, ScoreColor, scoreCssName } from './score.colors';

// Kontrast wg WCAG 2.x: luminancja względna sRGB i współczynnik (L1 + 0,05) / (L2 + 0,05).
function luminance(hex: string): number {
  const [r, g, b] = [1, 3, 5].map((i) => {
    const c = parseInt(hex.slice(i, i + 2), 16) / 255;
    return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

function contrast(a: string, b: string): number {
  const [hi, lo] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return (hi + 0.05) / (lo + 0.05);
}

describe('Score block and criticality badge colours', () => {
  it('computes the WCAG contrast ratio correctly for reference pairs', () => {
    expect(contrast('#000000', '#ffffff')).toBeCloseTo(21, 5);
    expect(contrast('#777777', '#ffffff')).toBeCloseTo(4.48, 2);
  });

  it('uses six-digit hex colours only and keeps shared colours in line with the global tokens', () => {
    for (const value of Object.values(SCORE_COLORS)) expect(value).toMatch(/^#[0-9a-f]{6}$/);
    // src/styles.scss: --surface, --page, --select-bg, --ink (#333), --indigo.
    expect(SCORE_COLORS.surface).toBe('#ffffff');
    expect(SCORE_COLORS.page).toBe('#f4f4f4');
    expect(SCORE_COLORS.selected).toBe('#fff4ea');
    expect(SCORE_COLORS.text).toBe('#333333');
    expect(SCORE_COLORS.meterFill).toBe('#524fb7');
  });

  it.each(SCORE_CONTRAST_PAIRS.map((pair) => [pair.what, pair] as const))('meets the WCAG threshold: %s', (_what, pair) => {
    expect(contrast(SCORE_COLORS[pair.fg], SCORE_COLORS[pair.bg])).toBeGreaterThanOrEqual(pair.min);
  });

  it('checks the meter bar against its track (3:1) and every badge text against its own background (4.5:1)', () => {
    expect(contrast(SCORE_COLORS.meterFill, SCORE_COLORS.meterTrack)).toBeGreaterThanOrEqual(3);
    for (const level of ['critical', 'high', 'medium', 'low'] as const) {
      expect(contrast(SCORE_COLORS[`${level}Text`], SCORE_COLORS[`${level}Bg`])).toBeGreaterThanOrEqual(4.5);
    }
  });

  it('covers every colour with at least one checked pair', () => {
    const used = new Set<ScoreColor>(SCORE_CONTRAST_PAIRS.flatMap((pair) => [pair.fg, pair.bg]));
    expect([...used].sort()).toEqual((Object.keys(SCORE_COLORS) as ScoreColor[]).sort());
  });

  it('exposes every colour as a CSS variable', () => {
    expect(scoreCssName('meterFill')).toBe('--sc-meter-fill');
    expect(Object.keys(SCORE_CSS_VARS)).toHaveLength(Object.keys(SCORE_COLORS).length);
    expect(SCORE_CSS_VARS['--sc-critical-bg']).toBe(SCORE_COLORS.criticalBg);
  });
});
