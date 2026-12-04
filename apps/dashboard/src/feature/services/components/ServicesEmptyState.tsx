import { Button } from '#/components/ui/button'
import { Layers, Plus, SearchX } from 'lucide-react'
import { useTranslation } from 'react-i18next'

interface ServicesEmptyStateProps {
  hasFilters: boolean
  canCreate: boolean
  onCreate: () => void
  onClearFilters: () => void
}

export function ServicesEmptyState({
  hasFilters,
  canCreate,
  onCreate,
  onClearFilters,
}: ServicesEmptyStateProps) {
  const { t } = useTranslation('services')

  return (
    <div className="flex flex-col items-center justify-center rounded-2xl border border-dashed bg-card/50 px-6 py-14 text-center">
      <div className="flex size-12 items-center justify-center rounded-xl bg-primary/10 text-primary">
        {hasFilters ? (
          <SearchX className="size-6" />
        ) : (
          <Layers className="size-6" />
        )}
      </div>

      <h3 className="mt-4 font-heading text-base font-semibold text-foreground">
        {hasFilters ? t('empty.filteredTitle') : t('empty.title')}
      </h3>
      <p className="mt-1.5 max-w-md text-xs text-muted-foreground">
        {hasFilters ? t('empty.filteredDescription') : t('empty.description')}
      </p>

      {hasFilters ? (
        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={onClearFilters}
          className="mt-5"
        >
          {t('empty.clearFilters')}
        </Button>
      ) : (
        canCreate && (
          <Button type="button" size="sm" onClick={onCreate} className="mt-5 gap-1.5">
            <Plus className="size-4" />
            {t('addService')}
          </Button>
        )
      )}
    </div>
  )
}
