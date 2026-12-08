import * as React from 'react'
import { ChevronsUpDownIcon, ShieldIcon, XIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { cn } from '@/lib/utils'
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Checkbox } from '#/components/ui/checkbox'
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from '#/components/ui/command'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '#/components/ui/popover'
import { ScrollArea } from '#/components/ui/scroll-area'
import { usePlatformRoles } from '#/feature/roles/hooks/use-roles'
import type { UserRoleSummary } from '../users-types'

export interface RoleMultiSelectProps {
  selectedRoleIds: string[]
  onChange: (roleIds: string[]) => void
  existingAssignedRoles?: UserRoleSummary[]
  placeholder?: string
  disabled?: boolean
  showChips?: boolean
  id?: string
  className?: string
}

export function RoleMultiSelect({
  selectedRoleIds,
  onChange,
  existingAssignedRoles = [],
  placeholder,
  disabled = false,
  showChips = true,
  id,
  className,
}: RoleMultiSelectProps) {
  const { t } = useTranslation('users')
  const [open, setOpen] = React.useState(false)

  const { data: rolesData, isLoading } = usePlatformRoles({
    pageNumber: 1,
    pageSize: 100,
    sortBy: 'name',
    sortDescending: false,
  })

  const existingIdsSet = React.useMemo(
    () => new Set(existingAssignedRoles.map((r) => r.id)),
    [existingAssignedRoles],
  )

  const allRoles = React.useMemo(() => {
    const map = new Map<
      string,
      { id: string; name: string; isActive: boolean; isSystemRole: boolean }
    >()
    for (const r of rolesData?.items ?? []) {
      map.set(r.id, {
        id: r.id,
        name: r.name,
        isActive: r.isActive,
        isSystemRole: r.isSystemRole,
      })
    }
    for (const r of existingAssignedRoles) {
      if (!map.has(r.id)) {
        map.set(r.id, r)
      }
    }
    return Array.from(map.values()).sort((a, b) => a.name.localeCompare(b.name))
  }, [rolesData?.items, existingAssignedRoles])

  const selectedRoles = React.useMemo(
    () => allRoles.filter((r) => selectedRoleIds.includes(r.id)),
    [allRoles, selectedRoleIds],
  )

  const toggleRole = (roleId: string, isSelectable: boolean) => {
    if (!isSelectable && !selectedRoleIds.includes(roleId)) return
    if (selectedRoleIds.includes(roleId)) {
      onChange(selectedRoleIds.filter((idItem) => idItem !== roleId))
    } else {
      onChange([...selectedRoleIds, roleId])
    }
  }

  return (
    <div className={cn('space-y-2', className)}>
      <Popover open={open} onOpenChange={setOpen}>
        <PopoverTrigger
          render={
            <Button
              id={id}
              type="button"
              variant="outline"
              role="combobox"
              aria-expanded={open}
              disabled={disabled}
              className="h-10 w-full justify-between px-3 font-normal"
            />
          }
        >
          <span className="truncate text-start">
            {selectedRoleIds.length > 0
              ? t('roleSelector.selectedCount', {
                  count: selectedRoleIds.length,
                })
              : (placeholder ?? t('roleSelector.placeholder'))}
          </span>
          <ChevronsUpDownIcon className="size-4 shrink-0 text-muted-foreground" />
        </PopoverTrigger>
        <PopoverContent
          align="start"
          className="w-(--anchor-width) min-w-64 p-0"
        >
          <Command>
            <CommandInput placeholder={t('roleSelector.searchPlaceholder')} />
            <CommandList>
              <CommandEmpty>
                {isLoading
                  ? t('roleSelector.loading')
                  : t('roleSelector.empty')}
              </CommandEmpty>
              <CommandGroup>
                <ScrollArea className="max-h-56">
                  {allRoles.map((role) => {
                    const isChecked = selectedRoleIds.includes(role.id)
                    const wasPreviouslyAssigned = existingIdsSet.has(role.id)
                    const isDisabledOption =
                      !role.isActive && !wasPreviouslyAssigned && !isChecked

                    return (
                      <CommandItem
                        key={role.id}
                        value={role.name}
                        disabled={isDisabledOption}
                        onSelect={() => toggleRole(role.id, !isDisabledOption)}
                        className="flex items-center gap-2.5 py-2"
                      >
                        <Checkbox
                          checked={isChecked}
                          disabled={isDisabledOption}
                          aria-hidden="true"
                          tabIndex={-1}
                        />
                        <span
                          dir="auto"
                          className="min-w-0 flex-1 truncate font-medium"
                        >
                          {role.name}
                        </span>
                        {!role.isActive && (
                          <Badge variant="muted" className="shrink-0 text-[10px]">
                            {t('badges.inactive')}
                          </Badge>
                        )}
                        {role.isSystemRole && (
                          <ShieldIcon className="size-3.5 shrink-0 text-warning" />
                        )}
                      </CommandItem>
                    )
                  })}
                </ScrollArea>
              </CommandGroup>
            </CommandList>
          </Command>
        </PopoverContent>
      </Popover>

      {showChips && selectedRoles.length > 0 && (
        <div className="flex flex-wrap gap-1.5">
          {selectedRoles.map((role) => (
            <Badge
              key={role.id}
              variant={role.isActive ? 'secondary' : 'muted'}
              className="max-w-full gap-1 pe-1"
            >
              <span dir="auto" className="max-w-44 truncate">
                {role.name}
              </span>
              {!role.isActive && (
                <span className="text-[10px] opacity-75">
                  ({t('badges.inactive')})
                </span>
              )}
              {!disabled && (
                <button
                  type="button"
                  aria-label={t('roleSelector.removeRole', { name: role.name })}
                  onClick={() =>
                    onChange(selectedRoleIds.filter((rId) => rId !== role.id))
                  }
                  className="ms-0.5 rounded-sm p-0.5 hover:bg-foreground/10 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                >
                  <XIcon className="size-3" />
                </button>
              )}
            </Badge>
          ))}
        </div>
      )}
    </div>
  )
}
