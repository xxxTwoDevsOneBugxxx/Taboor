import * as React from 'react'
import {
  CheckSquareIcon,
  ChevronDownIcon,
  Code2Icon,
  SearchIcon,
  SquareIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import { Skeleton } from '#/components/ui/skeleton'
import { useGroupedPermissions } from '../hooks/use-roles'

interface PermissionSelectorProps {
  selectedPermissions: string[]
  onChange: (next: string[]) => void
  disabled?: boolean
  columns?: 1 | 2
  collapsible?: boolean
  defaultCollapsed?: boolean
  hideTechnicalKeysByDefault?: boolean
}

export function PermissionSelector({
  selectedPermissions,
  onChange,
  disabled = false,
  columns = 1,
  collapsible = false,
  defaultCollapsed = false,
  hideTechnicalKeysByDefault = false,
}: PermissionSelectorProps) {
  const { t } = useTranslation('roles')
  const [search, setSearch] = React.useState('')
  const [showTechnicalKeys, setShowTechnicalKeys] = React.useState(
    !hideTechnicalKeysByDefault,
  )
  const [collapsedGroups, setCollapsedGroups] = React.useState<Set<string>>(
    () => new Set(),
  )
  const initializedCollapseRef = React.useRef(false)
  const { data: groups, isLoading, isError, refetch } = useGroupedPermissions()

  React.useEffect(() => {
    if (
      defaultCollapsed &&
      groups &&
      groups.length > 0 &&
      !initializedCollapseRef.current
    ) {
      initializedCollapseRef.current = true
      setCollapsedGroups(new Set(groups.map((g) => g.group)))
    }
  }, [defaultCollapsed, groups])

  const selectedSet = React.useMemo(
    () => new Set(selectedPermissions),
    [selectedPermissions],
  )

  const filteredGroups = React.useMemo(() => {
    if (!groups) return []
    const term = search.trim().toLowerCase()
    if (!term) return groups

    return groups
      .map((group) => {
        const groupMatches =
          group.groupName.toLowerCase().includes(term) ||
          group.group.toLowerCase().includes(term)

        if (groupMatches) return group

        const matchingPermissions = group.permissions.filter(
          (p) =>
            p.displayName.toLowerCase().includes(term) ||
            p.key.toLowerCase().includes(term) ||
            (p.description?.toLowerCase().includes(term) ?? false),
        )
        return { ...group, permissions: matchingPermissions }
      })
      .filter((g) => g.permissions.length > 0)
  }, [groups, search])

  const toggleGroupCollapsed = (groupKey: string) => {
    if (!collapsible) return
    setCollapsedGroups((prev) => {
      const next = new Set(prev)
      if (next.has(groupKey)) {
        next.delete(groupKey)
      } else {
        next.add(groupKey)
      }
      return next
    })
  }

  const togglePermission = (key: string) => {
    if (disabled) return
    const next = new Set(selectedSet)
    if (next.has(key)) {
      next.delete(key)
    } else {
      next.add(key)
    }
    onChange(Array.from(next))
  }

  const selectAllInGroup = (keys: string[]) => {
    if (disabled) return
    const next = new Set(selectedSet)
    for (const key of keys) next.add(key)
    onChange(Array.from(next))
  }

  const clearGroup = (keys: string[]) => {
    if (disabled) return
    const next = new Set(selectedSet)
    for (const key of keys) next.delete(key)
    onChange(Array.from(next))
  }

  if (isLoading) {
    return (
      <div className="space-y-3">
        <Skeleton className="h-10 w-full" />
        <div
          className={
            columns === 2
              ? 'grid grid-cols-1 gap-4 lg:grid-cols-2'
              : 'space-y-3'
          }
        >
          <Skeleton className="h-32 w-full" />
          <Skeleton className="h-32 w-full" />
        </div>
      </div>
    )
  }

  if (isError) {
    return (
      <div className="rounded-lg border border-destructive/30 bg-destructive/5 p-4 text-sm">
        <p className="font-medium text-destructive">{t('error.title')}</p>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="mt-2"
          onClick={() => void refetch()}
        >
          {t('error.retry')}
        </Button>
      </div>
    )
  }

  const isSearching = search.trim().length > 0

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-2.5">
        <div className="relative min-w-[200px] flex-1">
          <SearchIcon className="pointer-events-none absolute top-1/2 start-3.5 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder={t('permissionsEditor.searchPlaceholder')}
            className="ps-10 pe-9"
          />
          {search && (
            <button
              type="button"
              onClick={() => setSearch('')}
              aria-label={t('filters.reset')}
              className="absolute top-1/2 end-2.5 -translate-y-1/2 rounded p-1 text-muted-foreground hover:bg-muted hover:text-foreground"
            >
              <span aria-hidden="true" className="text-xs font-semibold">
                ×
              </span>
            </button>
          )}
        </div>

        {hideTechnicalKeysByDefault && (
          <Button
            type="button"
            variant="outline"
            size="sm"
            aria-pressed={showTechnicalKeys}
            onClick={() => setShowTechnicalKeys((prev) => !prev)}
            className="gap-1.5"
          >
            <Code2Icon className="size-3.5" />
            <span>
              {showTechnicalKeys
                ? t('permissionsEditor.hideTechnicalKeys')
                : t('permissionsEditor.showTechnicalKeys')}
            </span>
          </Button>
        )}

        {!hideTechnicalKeysByDefault && (
          <span className="rounded-md border border-border bg-surface-subtle px-3 py-1.5 text-xs font-semibold text-foreground">
            {t('permissionsEditor.selectedCount', {
              count: selectedPermissions.length,
            })}
          </span>
        )}
      </div>

      {filteredGroups.length === 0 ? (
        <div className="rounded-lg border border-dashed p-6 text-center text-sm text-muted-foreground">
          {t('permissionsEditor.emptySearch')}
        </div>
      ) : (
        <div
          className={
            columns === 2
              ? 'grid grid-cols-1 items-start gap-4 lg:grid-cols-2'
              : 'space-y-3'
          }
        >
          {filteredGroups.map((group) => {
            const groupKeys = group.permissions.map((p) => p.key)
            const selectedInGroup = groupKeys.filter((k) =>
              selectedSet.has(k),
            ).length
            const allSelected =
              groupKeys.length > 0 && selectedInGroup === groupKeys.length
            const isExpanded =
              !collapsible || isSearching || !collapsedGroups.has(group.group)

            return (
              <div
                key={group.group}
                className="rounded-xl border border-border bg-card overflow-hidden"
              >
                <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border/70 bg-surface-subtle/50 px-3.5 py-2.5">
                  {collapsible ? (
                    <button
                      type="button"
                      aria-expanded={isExpanded}
                      onClick={() => toggleGroupCollapsed(group.group)}
                      className="flex min-w-0 flex-1 items-center gap-2 text-start font-semibold text-foreground hover:text-primary"
                    >
                      <ChevronDownIcon
                        className={`size-4 shrink-0 text-muted-foreground transition-transform duration-150 ${
                          isExpanded ? '' : '-rotate-90 rtl:rotate-90'
                        }`}
                      />
                      <span className="truncate text-sm">{group.groupName}</span>
                      <span className="rounded-md border border-border bg-card px-1.5 py-0.5 text-[11px] font-semibold tabular-nums text-muted-foreground">
                        {selectedInGroup}/{groupKeys.length}
                      </span>
                    </button>
                  ) : (
                    <div className="flex items-center gap-2">
                      <span className="text-sm font-semibold text-foreground">
                        {group.groupName}
                      </span>
                      <span className="rounded bg-muted px-1.5 py-0.5 text-[11px] font-medium tabular-nums text-muted-foreground">
                        {selectedInGroup}/{groupKeys.length}
                      </span>
                    </div>
                  )}

                  {!disabled && (
                    <div className="flex items-center gap-1">
                      <Button
                        type="button"
                        variant="ghost"
                        size="xs"
                        disabled={allSelected}
                        onClick={() => selectAllInGroup(groupKeys)}
                        className="gap-1 text-xs"
                      >
                        <CheckSquareIcon className="size-3.5" />
                        {t('permissionsEditor.selectAllGroup')}
                      </Button>
                      <Button
                        type="button"
                        variant="ghost"
                        size="xs"
                        disabled={selectedInGroup === 0}
                        onClick={() => clearGroup(groupKeys)}
                        className="gap-1 text-xs text-muted-foreground"
                      >
                        <SquareIcon className="size-3.5" />
                        {t('permissionsEditor.clearGroup')}
                      </Button>
                    </div>
                  )}
                </div>

                {isExpanded && (
                  <div className="grid grid-cols-1 gap-1.5 p-2.5">
                    {group.permissions.map((permission) => {
                      const checked = selectedSet.has(permission.key)
                      return (
                        <label
                          key={permission.key}
                          className={`flex items-start gap-3 rounded-lg border p-2.5 transition-colors ${
                            checked
                              ? 'border-primary/35 bg-primary/5'
                              : 'border-transparent hover:bg-muted/50'
                          } ${disabled ? 'cursor-not-allowed opacity-70' : 'cursor-pointer'}`}
                        >
                          <input
                            type="checkbox"
                            checked={checked}
                            disabled={disabled}
                            onChange={() => togglePermission(permission.key)}
                            className="mt-0.5 size-4 shrink-0 rounded border-input accent-primary"
                          />
                          <div className="min-w-0 flex-1 text-start">
                            <div className="flex flex-wrap items-center gap-2">
                              <span className="text-sm font-medium text-foreground">
                                {permission.displayName}
                              </span>
                              {showTechnicalKeys && (
                                <code className="rounded bg-muted px-1.5 py-0.5 text-[11px] text-muted-foreground">
                                  {permission.key}
                                </code>
                              )}
                            </div>
                            {permission.description && (
                              <p className="mt-0.5 text-xs text-muted-foreground">
                                {permission.description}
                              </p>
                            )}
                          </div>
                        </label>
                      )
                    })}
                  </div>
                )}
              </div>
            )
          })}
        </div>
      )}
    </div>
  )
}
