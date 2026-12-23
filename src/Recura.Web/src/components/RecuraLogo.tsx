export interface RecuraLogoProps {
  alt: string;
  size?: number;
  className?: string;
}

export function RecuraLogo({ alt, size = 24, className }: RecuraLogoProps) {
  return (
    <svg
      xmlns="http://www.w3.org/2000/svg"
      viewBox="0 0 512 512"
      width={size}
      height={size}
      fill="none"
      role="img"
      aria-label={alt}
      className={
        className
          ? `shrink-0 text-[var(--ui-accent)] ${className}`
          : 'shrink-0 text-[var(--ui-accent)]'
      }
    >
      <path
        d="M 206.67 381.58 L 158.63 429.63 A 32.00 32.00 0 0 1 104.00 407.00 L 104.00 153.00 A 80.00 80.00 0 0 1 184.00 73.00 L 276.00 73.00 A 132.00 132.00 0 0 1 358.32 308.19 A 28.00 28.00 0 0 0 355.98 349.87 L 390.49 384.37 A 32.00 32.00 0 0 1 345.23 429.63 L 180.30 264.70 A 42.00 42.00 0 0 1 168.00 235.00 L 168.00 153.00 A 16.00 16.00 0 0 1 184.00 137.00 L 276.00 137.00 A 68.00 68.00 0 0 1 276.00 273.00 L 188.60 273.00"
        stroke="currentColor"
        strokeWidth="38"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  );
}
