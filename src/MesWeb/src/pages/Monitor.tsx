import { useEffect, useState } from 'react';
import { api } from '../api/client';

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

export default function Monitor() {
  const [data, setData] = useState<Latest | null>(null);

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

  return (
    <section>
      <h2>모니터링</h2>
      {(data === null || data.commStatus === 'DOWN') && <p role="alert">통신 끊김</p>}
      <dl>
        <dt>설비명</dt>
        <dd data-testid="equipment">{str(data?.equipmentName ?? null)}</dd>
        <dt>현재 생산</dt>
        <dd data-testid="current">{str(data?.currentProductName ?? null)}</dd>
        <dt>다음 생산 예정</dt>
        <dd data-testid="next">{str(data?.nextProductName ?? null)}</dd>
        <dt>생산수량</dt>
        <dd data-testid="qty">
          {num(data?.productionQty ?? null)} / {num(data?.targetQty ?? null)}
        </dd>
        <dt>가동 상태</dt>
        <dd data-testid="running">{running === null ? '-' : running ? '가동' : '비가동'}</dd>
        <dt>SPM</dt>
        <dd data-testid="spm">
          {num(data?.currentSpm ?? null)} / {num(data?.targetSpm ?? null)}
        </dd>
      </dl>
    </section>
  );
}
