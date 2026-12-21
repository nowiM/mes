import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen } from '@testing-library/react';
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
});
