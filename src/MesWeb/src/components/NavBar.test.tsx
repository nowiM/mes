import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import NavBar from './NavBar';
import { useTheme } from '../lib/theme';

const noop = () => undefined;

function Harness({ onSelect = noop }: { onSelect?: (key: string) => void }) {
  const [theme, toggle] = useTheme();
  return <NavBar current="monitor" theme={theme} onSelect={onSelect} onToggleTheme={toggle} onLogout={noop} />;
}

beforeEach(() => localStorage.clear());
afterEach(() => vi.unstubAllGlobals());

describe('Sidebar', () => {
  it('Collapsing_hides_labels_but_keeps_menu_usable', async () => {
    const user = userEvent.setup();
    const onSelect = vi.fn();
    render(<Harness onSelect={onSelect} />);
    expect(screen.getByText('생산 계획')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '메뉴 접기' }));
    expect(screen.queryByText('생산 계획')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: '메뉴 펼치기' })).toHaveAttribute('aria-expanded', 'false');

    await user.click(screen.getByRole('button', { name: '생산 계획' }));
    expect(onSelect).toHaveBeenCalledWith('plan');
  });

  it('Remembers_collapsed_state', async () => {
    const user = userEvent.setup();
    const { unmount } = render(<Harness />);
    await user.click(screen.getByRole('button', { name: '메뉴 접기' }));
    unmount();
    render(<Harness />);
    expect(screen.getByRole('button', { name: '메뉴 펼치기' })).toBeInTheDocument();
  });
});

describe('Sidebar_on_phone', () => {
  beforeEach(() => vi.stubGlobal('matchMedia', (q: string) => ({ matches: q.includes('max-width') })));

  it('Starts_closed_even_if_open_was_remembered', () => {
    localStorage.setItem('mes-sidebar', 'open');
    render(<Harness />);
    expect(screen.getByRole('button', { name: '메뉴 펼치기' })).toBeInTheDocument();
  });

  it('Closes_after_choosing_a_menu_and_on_escape', async () => {
    const user = userEvent.setup();
    render(<Harness />);
    await user.click(screen.getByRole('button', { name: '메뉴 펼치기' }));
    await user.click(screen.getByRole('button', { name: '생산 계획' }));
    expect(screen.getByRole('button', { name: '메뉴 펼치기' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '메뉴 펼치기' }));
    await user.keyboard('{Escape}');
    expect(screen.getByRole('button', { name: '메뉴 펼치기' })).toBeInTheDocument();
  });
});

describe('Theme', () => {
  it('Toggle_switches_document_theme_and_is_remembered', async () => {
    const user = userEvent.setup();
    const { unmount } = render(<Harness />);
    expect(document.documentElement.dataset.theme).toBe('light');
    await user.click(screen.getByRole('button', { name: '다크 모드' }));
    expect(document.documentElement.dataset.theme).toBe('dark');
    unmount();
    render(<Harness />);
    expect(screen.getByRole('button', { name: '라이트 모드' })).toBeInTheDocument();
  });

  it('Follows_OS_setting_until_chosen', () => {
    vi.stubGlobal('matchMedia', (q: string) => ({ matches: q.includes('dark') }));
    render(<Harness />);
    expect(document.documentElement.dataset.theme).toBe('dark');
  });

  it('Works_when_storage_is_blocked', async () => {
    vi.stubGlobal('localStorage', {
      getItem: () => { throw new Error('blocked'); },
      setItem: () => { throw new Error('blocked'); },
      clear: () => undefined,
    });
    const user = userEvent.setup();
    render(<Harness />);
    await user.click(screen.getByRole('button', { name: '다크 모드' }));
    expect(document.documentElement.dataset.theme).toBe('dark');
  });
});
