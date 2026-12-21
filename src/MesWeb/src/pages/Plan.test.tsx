import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import Plan from './Plan';

const products = [
  { codeType: 'PRODUCT', codeValue: 1, name: 'NE FR DR INR', partNo: 'PN-0001' },
  { codeType: 'PRODUCT', codeValue: 2, name: 'NE RR DR INR', partNo: 'PN-0002' },
];
const plan = [
  { start: '09:00', end: '12:00', productCode: 1, targetQty: 5000 },
  { start: '12:00', end: '13:00', productCode: 0, targetQty: 0 },
];

function res(status: number, body?: unknown): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), { status });
}
type Call = { method: string; path: string; body?: unknown };

function setup(opts: { rows?: unknown[]; put?: (call: Call) => Response | Promise<Response> } = {}) {
  const calls: Call[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (path: string, init?: RequestInit) => {
      const call: Call = { method: init?.method ?? 'GET', path, body: init?.body ? JSON.parse(init.body as string) : undefined };
      calls.push(call);
      if (call.method === 'PUT') return opts.put ? opts.put(call) : res(200, call.body);
      if (path.startsWith('/api/codes')) return res(200, products);
      return res(200, opts.rows ?? plan);
    }),
  );
  return calls;
}

async function mount() {
  const user = userEvent.setup();
  render(<Plan />);
  await screen.findByLabelText('시작 1');
  return user;
}

