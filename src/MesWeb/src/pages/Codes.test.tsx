import { afterEach, describe, expect, it, vi } from 'vitest';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import Codes from './Codes';

const list = [
  { codeType: 'EQUIPMENT', codeValue: 1, name: '1500T', partNo: null },
  { codeType: 'PRODUCT', codeValue: 1, name: 'NE FR DR INR', partNo: 'PN-0001' },
  { codeType: 'PRODUCT', codeValue: 9, name: null, partNo: null },
];

function res(status: number, body?: unknown): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), { status });
}

type Call = { method: string; path: string; body?: unknown };

function setup(handler?: (call: Call) => Response | undefined) {
  const calls: Call[] = [];
  const fetchMock = vi.fn(async (path: string, init?: RequestInit) => {
    const call: Call = {
      method: init?.method ?? 'GET',
      path,
      body: init?.body ? JSON.parse(init.body as string) : undefined,
    };
    calls.push(call);
    const custom = handler?.(call);
    if (custom) return custom;
    if (call.method === 'GET') return res(200, list);
    return res(204);
  });
  vi.stubGlobal('fetch', fetchMock);
  return calls;
}

async function mount() {
  const user = userEvent.setup();
  render(<Codes />);
  await screen.findByText('1500T');
  return user;
}

afterEach(() => {
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

describe('Codes', () => {
  it('Lists_codes', async () => {
    const calls = setup();
    await mount();
    expect(calls[0]).toMatchObject({ method: 'GET', path: '/api/codes' });
    const rows = screen.getAllByRole('row');
    expect(rows).toHaveLength(4);
    expect(within(rows[1]).getAllByRole('cell').map((c) => c.textContent).slice(0, 4)).toEqual(['설비', '1', '1500T', '-']);
    expect(within(rows[2]).getAllByRole('cell').map((c) => c.textContent).slice(0, 4)).toEqual(['제품', '1', 'NE FR DR INR', 'PN-0001']);
    expect(within(rows[3]).getAllByRole('cell').map((c) => c.textContent).slice(0, 4)).toEqual(['제품', '9', '미등록(9)', '-']);
  });

  it('Create_without_name_allowed', async () => {
    const calls = setup((c) => (c.method === 'POST' ? res(201, { codeType: 'PRODUCT', codeValue: 5, name: null, partNo: null }) : undefined));
    const user = await mount();
    await user.selectOptions(screen.getByLabelText('종류'), 'PRODUCT');
    await user.type(screen.getByLabelText('코드값'), '5');
    await user.click(screen.getByRole('button', { name: '등록' }));
    const post = calls.find((c) => c.method === 'POST')!;
    expect(post.path).toBe('/api/codes');
    expect(post.body).toMatchObject({ codeType: 'PRODUCT', codeValue: 5 });
    await vi.waitFor(() => expect(calls.filter((c) => c.method === 'GET')).toHaveLength(2));
    expect(screen.getByLabelText('코드값')).toHaveValue(null);
  });

  it('Create_duplicate_409_shows_message', async () => {
    setup((c) => (c.method === 'POST' ? res(409, { message: '이미 등록된 코드입니다.' }) : undefined));
    const user = await mount();
    await user.type(screen.getByLabelText('코드값'), '1');
    await user.click(screen.getByRole('button', { name: '등록' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('이미 등록된 코드입니다.');
  });

  it('Create_code_zero_shows_message', async () => {
    const calls = setup((c) => (c.method === 'POST' ? res(400, { message: '코드값 0은 사용할 수 없습니다.' }) : undefined));
    const user = await mount();
    await user.type(screen.getByLabelText('코드값'), '0');
    await user.click(screen.getByRole('button', { name: '등록' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('코드값 0은 사용할 수 없습니다.');
    expect(calls.some((c) => c.method === 'POST')).toBe(true);
  });

  it('Create_server_error_shows_generic_message', async () => {
    setup((c) => (c.method === 'POST' ? res(500, { error: 'x' }) : undefined));
    const user = await mount();
    await user.type(screen.getByLabelText('코드값'), '3');
    await user.click(screen.getByRole('button', { name: '등록' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('처리에 실패했습니다.');
  });

  it('Create_without_code_value_blocked_client_side', async () => {
    const calls = setup();
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '등록' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('코드값');
    expect(calls.some((c) => c.method === 'POST')).toBe(false);
  });

  it('Equipment_disables_part_no_input', async () => {
    setup();
    const user = await mount();
    expect(screen.getByLabelText('종류')).toHaveValue('EQUIPMENT');
    expect(screen.getByLabelText('품번')).toBeDisabled();
    await user.selectOptions(screen.getByLabelText('종류'), 'PRODUCT');
    expect(screen.getByLabelText('품번')).toBeEnabled();
  });

  it('Edit_disables_type_and_value_inputs', async () => {
    const calls = setup();
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '수정 PRODUCT 1' }));
    expect(screen.getByLabelText('수정 종류')).toBeDisabled();
    expect(screen.getByLabelText('수정 코드값')).toBeDisabled();
    const name = screen.getByLabelText('수정 이름');
    await user.clear(name);
    await user.type(name, 'New');
    await user.click(screen.getByRole('button', { name: '저장' }));
    const put = calls.find((c) => c.method === 'PUT')!;
    expect(put.path).toBe('/api/codes/PRODUCT/1');
    expect(put.body).toEqual({ name: 'New', partNo: 'PN-0001' });
    await vi.waitFor(() => expect(calls.filter((c) => c.method === 'GET')).toHaveLength(2));
    expect(screen.queryByLabelText('수정 이름')).not.toBeInTheDocument();
  });

  it('Delete_asks_confirmation_and_cancel_does_not_call_api', async () => {
    const calls = setup();
    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '삭제 PRODUCT 1' }));
    expect(confirm).toHaveBeenCalledTimes(1);
    expect(calls.some((c) => c.method === 'DELETE')).toBe(false);
  });

  it('Delete_confirmed_calls_api_and_refreshes', async () => {
    const calls = setup();
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const user = await mount();
    await user.click(screen.getByRole('button', { name: '삭제 PRODUCT 1' }));
    await vi.waitFor(() => expect(calls.filter((c) => c.method === 'GET')).toHaveLength(2));
    expect(calls.find((c) => c.method === 'DELETE')!.path).toBe('/api/codes/PRODUCT/1');
  });
});
