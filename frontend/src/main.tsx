import { lazy, Suspense, useState, useEffect, type ComponentType } from 'react';
import { createRoot } from 'react-dom/client';
import { message, startSession } from './api';
import { Context } from './shared';
import { Login, Navigation, canView } from './account';
import type { UserSession } from './model';
import './styles/account.css';

const Fleet = lazy(() => import('./fleet/Fleet'));
const screens: Record<string, ComponentType> = {
  'motoristas.html': Fleet,
  'manutencao.html': Fleet,
  'patio.html': lazy(() => import('./yard/Yard')),
  'dashboard.html': lazy(() => import('./dashboard/Dashboard')),
  'relatorios.html': lazy(() => import('./reports/Reports')),
  'admin.html': lazy(() => import('./Admin')),
  'auditoria.html': lazy(() => import('./Audit')),
};
function App({ user, Screen }: { user: UserSession; Screen: ComponentType }) {
  const [yard, setYard] = useState(user.yard);
  const [hash, setHash] = useState(location.hash);
  const [notice, setNotice] = useState<{ text: string; error: boolean }>();
  useEffect(() => {
    const change = () => setHash(location.hash);
    window.addEventListener('hashchange', change);
    return () => window.removeEventListener('hashchange', change);
  }, []);
  useEffect(() => {
    if (!notice) return;
    const timer = setTimeout(() => setNotice(undefined), 4200);
    return () => clearTimeout(timer);
  }, [notice]);
  return (
    <Context.Provider
      value={{
        session: { ...user, yard },
        hash,
        setYard,
        toast: (text, error = false) => setNotice({ text, error }),
      }}
    >
      <Navigation />
      <Suspense fallback={<main className="workspace">Carregando…</main>}>
        <Screen key={hash} />
      </Suspense>
      {notice && (
        <div role="status" className={'toast' + (notice.error ? ' error' : '')}>
          {notice.text}
        </div>
      )}
    </Context.Provider>
  );
}

const root = createRoot(document.getElementById('root')!);
async function start() {
  const session = await startSession();
  const path = location.pathname.slice(1);
  if (!session.username || !session.role) {
    if (path !== 'login.html') return location.replace('/login.html');
    root.render(<Login setup={session.setup} />);
    return;
  }
  const home = session.role === 'Gestor' ? '/dashboard.html' : '/patio.html';
  if (!Object.hasOwn(screens, path) || !canView(path, session.role)) return location.replace(home);
  root.render(
    <App
      user={{ ...session, username: session.username, role: session.role, yard: session.yard ?? '' }}
      Screen={screens[path]}
    />
  );
}
window.addEventListener('pageshow', (e) => {
  if (e.persisted) location.reload();
});
start().catch((e) => root.render(<p role="alert">{message(e)}</p>));
