import { NOTICE_COLORS, NOTICE_CONTRAST_PAIRS, NOTICE_SEVERITY_COLORS, NoticeColor } from './notice.colors';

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

describe('Notice colours', () => {
  it('computes the WCAG contrast ratio correctly for reference pairs', () => {
    expect(contrast('#000000', '#ffffff')).toBeCloseTo(21, 5);
    expect(contrast('#777777', '#ffffff')).toBeCloseTo(4.48, 2);
    // Globalna pomarańczowa obwódka fokusu nie ma 3:1 na tle błędu – dlatego komunikat ma własną (indygo).
    expect(contrast('#ff6200', NOTICE_COLORS.errorBg)).toBeLessThan(3);
  });

  it('uses six-digit hex colours only and repeats the global tokens it relies on', () => {
    for (const value of Object.values(NOTICE_COLORS)) expect(value).toMatch(/^#[0-9a-f]{6}$/);
    expect(NOTICE_COLORS.panel).toBe('#eef1f5');
    expect(NOTICE_COLORS.text).toBe('#1f2933');
    expect(NOTICE_COLORS.button).toBe('#4338ca');
  });

  it.each(NOTICE_CONTRAST_PAIRS.map((pair) => [pair.what, pair] as const))('meets the WCAG threshold: %s', (_what, pair) => {
    expect(contrast(NOTICE_COLORS[pair.fg], NOTICE_COLORS[pair.bg])).toBeGreaterThanOrEqual(pair.min);
  });

  it('checks every severity against text, icon, edge and focus', () => {
    for (const { bg, accent } of Object.values(NOTICE_SEVERITY_COLORS)) {
      const pairs = NOTICE_CONTRAST_PAIRS.filter((pair) => pair.bg === bg || pair.fg === accent);
      expect(pairs.filter((pair) => pair.min === 4.5).length).toBeGreaterThanOrEqual(4);
      expect(pairs.filter((pair) => pair.min === 3).length).toBeGreaterThanOrEqual(4);
    }
  });

  it('covers every colour with at least one checked pair', () => {
    const used = new Set<NoticeColor>(NOTICE_CONTRAST_PAIRS.flatMap((pair) => [pair.fg, pair.bg]));
    expect([...used].sort()).toEqual((Object.keys(NOTICE_COLORS) as NoticeColor[]).sort());
  });

  it('gives every severity a different background and accent (and a different icon shape in the template)', () => {
    const palettes = Object.values(NOTICE_SEVERITY_COLORS);
    expect(new Set(palettes.map((p) => NOTICE_COLORS[p.bg])).size).toBe(palettes.length);
    expect(new Set(palettes.map((p) => NOTICE_COLORS[p.accent])).size).toBe(palettes.length);
  });
});
