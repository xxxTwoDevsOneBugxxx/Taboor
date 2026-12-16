import { useMemo, useState } from 'react'
import {
  AlertTriangleIcon,
  CheckCircle2Icon,
  Edit3Icon,
  LockIcon,
  MailCheckIcon,
  MailIcon,
  RefreshCwIcon,
  SearchIcon,
  ServerIcon,
  ShieldCheckIcon,
  UserIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { SettingsGroup, SettingsRow } from '#/components/settings'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { SegmentedControl } from '#/components/ui/segmented-control'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { toast } from '#/components/ui/toast'
import { formatPlatformDateTime } from '#/lib/platform-format'
import {
  useEmailServiceStatus,
  useEmailTemplatesCatalog,
  useTestEmailConnection,
} from '../../hooks/use-platform-settings'
import type {
  EmailConnectionTestResult,
  EmailServiceStatus,
  PlatformSettingItem,
} from '../../types/platform-settings.types'
import { EmailDeliveryLogsTab } from './EmailDeliveryLogsTab'
import { EmailTemplateEditorWorkspace } from './EmailTemplateEditorWorkspace'

export const EMAIL_SETTING_KEYS = {
  senderNameEn: 'email.senderNameEn',
  senderNameAr: 'email.senderNameAr',
  senderEmail: 'email.senderEmail',
  replyToEmail: 'email.replyToEmail',
} as const

interface EmailSettingsWorkspaceProps {
  settings: PlatformSettingItem[]
  draft: Record<string, string>
  errors: Record<string, string>
  canManage: boolean
  canRestoreDefaults: boolean
  status?: EmailServiceStatus | null
  activeTab: 'config' | 'templates' | 'logs'
  onTabChange: (tab: 'config' | 'templates' | 'logs') => void
  onChange: (key: string, nextValue: string) => void
}

export function EmailSettingsWorkspace({
  settings,
  draft,
  errors,
  canManage,
  canRestoreDefaults,
  status: externalStatus,
  activeTab,
  onTabChange,
  onChange,
}: EmailSettingsWorkspaceProps) {
  const { t, i18n } = useTranslation('platformSettings')
  const [selectedTemplateKey, setSelectedTemplateKey] = useState<string | null>(
    null,
  )
  const [search, setSearch] = useState('')
  const [categoryFilter, setCategoryFilter] = useState<string>('all')
  const [statusFilter, setStatusFilter] = useState<string>('all')
  const [lastConnectionTest, setLastConnectionTest] =
    useState<EmailConnectionTestResult | null>(null)

  const statusQuery = useEmailServiceStatus(externalStatus === undefined)
  const status = externalStatus ?? statusQuery.data ?? null
  const testConnMutation = useTestEmailConnection()

  const catalogQuery = useEmailTemplatesCatalog(activeTab === 'templates')

  const byKey = useMemo(() => {
    const map = new Map<string, PlatformSettingItem>()
    for (const item of settings) {
      map.set(item.key, item)
    }
    return map
  }, [settings])

  const filteredCatalog = useMemo(() => {
    const items = catalogQuery.data ?? []
    const q = search.trim().toLowerCase()
    return items.filter((item) => {
      if (q && !item.title.toLowerCase().includes(q) && !item.templateKey.toLowerCase().includes(q)) {
        return false
      }
      if (categoryFilter !== 'all' && String(item.category) !== categoryFilter) {
        return false
      }
      if (statusFilter !== 'all' && item.effectiveStatus !== statusFilter) {
        return false
      }
      return true
    })
  }, [catalogQuery.data, categoryFilter, search, statusFilter])

  const handleTestConnection = async () => {
    try {
      const res = await testConnMutation.mutateAsync()
      setLastConnectionTest(res)
      toast.add({
        title: res.success
          ? t('email.connection.testPassed')
          : t('email.connection.testFailed'),
        type: res.success ? 'success' : 'error',
      })
    } catch {
      toast.add({ title: t('email.connection.testFailed'), type: 'error' })
    }
  }

  if (selectedTemplateKey && activeTab === 'templates') {
    return (
      <EmailTemplateEditorWorkspace
        templateKey={selectedTemplateKey}
        canEdit={canManage}
        canPublish={canManage}
        canViewHistory={true}
        canRestoreVersion={canManage}
        canRestoreDefault={canRestoreDefaults}
        canSendTest={canManage}
        onBack={() => setSelectedTemplateKey(null)}
      />
    )
  }

  const renderTextRow = (
    key: string,
    icon: React.ComponentType<{ className?: string }>,
    dir?: 'ltr' | 'rtl',
    placeholder?: string,
  ) => {
    const item = byKey.get(key)
    if (!item) return null
    const val = draft[key] ?? ''
    const err = errors[key] ?? null

    return (
      <SettingsRow
        key={key}
        icon={icon}
        htmlFor={key}
        title={item.title}
        description={item.description}
        required={item.constraints.required}
        error={err}
      >
        <div className="flex flex-col items-end gap-1.5">
          <Input
            id={key}
            type={item.valueType === 'Email' ? 'email' : 'text'}
            dir={dir}
            value={val}
            disabled={!item.isEditable || !canManage}
            placeholder={placeholder}
            onChange={(e) => onChange(key, e.target.value)}
            className="w-full sm:w-72"
          />
          {item.isOverridden && (
            <Badge variant="outline" className="h-5 px-1.5 text-[11px]">
              {t('badges.overridden')}
            </Badge>
          )}
        </div>
      </SettingsRow>
    )
  }

  return (
    <div className="space-y-5">
      {/* Internal Module Navigation */}
      <SegmentedControl<'config' | 'templates' | 'logs'>
        asTabs
        ariaLabel={t('sections.email.title')}
        value={activeTab}
        onValueChange={(nextTab) => {
          setSelectedTemplateKey(null)
          onTabChange(nextTab)
        }}
        options={[
          { value: 'config', label: t('email.tabs.config') },
          { value: 'templates', label: t('email.tabs.templates') },
          { value: 'logs', label: t('email.tabs.logs') },
        ]}
      />

      {activeTab === 'config' && (
        <div className="space-y-5">
          {/* Sender Identity */}
          <SettingsGroup
            title={t('email.groups.sender.title')}
            description={t('email.groups.sender.description')}
            divided
          >
            {status?.senderDiffersFromSmtpMailbox && (
              <div
                className="flex items-start gap-2.5 bg-amber-500/10 px-5 py-3 text-xs text-amber-900 dark:text-amber-200"
                role="alert"
              >
                <AlertTriangleIcon className="mt-0.5 size-4 shrink-0 text-amber-600" />
                <span>{t('email.warnings.senderDiffersFromSmtp')}</span>
              </div>
            )}
            {renderTextRow(
              EMAIL_SETTING_KEYS.senderNameEn,
              UserIcon,
              'ltr',
              status?.effectiveSenderNameEn,
            )}
            {renderTextRow(
              EMAIL_SETTING_KEYS.senderNameAr,
              UserIcon,
              'rtl',
              status?.effectiveSenderNameAr,
            )}
            {renderTextRow(
              EMAIL_SETTING_KEYS.senderEmail,
              MailIcon,
              'ltr',
              status?.effectiveSenderEmail,
            )}
            {renderTextRow(
              EMAIL_SETTING_KEYS.replyToEmail,
              MailCheckIcon,
              'ltr',
              'support@taboor.app',
            )}
          </SettingsGroup>

          {/* SMTP Service Status (Read-only server config) */}
          <SettingsGroup
            title={t('email.groups.smtp.title')}
            description={t('email.groups.smtp.description')}
            divided
          >
            <SettingsRow
              icon={ServerIcon}
              title={t('email.smtp.providerTitle')}
              description={t('email.smtp.providerDescription')}
            >
              <div className="flex flex-wrap items-center justify-end gap-2">
                <Badge
                  variant={
                    status?.credentialsConfigured ? 'default' : 'secondary'
                  }
                >
                  {status?.effectiveStatus ?? 'Unknown'}
                </Badge>
                {status && (
                  <span className="text-xs text-muted-foreground" dir="ltr">
                    {status.providerName} · {status.host}:{status.port} ({status.securityMode})
                  </span>
                )}
              </div>
            </SettingsRow>

            <SettingsRow
              icon={LockIcon}
              title={t('email.smtp.credentialsTitle')}
              description={t('email.smtp.credentialsDescription')}
            >
              <div className="flex flex-wrap items-center justify-end gap-2">
                <Badge variant="outline">
                  {status?.credentialsConfigured
                    ? t('email.smtp.credentialsPresent', {
                        user: status.maskedUsername ?? '***',
                      })
                    : t('email.smtp.credentialsMissing')}
                </Badge>
                {canManage && (
                  <Button
                    type="button"
                    size="sm"
                    variant="outline"
                    disabled={testConnMutation.isPending}
                    onClick={() => void handleTestConnection()}
                  >
                    <RefreshCwIcon
                      className={`me-1.5 size-3.5 ${
                        testConnMutation.isPending ? 'animate-spin' : ''
                      }`}
                    />
                    {t('email.smtp.testConnection')}
                  </Button>
                )}
              </div>
            </SettingsRow>

            {lastConnectionTest && (
              <div className="px-5 py-3 text-xs">
                <div
                  className={`flex items-center gap-2 rounded-lg border p-2.5 ${
                    lastConnectionTest.success
                      ? 'border-emerald-500/30 bg-emerald-500/10 text-emerald-800 dark:text-emerald-200'
                      : 'border-destructive/30 bg-destructive/10 text-destructive'
                  }`}
                >
                  <CheckCircle2Icon className="size-4 shrink-0" />
                  <span>
                    {lastConnectionTest.message} ({lastConnectionTest.durationMs}ms)
                  </span>
                </div>
              </div>
            )}

            <SettingsRow
              icon={MailCheckIcon}
              title={t('email.smtp.lastDeliveriesTitle')}
              description={t('email.smtp.lastDeliveriesDescription')}
            >
              <div className="text-end text-xs text-muted-foreground space-y-0.5">
                <div>
                  {t('email.smtp.lastSuccess')}:{' '}
                  {status?.lastSuccessfulSubmissionUtc
                    ? formatPlatformDateTime(
                        status.lastSuccessfulSubmissionUtc,
                        i18n.language,
                      )
                    : t('email.smtp.noneRecorded')}
                </div>
                <div>
                  {t('email.smtp.lastFailure')}:{' '}
                  {status?.lastFailedSubmissionUtc
                    ? formatPlatformDateTime(
                        status.lastFailedSubmissionUtc,
                        i18n.language,
                      )
                    : t('email.smtp.noneRecorded')}
                </div>
              </div>
            </SettingsRow>
          </SettingsGroup>
        </div>
      )}

      {activeTab === 'templates' && (
        <div className="space-y-4">
          <div className="flex flex-wrap items-center gap-2.5 rounded-xl border border-border/80 bg-card p-3">
            <div className="relative min-w-[200px] flex-1">
              <SearchIcon className="pointer-events-none absolute top-1/2 start-3 size-3.5 -translate-y-1/2 text-muted-foreground" />
              <Input
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder={t('email.catalog.searchPlaceholder')}
                className="h-9 ps-8 text-xs"
              />
            </div>

            <Select
              value={categoryFilter}
              onValueChange={(v) => setCategoryFilter(v ?? 'all')}
            >
              <SelectTrigger className="h-9 w-48 text-xs">
                <SelectValue>
                  {categoryFilter === 'all'
                    ? t('email.catalog.allCategories')
                    : t(`email.catalog.categories.${categoryFilter}`)}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">
                  {t('email.catalog.allCategories')}
                </SelectItem>
                <SelectItem value="AccountAndAuth">
                  {t('email.catalog.categories.AccountAndAuth')}
                </SelectItem>
                <SelectItem value="InvitationsAndBusiness">
                  {t('email.catalog.categories.InvitationsAndBusiness')}
                </SelectItem>
                <SelectItem value="Support">
                  {t('email.catalog.categories.Support')}
                </SelectItem>
                <SelectItem value="Security">
                  {t('email.catalog.categories.Security')}
                </SelectItem>
              </SelectContent>
            </Select>

            <Select
              value={statusFilter}
              onValueChange={(v) => setStatusFilter(v ?? 'all')}
            >
              <SelectTrigger className="h-9 w-40 text-xs">
                <SelectValue>
                  {statusFilter === 'all'
                    ? t('email.catalog.allStatuses')
                    : t(`email.preview.source.${statusFilter.toLowerCase()}`)}
                </SelectValue>
              </SelectTrigger>
              <SelectContent>
                <SelectItem value="all">
                  {t('email.catalog.allStatuses')}
                </SelectItem>
                <SelectItem value="Default">
                  {t('email.preview.source.default')}
                </SelectItem>
                <SelectItem value="Draft">
                  {t('email.preview.source.draft')}
                </SelectItem>
                <SelectItem value="Published">
                  {t('email.preview.source.published')}
                </SelectItem>
              </SelectContent>
            </Select>
          </div>

          <div className="overflow-x-auto rounded-xl border border-border/80 bg-card">
            <table className="w-full text-start text-xs">
              <thead className="border-b border-border/70 bg-muted/30 text-muted-foreground">
                <tr>
                  <th className="px-4 py-2.5 text-start font-medium">
                    {t('email.catalog.columns.template')}
                  </th>
                  <th className="px-4 py-2.5 text-start font-medium">
                    {t('email.catalog.columns.category')}
                  </th>
                  <th className="px-4 py-2.5 text-start font-medium">
                    {t('email.catalog.columns.status')}
                  </th>
                  <th className="px-4 py-2.5 text-start font-medium">
                    {t('email.catalog.columns.updated')}
                  </th>
                  <th className="px-4 py-2.5 text-end font-medium">
                    {t('email.catalog.columns.actions')}
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border/60">
                {catalogQuery.isLoading ? (
                  <tr>
                    <td
                      colSpan={5}
                      className="px-4 py-8 text-center text-muted-foreground"
                    >
                      {t('states.loading')}
                    </td>
                  </tr>
                ) : (
                  filteredCatalog.map((tpl) => (
                    <tr key={tpl.templateKey} className="hover:bg-muted/20">
                      <td className="px-4 py-3">
                        <div className="flex items-center gap-1.5 font-medium text-foreground">
                          <span>{tpl.title}</span>
                          {tpl.isSecurityCritical && (
                            <ShieldCheckIcon
                              className="size-3.5 text-primary"
                              aria-label={t('email.badges.securityCritical')}
                            />
                          )}
                        </div>
                        <div className="mt-0.5 text-[11px] text-muted-foreground">
                          {tpl.description}
                        </div>
                      </td>
                      <td className="px-4 py-3">
                        <Badge variant="outline" className="text-[10px]">
                          {t(`email.catalog.categories.${String(tpl.category)}`)}
                        </Badge>
                      </td>
                      <td className="px-4 py-3">
                        <div className="flex flex-wrap items-center gap-1">
                          <Badge
                            variant={
                              tpl.effectiveStatus === 'Published'
                                ? 'default'
                                : 'secondary'
                            }
                            className="text-[10px]"
                          >
                            {t(`email.preview.source.${tpl.effectiveStatus.toLowerCase()}`)}
                            {tpl.activeVersionNumber
                              ? ` v${tpl.activeVersionNumber}`
                              : ''}
                          </Badge>
                          {tpl.hasDraft &&
                            tpl.effectiveStatus !== 'Draft' && (
                              <Badge variant="outline" className="text-[10px]">
                                + {t('email.preview.source.draft')}
                              </Badge>
                            )}
                        </div>
                      </td>
                      <td className="px-4 py-3 text-muted-foreground">
                        {tpl.lastUpdatedAtUtc
                          ? formatPlatformDateTime(
                              tpl.lastUpdatedAtUtc,
                              i18n.language,
                            )
                          : t('email.catalog.bundledDefault')}
                      </td>
                      <td className="px-4 py-3 text-end">
                        <Button
                          type="button"
                          size="xs"
                          variant="outline"
                          onClick={() => setSelectedTemplateKey(tpl.templateKey)}
                        >
                          <Edit3Icon className="me-1 size-3" />
                          {canManage
                            ? t('email.catalog.edit')
                            : t('email.catalog.inspect')}
                        </Button>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {activeTab === 'logs' && <EmailDeliveryLogsTab />}
    </div>
  )
}
