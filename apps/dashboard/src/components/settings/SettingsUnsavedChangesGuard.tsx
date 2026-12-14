import * as React from 'react'
import { useBlocker } from '@tanstack/react-router'
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from '#/components/ui/alert-dialog'

interface SettingsUnsavedChangesGuardProps {
  hasUnsavedChanges: boolean
  title: string
  description: string
  stayLabel: string
  leaveLabel: string
  pendingSectionOpen: boolean
  onConfirmPendingSection: () => void
  onCancelPendingSection: () => void
}

function RouterUnsavedBlocker({
  when,
  onBlockedChange,
}: {
  when: boolean
  onBlockedChange: (
    blocked: boolean,
    proceed?: () => void,
    reset?: () => void,
  ) => void
}) {
  const blocker = useBlocker({
    shouldBlockFn: () => when,
    withResolver: true,
  })

  React.useEffect(() => {
    onBlockedChange(
      blocker.status === 'blocked',
      blocker.proceed,
      blocker.reset,
    )
  }, [blocker.status, blocker.proceed, blocker.reset, onBlockedChange])

  return null
}

class RouterBlockerBoundary extends React.Component<
  { children: React.ReactNode },
  { hasError: boolean }
> {
  state = { hasError: false }

  static getDerivedStateFromError() {
    return { hasError: true }
  }

  render() {
    if (this.state.hasError) return null
    return this.props.children
  }
}

export function SettingsUnsavedChangesGuard({
  hasUnsavedChanges,
  title,
  description,
  stayLabel,
  leaveLabel,
  pendingSectionOpen,
  onConfirmPendingSection,
  onCancelPendingSection,
}: SettingsUnsavedChangesGuardProps) {
  const [routeBlocked, setRouteBlocked] = React.useState(false)
  const routeProceedRef = React.useRef<(() => void) | undefined>(undefined)
  const routeResetRef = React.useRef<(() => void) | undefined>(undefined)

  const handleBlockedChange = React.useCallback(
    (blocked: boolean, proceed?: () => void, reset?: () => void) => {
      setRouteBlocked(blocked)
      routeProceedRef.current = proceed
      routeResetRef.current = reset
    },
    [],
  )

  React.useEffect(() => {
    if (!hasUnsavedChanges) return
    const handleBeforeUnload = (event: BeforeUnloadEvent) => {
      event.preventDefault()
      event.returnValue = ''
    }
    window.addEventListener('beforeunload', handleBeforeUnload)
    return () => window.removeEventListener('beforeunload', handleBeforeUnload)
  }, [hasUnsavedChanges])

  const open = routeBlocked || pendingSectionOpen

  const handleStay = () => {
    if (routeBlocked) {
      routeResetRef.current?.()
      setRouteBlocked(false)
    }
    if (pendingSectionOpen) {
      onCancelPendingSection()
    }
  }

  const handleLeave = () => {
    if (routeBlocked) {
      routeProceedRef.current?.()
      setRouteBlocked(false)
    }
    if (pendingSectionOpen) {
      onConfirmPendingSection()
    }
  }

  return (
    <>
      <RouterBlockerBoundary>
        <RouterUnsavedBlocker
          when={hasUnsavedChanges}
          onBlockedChange={handleBlockedChange}
        />
      </RouterBlockerBoundary>

      <AlertDialog
        open={open}
        onOpenChange={(nextOpen) => {
          if (!nextOpen) handleStay()
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{title}</AlertDialogTitle>
            <AlertDialogDescription>{description}</AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel onClick={handleStay}>
              {stayLabel}
            </AlertDialogCancel>
            <AlertDialogAction variant="destructive" onClick={handleLeave}>
              {leaveLabel}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  )
}