const puts = (calls: Call[]) => calls.filter((c) => c.method === 'PUT');

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe('Plan', () => {
  it('Fills_table_from_api', async () => {
    const calls = setup();
    await mount();
    expect(calls.some((c) => c.path === '/api/plan')).toBe(true);
    expect(calls.some((c) => c.path === '/api/codes?type=PRODUCT')).toBe(true);
    expect(screen.getByLabelText('시작 1')).toHaveValue('09:00');
    expect(screen.getByLabelText('종료 1')).toHaveValue('12:00');
    expect(screen.getByLabelText('제품 1')).toHaveValue('1');
    expect(screen.getByLabelText('목표수량 1')).toHaveValue(5000);
    expect(screen.getByLabelText('제품 2')).toHaveValue('0');
    expect(screen.getByLabelText('목표수량 2')).toBeDisabled();
    expect(screen.getAllByRole('option', { name: 'NE FR DR INR' })).toHaveLength(2);
  });

  it('Save_and_add_disabled_until_loaded', async () => {
    let release!: () => void;
    const gate = new Promise<void>((r) => (release = r));
    vi.stubGlobal(
      'fetch',
      vi.fn(async (path: string) => {
        await gate;
        return path.startsWith('/api/codes') ? res(200, products) : res(200, plan);
      }),
    );
    render(<Plan />);
    expect(screen.getByRole('button', { name: '저장' })).toBeDisabled();
    expect(screen.getByRole('button', { name: '행 추가' })).toBeDisabled();
    release();
    await screen.findByLabelText('시작 1');
    await waitFor(() => expect(screen.getByRole('button', { name: '저장' })).toBeEnabled());
    expect(screen.getByRole('button', { name: '행 추가' })).toBeEnabled();
  });

  it('Failed_initial_load_keeps_save_disabled_and_sends_no_put', async () => {
    const calls: Call[] = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (path: string, init?: RequestInit) => {
        calls.push({ method: init?.method ?? 'GET', path });
        if (path.startsWith('/api/codes')) return res(200, products);
        return res(500, { message: 'x' });
      }),
    );
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(true);
    const user = userEvent.setup();
    render(<Plan />);
    expect(await screen.findByText('계획을 불러오지 못했습니다.')).toBeInTheDocument();
    const save = screen.getByRole('button', { name: '저장' });
    expect(save).toBeDisabled();
    expect(screen.getByRole('button', { name: '행 추가' })).toBeDisabled();
    await user.click(save);
    expect(confirm).not.toHaveBeenCalled();
    expect(puts(calls)).toHaveLength(0);
  });

  it('Unknown_product_code_shows_미등록_option', async () => {
    setup({ rows: [{ start: '09:00', end: '12:00', productCode: 7, targetQty: 10 }] });
    await mount();
    const select = screen.getByLabelText('제품 1');
    expect(select).toHaveValue('7');
    expect(screen.getByRole('option', { name: '미등록(7)' })).toBeInTheDocument();
  });

  it('Add_row_disabled_at_12', async () => {
    const rows = Array.from({ length: 11 }, (_, i) => ({ start: `${String(i).padStart(2, '0')}:00`, end: `${String(i).padStart(2, '0')}:30`, productCode: 0, targetQty: 0 }));
    setup({ rows });
    const user = await mount();
    const add = screen.getByRole('button', { name: '행 추가' });
    expect(add).toBeEnabled();
    await user.click(add);
    expect(screen.getByLabelText('시작 12')).toBeInTheDocument();
    expect(add).toBeDisabled();
    await user.click(screen.getByRole('button', { name: '행 12 삭제' }));
    expect(add).toBeEnabled();
  });

  it('Invalid_row_blocks_save_and_shows_message_on_that_row', async () => {
    const calls = setup();
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(true);
    const user = await mount();
    await user.clear(screen.getByLabelText('시작 2'));
    await user.type(screen.getByLabelText('시작 2'), '11:00');
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(screen.getByTestId('row-error-2')).toHaveTextContent('겹칩니다');
    expect(screen.getByTestId('row-error-1')).toBeEmptyDOMElement();
    expect(confirm).not.toHaveBeenCalled();
    expect(puts(calls)).toHaveLength(0);
  });

  it('Confirm_cancel_does_not_call_put', async () => {
    const calls = setup();
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(confirm).toHaveBeenCalledWith('진행 중인 생산이 처음부터 다시 시작됩니다');
    expect(puts(calls)).toHaveLength(0);
  });

  it('Success_shows_저장되었습니다', async () => {
    const returned = [{ start: '00:00', end: '24:00', productCode: 2, targetQty: 77 }];
    const calls = setup({ put: () => res(200, returned) });
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(await screen.findByText('저장되었습니다.')).toBeInTheDocument();
    const put = puts(calls)[0];
    expect(put.path).toBe('/api/plan');
    expect(put.body).toEqual(plan); // plain array, non-production qty 0
    await waitFor(() => expect(screen.getByLabelText('목표수량 1')).toHaveValue(77));
    expect(screen.queryByLabelText('시작 2')).not.toBeInTheDocument();
  });

  it('Server_400_maps_row_numbers_through_server_sort', async () => {
    setup({
      rows: [
        { start: '12:00', end: '13:00', productCode: 0, targetQty: 0 },
        { start: '09:00', end: '12:00', productCode: 1, targetQty: 5000 },
      ],
      put: () => res(400, { message: 'invalid', errors: [{ rowNo: 1, message: '서버 오류 A' }] }),
    });
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '저장' }));
    // server rowNo 1 = earliest start = input index 1 = displayed row 2
    expect(await screen.findByTestId('row-error-2')).toHaveTextContent('서버 오류 A');
    expect(screen.getByTestId('row-error-1')).toBeEmptyDOMElement();
  });

  it('Server_400_without_errors_shows_message_on_page', async () => {
    setup({ put: () => res(400, { message: '잘못된 요청 형식' }) });
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(await screen.findByText('잘못된 요청 형식')).toBeInTheDocument();
  });

  it('Server_503_shows_failure_and_keeps_input', async () => {
    setup({ put: () => res(503, { message: 'plc' }) });
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const user = await mount();
    await user.clear(screen.getByLabelText('목표수량 1'));
    await user.type(screen.getByLabelText('목표수량 1'), '1234');
    await user.click(screen.getByRole('button', { name: '저장' }));
    expect(await screen.findByText('PLC 쓰기에 실패했습니다. 저장되지 않았습니다.')).toBeInTheDocument();
    expect(screen.getByLabelText('목표수량 1')).toHaveValue(1234);
    expect(screen.queryByText('저장되었습니다.')).not.toBeInTheDocument();
  });

  it('Save_button_disabled_while_request_in_flight', async () => {
    let release!: (r: Response) => void;
    const calls = setup({ put: () => new Promise<Response>((r) => (release = r)) });
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const user = await mount();
    const save = screen.getByRole('button', { name: '저장' });
    await user.click(save);
    await waitFor(() => expect(save).toBeDisabled());
    await user.click(save);
    expect(puts(calls)).toHaveLength(1);
    release(res(200, plan));
    await screen.findByText('저장되었습니다.');
    expect(save).toBeEnabled();
  });
});
