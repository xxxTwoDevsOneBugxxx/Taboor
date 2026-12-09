import * as React from 'react'
import { useTranslation } from 'react-i18next'
import {
  CheckIcon,
  ChevronsUpDownIcon,
  UserIcon,
} from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Spinner } from '@/components/ui/spinner'
import {
  Command,
  CommandEmpty,
  CommandGroup,
  CommandInput,
  CommandItem,
  CommandList,
} from '@/components/ui/command'
import {
  Popover,
  PopoverContent,
  PopoverTrigger,
} from '@/components/ui/popover'
import { usePlatformUsers } from '#/feature/users/hooks/use-users'
import type { UserListItem } from '#/feature/users/users-types'
import { useDebounce } from '@/hooks/use-debounce'
import { cn } from '@/lib/utils'

interface ExistingUserComboboxProps {
  id?: string
  value: string
  onValueChange: (userId: string) => void
  enabled?: boolean
  placeholder?: string
  triggerClassName?: string
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'U'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

export function ExistingUserCombobox({
  id,
  value,
  onValueChange,
  enabled = true,
  placeholder,
  triggerClassName,
}: ExistingUserComboboxProps) {
  const { t } = useTranslation('tenants')
  const [open, setOpen] = React.useState(false)
  const [search, setSearch] = React.useState('')
  const [selectedCache, setSelectedCache] =
    React.useState<UserListItem | null>(null)

  const debouncedSearch = useDebounce(search, 250)

  const { data, isFetching } = usePlatformUsers(
    {
      search: debouncedSearch.trim() || undefined,
      status: 'Active',
      pageSize: 15,
    },
    open && enabled,
  )

  const users = data?.items ?? []

  React.useEffect(() => {
    if (!value) {
      setSelectedCache(null)
      return
    }
    const found = users.find((u) => u.id === value)
    if (found) {
      setSelectedCache(found)
    }
  }, [value, users])

  const selectedUser = React.useMemo(() => {
    if (!value) return null
    return (
      users.find((u) => u.id === value) ??
      (selectedCache?.id === value ? selectedCache : null)
    )
  }, [value, users, selectedCache])

  const handleSelect = (user: UserListItem) => {
    setSelectedCache(user)
    onValueChange(user.id)
    setOpen(false)
  }

  return (
    <Popover
      open={open}
      onOpenChange={(nextOpen) => {
        setOpen(nextOpen)
        if (!nextOpen) {
          setSearch('')
        }
      }}
    >
      <PopoverTrigger
        render={
          <Button
            id={id}
            type="button"
            variant="outline"
            role="combobox"
            aria-expanded={open}
            className={cn(
              'h-10 w-full justify-between gap-2 px-3 font-normal',
              !selectedUser && 'text-muted-foreground',
              triggerClassName,
            )}
          />
        }
      >
        {selectedUser ? (
          <span className="flex min-w-0 items-center gap-2.5 text-start">
            <span className="flex size-6 shrink-0 items-center justify-center rounded-full bg-primary/10 text-[11px] font-semibold text-primary">
              {getInitials(selectedUser.fullName)}
            </span>
            <span className="flex min-w-0 items-baseline gap-1.5 truncate">
              <span className="truncate font-medium text-foreground">
                {selectedUser.fullName}
              </span>
              <span
                dir="ltr"
                className="hidden truncate text-xs text-muted-foreground sm:inline"
              >
                ({selectedUser.email})
              </span>
            </span>
          </span>
        ) : (
          <span className="flex min-w-0 items-center gap-2 truncate">
            <UserIcon className="size-4 shrink-0 text-muted-foreground" />
            <span className="truncate">
              {placeholder ?? t('wizard.fields.selectUserPlaceholder')}
            </span>
          </span>
        )}
        <ChevronsUpDownIcon className="size-4 shrink-0 text-muted-foreground opacity-70" />
      </PopoverTrigger>

      <PopoverContent
        align="start"
        className="w-(--anchor-width) min-w-72 p-0"
      >
        <Command shouldFilter={false}>
          <CommandInput
            value={search}
            onValueChange={setSearch}
            placeholder={t('wizard.fields.existingUserPlaceholder')}
          />
          <CommandList>
            {isFetching ? (
              <div className="flex items-center justify-center gap-2 py-6 text-xs text-muted-foreground">
                <Spinner className="size-3.5" />
                <span>{t('wizard.fields.searchingUsers')}</span>
              </div>
            ) : users.length === 0 ? (
              <CommandEmpty>{t('wizard.fields.noUsersFound')}</CommandEmpty>
            ) : (
              <CommandGroup>
                {users.map((user) => {
                  const isSelected = value === user.id
                  return (
                    <CommandItem
                      key={user.id}
                      value={user.id}
                      onSelect={() => handleSelect(user)}
                      className="flex items-center gap-2.5 py-2"
                    >
                      <span className="flex size-7 shrink-0 items-center justify-center rounded-full bg-primary/10 text-xs font-semibold text-primary">
                        {getInitials(user.fullName)}
                      </span>
                      <div className="min-w-0 flex-1 text-start">
                        <div className="truncate text-sm font-medium">
                          {user.fullName}
                        </div>
                        <div
                          dir="ltr"
                          className="truncate text-xs text-muted-foreground"
                        >
                          {user.email}
                        </div>
                      </div>
                      {isSelected && (
                        <CheckIcon className="ms-auto size-4 shrink-0 text-primary" />
                      )}
                    </CommandItem>
                  )
                })}
              </CommandGroup>
            )}
          </CommandList>
        </Command>
      </PopoverContent>
    </Popover>
  )
}
