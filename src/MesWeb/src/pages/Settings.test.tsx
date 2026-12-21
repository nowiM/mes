import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import Settings from './Settings';

const initial = { n: 1, m: 5, k: 1, targetSpm: 60 };

function res(status: number, body?: unknown): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), { status });
}
type Call = { method: string; path: string; body?: unknown };

function setup(put?: (call: Call) => Response | Promise<Response>) {
  const calls: Call[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (path: string, init?: RequestInit) => {
      const call: Call = { method: init?.method ?? 'GET', path, body: init?.body ? JSON.parse(init.body as string) : undefined };
      calls.push(call);
      if (call.method === 'PUT') return put ? put(call) : res(200, call.body);
      return res(200, initial);
    }),
  );
  return calls;
}

async function mount() {
  const user = userEvent.setup();
  render(<Settings />);
  await screen.findByDisplayValue('60');
  return user;
}

const puts = (calls: Call[]) => calls.filter((c) => c.method === 'PUT');

async function fill(user: ReturnType<typeof userEvent.setup>, label: string, value: string) {
  const input = screen.getByLabelText(label);
  await user.clear(input);
  if (value !== '') await user.type(input, value);
}

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe('Settings', () => {
  it('Fills_from_api', async () => {
    const calls = setup();
    await mount();
    expect(calls[0].path).toBe('/api/settings');
    expect(screen.getByLabelText('N')).toHaveValue(1);
    expect(screen.getByLabelText('M(분)')).toHaveValue(5);
    expect(screen.getByLabelText('K(분)')).toHaveValue(1);
    expect(screen.getByLabelText('목표 SPM')).toHaveValue(60);
  });

  it('Empty_field_blocks_save', async () => {
    const calls = setup();
    const user = await mount();
    await fill(user, 'N', '');
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(puts(calls)).toHaveLength(0);
    expect(screen.getByTestId('error-n')).not.toBeEmptyDOMElement();
  });

  it('Boundary_values_accepted_and_out_of_range_rejected', async () => {
    const calls = setup();
    const user = await mount();
    const save = () => user.click(screen.getByRole('button', { name: '저장' }));

    for (const [label, bad] of [['N', '0'], ['N', '1001'], ['M(분)', '0'], ['M(분)', '1441'], ['K(분)', '0'], ['K(분)', '1441'], ['목표 SPM', '0'], ['목표 SPM', '60001'], ['N', '1.5']] as const) {
      const original = (screen.getByLabelText(label) as HTMLInputElement).value;
      await fill(user, label, bad);
      await save();
      expect(puts(calls)).toHaveLength(0);
      await fill(user, label, original);
    }

    await fill(user, 'N', '1000');
    await fill(user, 'M(분)', '1440');
    await fill(user, 'K(분)', '1');
    await fill(user, '목표 SPM', '60000');
    await save();
    expect(puts(calls)).toHaveLength(1);
    expect(puts(calls)[0].body).toEqual({ n: 1000, m: 1440, k: 1, targetSpm: 60000 });
  });

  it('Success_message', async () => {
    setup();
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(await screen.findByText('저장되었습니다.')).toBeInTheDocument();
  });

  it('503_shows_failure', async () => {
    setup(() => res(503, { message: 'x' }));
    const user = await mount();
    await fill(user, 'N', '7');
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(await screen.findByText('PLC 쓰기에 실패했습니다. 저장되지 않았습니다.')).toBeInTheDocument();
    expect(screen.getByLabelText('N')).toHaveValue(7);
    expect(screen.queryByText('저장되었습니다.')).not.toBeInTheDocument();
  });

  it('400_shows_server_message', async () => {
    setup(() => res(400, { message: '입력 오류', errors: ['N 범위 오류'] }));
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(await screen.findByText(/N 범위 오류/)).toBeInTheDocument();
  });

  it('Load_failure_keeps_save_disabled', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => res(500)));
    render(<Settings />);
    expect(await screen.findByText('설정을 불러오지 못했습니다.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: '저장' })).toBeDisabled();
  });

  it('In_flight_disables_save_and_blocks_second_put', async () => {
    let release!: (r: Response) => void;
    const calls = setup(() => new Promise<Response>((resolve) => (release = resolve)));
    const user = await mount();
    const button = screen.getByRole('button', { name: '저장' });
    await user.click(button);
    await waitFor(() => expect(button).toBeDisabled());
    await user.click(button);
    expect(puts(calls)).toHaveLength(1);
    release(res(200, initial));
    await waitFor(() => expect(button).toBeEnabled());
    expect(puts(calls)).toHaveLength(1);
  });

  it('500_shows_generic_failure', async () => {
    setup(() => res(500, { message: 'boom' }));
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(await screen.findByText('저장에 실패했습니다.')).toBeInTheDocument();
    expect(screen.queryByText('저장되었습니다.')).not.toBeInTheDocument();
  });

  it('Success_shows_values_returned_by_server', async () => {
    setup(() => res(200, { n: 9, m: 8, k: 7, targetSpm: 600 }));
    const user = await mount();
    await fill(user, 'N', '2');
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(await screen.findByText('저장되었습니다.')).toBeInTheDocument();
    expect(screen.getByLabelText('N')).toHaveValue(9);
    expect(screen.getByLabelText('M(분)')).toHaveValue(8);
    expect(screen.getByLabelText('K(분)')).toHaveValue(7);
    expect(screen.getByLabelText('목표 SPM')).toHaveValue(600);
  });
});
