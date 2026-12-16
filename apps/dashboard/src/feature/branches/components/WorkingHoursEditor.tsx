import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { Copy } from 'lucide-react'
import { Controller } from 'react-hook-form'
import type {
  Control,
  FieldErrors,
  UseFormSetValue,
  UseFormWatch,
} from 'react-hook-form'
import { useTranslation } from 'react-i18next'
import type { BranchFormValues } from '../branch-schema'
import { DAYS_OF_WEEK } from '../branches-types'
import { getOrderedWeekDays } from '#/lib/platform-format'

interface WorkingHoursEditorProps {
  control: Control<BranchFormValues>
  watch: UseFormWatch<BranchFormValues>
  setValue: UseFormSetValue<BranchFormValues>
  errors: FieldErrors<BranchFormValues>
}

export function WorkingHoursEditor({
  control,
  watch,
  setValue,
  errors,
}: WorkingHoursEditorProps) {
  const { t } = useTranslation('branches')
  const workingHours = watch('workingHours')

  const handleCopyFirstOpenDay = () => {
    const firstOpen = workingHours.find(
      (item) => item.isOpen && item.openTime && item.closeTime,
    )
    if (!firstOpen) return

    workingHours.forEach((item, index) => {
      if (item.isOpen) {
        setValue(`workingHours.${index}.openTime`, firstOpen.openTime ?? '09:00', {
          shouldDirty: true,
          shouldValidate: true,
        })
        setValue(
          `workingHours.${index}.closeTime`,
          firstOpen.closeTime ?? '21:00',
          {
            shouldDirty: true,
            shouldValidate: true,
          },
        )
      }
    })
  }

  return (
    <div className="space-y-3 rounded-xl border bg-muted/20 p-3.5">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <span className="text-sm font-medium text-foreground">
          {t('form.hoursSection')}
        </span>

        <Button
          type="button"
          variant="ghost"
          size="sm"
          onClick={handleCopyFirstOpenDay}
          className="h-7 gap-1.5 text-xs text-muted-foreground hover:text-foreground"
        >
          <Copy className="size-3" />
          {t('form.applyToOpenDays')}
        </Button>
      </div>

      <div className="divide-y rounded-lg border bg-background overflow-hidden">
        <div className="hidden sm:flex items-center justify-between gap-2 bg-muted/40 px-3 py-2 text-[11px] font-medium text-muted-foreground">
          <span>{t('form.dayLabel')}</span>
          <div className="flex items-center gap-2" dir="ltr">
            <span className="w-36 px-2.5 text-left">
              {t('form.openTimeLabel')}
            </span>
            <span className="w-3" />
            <span className="w-36 px-2.5 text-left">
              {t('form.closeTimeLabel')}
            </span>
          </div>
        </div>
        {getOrderedWeekDays().map((day) => {
          const index = DAYS_OF_WEEK.indexOf(day)
          const item = workingHours[index]
          const isOpen = Boolean(item?.isOpen)
          const dayErrors = errors.workingHours?.[index]
          const rowError =
            dayErrors?.openTime?.message ?? dayErrors?.closeTime?.message

          return (
            <div key={day} className="px-3 py-2.5 space-y-1.5">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <div className="flex items-center gap-2.5 min-w-28">
                  <button
                    type="button"
                    role="switch"
                    aria-checked={isOpen}
                    aria-label={t(`days.${day}`)}
                    onClick={() => {
                      const nextOpen = !isOpen
                      setValue(`workingHours.${index}.isOpen`, nextOpen, {
                        shouldDirty: true,
                        shouldValidate: true,
                      })
                      if (nextOpen) {
                        if (!item?.openTime) {
                          setValue(`workingHours.${index}.openTime`, '09:00', {
                            shouldDirty: true,
                            shouldValidate: true,
                          })
                        }
                        if (!item?.closeTime) {
                          setValue(`workingHours.${index}.closeTime`, '21:00', {
                            shouldDirty: true,
                            shouldValidate: true,
                          })
                        }
                      } else {
                        setValue(`workingHours.${index}.openTime`, null, {
                          shouldDirty: true,
                          shouldValidate: true,
                        })
                        setValue(`workingHours.${index}.closeTime`, null, {
                          shouldDirty: true,
                          shouldValidate: true,
                        })
                      }
                    }}
                    className={`relative inline-flex h-5 w-9 shrink-0 cursor-pointer items-center rounded-full p-0.5 transition-colors ${
                      isOpen ? 'bg-primary' : 'bg-muted-foreground/30'
                    }`}
                  >
                    <span
                      className={`pointer-events-none inline-block size-4 rounded-full bg-white shadow-xs transition-transform ${
                        isOpen
                          ? 'translate-x-4 rtl:-translate-x-4'
                          : 'translate-x-0'
                      }`}
                    />
                  </button>

                  <span className="text-xs font-medium text-foreground">
                    {t(`days.${day}`)}
                  </span>
                </div>

                {isOpen ? (
                  <div className="flex items-center gap-2" dir="ltr">
                    <Controller
                      control={control}
                      name={`workingHours.${index}.openTime`}
                      render={({ field }) => (
                        <Input
                          type="time"
                          aria-label={`${t(`days.${day}`)} ${t('form.openTimeLabel')}`}
                          value={field.value ?? ''}
                          onChange={(e) => field.onChange(e.target.value)}
                          className="h-8 w-36 px-2.5 text-xs tabular-nums"
                        />
                      )}
                    />
                    <span className="w-3 text-center text-xs text-muted-foreground">
                      –
                    </span>
                    <Controller
                      control={control}
                      name={`workingHours.${index}.closeTime`}
                      render={({ field }) => (
                        <Input
                          type="time"
                          aria-label={`${t(`days.${day}`)} ${t('form.closeTimeLabel')}`}
                          value={field.value ?? ''}
                          onChange={(e) => field.onChange(e.target.value)}
                          className="h-8 w-36 px-2.5 text-xs tabular-nums"
                        />
                      )}
                    />
                  </div>
                ) : (
                  <span className="text-xs text-muted-foreground">
                    {t('status.closed')}
                  </span>
                )}
              </div>

              {rowError && (
                <p className="text-[11px] text-destructive">{rowError}</p>
              )}
            </div>
          )
        })}
      </div>

      {typeof errors.workingHours?.message === 'string' && (
        <p className="text-xs text-destructive">{errors.workingHours.message}</p>
      )}
    </div>
  )
}
