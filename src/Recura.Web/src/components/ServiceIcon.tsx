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
  const sizeClass = size === 'sm' ? 'h-8 w-8 text-xs' : 'h-10 w-10 text-sm';
  const canLoad = icon !== null && SAFE_ICON_FILE.test(icon) && failedIcon !== icon;

  if (canLoad) {
    return (
      <img
        src={`/catalog/icons/${icon}`}
        alt=""
        width={size === 'sm' ? 32 : 40}
        height={size === 'sm' ? 32 : 40}
        onError={() => setFailedIcon(icon)}
        className={`${sizeClass} shrink-0 rounded-xl bg-recura-navy object-cover`}
      />
    );
  }

  const initial = name.trim().charAt(0).toUpperCase() || '?';
  const fallbackStyle = accentHex
    ? { backgroundColor: `${accentHex}26`, color: accentHex, borderColor: `${accentHex}55` }
    : undefined;

  return (
    <span
      aria-hidden="true"
      style={fallbackStyle}
      className={`${sizeClass} inline-flex shrink-0 items-center justify-center rounded-xl border border-recura-surface-elevated bg-recura-navy font-display font-bold text-recura-cyan`}
    >
      {initial}
    </span>
  );
}
