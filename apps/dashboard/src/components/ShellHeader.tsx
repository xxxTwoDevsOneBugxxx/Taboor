import { GlobeIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { NotificationBellPopover } from '#/feature/notifications/components/NotificationBellPopover'
import { SupportPresenceControl } from '#/feature/support/components/SupportPresenceControl'
import { usePageHeaderSlot } from './layout/PageHeaderSlot'
import { Button } from './ui/button'
import { SidebarTrigger } from './ui/sidebar'

export default function ShellHeader() {
  const { register } = usePageHeaderSlot()
  const { i18n } = useTranslation()

  const isArabic = i18n.language.startsWith('ar')
  const toggleLanguage = () => {
    void i18n.changeLanguage(isArabic ? 'en' : 'ar')
  }

  return (
    <header className="sticky top-0 z-10 flex min-h-16 shrink-0 items-center gap-1.5 border-b border-border bg-card/95 px-2.5 py-2.5 backdrop-blur sm:gap-3 sm:px-6">
      <SidebarTrigger />

      <div className="min-w-0 flex-1" ref={register} />

      <SupportPresenceControl />
      <NotificationBellPopover />

      <Button
        type="button"
        variant="outline"
        size="sm"
        onClick={toggleLanguage}
        aria-label={isArabic ? 'Switch to English' : 'التبديل إلى العربية'}
        className="shrink-0 gap-1.5 text-xs font-medium"
      >
        <GlobeIcon className="size-3.5" />
        <span>{isArabic ? 'EN' : 'عربي'}</span>
      </Button>
    </header>
  )
}
