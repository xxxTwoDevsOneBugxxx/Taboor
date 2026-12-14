import { cn } from '@/lib/utils'

interface SettingsUnitInputProps {
  id?: string
  value: number
  onChange: (value: string) => void
  unit: string
  min?: number
  max?: number
  disabled?: boolean
  invalid?: boolean
  ariaLabel?: string
  className?: string
}

export function SettingsUnitInput({
  id,
  value,
  onChange,
  unit,
  min,
  max,
  disabled = false,
  invalid = false,
  ariaLabel,
  className,
}: SettingsUnitInputProps) {
  return (
    <div
      className={cn(
        'inline-flex h-10.5 items-center overflow-hidden rounded-lg border bg-background transition-colors',
        'focus-within:border-ring focus-within:ring-3 focus-within:ring-ring/25',
        invalid ? 'border-destructive' : 'border-input',
        disabled && 'opacity-60 cursor-not-allowed bg-muted/40',
        className,
      )}
    >
      <input
        id={id}
        type="number"
        min={min}
        max={max}
        disabled={disabled}
        aria-label={ariaLabel}
        aria-invalid={invalid || undefined}
        value={Number.isFinite(value) ? value : ''}
        onChange={(e) => onChange(e.target.value)}
        dir="ltr"
        className="h-full w-24 bg-transparent px-3 text-center text-[15px] font-medium text-foreground tabular-nums outline-none disabled:cursor-not-allowed"
      />
      <span className="flex h-full items-center border-s border-border/80 bg-muted/45 px-3 text-[13px] font-medium text-foreground/80 whitespace-nowrap select-none">
        {unit}
      </span>
    </div>
  )
}
