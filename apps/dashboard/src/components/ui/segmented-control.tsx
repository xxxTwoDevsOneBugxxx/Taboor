import * as React from 'react'
import { cn } from '@/lib/utils'

export interface SegmentedControlOption<T extends string> {
  value: T
  label: string
}

export interface SegmentedControlProps<T extends string> {
  value: T
  onValueChange: (value: T) => void
  options: readonly SegmentedControlOption<T>[]
  ariaLabel: string
  asTabs?: boolean
  fullWidth?: boolean
  className?: string
}

export function SegmentedControl<T extends string>({
  value,
  onValueChange,
  options,
  ariaLabel,
  asTabs = false,
  fullWidth = false,
  className,
}: SegmentedControlProps<T>) {
  const containerRef = React.useRef<HTMLDivElement>(null)
  const buttonRefs = React.useRef<Partial<Record<T, HTMLButtonElement | null>>>(
    {},
  )
  const [indicator, setIndicator] = React.useState<{
    left: number
    width: number
    ready: boolean
  }>({ left: 0, width: 0, ready: false })

  const updateIndicator = React.useCallback(() => {
    const activeButton = buttonRefs.current[value]
    if (!activeButton) return
    setIndicator({
      left: activeButton.offsetLeft,
      width: activeButton.offsetWidth,
      ready: true,
    })
  }, [value])

  React.useLayoutEffect(() => {
    updateIndicator()
  }, [updateIndicator, options])

  React.useEffect(() => {
    const container = containerRef.current
    if (!container) return
    const observer =
      typeof ResizeObserver !== 'undefined'
        ? new ResizeObserver(() => {
            updateIndicator()
          })
        : null
    observer?.observe(container)

    const dirObserver =
      typeof MutationObserver !== 'undefined'
        ? new MutationObserver(() => {
            requestAnimationFrame(updateIndicator)
          })
        : null
    dirObserver?.observe(document.documentElement, {
      attributes: true,
      attributeFilter: ['dir'],
    })

    return () => {
      observer?.disconnect()
      dirObserver?.disconnect()
    }
  }, [updateIndicator])

  return (
    <div
      ref={containerRef}
      role={asTabs ? 'tablist' : 'group'}
      aria-label={ariaLabel}
      className={cn(
        fullWidth ? 'flex w-full' : 'inline-flex',
        'relative items-center gap-1 rounded-lg border border-border bg-surface-subtle p-1 text-xs',
        className,
      )}
    >
      {indicator.ready && (
        <span
          aria-hidden="true"
          style={{
            width: `${indicator.width}px`,
            transform: `translateX(${indicator.left}px)`,
          }}
          className="pointer-events-none absolute inset-y-1 left-0 z-0 rounded-md bg-primary shadow-2xs transition-[transform,width] duration-250 ease-[cubic-bezier(0.22,1,0.36,1)] motion-reduce:transition-none"
        />
      )}

      {options.map((option) => {
        const active = option.value === value
        return (
          <button
            key={option.value}
            ref={(node) => {
              buttonRefs.current[option.value] = node
            }}
            type="button"
            role={asTabs ? 'tab' : undefined}
            aria-selected={asTabs ? active : undefined}
            aria-pressed={asTabs ? undefined : active}
            onClick={() => onValueChange(option.value)}
            className={cn(
              'relative z-10 rounded-md px-3 py-1.5 whitespace-nowrap font-medium transition-colors duration-200 outline-none focus-visible:ring-2 focus-visible:ring-ring/50',
              fullWidth && 'flex-1 text-center',
              active
                ? 'text-primary-foreground'
                : 'text-muted-foreground hover:text-foreground',
            )}
          >
            {option.label}
          </button>
        )
      })}
    </div>
  )
}
