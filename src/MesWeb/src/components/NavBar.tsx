export type PageKey = 'monitor' | 'codes' | 'plan' | 'settings' | 'status';

export const MENU: { key: PageKey; label: string }[] = [
  { key: 'monitor', label: '모니터링' },
  { key: 'codes', label: '코드 관리' },
  { key: 'plan', label: '생산 계획' },
  { key: 'settings', label: '설비 설정' },
  { key: 'status', label: '수신 상태' },
];

interface NavBarProps {
  current: PageKey;
  onSelect: (key: PageKey) => void;
  onLogout: () => void;
}

export default function NavBar({ current, onSelect, onLogout }: NavBarProps) {
  return (
    <nav>
      {MENU.map((m) => (
        <button key={m.key} type="button" aria-current={m.key === current ? 'page' : undefined} onClick={() => onSelect(m.key)}>
          {m.label}
        </button>
      ))}
      <button type="button" onClick={onLogout}>로그아웃</button>
    </nav>
  );
}
