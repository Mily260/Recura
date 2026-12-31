import { Activity, AlertTriangle, KeyRound, Users, type LucideIcon } from 'lucide-react';
import { useRef, useState, type KeyboardEvent } from 'react';
import { useTranslation } from 'react-i18next';
import type { UserProfile } from '../../api/authTypes';
import { AdminNotificationLogsSection } from './AdminNotificationLogsSection';
import { AdminUsersSection } from './AdminUsersSection';
import { AdminWorkersSection } from './AdminWorkersSection';
import { ManageOidcProviders } from './ManageOidcProviders';

type AdminSubTabId = 'users' | 'workers' | 'logs' | 'sso';

const ADMIN_SUBTABS: ReadonlyArray<{
  id: AdminSubTabId;
  labelKey: string;
  Icon: LucideIcon;
}> = [
  { id: 'users', labelKey: 'admin.subtabs.users', Icon: Users },
  { id: 'workers', labelKey: 'admin.subtabs.workers', Icon: Activity },
  { id: 'logs', labelKey: 'admin.subtabs.logs', Icon: AlertTriangle },
  { id: 'sso', labelKey: 'admin.subtabs.sso', Icon: KeyRound },
];

export interface ManageAdminPanelProps {
  user: UserProfile;
  isActive: boolean;
}

export function ManageAdminPanel({ user, isActive }: ManageAdminPanelProps) {
  const { t } = useTranslation();
  const [subTab, setSubTab] = useState<AdminSubTabId>('users');
  const tabRefs = useRef<Array<HTMLButtonElement | null>>([]);

  const handleKeyDown = (event: KeyboardEvent<HTMLButtonElement>, index: number) => {
    let nextIndex: number | null = null;
    if (event.key === 'ArrowRight') {
      nextIndex = (index + 1) % ADMIN_SUBTABS.length;
    } else if (event.key === 'ArrowLeft') {
      nextIndex = (index - 1 + ADMIN_SUBTABS.length) % ADMIN_SUBTABS.length;
    } else if (event.key === 'Home') {
      nextIndex = 0;
    } else if (event.key === 'End') {
      nextIndex = ADMIN_SUBTABS.length - 1;
    }

    if (nextIndex === null) return;
    event.preventDefault();
    const target = tabRefs.current[nextIndex];
    setSubTab(ADMIN_SUBTABS[nextIndex].id);
    target?.focus();
    target?.scrollIntoView({ block: 'nearest', inline: 'nearest' });
  };

  return (
    <div className="min-w-0 space-y-6">
      <div className="border-b border-[var(--ui-border)]">
        <div
          role="tablist"
          aria-label={t('admin.subtabsLabel')}
          className="flex flex-nowrap gap-1 overflow-x-auto"
        >
          {ADMIN_SUBTABS.map(({ id, labelKey, Icon }, index) => {
            const selected = subTab === id;
            return (
              <button
                key={id}
                ref={(el) => {
                  tabRefs.current[index] = el;
                }}
                id={`admin-subtab-${id}`}
                type="button"
                role="tab"
                aria-selected={selected}
                tabIndex={selected ? 0 : -1}
                onClick={() => setSubTab(id)}
                onKeyDown={(event) => handleKeyDown(event, index)}
                className={`relative inline-flex shrink-0 items-center gap-2 px-3.5 py-2.5 text-sm font-medium whitespace-nowrap transition-colors ${
                  selected
                    ? 'text-[var(--ui-accent)] after:absolute after:inset-x-0 after:bottom-0 after:border-b-2 after:border-[var(--ui-accent)] after:content-[""]'
                    : 'text-[var(--ui-text-secondary)] hover:text-[var(--ui-text)]'
                }`}
              >
                <Icon size={15} strokeWidth={1.5} aria-hidden="true" />
                <span>{t(labelKey)}</span>
              </button>
            );
          })}
        </div>
      </div>

      <div
        id="admin-subpanel-users"
        role="tabpanel"
        aria-labelledby="admin-subtab-users"
        hidden={subTab !== 'users'}
      >
        <AdminUsersSection currentUserId={user.id} enabled={isActive && subTab === 'users'} />
      </div>

      <div
        id="admin-subpanel-workers"
        role="tabpanel"
        aria-labelledby="admin-subtab-workers"
        hidden={subTab !== 'workers'}
      >
        <AdminWorkersSection enabled={isActive && subTab === 'workers'} timezone={user.timezone} />
      </div>

      <div
        id="admin-subpanel-logs"
        role="tabpanel"
        aria-labelledby="admin-subtab-logs"
        hidden={subTab !== 'logs'}
      >
        <AdminNotificationLogsSection
          enabled={isActive && subTab === 'logs'}
          timezone={user.timezone}
        />
      </div>

      <div
        id="admin-subpanel-sso"
        role="tabpanel"
        aria-labelledby="admin-subtab-sso"
        hidden={subTab !== 'sso'}
      >
        <div className="max-w-2xl">
          <ManageOidcProviders enabled={isActive && subTab === 'sso'} />
        </div>
      </div>
    </div>
  );
}
