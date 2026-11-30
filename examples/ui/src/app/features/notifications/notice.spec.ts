import { Component, signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MessageActionId, MessageSeverity, UserMessage } from '../../core/user-messages';
import { axeViolations } from '../../testing/a11y';
import { Notice } from './notice';
import { NOTICE_COLORS } from './notice.colors';

function message(overrides: Partial<UserMessage> = {}): UserMessage {
  return {
    code: 'file-in-use',
    severity: 'error',
    title: 'Nie udało się odczytać pliku',
    cause: 'Plik „pismo.docx” jest teraz używany przez inny program.',
    next: 'Zamknij plik w programie Word albo wczytaj jego kopię.',
    details: 'Błąd odczytu pliku w przeglądarce: NotReadableError.',
    actions: [
      { id: 'retry', label: 'Spróbuj ponownie' },
      { id: 'pick', label: 'Wybierz inny plik' },
    ],
    ...overrides,
  };
}

// Ekran z polem, którego dotyczy komunikat – jak pole pliku w walidatorze.
@Component({
  imports: [Notice],
  template: `
    <main>
      <h1>Ekran</h1>
      <button type="button" id="field" [attr.aria-describedby]="shown() ? 'problem' : null">Wybierz plik</button>
      @if (shown()) {
        <app-notice [message]="message()" messageId="problem" [dismissible]="dismissible()" (action)="actions.push($event)" (dismissed)="dismissed = dismissed + 1" />
      }
    </main>
  `,
})
class Host {
  readonly message = signal(message());
  readonly shown = signal(true);
  readonly dismissible = signal(true);
  actions: MessageActionId[] = [];
  dismissed = 0;
}

