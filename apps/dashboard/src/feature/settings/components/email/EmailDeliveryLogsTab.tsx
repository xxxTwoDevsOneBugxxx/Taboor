import { useState } from 'react'
import {
  AlertTriangleIcon,
  CheckCircle2Icon,
  EyeIcon,
  SearchIcon,
  XCircleIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import {
  Dialog,
  DialogContent,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Input } from '#/components/ui/input'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { formatPlatformDateTime } from '#/lib/platform-format'
import {
  useEmailDeliveryLogs,
  useEmailTemplatesCatalog,
} from '../../hooks/use-platform-settings'
import type { EmailDeliveryLogItem } from '../../types/platform-settings.types'

export function EmailDeliveryLogsTab() {
  const { t, i18n } = useTranslation('platformSettings')
  const [templateKey, setTemplateKey] = useState<string>('all')
  const [language, setLanguage] = useState<string>('all')
  const [status, setStatus] = useState<string>('all')
  const [kindFilter, setKindFilter] = useState<string>('all')
  const [search, setSearch] = useState('')
  const [pageNumber, setPageNumber] = useState(1)
  const [selectedLog, setSelectedLog] = useState<EmailDeliveryLogItem | null>(
    null,
  )

  const catalogQuery = useEmailTemplatesCatalog(true)
  const logsQuery = useEmailDeliveryLogs({
    templateKey: templateKey === 'all' ? undefined : templateKey,
    language: language === 'all' ? undefined : language,
    status: status === 'all' ? undefined : status,
    isTest:
      kindFilter === 'test'
        ? true
        : kindFilter === 'prod'
          ? false
          : undefined,
    usedFallback: kindFilter === 'fallback' ? true : undefined,
    search: search.trim() || undefined,
    pageNumber,
    pageSize: 20,
  })

  const page = logsQuery.data
  const totalPages = page ? Math.max(1, Math.ceil(page.totalCount / page.pageSize)) : 1

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center gap-2.5 rounded-xl border border-border/80 bg-card p-3">
        <div className="relative min-w-[200px] flex-1">
          <SearchIcon className="pointer-events-none absolute top-1/2 start-3 size-3.5 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={search}
            onChange={(e) => {
              setSearch(e.target.value)
              setPageNumber(1)
            }}
            placeholder={t('email.logs.searchPlaceholder')}
            className="h-9 ps-8 text-xs"
          />
        </div>

        <Select
          value={templateKey}
          onValueChange={(v) => {
            setTemplateKey(v ?? 'all')
            setPageNumber(1)
          }}
        >
          <SelectTrigger className="h-9 w-48 text-xs">
            <SelectValue>
              {templateKey === 'all'
                ? t('email.logs.allTemplates')
                : catalogQuery.data?.find((c) => c.templateKey === templateKey)?.title ?? templateKey}
            </SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">{t('email.logs.allTemplates')}</SelectItem>
            {catalogQuery.data?.map((item) => (
              <SelectItem key={item.templateKey} value={item.templateKey}>
                {item.title}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>

        <Select
          value={status}
          onValueChange={(v) => {
            setStatus(v ?? 'all')
            setPageNumber(1)
          }}
        >
          <SelectTrigger className="h-9 w-36 text-xs">
            <SelectValue>
              {status === 'all'
                ? t('email.logs.allStatuses')
                : status === 'Submitted'
                  ? t('email.logs.statusSubmitted')
                  : t('email.logs.statusFailed')}
            </SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">{t('email.logs.allStatuses')}</SelectItem>
            <SelectItem value="Submitted">
              {t('email.logs.statusSubmitted')}
            </SelectItem>
            <SelectItem value="Failed">
              {t('email.logs.statusFailed')}
            </SelectItem>
          </SelectContent>
        </Select>

        <Select
          value={language}
          onValueChange={(v) => {
            setLanguage(v ?? 'all')
            setPageNumber(1)
          }}
        >
          <SelectTrigger className="h-9 w-32 text-xs">
            <SelectValue>
              {language === 'all'
                ? t('email.logs.allLanguages')
                : language === 'en'
                  ? 'English'
                  : 'العربية'}
            </SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">{t('email.logs.allLanguages')}</SelectItem>
            <SelectItem value="en">English</SelectItem>
            <SelectItem value="ar">العربية</SelectItem>
          </SelectContent>
        </Select>

        <Select
          value={kindFilter}
          onValueChange={(v) => {
            setKindFilter(v ?? 'all')
            setPageNumber(1)
          }}
        >
          <SelectTrigger className="h-9 w-40 text-xs">
            <SelectValue>
              {kindFilter === 'all'
                ? t('email.logs.allTypes')
                : kindFilter === 'prod'
                  ? t('email.logs.productionOnly')
                  : kindFilter === 'test'
                    ? t('email.logs.testOnly')
                    : t('email.logs.fallbackOnly')}
            </SelectValue>
          </SelectTrigger>
          <SelectContent>
            <SelectItem value="all">{t('email.logs.allTypes')}</SelectItem>
            <SelectItem value="prod">{t('email.logs.productionOnly')}</SelectItem>
            <SelectItem value="test">{t('email.logs.testOnly')}</SelectItem>
            <SelectItem value="fallback">{t('email.logs.fallbackOnly')}</SelectItem>
          </SelectContent>
        </Select>
      </div>

      <div className="overflow-x-auto rounded-xl border border-border/80 bg-card">
        <table className="w-full text-start text-xs">
          <thead className="border-b border-border/70 bg-muted/30 text-muted-foreground">
            <tr>
              <th className="px-4 py-2.5 text-start font-medium">
                {t('email.logs.columns.template')}
              </th>
              <th className="px-4 py-2.5 text-start font-medium">
                {t('email.logs.columns.recipient')}
              </th>
              <th className="px-4 py-2.5 text-start font-medium">
                {t('email.logs.columns.language')}
              </th>
              <th className="px-4 py-2.5 text-start font-medium">
                {t('email.logs.columns.status')}
              </th>
              <th className="px-4 py-2.5 text-start font-medium">
                {t('email.logs.columns.submittedAt')}
              </th>
              <th className="px-4 py-2.5 text-end font-medium">
                {t('email.logs.columns.actions')}
              </th>
            </tr>
          </thead>
          <tbody className="divide-y divide-border/60">
            {logsQuery.isLoading ? (
              <tr>
                <td colSpan={6} className="px-4 py-8 text-center text-muted-foreground">
                  {t('states.loading')}
                </td>
              </tr>
            ) : !page?.items.length ? (
              <tr>
                <td colSpan={6} className="px-4 py-8 text-center text-muted-foreground">
                  {t('email.logs.empty')}
                </td>
              </tr>
            ) : (
              page.items.map((log) => {
                const isSubmitted = log.status === 'Submitted' || log.status === 1
                return (
                  <tr key={log.id} className="hover:bg-muted/20">
                    <td className="px-4 py-2.5">
                      <div className="font-medium text-foreground">
                        {log.templateTitle}
                      </div>
                      <div className="mt-0.5 flex flex-wrap gap-1">
                        {log.isTest && (
                          <Badge variant="outline" className="text-[10px]">
                            TEST
                          </Badge>
                        )}
                        {log.usedFallback && (
                          <Badge variant="secondary" className="gap-1 text-[10px]">
                            <AlertTriangleIcon className="size-2.5" />
                            Fallback
                          </Badge>
                        )}
                      </div>
                    </td>
                    <td className="px-4 py-2.5 font-mono text-[11px]" dir="ltr">
                      {log.recipientDisplay}
                    </td>
                    <td className="px-4 py-2.5 uppercase">{log.language}</td>
                    <td className="px-4 py-2.5">
                      {isSubmitted ? (
                        <Badge variant="default" className="gap-1 text-[10px]">
                          <CheckCircle2Icon className="size-3" />
                          {t('email.logs.statusSubmitted')}
                        </Badge>
                      ) : (
                        <Badge variant="destructive" className="gap-1 text-[10px]">
                          <XCircleIcon className="size-3" />
                          {t('email.logs.statusFailed')}
                        </Badge>
                      )}
                    </td>
                    <td className="px-4 py-2.5 text-muted-foreground">
                      {formatPlatformDateTime(
                        log.submittedAtUtc ?? log.createdAtUtc,
                        i18n.language,
                      )}
                    </td>
                    <td className="px-4 py-2.5 text-end">
                      <Button
                        type="button"
                        size="icon-xs"
                        variant="ghost"
                        aria-label={t('email.logs.viewDetails')}
                        onClick={() => setSelectedLog(log)}
                      >
                        <EyeIcon className="size-3.5" />
                      </Button>
                    </td>
                  </tr>
                )
              })
            )}
          </tbody>
        </table>
      </div>

      {page && page.totalCount > page.pageSize && (
        <div className="flex items-center justify-between text-xs text-muted-foreground">
          <span>
            {t('email.logs.pagination', {
              page: pageNumber,
              totalPages,
              totalCount: page.totalCount,
            })}
          </span>
          <div className="flex gap-2">
            <Button
              type="button"
              size="xs"
              variant="outline"
              disabled={pageNumber <= 1}
              onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
            >
              {t('email.logs.previous')}
            </Button>
            <Button
              type="button"
              size="xs"
              variant="outline"
              disabled={pageNumber >= totalPages}
              onClick={() => setPageNumber((p) => p + 1)}
            >
              {t('email.logs.next')}
            </Button>
          </div>
        </div>
      )}

      <Dialog
        open={Boolean(selectedLog)}
        onOpenChange={(o) => !o && setSelectedLog(null)}
      >
        <DialogContent className="max-w-md">
          <DialogHeader>
            <DialogTitle>{t('email.logs.detailsTitle')}</DialogTitle>
          </DialogHeader>
          {selectedLog && (
            <div className="space-y-2 text-xs">
              <div className="flex justify-between">
                <span className="text-muted-foreground">
                  {t('email.logs.columns.template')}
                </span>
                <span className="font-medium">{selectedLog.templateTitle}</span>
              </div>
              <div className="flex justify-between">
                <span className="text-muted-foreground">
                  {t('email.logs.columns.recipient')}
                </span>
                <span className="font-mono" dir="ltr">
                  {selectedLog.recipientDisplay}
                </span>
              </div>
              <div className="flex justify-between">
                <span className="text-muted-foreground">
                  {t('email.logs.purposeLabel')}
                </span>
                <span>{selectedLog.deliveryPurpose}</span>
              </div>
              <div className="flex justify-between">
                <span className="text-muted-foreground">
                  {t('email.logs.versionLabel')}
                </span>
                <span>
                  {selectedLog.isDefaultTemplate
                    ? t('email.preview.source.default')
                    : `v${selectedLog.effectiveVersionNumber}`}
                </span>
              </div>
              {selectedLog.usedFallback && (
                <div className="rounded-lg bg-amber-500/10 p-2 text-amber-800 dark:text-amber-200">
                  Fallback: {selectedLog.fallbackReason}
                </div>
              )}
              {selectedLog.safeFailureSummary && (
                <div className="rounded-lg bg-destructive/10 p-2 text-destructive">
                  {selectedLog.safeFailureSummary}
                </div>
              )}
            </div>
          )}
        </DialogContent>
      </Dialog>
    </div>
  )
}
