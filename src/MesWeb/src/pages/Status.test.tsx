import { afterEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen } from '@testing-library/react';
import Status from './Status';

function stub(body: unknown) {
  vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(body), { status: 200 })));
}

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe('Status', () => {
  it('Shows_last_received_time_formatted', async () => {
    stub({ commStatus: 'OK', lastReceivedAt: '2026-05-01T09:30:15' });
    render(<Status />);
    expect(await screen.findByText('2026-05-01 09:30:15')).toBeInTheDocument();
    expect(screen.getByTestId('comm')).toHaveTextContent('정상');
  });

  it('Null_shows_dash', async () => {
    stub({ commStatus: 'OK', lastReceivedAt: null });
    render(<Status />);
    expect(await screen.findByText('정상')).toBeInTheDocument();
    expect(screen.getByTestId('last')).toHaveTextContent('-');
  });

  it('DOWN_shows_통신_끊김', async () => {
    stub({ commStatus: 'DOWN', lastReceivedAt: '2026-05-01T09:30:15' });
    render(<Status />);
    expect(await screen.findByText('2026-05-01 09:30:15')).toBeInTheDocument();
    expect(screen.getByTestId('comm')).toHaveTextContent('통신 끊김');
  });

  it('Initial_state_before_response', () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    render(<Status />);
    expect(screen.getByTestId('last')).toHaveTextContent('-');
    expect(screen.getByTestId('comm')).toHaveTextContent('통신 끊김');
  });

  describe('polling', () => {
    const body = { commStatus: 'OK', lastReceivedAt: '2026-05-01T09:30:15' };
    const advance = (ms: number) =>
      act(async () => {
        await vi.advanceTimersByTimeAsync(ms);
      });

    afterEach(() => {
      vi.useRealTimers();
    });

    it('Refetches_after_10s_not_before', async () => {
      vi.useFakeTimers();
      const fetchMock = vi.fn(async () => new Response(JSON.stringify(body), { status: 200 }));
      vi.stubGlobal('fetch', fetchMock);
      render(<Status />);
      await advance(0);
      expect(fetchMock).toHaveBeenCalledTimes(1);
      await advance(9900);
      expect(fetchMock).toHaveBeenCalledTimes(1);
      await advance(100);
      expect(fetchMock).toHaveBeenCalledTimes(2);
    });

    it('Keeps_previous_values_when_refetch_fails', async () => {
      vi.useFakeTimers();
      let n = 0;
      const fetchMock = vi.fn(async () => {
        if (++n === 1) return new Response(JSON.stringify(body), { status: 200 });
        throw new Error('network');
      });
      vi.stubGlobal('fetch', fetchMock);
      render(<Status />);
      await advance(0);
      expect(screen.getByTestId('last')).toHaveTextContent('2026-05-01 09:30:15');
      await advance(10000);
      expect(fetchMock).toHaveBeenCalledTimes(2);
      expect(screen.getByTestId('last')).toHaveTextContent('2026-05-01 09:30:15');
      expect(screen.getByTestId('comm')).toHaveTextContent('정상');
    });

    it('Stops_polling_after_unmount', async () => {
      vi.useFakeTimers();
      const fetchMock = vi.fn(async () => new Response(JSON.stringify(body), { status: 200 }));
      vi.stubGlobal('fetch', fetchMock);
      const { unmount } = render(<Status />);
      await advance(0);
      unmount();
      await advance(30000);
      expect(fetchMock).toHaveBeenCalledTimes(1);
    });
  });
});
