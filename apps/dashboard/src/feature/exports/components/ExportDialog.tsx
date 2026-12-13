import * as React from 'react'
import { DownloadIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import { Checkbox } from '#/components/ui/checkbox'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '#/components/ui/dialog'
import { Label } from '#/components/ui/label'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Spinner } from '#/components/ui/spinner'
import { toast } from '#/components/ui/toast'
import { extractExportErrorMessage } from '../api/exports-api'
import { useDownloadExport, useExportMetadata } from '../hooks/use-exports'
import type {
  ExportFormat,
  ExportRequestParameters,
  ExportScope,
} from '../types/export-types'

interface ExportDialogProps {
  moduleKey: string
  subTab?: string
  parameters?: ExportRequestParameters
  open: boolean
  onOpenChange: (open: boolean) => void
}

function isAbortError(err: unknown): boolean {
  if (typeof err !== 'object' || err === null) return false
  const name = (err as { name?: string }).name
  const code = (err as { code?: string }).code
  return name === 'AbortError' || name === 'CanceledError' || code === 'ERR_CANCELED'
}

export function ExportDialog({
  moduleKey,
  subTab,
  parameters = {},
  open,
  onOpenChange,
}: ExportDialogProps) {
  const { t, i18n } = useTranslation('reports')
  const { data: metadata, isLoading } = useExportMetadata(
    moduleKey,
    subTab,
    open,
  )
  const downloadMutation = useDownloadExport()
  const abortControllerRef = React.useRef<AbortController | null>(null)

  const [format, setFormat] = React.useState<ExportFormat>('Excel')
  const [scope, setScope] = React.useState<ExportScope>('FilteredTable')
  const [includeCharts, setIncludeCharts] = React.useState(true)
  const [selectedColumns, setSelectedColumns] = React.useState<string[]>([])

  React.useEffect(() => {
    if (!open || !metadata) return
    setScope(
      metadata.supportsCompleteReport ? 'CompleteReport' : 'FilteredTable',
    )
    setIncludeCharts(metadata.supportsCharts)
    setSelectedColumns(
      metadata.columns.filter((c) => c.isDefault).map((c) => c.key),
    )
  }, [open, metadata])

  React.useEffect(() => {
    if (format === 'Csv') {
      if (scope === 'CompleteReport') {
        setScope('FilteredTable')
      }
      setIncludeCharts(false)
    }
  }, [format, scope])

  React.useEffect(() => {
    if (!open && abortControllerRef.current) {
      abortControllerRef.current.abort()
      abortControllerRef.current = null
    }
  }, [open])

  React.useEffect(() => {
    return () => {
      abortControllerRef.current?.abort()
    }
  }, [])

  const availableScopes = React.useMemo(() => {
    if (!metadata) return []
    return metadata.supportedScopes.filter(
      (s) => !(format === 'Csv' && s === 'CompleteReport'),
    )
  }, [metadata, format])

  const toggleColumn = (key: string) => {
    setSelectedColumns((prev) =>
      prev.includes(key) ? prev.filter((k) => k !== key) : [...prev, key],
    )
  }

  const canSubmit =
    !isLoading &&
    !downloadMutation.isPending &&
    (scope === 'CompleteReport' || selectedColumns.length > 0)

  const handleClose = () => {
    if (abortControllerRef.current) {
      abortControllerRef.current.abort()
      abortControllerRef.current = null
    }
    onOpenChange(false)
  }

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    if (!canSubmit) return

    abortControllerRef.current?.abort()
    const controller = new AbortController()
    abortControllerRef.current = controller

    try {
      await downloadMutation.mutateAsync({
        payload: {
          moduleKey,
          format,
          scope,
          language: i18n.language.startsWith('ar') ? 'ar' : 'en',
          parameters: {
            ...parameters,
            subTab,
            selectedColumns,
            includeCharts:
              format !== 'Csv' &&
              Boolean(metadata?.supportsCharts) &&
              scope === 'CompleteReport' &&
              includeCharts,
          },
        },
        signal: controller.signal,
      })

      toast.add({ title: t('exports.syncReady'), type: 'success' })
      onOpenChange(false)
    } catch (err: unknown) {
      if (isAbortError(err)) return
      const message = await extractExportErrorMessage(err, t('exports.error'))
      toast.add({ title: message, type: 'error' })
    } finally {
      if (abortControllerRef.current === controller) {
        abortControllerRef.current = null
      }
    }
  }

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        if (!next) {
          handleClose()
          return
        }
        onOpenChange(true)
      }}
    >
      <DialogContent className="w-[min(95vw,560px)] max-w-[min(95vw,560px)] sm:max-w-[min(95vw,560px)]">
        <DialogHeader className="text-start">
          <DialogTitle>{t('exports.dialogTitle')}</DialogTitle>
          <DialogDescription>{t('exports.dialogSubtitle')}</DialogDescription>
        </DialogHeader>

        {isLoading ? (
          <div className="flex justify-center py-8">
            <Spinner className="size-6" />
          </div>
        ) : (
          <form onSubmit={(e) => void handleSubmit(e)} className="space-y-4">
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
              <div className="space-y-1.5">
                <Label>{t('exports.format')}</Label>
                <Select
                  value={format}
                  onValueChange={(v) => setFormat(v ?? 'Excel')}
                  disabled={downloadMutation.isPending}
                >
                  <SelectTrigger>
                    <SelectValue>{t(`exports.formats.${format}`)}</SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    {(metadata?.supportedFormats ?? ['Excel', 'Pdf', 'Word', 'Csv']).map(
                      (fmt) => (
                        <SelectItem key={fmt} value={fmt}>
                          {t(`exports.formats.${fmt}`)}
                        </SelectItem>
                      ),
                    )}
                  </SelectContent>
                </Select>
              </div>

              <div className="space-y-1.5">
                <Label>{t('exports.scope')}</Label>
                <Select
                  value={scope}
                  onValueChange={(v) => setScope(v ?? 'FilteredTable')}
                  disabled={downloadMutation.isPending}
                >
                  <SelectTrigger>
                    <SelectValue>{t(`exports.scopes.${scope}`)}</SelectValue>
                  </SelectTrigger>
                  <SelectContent>
                    {availableScopes.map((sc) => (
                      <SelectItem key={sc} value={sc}>
                        {t(`exports.scopes.${sc}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            </div>

            {format !== 'Csv' &&
              metadata?.supportsCharts &&
              scope === 'CompleteReport' && (
                <label className="flex cursor-pointer items-center gap-2 rounded-lg border border-border bg-muted/30 px-3 py-2 text-sm">
                  <Checkbox
                    checked={includeCharts}
                    onCheckedChange={(checked) => setIncludeCharts(Boolean(checked))}
                    disabled={downloadMutation.isPending}
                  />
                  <span>{t('exports.includeCharts')}</span>
                </label>
              )}

            <div className="space-y-2">
              <div className="flex items-center justify-between gap-2">
                <Label>{t('exports.columns')}</Label>
                <div className="flex items-center gap-2 text-xs">
                  <button
                    type="button"
                    className="text-primary hover:underline disabled:opacity-50"
                    disabled={downloadMutation.isPending}
                    onClick={() =>
                      setSelectedColumns(
                        metadata?.columns.map((c) => c.key) ?? [],
                      )
                    }
                  >
                    {t('exports.selectAll')}
                  </button>
                  <span className="text-muted-foreground">·</span>
                  <button
                    type="button"
                    className="text-muted-foreground hover:text-foreground hover:underline disabled:opacity-50"
                    disabled={downloadMutation.isPending}
                    onClick={() => setSelectedColumns([])}
                  >
                    {t('exports.deselectAll')}
                  </button>
                </div>
              </div>

              <div className="grid max-h-48 grid-cols-1 gap-2 overflow-y-auto rounded-lg border border-border p-3 sm:grid-cols-2">
                {(metadata?.columns ?? []).map((col) => (
                  <label
                    key={col.key}
                    className="flex cursor-pointer items-center gap-2 text-sm"
                  >
                    <Checkbox
                      checked={selectedColumns.includes(col.key)}
                      onCheckedChange={() => toggleColumn(col.key)}
                      disabled={downloadMutation.isPending}
                    />
                    <span className="truncate">{col.label}</span>
                  </label>
                ))}
              </div>
              {scope !== 'CompleteReport' && selectedColumns.length === 0 && (
                <p className="text-xs text-destructive">
                  {t('exports.noColumnsError')}
                </p>
              )}
            </div>

            <DialogFooter>
              <Button
                type="button"
                variant="outline"
                onClick={handleClose}
              >
                {t('exports.cancel')}
              </Button>
              <Button type="submit" disabled={!canSubmit}>
                {downloadMutation.isPending ? (
                  <Spinner className="me-2 size-4" />
                ) : (
                  <DownloadIcon className="me-2 size-4" />
                )}
                {downloadMutation.isPending
                  ? t('exports.generating')
                  : t('exports.download')}
              </Button>
            </DialogFooter>
          </form>
        )}
      </DialogContent>
    </Dialog>
  )
}