describe('Notice', () => {
  function render(initial: UserMessage = message()) {
    const fixture = TestBed.createComponent(Host);
    fixture.componentInstance.message.set(initial);
    document.body.appendChild(fixture.nativeElement);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const q = <T extends HTMLElement = HTMLElement>(selector: string) => el.querySelector<T>(selector);
    return { fixture, host: fixture.componentInstance, el, q };
  }

  afterEach(() => document.body.replaceChildren());

  it('shows the title, the cause and the next step', () => {
    const { q } = render();
    expect(q('.notice-title')!.textContent).toBe('Błąd: Nie udało się odczytać pliku');
    expect(q('.notice-cause')!.textContent).toBe('Plik „pismo.docx” jest teraz używany przez inny program.');
    expect(q('.notice-next')!.textContent).toBe('Zamknij plik w programie Word albo wczytaj jego kopię.');
  });

  it('leaves out the next step, the details and the actions when the message has none', () => {
    const { q } = render(message({ next: '', details: null, actions: [] }));
    expect(q('.notice-next')).toBeNull();
    expect(q('details')).toBeNull();
    expect(q('.notice-actions')).toBeNull();
  });

  // ------------------------------------------------------------ role i ogłoszenie

  it.each([
    ['error', 'alert', 'Błąd'],
    ['warning', 'status', 'Ostrzeżenie'],
    ['info', 'status', 'Informacja'],
  ] as const)('announces %s with role="%s" and says the severity in words', (severity: MessageSeverity, role, label) => {
    const { q } = render(message({ severity }));
    const region = q('#problem')!;
    expect(region.getAttribute('role')).toBe(role);
    // Waga słowem przed tytułem (dla czytnika), nie samym kolorem.
    expect(q('.notice-title .visually-hidden')!.textContent).toBe(`${label}: `);
    expect(q('app-notice')!.getAttribute('data-severity')).toBe(severity);
  });

  it('keeps the buttons and the technical details outside the announced region', () => {
    const { q } = render();
    const region = q('[role="alert"]')!;
    expect(region.querySelectorAll('button, details, summary').length).toBe(0);
    expect(region.textContent).not.toContain('Spróbuj ponownie');
    expect(region.textContent).not.toContain('NotReadableError');
  });

  it('gives the region the id used by aria-describedby of the related field', () => {
    const { q } = render();
    expect(q('#field')!.getAttribute('aria-describedby')).toBe('problem');
    expect(q('#problem')!.getAttribute('data-testid')).toBe('problem');
  });

  it('shows a different icon shape for each severity, hidden from assistive technology', () => {
    const shapes = (['error', 'warning', 'info'] as const).map((severity) => {
      const { q } = render(message({ severity }));
      const icon = q('.notice-icon')!;
      expect(icon.getAttribute('aria-hidden')).toBe('true');
      expect(icon.querySelector('svg')!.getAttribute('focusable')).toBe('false');
      const shape = icon.querySelector('svg')!.firstElementChild!;
      const d = `${shape.tagName}:${shape.getAttribute('d') ?? shape.getAttribute('r')}`;
      document.body.replaceChildren();
      return d;
    });
    expect(new Set(shapes).size).toBe(3);
  });

  // ------------------------------------------------------------ szczegóły techniczne

  it('hides technical details in a collapsed <details> named "Szczegóły techniczne"', () => {
    const { q } = render();
    const details = q<HTMLDetailsElement>('details')!;
    expect(details.open).toBe(false);
    expect(details.querySelector('summary')!.textContent).toBe('Szczegóły techniczne');
    expect(details.querySelector('p')!.textContent).toBe('Błąd odczytu pliku w przeglądarce: NotReadableError.');
  });

  // ------------------------------------------------------------ akcje i klawiatura

  it('emits the chosen action; the first action is the primary button', () => {
    const { host, q, el } = render();
    const buttons = Array.from(el.querySelectorAll<HTMLButtonElement>('.notice-actions button'));
    expect(buttons.map((b) => b.textContent)).toEqual(['Spróbuj ponownie', 'Wybierz inny plik']);
    expect(buttons.map((b) => b.classList.contains('secondary'))).toEqual([false, true]);
    expect(buttons.every((b) => b.type === 'button')).toBe(true);

    q('[data-testid="notice-action-retry"]')!.click();
    q('[data-testid="notice-action-pick"]')!.click();
    expect(host.actions).toEqual(['retry', 'pick']);
    expect(host.dismissed).toBe(0);
  });

  it('closes with the named close button', () => {
    const { host, q } = render();
    const close = q<HTMLButtonElement>('[data-testid="notice-close"]')!;
    expect(close.getAttribute('aria-label')).toBe('Zamknij komunikat');
    expect(close.querySelector('svg')!.getAttribute('aria-hidden')).toBe('true');
    close.click();
    expect(host.dismissed).toBe(1);
  });

  it('closes with Escape when the focus is inside the notice, and only then', () => {
    const { host, q } = render();
    const escape = () => new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true });

    q('#field')!.dispatchEvent(escape());
    expect(host.dismissed).toBe(0);

    q('[data-testid="notice-action-retry"]')!.dispatchEvent(escape());
    expect(host.dismissed).toBe(1);
    q('summary')!.dispatchEvent(escape());
    expect(host.dismissed).toBe(2);
  });

  it('cannot be closed when it is not dismissible', () => {
    const { fixture, host, q } = render();
    host.dismissible.set(false);
    fixture.detectChanges();

    expect(q('[data-testid="notice-close"]')).toBeNull();
    q('[data-testid="notice-action-retry"]')!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true }));
    expect(host.dismissed).toBe(0);
  });

  it('reaches every control with the keyboard in reading order: details, actions, close', () => {
    const { el } = render();
    const focusable = Array.from(el.querySelectorAll<HTMLElement>('app-notice summary, app-notice button'));
    expect(focusable.map((n) => n.textContent!.trim() || n.getAttribute('aria-label'))).toEqual(['Szczegóły techniczne', 'Spróbuj ponownie', 'Wybierz inny plik', 'Zamknij komunikat']);
    expect(focusable.every((n) => n.tabIndex === 0)).toBe(true);
  });

  // ------------------------------------------------------------ fokus i trwałość

  it('does not move the focus when it appears or when its message changes', () => {
    const { fixture, host, q } = render();
    host.shown.set(false);
    fixture.detectChanges();
    q('#field')!.focus();

    host.shown.set(true);
    fixture.detectChanges();
    expect(document.activeElement).toBe(q('#field'));

    host.message.set(message({ title: 'Nie znaleziono pliku', code: 'file-missing' }));
    fixture.detectChanges();
    expect(document.activeElement).toBe(q('#field'));
    expect(q('.notice-title')!.textContent).toContain('Nie znaleziono pliku');
  });

  it('stays on screen until it is closed – no auto-dismiss (WCAG 2.2.1)', () => {
    vi.useFakeTimers();
    try {
      const { fixture, host, q } = render();
      vi.advanceTimersByTime(10 * 60 * 1000);
      fixture.detectChanges();
      expect(q('.notice')).toBeTruthy();
      expect(host.dismissed).toBe(0);
    } finally {
      vi.useRealTimers();
    }
  });

  // ------------------------------------------------------------ kolory i ruch

  it('exposes the colours of its severity as CSS variables on the host', () => {
    const { fixture, host, q } = render();
    const style = () => q('app-notice')!.style;
    expect(style().getPropertyValue('--nt-bg')).toBe(NOTICE_COLORS.errorBg);
    expect(style().getPropertyValue('--nt-accent')).toBe(NOTICE_COLORS.errorAccent);
    expect(style().getPropertyValue('--nt-button')).toBe(NOTICE_COLORS.button);

    host.message.set(message({ severity: 'warning' }));
    fixture.detectChanges();
    expect(style().getPropertyValue('--nt-bg')).toBe(NOTICE_COLORS.warningBg);
    host.message.set(message({ severity: 'info' }));
    fixture.detectChanges();
    expect(style().getPropertyValue('--nt-accent')).toBe(NOTICE_COLORS.infoAccent);
  });

  // ------------------------------------------------------------ axe

  it.each(['error', 'warning', 'info'] as const)('has no axe violations (WCAG 2.x A and AA): %s', async (severity) => {
    const { el } = render(message({ severity }));
    expect(await axeViolations(el)).toEqual([]);
  });

  it('has no axe violations with the details expanded and without actions', async () => {
    const { fixture, el, q } = render(message({ actions: [] }));
    q<HTMLDetailsElement>('details')!.open = true;
    fixture.detectChanges();
    expect(await axeViolations(el)).toEqual([]);
  });
});
