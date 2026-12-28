import { BrowserRouter, useLocation, Navigate } from 'react-router';
import { lazy, useLayoutEffect, Suspense, useState, useEffect, type ComponentType } from 'react';
import { createRoot } from 'react-dom/client';
import { message, startSession } from './api';
import { startUpdates } from './live';
import { Context } from './shared';
import { Login, Navigation, canView } from './account';
import type { UserSession } from './model';
import './styles/theme.css';
import './styles/account.css';
import './styles/quick-search.css';

const Fleet = lazy(() => import('./fleet/Fleet'));
const screens: Record<string, ComponentType> = {
  'motoristas.html': Fleet,
  'manutencao.html': Fleet,
  'patio.html': lazy(() => import('./yard/Yard')),
  'operacao.html': lazy(() => import('./operations/Operations')),
  'dashboard.html': lazy(() => import('./dashboard/Dashboard')),
  'analises.html': lazy(() => import('./insights/Insights')),
  'financeiro.html': lazy(() => import('./finance/Finance')),
  'custos.html': lazy(() => import('./costs/Costs')),
  'relatorios.html': lazy(() => import('./reports/Reports')),
  'admin.html': lazy(() => import('./Admin')),
  'auditoria.html': lazy(() => import('./Audit')),
};
function App({ user }: { user: UserSession }) {
  useEffect(startUpdates, []);
  const route = useLocation();
  const path = route.pathname.slice(1);
  const Screen = screens[path];
  const home = user.role === 'Gestor' ? '/dashboard.html' : '/patio.html';
  const section = path.split('.')[0];
  const [yard, setYard] = useState(user.yard);

  const [notice, setNotice] = useState<{ text: string; error: boolean }>();
  useLayoutEffect(() => {
    window.scrollTo(0, 0);
    if (route.key !== 'default') document.getElementById('content-start')?.focus({ preventScroll: true });
  }, [route.key]);
  useEffect(() => {
    if (!notice) return;
    const timer = setTimeout(() => setNotice(undefined), 4200);
    return () => clearTimeout(timer);
  }, [notice]);
  if (!Object.hasOwn(screens, path) || !canView(path, user.role)) return <Navigate replace to={home} />;
  return (
    <Context.Provider
      value={{
        session: { ...user, yard },
        hash: route.hash,
        setYard,
        toast: (text, error = false) => setNotice({ text, error }),
      }}
    >
      <a
        className="skip"
        href="#content-start"
        onClick={(e) => {
          e.preventDefault();
          document.getElementById('content-start')?.focus();
        }}
      >
        Ir para o conteúdo
      </a>
      <Navigation />
      <div className={'view-' + section} tabIndex={-1} id="content-start">
        <Suspense fallback={<main className="workspace">Carregando…</main>}>
          <Screen key={route.key} />
        </Suspense>
      </div>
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
    <BrowserRouter>
      <App user={{ ...session, username: session.username, role: session.role, yard: session.yard ?? '' }} />
    </BrowserRouter>
  );
}
window.addEventListener('pageshow', (e) => {
  if (e.persisted) location.reload();
});
start().catch((e) => root.render(<p role="alert">{message(e)}</p>));
