import { useState } from 'react';

const SAFE_ICON_FILE = /^[a-zA-Z0-9._-]+\.(svg|png|webp|jpg|jpeg)$/i;

interface ServiceIconProps {
  name: string;
  icon: string | null;
  accentHex?: string | null;
  size?: 'sm' | 'md';
}

export function ServiceIcon({ name, icon, accentHex, size = 'md' }: ServiceIconProps) {
  const [failedIcon, setFailedIcon] = useState<string | null>(null);
  const isSmall = size === 'sm';
  const sizeClass = isSmall ? 'h-8 w-8 rounded-md text-xs' : 'h-10 w-10 rounded-lg text-sm';
  const canLoad = icon !== null && SAFE_ICON_FILE.test(icon) && failedIcon !== icon;

  if (canLoad) {
    return (
      <img
        src={`/catalog/icons/${icon}`}
        alt=""
        width={isSmall ? 32 : 40}
        height={isSmall ? 32 : 40}
        onError={() => setFailedIcon(icon)}
        className={`${sizeClass} shrink-0 border border-[var(--ui-border)] bg-[var(--ui-surface)] object-cover`}
      />
    );
  }

  const initial = name.trim().charAt(0).toUpperCase() || '?';

  return (
    <span
      aria-hidden="true"
      className={`${sizeClass} relative inline-flex shrink-0 items-center justify-center border border-[var(--ui-border)] bg-[var(--ui-surface-low)] font-medium text-[var(--ui-text-secondary)]`}
    >
      {initial}
      {accentHex ? (
        <span
          className="absolute right-0.5 bottom-0.5 h-1.5 w-1.5 rounded-full"
          style={{ backgroundColor: accentHex }}
        />
      ) : null}
    </span>
  );
}
