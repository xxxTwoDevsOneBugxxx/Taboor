import { createFileRoute } from '@tanstack/react-router'
import { PlatformSettingsWorkspace } from '#/feature/settings/components/PlatformSettingsWorkspace'
import type { PlatformSettingsSectionId } from '#/feature/settings/types/platform-settings.types'
import { parsePlatformSettingsSectionSearch } from '#/feature/settings/utils/platform-settings-config'

export const Route = createFileRoute(
  '/_authenticated/_platformAdmin/platform-settings',
)({
  validateSearch: (search: Record<string, unknown>) => ({
    section: parsePlatformSettingsSectionSearch(search.section),
  }),
  component: PlatformSettingsPage,
})

export function PlatformSettingsPage() {
  const { section } = Route.useSearch()
  const navigate = Route.useNavigate()

  const handleSectionChange = (nextSection: PlatformSettingsSectionId) => {
    void navigate({
      search: { section: nextSection },
      replace: true,
    })
  }

  return (
    <PlatformSettingsWorkspace
      activeSection={section}
      onSectionChange={handleSectionChange}
    />
  )
}
