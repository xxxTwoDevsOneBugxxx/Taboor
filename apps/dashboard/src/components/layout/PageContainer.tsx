import type * as React from 'react'
import { cn } from '@/lib/utils'

interface PageContainerProps extends React.ComponentProps<'div'> {
  variant?: 'fluid' | 'constrained'
}

export function PageContainer({
  variant = 'fluid',
  className,
  ...props
}: PageContainerProps) {
  return (
    <div
      className={cn(
        'w-full',
        variant === 'constrained' && 'mx-auto max-w-5xl',
        className,
      )}
      {...props}
    />
  )
}
