import { CheckCircle2, Info, Lightbulb } from 'lucide-react'
import { Badge } from '#/components/ui/badge'
import { cn } from '@/lib/utils'

export interface SettingsContextPolicyItem {
  label: string
  isDraft?: boolean
}

interface SettingsContextPanelProps {
  aboutTitle: string
  aboutDescription: string
  policiesTitle: string
  policies: SettingsContextPolicyItem[]
  unsavedBadgeLabel?: string
  hasDraftChanges?: boolean
  notesTitle?: string
  notes?: string[]
  className?: string
}

export function SettingsContextPanel({
  aboutTitle,
  aboutDescription,
  policiesTitle,
  policies,
  unsavedBadgeLabel,
  hasDraftChanges = false,
  notesTitle,
  notes = [],
  className,
}: SettingsContextPanelProps) {
  return (
    <div className={cn('space-y-4', className)}>
      <div className="rounded-xl border border-border/80 bg-card p-5 space-y-4">
        <div className="space-y-2">
          <div className="flex items-center justify-between gap-2">
            <div className="flex items-center gap-2 text-[15px] font-semibold text-foreground">
              <Info className="size-4 shrink-0 text-primary" />
              <span>{aboutTitle}</span>
            </div>
            {hasDraftChanges && unsavedBadgeLabel ? (
              <Badge
                variant="outline"
                className="border-amber-500/40 bg-amber-500/10 text-amber-700 dark:text-amber-300 text-[11px]"
              >
                {unsavedBadgeLabel}
              </Badge>
            ) : null}
          </div>
          <p className="text-[13px] leading-relaxed text-foreground/75">
            {aboutDescription}
          </p>
        </div>

        {policies.length > 0 ? (
          <div className="space-y-2.5 border-t border-border/70 pt-3.5">
            <div className="text-xs font-semibold uppercase tracking-wider text-muted-foreground">
              {policiesTitle}
            </div>
            <ul className="space-y-2">
              {policies.map((item, idx) => (
                <li
                  key={`${idx}-${item.label}`}
                  className="flex items-start gap-2 text-[13px] leading-snug text-foreground"
                >
                  <CheckCircle2
                    className={cn(
                      'mt-0.5 size-4 shrink-0',
                      item.isDraft ? 'text-amber-500' : 'text-emerald-600',
                    )}
                  />
                  <span className="min-w-0 flex-1">{item.label}</span>
                </li>
              ))}
            </ul>
          </div>
        ) : null}
      </div>

      {notes.length > 0 && notesTitle ? (
        <div className="rounded-xl border border-border/80 bg-card p-5 space-y-2.5">
          <div className="flex items-center gap-2 text-[15px] font-semibold text-foreground">
            <Lightbulb className="size-4 shrink-0 text-amber-500" />
            <span>{notesTitle}</span>
          </div>
          <ul className="space-y-2 text-[13px] leading-relaxed text-foreground/75 list-disc ps-4">
            {notes.map((note, idx) => (
              <li key={idx}>{note}</li>
            ))}
          </ul>
        </div>
      ) : null}
    </div>
  )
}
