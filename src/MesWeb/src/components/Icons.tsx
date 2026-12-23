const PATHS = {
  // press: crown, uprights, slide, bed
  monitor: 'M4 4h16v4H4zM6 8v9M18 8v9M9 8v4h6V8M3 17h18v3H3z',
  codes: 'M4 12V4h8l8 8-8 8zM8 8h.01',
  plan: 'M4 6h16v14H4zM4 10h16M8 3v4M16 3v4M8 14h5M11 17h5',
  settings: 'M4 7h9M17 7h3M4 17h3M11 17h9M15 4.5v5M9 14.5v5',
  status: 'M3 12h4l3-7 4 14 3-7h4',
  logout: 'M10 4H4v16h6M9 12h11M16 8l4 4-4 4',
  sun: 'M12 8a4 4 0 100 8 4 4 0 000-8zM12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2',
  moon: 'M20 14.5A8.5 8.5 0 019.500 4a8.500 8.500 0 1010.500 10.500z',
  collapse: 'M3 5h18v14H3zM9 5v14M16 9l-3 3 3 3',
  expand: 'M3 5h18v14H3zM9 5v14M13 9l3 3-3 3',
  eye: 'M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12zM12 9a3 3 0 100 6 3 3 0 000-6z',
  eyeOff: 'M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12zM4 4l16 16',
} as const;

export type IconName = keyof typeof PATHS;

export default function Icon({ name }: { name: IconName }) {
  return (
    <svg className="icon" viewBox="0 0 24 24" width="22" height="22" aria-hidden="true" focusable="false">
      <path d={PATHS[name]} fill="none" stroke="currentColor" strokeWidth="1.7" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  );
}
