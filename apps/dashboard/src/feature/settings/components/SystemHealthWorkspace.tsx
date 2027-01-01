import { useEffect, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { ActivityIcon, InfoIcon, RefreshCwIcon, ServerIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SettingsGroup } from '#/components/settings'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { toast } from '#/components/ui/toast'
import { formatPlatformDateTime } from '#/lib/platform-format'
import { platformSettingsApi } from '../api/platform-settings-api'
import { platformSettingsKeys, useSystemHealth } from '../hooks/use-platform-settings'
import type { HealthCheckStatus } from '../types/platform-settings.types'

interface SystemHealthWorkspaceProps {
  canRunDiagnostics: boolean
}

function statusBadgeVariant(status: HealthCheckStatus) {
  if (status === 'Healthy') return 'default' as const
  if (status === 'Degraded') return 'secondary' as const
  if (status === 'Unhealthy') return 'destructive' as const
  return 'outline' as const
}

export function SystemHealthWorkspace({
  canRunDiagnostics,
}: SystemHealthWorkspaceProps) {
  const { t, i18n } = useTranslation('platformSettings')
  const queryClient = useQueryClient()
  const healthQuery = useSystemHealth(true)
  const [probing, setProbing] = useState(false)

  useEffect(() => {
    void queryClient.invalidateQueries({
      queryKey: platformSettingsKeys.systemHealth(),
    })
  }, [i18n.language, queryClient])

  const handleRunDiagnostics = async () => {
    setProbing(true)
    try {
      const next = await platformSettingsApi.runSystemHealthDiagnostics()
      queryClient.setQueryData(platformSettingsKeys.systemHealth(), next)
      toast.add({ title: t('health.messages.diagnosticsComplete'), type: 'success' })
    } catch {
      toast.add({ title: t('messages.saveError'), type: 'error' })
    } finally {
      setProbing(false)
    }
  }

  const data = healthQuery.data

  return (
    <div className="space-y-5">
      <SettingsGroup
        title={t('health.runtime.title')}
        description={t('health.runtime.description')}
      >
        {data ? (
          <div className="space-y-4 p-5 text-xs">
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="flex flex-wrap items-center gap-2">
                <ActivityIcon className="size-4 text-primary" />
                <span className="text-sm font-medium">{t('health.labels.overall')}</span>
                <Badge variant={statusBadgeVariant(data.overallStatus)}>
                  {t(`health.status.${data.overallStatus}`)}
                </Badge>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  onClick={() => void healthQuery.refetch()}
                  disabled={healthQuery.isFetching}
                >
                  <RefreshCwIcon className="me-1.5 size-3.5" />
                  {t('health.actions.refresh')}
                </Button>
                {canRunDiagnostics && (
                  <Button
                    type="button"
                    size="sm"
                    onClick={() => void handleRunDiagnostics()}
                    disabled={probing}
                  >
                    <ServerIcon className="me-1.5 size-3.5" />
                    {t('health.actions.runDiagnostics')}
                  </Button>
                )}
              </div>
            </div>

            <div className="flex items-start gap-2 rounded-lg border border-border/70 bg-muted/30 p-3 text-muted-foreground">
              <InfoIcon className="mt-0.5 size-4 shrink-0" />
              <span>{data.hostingLimitationsNotice}</span>
            </div>

            <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
              <div className="rounded-lg border border-border/70 p-3">
                <div className="text-muted-foreground">{t('health.labels.appVersion')}</div>
                <div className="mt-1 font-medium">{data.applicationVersion}</div>
                <div className="text-[11px] text-muted-foreground">{data.environmentName}</div>
              </div>
              <div className="rounded-lg border border-border/70 p-3">
                <div className="text-muted-foreground">{t('health.labels.runtime')}</div>
                <div className="mt-1 font-medium truncate">{data.runtimeVersion}</div>
                <div className="text-[11px] text-muted-foreground">
                  {t('health.labels.uptime')}: {Math.round(data.processUptimeSeconds)}s
                </div>
              </div>
              <div className="rounded-lg border border-border/70 p-3">
                <div className="text-muted-foreground">{t('health.labels.memory')}</div>
                <div className="mt-1 font-medium">
                  {data.workingSetMb !== null ? `${data.workingSetMb} MB` : t('health.status.Unknown')}
                </div>
                <div className="text-[11px] text-muted-foreground">
                  {t('health.labels.managed')}:{' '}
                  {data.managedMemoryMb !== null ? `${data.managedMemoryMb} MB` : t('health.status.Unknown')}
                </div>
              </div>
              <div className="rounded-lg border border-border/70 p-3">
                <div className="text-muted-foreground">{t('health.labels.requests')}</div>
                <div className="mt-1 font-medium">
                  {data.totalRequestsObserved} ({data.serverErrorCount} 5xx)
                </div>
                <div className="text-[11px] text-muted-foreground">
                  {t('health.labels.avgLatency')}:{' '}
                  {data.averageRequestLatencyMs !== null
                    ? `${data.averageRequestLatencyMs} ms`
                    : t('health.status.Unknown')}
                </div>
              </div>
            </div>
          </div>
        ) : (
          <div className="p-6 text-center text-xs text-muted-foreground">
            {t('states.loading')}
          </div>
        )}
      </SettingsGroup>

      {data && (
        <SettingsGroup
          title={t('health.components.title')}
          description={t('health.components.description')}
        >
          <div className="divide-y divide-border/60">
            {data.components.map((comp) => (
              <div
                key={comp.key}
                className="flex flex-col gap-2 px-5 py-3.5 text-xs sm:flex-row sm:items-center sm:justify-between"
              >
                <div className="space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    <span className="text-sm font-medium">{comp.name}</span>
                    <Badge variant={statusBadgeVariant(comp.status)}>
                      {t(`health.status.${comp.status}`)}
                    </Badge>
                    {comp.latencyMs !== null && (
                      <span className="text-[11px] text-muted-foreground">
                        {Math.round(comp.latencyMs)} ms
                      </span>
                    )}
                  </div>
                  <p className="text-muted-foreground">{comp.summary}</p>
                </div>
                <span className="text-[11px] text-muted-foreground shrink-0">
                  {formatPlatformDateTime(comp.checkedAtUtc, i18n.language)}
                </span>
              </div>
            ))}
          </div>
        </SettingsGroup>
      )}
    </div>
  )
}
