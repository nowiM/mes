import { useEffect, useState } from 'react';
import { readStored, writeStored, type Theme } from '../lib/theme';
import Icon from './Icons';

export type PageKey = 'monitor' | 'codes' | 'plan' | 'settings' | 'status';

export const MENU: { key: PageKey; label: string }[] = [
  { key: 'monitor', label: '모니터링' },
  { key: 'codes', label: '코드 관리' },
  { key: 'plan', label: '생산 계획' },
  { key: 'settings', label: '설비 설정' },
  { key: 'status', label: '수신 상태' },
];

const KEY = 'mes-sidebar';

const matches = (query: string) => window.matchMedia?.(query).matches ?? false;
/** Phone: the open sidebar covers the page, so it closes itself after use and is never remembered as open. */
const OVERLAY = '(max-width: 760px)';
const isOverlay = () => matches(OVERLAY);

function initiallyOpen(): boolean {
  if (isOverlay()) return false;
  const saved = readStored(KEY);
  if (saved !== null) return saved === 'open';
  return !matches('(max-width: 1000px)');
}

interface NavBarProps {
  current: PageKey;
  theme: Theme;
  onSelect: (key: PageKey) => void;
  onToggleTheme: () => void;
  onLogout: () => void;
}

export default function NavBar({ current, theme, onSelect, onToggleTheme, onLogout }: NavBarProps) {
  const [open, setOpen] = useState(initiallyOpen);
  const themeLabel = theme === 'dark' ? '라이트 모드' : '다크 모드';
  const toggleLabel = open ? '메뉴 접기' : '메뉴 펼치기';
  // Collapsed: the visible text is gone, so the name comes from aria-label and a native tooltip.
  const named = (label: string) => (open ? {} : { 'aria-label': label, title: label });

  function toggle() {
    if (!isOverlay()) writeStored(KEY, open ? 'closed' : 'open');
    setOpen(!open);
  }

  function select(key: PageKey) {
    if (isOverlay()) setOpen(false);
    onSelect(key);
  }

  // Turning a phone upright switches to the overlay: do not cover the page with it.
  useEffect(() => {
    const query = window.matchMedia?.(OVERLAY);
    const onChange = () => {
      if (query.matches) setOpen(false);
    };
    query?.addEventListener?.('change', onChange);
    return () => query?.removeEventListener?.('change', onChange);
  }, []);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape' && isOverlay()) setOpen(false);
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open]);

  return (
    <>
      {open && <div className="sidebar-backdrop" onClick={() => setOpen(false)} />}
      <aside className="sidebar" data-open={open}>
        <div className="sidebar-head">
          <span className="sidebar-brand">MES</span>
          <button
            type="button"
            className="icon-button"
            aria-label={toggleLabel}
            title={toggleLabel}
            aria-expanded={open}
            aria-controls="main-menu"
            onClick={toggle}
          >
            <Icon name={open ? 'collapse' : 'expand'} />
          </button>
        </div>
        <nav id="main-menu" aria-label="주 메뉴">
          {MENU.map((m) => (
            <button
              key={m.key}
              type="button"
              className="menu-item"
              aria-current={m.key === current ? 'page' : undefined}
              onClick={() => select(m.key)}
              {...named(m.label)}
            >
              <Icon name={m.key} />
              {open && <span>{m.label}</span>}
            </button>
          ))}
        </nav>
        <div className="sidebar-foot">
          <button type="button" className="menu-item" onClick={onToggleTheme} {...named(themeLabel)}>
            <Icon name={theme === 'dark' ? 'sun' : 'moon'} />
            {open && <span>{themeLabel}</span>}
          </button>
          <button type="button" className="menu-item" onClick={onLogout} {...named('로그아웃')}>
            <Icon name="logout" />
            {open && <span>로그아웃</span>}
          </button>
        </div>
      </aside>
    </>
  );
}
