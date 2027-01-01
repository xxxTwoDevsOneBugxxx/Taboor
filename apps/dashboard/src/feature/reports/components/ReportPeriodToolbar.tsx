import { useTranslation } from 'react-i18next'
import { Download, Calendar, GitCompare, Info } from 'lucide-react'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { Checkbox } from '#/components/ui/checkbox'
import { Label } from '#/components/ui/label'
import { Badge } from '#/components/ui/badge'
import type {
  ReportFilterState,
  ReportPeriodMetadata,
  ReportPreset,
} from '../types/report-types'

interface ReportPeriodToolbarProps {
  filter: ReportFilterState
  onChange: (next: ReportFilterState) => void
  period?: ReportPeriodMetadata
  canExport?: boolean
  onExportClick?: () => void
  extraActions?: React.ReactNode
}

const PRESETS: { value: ReportPreset; labelKey: string }[] = [
  { value: 'Today', labelKey: 'periods.Today' },
  { value: 'Last7Days', labelKey: 'periods.Last7Days' },
  { value: 'Last30Days', labelKey: 'periods.Last30Days' },
  { value: 'Last90Days', labelKey: 'periods.Last90Days' },
  { value: 'ThisMonth', labelKey: 'periods.ThisMonth' },
  { value: 'LastMonth', labelKey: 'periods.LastMonth' },
  { value: 'ThisYear', labelKey: 'periods.ThisYear' },
  { value: 'AllTime', labelKey: 'periods.AllTime' },
  { value: 'Custom', labelKey: 'periods.Custom' },
]

export function ReportPeriodToolbar({
  filter,
  onChange,
  period,
  canExport = false,
  onExportClick,
  extraActions,
}: ReportPeriodToolbarProps) {
  const { t, i18n } = useTranslation('reports')
  const isArabic = (i18n.resolvedLanguage ?? i18n.language)
    .toLowerCase()
    .startsWith('ar')
  const canCompare = filter.preset !== 'AllTime' && (period?.canCompare ?? true)

  const handlePreset = (preset: ReportPreset) => {
    const today = new Date().toISOString().slice(0, 10)
    const thirtyDaysAgo = new Date(Date.now() - 29 * 86400000)
      .toISOString()
      .slice(0, 10)
    onChange({
      ...filter,
      preset,
      startDate:
        preset === 'Custom' ? (filter.startDate ?? thirtyDaysAgo) : undefined,
      endDate: preset === 'Custom' ? (filter.endDate ?? today) : undefined,
      compare: preset === 'AllTime' ? false : filter.compare,
    })
  }

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-border/70 bg-card p-3 shadow-xs">
        <div className="flex flex-wrap items-center gap-1.5">
          {PRESETS.map((p) => (
            <Button
              key={p.value}
              type="button"
              size="sm"
              variant={filter.preset === p.value ? 'default' : 'outline'}
              onClick={() => handlePreset(p.value)}
              className="h-8 text-xs"
            >
              {t(p.labelKey)}
            </Button>
          ))}
        </div>

        {filter.preset === 'Custom' && (
          <div className="flex flex-wrap items-center gap-2">
            <div className="flex items-center gap-1.5">
              <Calendar className="h-3.5 w-3.5 text-muted-foreground" />
              <Input
                type="date"
                aria-label={t('periods.startDate')}
                value={filter.startDate ?? ''}
                onChange={(e) =>
                  onChange({ ...filter, startDate: e.target.value })
                }
                className="h-8 w-[140px] text-xs"
              />
            </div>
            <span className="text-xs text-muted-foreground">–</span>
            <Input
              type="date"
              aria-label={t('periods.endDate')}
              value={filter.endDate ?? ''}
              onChange={(e) => onChange({ ...filter, endDate: e.target.value })}
              className="h-8 w-[140px] text-xs"
            />
          </div>
        )}

        <div className="flex flex-wrap items-center gap-3">
          <div className="flex items-center gap-2">
            <Checkbox
              id="report-compare-toggle"
              checked={Boolean(filter.compare && canCompare)}
              disabled={!canCompare}
              onCheckedChange={(checked) =>
                onChange({ ...filter, compare: checked === true })
              }
            />
            <Label
              htmlFor="report-compare-toggle"
              className="flex items-center gap-1 text-xs font-medium text-muted-foreground"
            >
              <GitCompare className="h-3.5 w-3.5" />
              {t('periods.compare')}
            </Label>
          </div>

          <Badge variant="outline" className="text-[11px] font-normal">
            {t('periods.timezoneCairo')}
          </Badge>

          {extraActions}

          {canExport && onExportClick && (
            <Button
              type="button"
              size="sm"
              onClick={onExportClick}
              className="h-8 gap-1.5"
            >
              <Download className="h-3.5 w-3.5" />
              {t('actions.export')}
            </Button>
          )}
        </div>
      </div>

      {period && period.hasFullPeriodCoverage === false && period.instrumentationStartedAtUtc && (
        <div
          role="status"
          className="flex items-start gap-2 rounded-lg border border-amber-500/30 bg-amber-500/10 px-3 py-2 text-xs text-amber-800 dark:text-amber-300"
        >
          <Info className="mt-0.5 h-4 w-4 shrink-0" />
          <span>
            {t('periods.partialCoverageNote', {
              date: new Intl.DateTimeFormat(isArabic ? 'ar-EG' : 'en-US', {
                dateStyle: 'medium',
                timeStyle: 'short',
              }).format(new Date(period.instrumentationStartedAtUtc)),
            })}
          </span>
        </div>
      )}
    </div>
  )
}
