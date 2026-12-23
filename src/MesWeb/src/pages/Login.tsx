import { useState, type FormEvent } from 'react';
import { api } from '../api/client';
import Icon from '../components/Icons';
import PlantScene from '../components/PlantScene';
import type { Theme } from '../lib/theme';

interface LoginProps {
  notice?: string;
  theme: Theme;
  onToggleTheme: () => void;
  onLoggedIn: () => void;
}

export default function Login({ notice, theme, onToggleTheme, onLoggedIn }: LoginProps) {
  const [id, setId] = useState('');
  const [pw, setPw] = useState('');
  const [showPw, setShowPw] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const themeLabel = theme === 'dark' ? '라이트 모드' : '다크 모드';
  const showLabel = showPw ? '비밀번호 숨기기' : '비밀번호 표시';

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (busy) return;
    if (id === '') {
      setError('ID를 입력해 주세요.');
      return;
    }
    if (pw === '') {
      setError('PW를 입력해 주세요.');
      return;
    }
    setError('');
    setBusy(true);
    try {
      await api('POST', '/api/auth/login', { id, pw });
    } catch {
      setBusy(false);
      setError('로그인에 실패했습니다.');
      return;
    }
    onLoggedIn();
  }

  return (
    <div className="login">
      <div className="login-side">
        <button type="button" className="icon-button login-theme" aria-label={themeLabel} title={themeLabel} onClick={onToggleTheme}>
          <Icon name={theme === 'dark' ? 'sun' : 'moon'} />
        </button>
        <form onSubmit={submit} noValidate>
          <h1>MES 로그인</h1>
          <p className="login-lead">프레스 라인의 생산 현황을 확인하고 계획을 관리합니다.</p>
          {notice && (
            <p role="alert" className="notice notice-warn">
              {notice}
            </p>
          )}
          <div className="field">
            <label htmlFor="login-id">ID</label>
            <input id="login-id" type="text" autoComplete="username" autoFocus value={id} onChange={(e) => setId(e.target.value)} />
          </div>
          <div className="field">
            <label htmlFor="login-pw">PW</label>
            <div className="field-with-button">
              <input
                id="login-pw"
                type={showPw ? 'text' : 'password'}
                autoComplete="current-password"
                value={pw}
                onChange={(e) => setPw(e.target.value)}
              />
              <button type="button" className="icon-button" aria-label={showLabel} title={showLabel} onClick={() => setShowPw(!showPw)}>
                <Icon name={showPw ? 'eyeOff' : 'eye'} />
              </button>
            </div>
          </div>
          {error && (
            <p role="alert" className="notice notice-error">
              {error}
            </p>
          )}
          <button type="submit" className="primary" aria-disabled={busy}>
            로그인
          </button>
        </form>
      </div>
      <div className="login-view">
        {/* no live data before login: a fixed, slow stroke */}
        <PlantScene view="login" theme={theme} state="running" progress={0.5} spm={18} />
      </div>
    </div>
  );
}
