import { RotateCcw, Save } from 'lucide-react'
import { Button } from '#/components/ui/button'
import { Spinner } from '#/components/ui/spinner'
import { cn } from '@/lib/utils'

interface SettingsSaveBarProps {
  isDirty: boolean
  isSaving: boolean
  canEdit?: boolean
  hasValidationError?: boolean
  onSave: () => void
  onDiscard: () => void
  saveLabel: string
  savingLabel?: string
  discardLabel: string
  unsavedLabel: string
  readOnlyLabel?: string
  className?: string
}

export function SettingsSaveBar({
  isDirty,
  isSaving,
  canEdit = true,
  hasValidationError = false,
  onSave,
  onDiscard,
  saveLabel,
  savingLabel,
  discardLabel,
  unsavedLabel,
  readOnlyLabel,
  className,
}: SettingsSaveBarProps) {
  if (!canEdit && readOnlyLabel) {
    return (
      <div
        className={cn(
          'rounded-xl border border-border/80 bg-muted/40 px-5 py-3 text-xs text-muted-foreground',
          className,
        )}
      >
        {readOnlyLabel}
      </div>
    )
  }

  if (!isDirty && !isSaving) {
    return null
  }

  return (
    <div
      role="region"
      aria-label={unsavedLabel}
      className={cn(
        'mx-auto flex w-fit max-w-full flex-wrap items-center justify-center gap-4 rounded-2xl border border-border/80 bg-card px-4 py-2.5 shadow-lg shadow-black/8 sm:gap-6',
        className,
      )}
    >
      <div className="flex items-center gap-2.5 text-sm font-medium text-foreground">
        <span
          className="size-2 shrink-0 rounded-full bg-amber-500 ring-4 ring-amber-500/15"
          aria-hidden="true"
        />
        <span>{unsavedLabel}</span>
      </div>

      <div className="h-4 w-px bg-border/80 hidden sm:block" aria-hidden="true" />

      <div className="flex items-center gap-2">
        <Button
          type="button"
          variant="ghost"
          size="sm"
          disabled={isSaving}
          onClick={onDiscard}
          className="h-8.5 px-3 text-muted-foreground hover:text-foreground"
        >
          <RotateCcw className="size-3.5" />
          {discardLabel}
        </Button>
        <Button
          type="button"
          size="sm"
          disabled={isSaving || hasValidationError}
          onClick={onSave}
          className="h-8.5 px-4 shadow-xs"
        >
          {isSaving ? (
            <>
              <Spinner className="size-3.5" />
              {savingLabel ?? saveLabel}
            </>
          ) : (
            <>
              <Save className="size-3.5" />
              {saveLabel}
            </>
          )}
        </Button>
      </div>
    </div>
  )
}
