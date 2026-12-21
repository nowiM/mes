import { useState, type FormEvent } from 'react';
import { api } from '../api/client';

interface LoginProps {
  notice?: string;
  onLoggedIn: () => void;
}

export default function Login({ notice, onLoggedIn }: LoginProps) {
  const [id, setId] = useState('');
  const [pw, setPw] = useState('');
  const [error, setError] = useState('');

  async function submit(e: FormEvent) {
    e.preventDefault();
    if (id === '') {
      setError('ID를 입력해 주세요.');
      return;
    }
    if (pw === '') {
      setError('PW를 입력해 주세요.');
      return;
    }
    try {
      await api('POST', '/api/auth/login', { id, pw });
    } catch {
      setError('로그인에 실패했습니다.');
      return;
    }
    onLoggedIn();
  }

  return (
    <form onSubmit={submit} noValidate>
      <h1>MES 로그인</h1>
      {notice && <p role="alert">{notice}</p>}
      <div>
        <label htmlFor="login-id">ID</label>
        <input id="login-id" type="text" value={id} onChange={(e) => setId(e.target.value)} />
      </div>
      <div>
        <label htmlFor="login-pw">PW</label>
        <input id="login-pw" type="password" value={pw} onChange={(e) => setPw(e.target.value)} />
      </div>
      {error && <p role="alert">{error}</p>}
      <button type="submit">로그인</button>
    </form>
  );
}
