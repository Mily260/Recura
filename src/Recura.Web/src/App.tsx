import { useEffect, useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';
import { useMeQuery } from './api/auth';
import { getTokens, subscribeTokens } from './api/tokenStorage';
import { AuthScreen } from './features/auth/AuthScreen';
import { ProfileSettings } from './features/auth/ProfileSettings';

export function App() {
  const { t, i18n } = useTranslation();
  const tokens = useSyncExternalStore(subscribeTokens, getTokens);
  const meQuery = useMeQuery(tokens !== null);

  useEffect(() => {
    const userLocale = meQuery.data?.locale;
    if (
      userLocale &&
      (userLocale === 'en' || userLocale === 'pl') &&
      i18n.language !== userLocale
    ) {
      void i18n.changeLanguage(userLocale);
    }
  }, [meQuery.data?.locale, i18n]);

  if (!tokens) {
    return <AuthScreen />;
  }

  if (meQuery.isLoading) {
    return (
      <main className="flex min-h-screen items-center justify-center bg-recura-navy px-6 text-recura-slate-muted">
        <p className="text-sm">{t('app.loadingSession')}</p>
      </main>
    );
  }

  if (!meQuery.data) {
    return <AuthScreen />;
  }

  return <ProfileSettings key={meQuery.data.id} user={meQuery.data} />;
}

export default App;
