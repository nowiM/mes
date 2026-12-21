import { afterEach, describe, expect, it, vi } from 'vitest';
import { act, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import App from '../App';
import { api, setUnauthorizedHandler } from '../api/client';

function res(status: number, body?: unknown): Response {
  return new Response(body === undefined ? null : JSON.stringify(body), { status });
}

afterEach(() => {
  vi.unstubAllGlobals();
  setUnauthorizedHandler(null);
});

async function login(fetchMock: ReturnType<typeof vi.fn>) {
  vi.stubGlobal('fetch', fetchMock);
  const user = userEvent.setup();
  render(<App />);
  await user.type(screen.getByLabelText('ID'), 'admin');
  await user.type(screen.getByLabelText('PW'), 'pw');
  await user.click(screen.getByRole('button', { name: '로그인' }));
  return user;
}

describe('Login', () => {
  it('Empty_id_shows_ID를_입력해_주세요_without_calling_api', async () => {
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
    const user = userEvent.setup();
    render(<App />);
    await user.type(screen.getByLabelText('PW'), 'pw');
    await user.click(screen.getByRole('button', { name: '로그인' }));
    expect(screen.getByText('ID를 입력해 주세요.')).toBeInTheDocument();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('Empty_pw_shows_PW를_입력해_주세요', async () => {
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
    const user = userEvent.setup();
    render(<App />);
    await user.type(screen.getByLabelText('ID'), 'admin');
    await user.click(screen.getByRole('button', { name: '로그인' }));
    expect(screen.getByText('PW를 입력해 주세요.')).toBeInTheDocument();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('Failed_login_shows_로그인에_실패했습니다_only', async () => {
    await login(vi.fn().mockResolvedValue(res(401, { message: 'bad password for admin' })));
    expect(await screen.findByText('로그인에 실패했습니다.')).toBeInTheDocument();
    expect(screen.queryByText(/bad password/)).toBeNull();
    expect(screen.queryByText('로그인이 만료되었습니다.')).toBeNull();
  });

  it('Failed_login_on_network_error_shows_same_message', async () => {
    await login(vi.fn().mockRejectedValue(new TypeError('Failed to fetch')));
    expect(await screen.findByText('로그인에 실패했습니다.')).toBeInTheDocument();
  });

  it('Success_navigates_to_monitor', async () => {
    const fetchMock = vi.fn().mockResolvedValue(res(200, { userId: 'admin' }));
    await login(fetchMock);
    expect(await screen.findByRole('heading', { name: '모니터링' })).toBeInTheDocument();
    for (const name of ['모니터링', '코드 관리', '생산 계획', '설비 설정', '수신 상태', '로그아웃']) {
      expect(screen.getByRole('button', { name })).toBeInTheDocument();
    }
    expect(fetchMock.mock.calls[0][0]).toBe('/api/auth/login');
    expect(JSON.parse(fetchMock.mock.calls[0][1].body)).toEqual({ id: 'admin', pw: 'pw' });
  });

  it('Password_input_is_masked', () => {
    render(<App />);
    expect(screen.getByLabelText('PW')).toHaveAttribute('type', 'password');
  });

  it('Unauthorized_event_returns_to_login_with_만료_message', async () => {
    let expired = false;
    const fetchMock = vi.fn(async (url: string) =>
      url === '/api/auth/login' || !expired ? res(200, { userId: 'admin' }) : res(401, { message: 'expired' }),
    );
    await login(fetchMock);
    await screen.findByRole('heading', { name: '모니터링' });
    expired = true;
    await act(async () => {
      await api('GET', '/api/equipment/latest').catch(() => undefined);
    });
    expect(screen.getByText('로그인이 만료되었습니다.')).toBeInTheDocument();
    expect(screen.getByLabelText('ID')).toBeInTheDocument();
  });

  it('Logout_returns_to_login_without_만료_message', async () => {
    const fetchMock = vi.fn(async (url: string) => {
      if (url === '/api/auth/logout') throw new TypeError('down');
      return res(200, url === '/api/auth/login' ? { userId: 'admin' } : {});
    });
    const user = await login(fetchMock);
    await screen.findByRole('heading', { name: '모니터링' });
    await user.click(screen.getByRole('button', { name: '로그아웃' }));
    expect(await screen.findByLabelText('ID')).toBeInTheDocument();
    expect(screen.queryByText('로그인이 만료되었습니다.')).toBeNull();
    expect(fetchMock.mock.calls.map((c) => c[0])).toContain('/api/auth/logout');
  });

  it('Navigation_switches_placeholder_pages', async () => {
    const user = await login(vi.fn().mockResolvedValue(res(200, { userId: 'admin' })));
    await screen.findByRole('heading', { name: '모니터링' });
    await user.click(screen.getByRole('button', { name: '코드 관리' }));
    expect(screen.getByRole('heading', { name: '코드 관리' })).toBeInTheDocument();
  });
});
