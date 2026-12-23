import { useEffect, useState } from 'react';
import { api } from '../api/client';

interface Latest {
  commStatus: 'OK' | 'DOWN';
  lastReceivedAt: string | null;
}

const POLL_MS = 10000;

export default function Status() {
  const [data, setData] = useState<Latest | null>(null);

  useEffect(() => {
    let active = true;
    async function load() {
      try {
        const result = await api<Latest>('GET', '/api/equipment/latest');
        if (active) setData(result);
      } catch {
        // keep previous values
      }
    }
    void load();
    const timer = setInterval(() => void load(), POLL_MS);
    return () => {
      active = false;
      clearInterval(timer);
    };
  }, []);

  const last = data?.lastReceivedAt ? data.lastReceivedAt.replace('T', ' ') : '-';
  const comm = data?.commStatus === 'OK' ? '정상' : '통신 끊김';

  return (
    <section className="page">
      <h2>수신 상태</h2>
      <dl className="status-list">
        <dt>마지막 수신 시각</dt>
        <dd data-testid="last">{last}</dd>
        <dt>통신 상태</dt>
        <dd data-testid="comm" data-ok={data?.commStatus === 'OK'}>{comm}</dd>
      </dl>
    </section>
  );
}
