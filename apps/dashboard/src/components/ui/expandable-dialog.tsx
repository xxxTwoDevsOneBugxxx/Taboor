import type * as React from 'react'
import { cn } from '@/lib/utils'
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from '@/components/ui/dialog'

interface ExpandableDialogProps {
  open: boolean
  expanded: boolean
  onOpenChange: (open: boolean) => void
  onCollapseExpanded?: () => void
  disableEscapeCollapse?: boolean
  children: React.ReactNode
}

function ExpandableDialog({
  open,
  expanded,
  onOpenChange,
  onCollapseExpanded,
  disableEscapeCollapse = false,
  children,
}: ExpandableDialogProps) {
  const handleOpenChange = (
    nextOpen: boolean,
    eventDetails?: { reason?: string },
  ) => {
    if (
      !nextOpen &&
      expanded &&
      onCollapseExpanded &&
      !disableEscapeCollapse &&
      eventDetails?.reason === 'escape-key'
    ) {
      onCollapseExpanded()
      return
    }
    onOpenChange(nextOpen)
  }

  return (
    <Dialog open={open} onOpenChange={handleOpenChange}>
      {children}
    </Dialog>
  )
}

interface ExpandableDialogContentProps
  extends React.ComponentProps<typeof DialogContent> {
  expanded: boolean
}

function ExpandableDialogContent({
  expanded,
  className,
  children,
  ...props
}: ExpandableDialogContentProps) {
  return (
    <DialogContent
      className={cn(
        'flex max-h-[90dvh] flex-col gap-0 overflow-hidden border-border p-0 shadow-lg transition-[width,max-width] duration-250 ease-out motion-reduce:transition-none',
        expanded
          ? 'w-[min(95vw,560px)] max-w-[min(95vw,560px)] sm:max-w-[min(95vw,560px)] lg:h-[min(86dvh,780px)] lg:w-[min(95vw,1200px)] lg:max-w-[min(95vw,1200px)]'
          : 'w-[min(95vw,560px)] max-w-[min(95vw,560px)] sm:max-w-[560px]',
        className,
      )}
      {...props}
    >
      {children}
    </DialogContent>
  )
}

function ExpandableDialogHeader({
  className,
  ...props
}: React.ComponentProps<typeof DialogHeader>) {
  return (
    <DialogHeader
      className={cn(
        'shrink-0 border-b border-border px-6 py-4 pe-12 text-start',
        className,
      )}
      {...props}
    />
  )
}

function ExpandableDialogBody({
  className,
  ...props
}: React.ComponentProps<'div'>) {
  return (
    <div
      className={cn(
        'flex min-h-0 flex-1 flex-col overflow-hidden lg:flex-row',
        className,
      )}
      {...props}
    />
  )
}

function ExpandableDialogPrimaryPanel({
  expanded,
  className,
  ...props
}: React.ComponentProps<'div'> & { expanded: boolean }) {
  return (
    <div
      className={cn(
        'min-h-0 overflow-y-auto px-6 py-5',
        expanded
          ? 'hidden lg:flex lg:w-[38%] lg:shrink-0 lg:flex-col'
          : 'flex w-full flex-col',
        className,
      )}
      {...props}
    />
  )
}

function ExpandableDialogSecondaryPanel({
  className,
  ...props
}: React.ComponentProps<'div'>) {
  return (
    <div
      className={cn(
        'flex min-h-0 flex-1 flex-col overflow-hidden border-t border-border lg:w-[62%] lg:border-t-0 lg:border-s animate-in fade-in-0 duration-200 motion-reduce:animate-none',
        className,
      )}
      {...props}
    />
  )
}

function ExpandableDialogFooter({
  expanded,
  hideOnMobileExpanded = true,
  className,
  ...props
}: React.ComponentProps<typeof DialogFooter> & {
  expanded?: boolean
  hideOnMobileExpanded?: boolean
}) {
  return (
    <DialogFooter
      className={cn(
        'shrink-0 flex-row items-center justify-end gap-3 border-t border-border bg-surface-subtle/40 px-6 py-4',
        expanded && hideOnMobileExpanded ? 'hidden lg:flex' : 'flex',
        className,
      )}
      {...props}
    />
  )
}

export {
  DialogDescription as ExpandableDialogDescription,
  DialogTitle as ExpandableDialogTitle,
  ExpandableDialog,
  ExpandableDialogBody,
  ExpandableDialogContent,
  ExpandableDialogFooter,
  ExpandableDialogHeader,
  ExpandableDialogPrimaryPanel,
  ExpandableDialogSecondaryPanel,
}
