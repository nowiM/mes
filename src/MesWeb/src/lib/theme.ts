import { useEffect, useState } from 'react';

export type Theme = 'light' | 'dark';

const KEY = 'mes-theme';

function initialTheme(): Theme {
  const saved = readStored(KEY);
  if (saved === 'light' || saved === 'dark') return saved;
  return window.matchMedia?.('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
}

/** localStorage may be blocked by browser policy; preferences are then kept for the session only. */
export function readStored(key: string): string | null {
  try {
    return localStorage.getItem(key);
  } catch {
    return null;
  }
}

export function writeStored(key: string, value: string): void {
  try {
    localStorage.setItem(key, value);
  } catch {
    // ignore
  }
}

export function useTheme(): [Theme, () => void] {
  const [theme, setTheme] = useState<Theme>(initialTheme);

  useEffect(() => {
    document.documentElement.dataset.theme = theme;
  }, [theme]);

  function toggle() {
    const next = theme === 'dark' ? 'light' : 'dark';
    writeStored(KEY, next);
    setTheme(next);
  }

  return [theme, toggle];
}
