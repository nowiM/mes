import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen } from '@testing-library/react';
import Monitor from './Monitor';

const base = {
  equipmentName: '1500T',
  currentProductName: 'NE FR DR INR',
  nextProductName: 'NE RR DR INR',
  productionQty: 1230,
  targetQty: 5000,
  running: true,
  currentSpm: 60,
  targetSpm: 60000,
  commStatus: 'OK',
  lastReceivedAt: '2026-01-01T09:00:00',
};

function res(status: number, body?: unknown): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), { status });
}

async function mount(fetchMock: ReturnType<typeof vi.fn>) {
  vi.stubGlobal('fetch', fetchMock);
  const view = render(<Monitor />);
  await act(async () => {
    await vi.advanceTimersByTimeAsync(0);
  });
  return view;
}

const text = (id: string) => screen.getByTestId(id).textContent;

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
  vi.unstubAllGlobals();
});

describe('Monitor', () => {
  it('Renders_values_with_thousand_separators', async () => {
    await mount(vi.fn().mockResolvedValue(res(200, base)));
    expect(text('equipment')).toBe('1500T');
    expect(text('current')).toBe('NE FR DR INR');
    expect(text('next')).toBe('NE RR DR INR');
    expect(text('qty')).toBe('1,230 / 5,000');
    expect(text('running')).toBe('가동');
    expect(text('spm')).toBe('60 / 60,000');
  });

  it('Null_current_product_shows_dash_for_name_qty_target_and_running_shows_비가동', async () => {
    const body = { ...base, currentProductName: null, productionQty: null, targetQty: null, running: false };
    await mount(vi.fn().mockResolvedValue(res(200, body)));
    expect(text('current')).toBe('-');
    expect(text('qty')).toBe('- / -');
    expect(text('running')).toBe('비가동');
  });

  it('Null_next_shows_dash', async () => {
    await mount(vi.fn().mockResolvedValue(res(200, { ...base, nextProductName: null })));
    expect(text('next')).toBe('-');
  });

  it('Unregistered_name_shown_as_is', async () => {
    await mount(vi.fn().mockResolvedValue(res(200, { ...base, currentProductName: '미등록(7)' })));
    expect(text('current')).toBe('미등록(7)');
  });

  it('DOWN_shows_통신_끊김_with_last_values', async () => {
    await mount(vi.fn().mockResolvedValue(res(200, { ...base, commStatus: 'DOWN' })));
    expect(screen.getByText('통신 끊김')).toBeInTheDocument();
    expect(text('qty')).toBe('1,230 / 5,000');
  });

  it('OK_hides_통신_끊김', async () => {
    await mount(vi.fn().mockResolvedValue(res(200, base)));
    expect(screen.queryByText('통신 끊김')).not.toBeInTheDocument();
  });

  it('No_data_yet_shows_통신_끊김_after_failed_first_fetch', async () => {
    await mount(vi.fn().mockRejectedValue(new TypeError('network')));
    expect(screen.getByText('통신 끊김')).toBeInTheDocument();
    expect(text('equipment')).toBe('-');
  });

  it('Later_failure_keeps_previous_commStatus_OK_without_통신_끊김', async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(res(200, base)).mockRejectedValueOnce(new TypeError('network'));
    await mount(fetchMock);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(10000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);
    expect(screen.queryByText('통신 끊김')).not.toBeInTheDocument();
  });

  it('Before_first_reception_all_dash_and_통신_끊김', async () => {
    const body = {
      equipmentName: null, currentProductName: null, nextProductName: null, productionQty: null,
      targetQty: null, running: null, currentSpm: null, targetSpm: null, commStatus: 'DOWN', lastReceivedAt: null,
    };
    await mount(vi.fn().mockResolvedValue(res(200, body)));
    for (const id of ['equipment', 'current', 'next', 'running']) expect(text(id)).toBe('-');
    expect(text('qty')).toBe('- / -');
    expect(text('spm')).toBe('- / -');
    expect(screen.getByText('통신 끊김')).toBeInTheDocument();
  });

  it('Refetches_every_10_seconds', async () => {
    const fetchMock = vi.fn().mockImplementation(async () => res(200, base));
    await mount(fetchMock);
    expect(fetchMock).toHaveBeenCalledTimes(1);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(9900);
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(100);
    });
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('Failure_keeps_previous_values', async () => {
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(res(200, base))
      .mockRejectedValueOnce(new TypeError('network'))
      .mockResolvedValueOnce(res(500, { error: 'x' }));
    await mount(fetchMock);
    for (let i = 0; i < 2; i++) {
      await act(async () => {
        await vi.advanceTimersByTimeAsync(10000);
      });
    }
    expect(fetchMock).toHaveBeenCalledTimes(3);
    expect(text('qty')).toBe('1,230 / 5,000');
    expect(text('equipment')).toBe('1500T');
  });

  it('Unmount_stops_polling', async () => {
    const fetchMock = vi.fn().mockImplementation(async () => res(200, base));
    const { unmount } = await mount(fetchMock);
    unmount();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(30000);
    });
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('Value_updates_within_1_second_after_response', async () => {
    let resolveSecond!: (r: Response) => void;
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(res(200, base))
      .mockReturnValueOnce(new Promise<Response>((r) => (resolveSecond = r)));
    await mount(fetchMock);
    await act(async () => {
      await vi.advanceTimersByTimeAsync(10000);
    });
    expect(text('qty')).toBe('1,230 / 5,000');
    resolveSecond(res(200, { ...base, productionQty: 1231 }));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1000);
    });
    expect(text('qty')).toBe('1,231 / 5,000');
  });
});
