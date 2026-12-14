import { AlertCircle, RotateCcw, Save } from 'lucide-react'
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
        'sticky bottom-3 z-20 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-amber-500/40 bg-card px-5 py-3.5 shadow-sm',
        className,
      )}
    >
      <div className="flex items-center gap-2 text-sm font-medium text-amber-700 dark:text-amber-400">
        <AlertCircle className="size-4 shrink-0" />
        <span>{unsavedLabel}</span>
      </div>

      <div className="flex items-center gap-2.5">
        <Button
          type="button"
          variant="outline"
          size="default"
          disabled={isSaving}
          onClick={onDiscard}
        >
          <RotateCcw className="size-4" />
          {discardLabel}
        </Button>
        <Button
          type="button"
          size="default"
          disabled={isSaving || hasValidationError}
          onClick={onSave}
        >
          {isSaving ? (
            <>
              <Spinner className="size-4" />
              {savingLabel ?? saveLabel}
            </>
          ) : (
            <>
              <Save className="size-4" />
              {saveLabel}
            </>
          )}
        </Button>
      </div>
    </div>
  )
}
