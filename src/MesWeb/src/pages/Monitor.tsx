import { useCallback, useEffect, useRef, useState } from 'react';
import { api } from '../api/client';
import PlantScene from '../components/PlantScene';
import type { Theme } from '../lib/theme';

interface Latest {
  equipmentName: string | null;
  currentProductName: string | null;
  nextProductName: string | null;
  productionQty: number | null;
  targetQty: number | null;
  running: boolean | null;
  currentSpm: number | null;
  targetSpm: number | null;
  commStatus: 'OK' | 'DOWN';
  lastReceivedAt: string | null;
}

const POLL_MS = 10000;

const num = (v: number | null) => (v === null ? '-' : v.toLocaleString('en-US'));
const str = (v: string | null) => (v === null ? '-' : v);

/** Gap between the press and the data panel, bridged by the leader line. */
const LEADER = 130;
const EDGE = 16;
/** Same width as the stacked layout's container query in styles.css. */
const STACK_BELOW = 820;

interface Placement {
  left: number;
  top: number;
  x: number;
  y: number;
}

export default function Monitor({ theme = 'light' }: { theme?: Theme }) {
  const [data, setData] = useState<Latest | null>(null);
  const stage = useRef<HTMLElement>(null);
  const panel = useRef<HTMLDivElement>(null);
  // null = no 3D anchor (narrow screen or no WebGL): the panel stays in its default place
  const [place, setPlace] = useState<Placement | null>(null);

  const onAnchor = useCallback((x: number, y: number) => {
    const s = stage.current;
    const p = panel.current;
    if (!s || !p || s.clientWidth <= STACK_BELOW) {
      setPlace(null);
      return;
    }
    const left = Math.min(x + LEADER, s.clientWidth - p.offsetWidth - EDGE);
    const top = Math.max(EDGE, Math.min(y - 170, s.clientHeight - p.offsetHeight - EDGE));
    setPlace({ left, top, x, y });
  }, []);

  useEffect(() => {
    let active = true;
    async function load() {
      try {
        const result = await api<Latest>('GET', '/api/equipment/latest');
        if (active) setData(result);
      } catch {
        // keep previous values; 401 is handled globally by the api client
      }
    }
    void load();
    const timer = setInterval(() => void load(), POLL_MS);
    return () => {
      active = false;
      clearInterval(timer);
    };
  }, []);

  const running = data?.running ?? null;
  const down = data === null || data.commStatus === 'DOWN';
  const qty = data?.productionQty ?? null;
  const target = data?.targetQty ?? null;
  const progress = qty !== null && target ? Math.min(1, qty / target) : 0;
  const state = down ? 'down' : running ? 'running' : 'stopped';
  const lastReceived = data?.lastReceivedAt ? data.lastReceivedAt.replace('T', ' ') : null;

  return (
    <section className="monitor" ref={stage}>
      <PlantScene view="monitor" theme={theme} state={state} progress={progress} spm={data?.currentSpm ?? 0} onAnchor={onAnchor} />
      <header className="monitor-head">
        <h2>모니터링</h2>
        {lastReceived && <p>마지막 수신 {lastReceived}</p>}
        {down && (
          <p role="alert" className="notice notice-error">
            통신 끊김
          </p>
        )}
      </header>

      {place && (
        <svg className="leader" aria-hidden="true">
          <path d={`M${place.x} ${place.y}L${place.left} ${Math.max(place.top + 28, Math.min(place.y - 40, place.top + 200))}`} />
          <circle cx={place.x} cy={place.y} r="4.5" />
        </svg>
      )}
      <div
        ref={panel}
        className="press-panel"
        data-state={state}
        data-placed={place !== null}
        style={place ? { left: place.left, top: place.top } : undefined}
      >
        <dl>
          <div className="row row-name">
            <dt>설비명</dt>
            <dd data-testid="equipment">{str(data?.equipmentName ?? null)}</dd>
          </div>
          <div className="row row-state">
            <dt>가동 상태</dt>
            <dd data-testid="running">{running === null ? '-' : running ? '가동' : '비가동'}</dd>
          </div>
          <div className="row row-wide">
            <dt>현재 생산</dt>
            <dd data-testid="current">{str(data?.currentProductName ?? null)}</dd>
          </div>
          <div className="row row-wide">
            <dt>다음 생산 예정</dt>
            <dd data-testid="next">{str(data?.nextProductName ?? null)}</dd>
          </div>
          <div className="row row-figure">
            <dt>생산수량 / 목표</dt>
            <dd data-testid="qty">
              <b>{num(qty)}</b> / {num(target)}
            </dd>
          </div>
          <div className="row row-figure">
            <dt>SPM / 목표</dt>
            <dd data-testid="spm">
              <b>{num(data?.currentSpm ?? null)}</b> / {num(data?.targetSpm ?? null)}
            </dd>
          </div>
        </dl>
        <div className="attainment">
          <div
            className="attainment-bar"
            role="progressbar"
            aria-label="생산 달성률"
            aria-valuemin={0}
            aria-valuemax={100}
            aria-valuenow={Math.floor(progress * 100)}
          >
            <i style={{ width: `${progress * 100}%` }} />
          </div>
          <span>달성률 {target ? `${Math.floor(progress * 100)}%` : '없음'}</span>
        </div>
      </div>
    </section>
  );
}
