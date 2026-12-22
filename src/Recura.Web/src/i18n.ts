import i18n from 'i18next';
import { initReactI18next } from 'react-i18next';
import en from './locales/en.json';
import pl from './locales/pl.json';

const LOCALE_STORAGE_KEY = 'recura.locale';

function detectInitialLanguage(): 'en' | 'pl' {
  if (typeof window === 'undefined') {
    return 'en';
  }

  try {
    const stored = window.localStorage.getItem(LOCALE_STORAGE_KEY);
    if (stored === 'en' || stored === 'pl') {
      return stored;
    }
  } catch {
    // Ignore storage read errors.
  }

  return window.navigator.language.toLowerCase().startsWith('pl') ? 'pl' : 'en';
}

const initialLanguage = detectInitialLanguage();

void i18n.use(initReactI18next).init({
  resources: {
    en: { translation: en },
    pl: { translation: pl },
  },
  lng: initialLanguage,
  fallbackLng: 'en',
  interpolation: {
    escapeValue: false,
  },
});

if (typeof document !== 'undefined') {
  document.documentElement.lang = initialLanguage;
}

i18n.on('languageChanged', (lng) => {
  if (lng !== 'en' && lng !== 'pl') {
    return;
  }

  if (typeof document !== 'undefined') {
    document.documentElement.lang = lng;
  }

  try {
    window.localStorage.setItem(LOCALE_STORAGE_KEY, lng);
  } catch {
    // Ignore storage write errors.
  }
});

export default i18n;
