import { useEffect, useRef, useState } from 'react';
import { api, setUnauthorizedHandler } from './api/client';
import Login from './pages/Login';
import Monitor from './pages/Monitor';
import Codes from './pages/Codes';
import Plan from './pages/Plan';
import Settings from './pages/Settings';
import Status from './pages/Status';
import NavBar, { type PageKey } from './components/NavBar';
import { useTheme } from './lib/theme';

const EXPIRED = '로그인이 만료되었습니다.';

export default function App() {
  const [loggedIn, setLoggedIn] = useState(false);
  const [notice, setNotice] = useState<string | undefined>(undefined);
  const [page, setPage] = useState<PageKey>('monitor');
  const [theme, toggleTheme] = useTheme();
  const loggedInRef = useRef(false);

  function updateLoggedIn(value: boolean) {
    loggedInRef.current = value;
    setLoggedIn(value);
  }

  useEffect(() => {
    setUnauthorizedHandler(() => {
      // A 401 from the login call itself (not logged in yet) must not show the expiry message.
      if (!loggedInRef.current) return;
      updateLoggedIn(false);
      setNotice(EXPIRED);
    });
    return () => setUnauthorizedHandler(null);
  }, []);

  async function logout() {
    try {
      await api('POST', '/api/auth/logout');
    } catch {
      // ignore errors
    }
    setNotice(undefined);
    updateLoggedIn(false);
  }

  if (!loggedIn) {
    return (
      <Login
        notice={notice}
        theme={theme}
        onToggleTheme={toggleTheme}
        onLoggedIn={() => {
          setNotice(undefined);
          setPage('monitor');
          updateLoggedIn(true);
        }}
      />
    );
  }

  return (
    <div className="shell">
      <NavBar current={page} theme={theme} onSelect={setPage} onToggleTheme={toggleTheme} onLogout={logout} />
      <main className="content">
        {page === 'monitor' && <Monitor theme={theme} />}
        {page === 'codes' && <Codes />}
        {page === 'plan' && <Plan />}
        {page === 'settings' && <Settings />}
        {page === 'status' && <Status />}
      </main>
    </div>
  );
}
