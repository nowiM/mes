import { useEffect, useRef, useState } from 'react';
import { api, setUnauthorizedHandler } from './api/client';
import Login from './pages/Login';
import Monitor from './pages/Monitor';
import Codes from './pages/Codes';
import Plan from './pages/Plan';
import Settings from './pages/Settings';
import Status from './pages/Status';
import NavBar, { MENU, type PageKey } from './components/NavBar';

const EXPIRED = '로그인이 만료되었습니다.';

// Placeholder pages: later tasks (21~23) replace these with real screens.
function Placeholder({ page }: { page: PageKey }) {
  const label = MENU.find((m) => m.key === page)!.label;
  return <h2>{label}</h2>;
}

export default function App() {
  const [loggedIn, setLoggedIn] = useState(false);
  const [notice, setNotice] = useState<string | undefined>(undefined);
  const [page, setPage] = useState<PageKey>('monitor');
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
        onLoggedIn={() => {
          setNotice(undefined);
          setPage('monitor');
          updateLoggedIn(true);
        }}
      />
    );
  }

  return (
    <div>
      <NavBar current={page} onSelect={setPage} onLogout={logout} />
      <main>
        {page === 'monitor' ? <Monitor /> : page === 'codes' ? <Codes /> : page === 'plan' ? <Plan /> : page === 'settings' ? <Settings /> : page === 'status' ? <Status /> : <Placeholder page={page} />}
      </main>
    </div>
  );
}
