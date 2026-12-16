import { useEffect } from 'react'
import { Outlet, createRootRoute } from '@tanstack/react-router'

import { TanStackRouterDevtoolsPanel } from '@tanstack/react-router-devtools'
import { TanStackDevtools } from '@tanstack/react-devtools'
import { usePublicBranding } from '#/feature/settings/hooks/use-public-branding'
import { usePublicLocalizationSync } from '#/feature/settings/hooks/use-public-localization'

import '../styles.css'

export const Route = createRootRoute({
  component: RootComponent,
})

function RootComponent() {
  const { platformName, faviconUrl } = usePublicBranding()
  usePublicLocalizationSync()

  useEffect(() => {
    document.title = platformName
  }, [platformName])

  useEffect(() => {
    let link = document.querySelector<HTMLLinkElement>("link[rel='icon']")
    if (faviconUrl) {
      if (!link) {
        link = document.createElement('link')
        link.rel = 'icon'
        document.head.appendChild(link)
      }
      link.href = faviconUrl
    } else if (link) {
      link.remove()
    }
  }, [faviconUrl])

  return (
    <>
      <Outlet />
      <TanStackDevtools
        config={{
          position: 'bottom-right',
        }}
        plugins={[
          {
            name: 'TanStack Router',
            render: <TanStackRouterDevtoolsPanel />,
          },
        ]}
      />
    </>
  )
}
