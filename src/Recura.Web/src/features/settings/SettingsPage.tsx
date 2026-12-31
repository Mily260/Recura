import { Bell, Database, ShieldCheck, Tags, User, type LucideIcon } from 'lucide-react';
import { useRef, useState, type KeyboardEvent } from 'react';
import { useTranslation } from 'react-i18next';
import type { UserProfile } from '../../api/authTypes';
import { ProfileSettings } from '../auth/ProfileSettings';
import { ManageAdminPanel } from './ManageAdminPanel';
import { ManageApiTokens } from './ManageApiTokens';
import { ManageCalendarFeed } from './ManageCalendarFeed';
import { ManageDataPortability } from './ManageDataPortability';
import { ManageNotifications } from './ManageNotifications';
import { ManageTaxonomies } from './ManageTaxonomies';

type SettingsTabId = 'profile' | 'notifications' | 'taxonomies' | 'data' | 'admin';

interface SettingsTab {
  id: SettingsTabId;
  labelKey: string;
  Icon: LucideIcon;
  adminOnly?: boolean;
}

const SETTINGS_TABS: readonly SettingsTab[] = [
  { id: 'profile', labelKey: 'settings.tabs.profile', Icon: User },
  { id: 'notifications', labelKey: 'settings.tabs.notifications', Icon: Bell },
  { id: 'taxonomies', labelKey: 'settings.tabs.taxonomies', Icon: Tags },
  { id: 'data', labelKey: 'settings.tabs.data', Icon: Database },
  { id: 'admin', labelKey: 'settings.tabs.admin', Icon: ShieldCheck, adminOnly: true },
];

export interface SettingsPageProps {
  user: UserProfile;
}

export function SettingsPage({ user }: SettingsPageProps) {
  const { t } = useTranslation();
  const [activeTab, setActiveTab] = useState<SettingsTabId>('profile');
  const tabRefs = useRef<Array<HTMLButtonElement | null>>([]);
  const visibleTabs = SETTINGS_TABS.filter((tab) => !tab.adminOnly || Boolean(user.isAdmin));

  const handleTabKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    let nextIndex: number | null = null;

    if (event.key === 'ArrowRight' || event.key === 'ArrowDown') {
      nextIndex = (index + 1) % visibleTabs.length;
    } else if (event.key === 'ArrowLeft' || event.key === 'ArrowUp') {
      nextIndex = (index - 1 + visibleTabs.length) % visibleTabs.length;
    } else if (event.key === 'Home') {
      nextIndex = 0;
    } else if (event.key === 'End') {
      nextIndex = visibleTabs.length - 1;
    }

    if (nextIndex === null) {
      return;
    }

    event.preventDefault();
    setActiveTab(visibleTabs[nextIndex].id);
    tabRefs.current[nextIndex]?.focus();
  };

  return (
    <div className="min-w-0 space-y-8">
      <header className="space-y-1">
        <h1 className="font-display text-3xl font-medium tracking-[-0.02em] text-[var(--ui-text)] sm:text-[2rem]">
          {t('settings.title')}
        </h1>
        <p className="text-sm text-[var(--ui-text-secondary)]">{t('settings.subtitle')}</p>
      </header>

      <div className="grid grid-cols-1 gap-8 lg:grid-cols-[13.5rem_minmax(0,1fr)] lg:gap-12">
        <div className="max-w-full overflow-x-auto pb-1 lg:overflow-visible lg:pb-0">
          <div
            role="tablist"
            aria-label={t('settings.tabsLabel')}
            className="ui-segmented min-w-max lg:flex lg:min-w-0 lg:flex-col lg:items-stretch lg:gap-1 lg:border-0 lg:bg-transparent lg:p-0"
          >
            {visibleTabs.map(({ id, labelKey, Icon }, index) => {
              const isActive = activeTab === id;
              return (
                <button
                  key={id}
                  ref={(element) => {
                    tabRefs.current[index] = element;
                  }}
                  id={`settings-tab-${id}`}
                  type="button"
                  role="tab"
                  aria-selected={isActive}
                  aria-controls={`settings-panel-${id}`}
                  tabIndex={isActive ? 0 : -1}
                  onClick={() => setActiveTab(id)}
                  onKeyDown={(event) => handleTabKeyDown(event, index)}
                  className={`inline-flex items-center gap-2.5 rounded-md px-3 py-2 text-left text-sm font-medium whitespace-nowrap transition-colors ${
                    isActive
                      ? 'bg-[var(--ui-accent-soft)] text-[var(--ui-accent-soft-text)] lg:bg-[var(--ui-accent-soft)] lg:text-[var(--ui-accent-soft-text)]'
                      : 'text-[var(--ui-text-secondary)] hover:bg-[var(--ui-raised)] hover:text-[var(--ui-text)]'
                  }`}
                >
                  <Icon className="h-4 w-4 shrink-0" strokeWidth={1.5} aria-hidden="true" />
                  <span>{t(labelKey)}</span>
                </button>
              );
            })}
          </div>
        </div>

        <div className={`min-w-0 ${activeTab === 'admin' ? 'max-w-none' : 'max-w-2xl'}`}>
          {/* Keep all panels mounted so unsaved form drafts persist when switching tabs. */}
          <div
            id="settings-panel-profile"
            role="tabpanel"
            aria-labelledby="settings-tab-profile"
            hidden={activeTab !== 'profile'}
          >
            <div className="space-y-12">
              <ProfileSettings key={user.id} user={user} />
              <ManageApiTokens isActive={activeTab === 'profile'} />
            </div>
          </div>
          <div
            id="settings-panel-notifications"
            role="tabpanel"
            aria-labelledby="settings-tab-notifications"
            hidden={activeTab !== 'notifications'}
          >
            <ManageNotifications isActive={activeTab === 'notifications'} />
          </div>
          <div
            id="settings-panel-taxonomies"
            role="tabpanel"
            aria-labelledby="settings-tab-taxonomies"
            hidden={activeTab !== 'taxonomies'}
          >
            <ManageTaxonomies isActive={activeTab === 'taxonomies'} />
          </div>
          <div
            id="settings-panel-data"
            role="tabpanel"
            aria-labelledby="settings-tab-data"
            hidden={activeTab !== 'data'}
          >
            <div className="space-y-12">
              <ManageDataPortability />
              <ManageCalendarFeed isActive={activeTab === 'data'} />
            </div>
          </div>
          {user.isAdmin ? (
            <div
              id="settings-panel-admin"
              role="tabpanel"
              aria-labelledby="settings-tab-admin"
              hidden={activeTab !== 'admin'}
            >
              <ManageAdminPanel user={user} isActive={activeTab === 'admin'} />
            </div>
          ) : null}
        </div>
      </div>
    </div>
  );
}
