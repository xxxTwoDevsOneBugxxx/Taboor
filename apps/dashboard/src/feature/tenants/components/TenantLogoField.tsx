import * as React from 'react'
import { ImagePlusIcon, Loader2Icon, Trash2Icon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Avatar, AvatarFallback, AvatarImage } from '#/components/ui/avatar'
import { Button } from '#/components/ui/button'
import { useUploadTenantLogo } from '../hooks/use-tenants'

interface TenantLogoFieldProps {
  companyName: string
  logoUrl: string | null
  onChange: (url: string | null) => void
  disabled?: boolean
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'CO'
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase()
  return `${parts[0][0]}${parts[1][0]}`.toUpperCase()
}

export function TenantLogoField({
  companyName,
  logoUrl,
  onChange,
  disabled = false,
}: TenantLogoFieldProps) {
  const { t } = useTranslation('tenants')
  const fileInputRef = React.useRef<HTMLInputElement>(null)
  const uploadMutation = useUploadTenantLogo()

  const handleFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0]
    e.target.value = ''
    if (!file) return

    try {
      const result = await uploadMutation.mutateAsync(file)
      onChange(result.logoUrl)
    } catch {
      // Error toast is already handled by useUploadTenantLogo
    }
  }

  return (
    <div className="flex flex-wrap items-center gap-4 rounded-xl border border-border bg-surface-subtle/40 p-3.5">
      <Avatar className="size-14 shrink-0 rounded-xl border border-border">
        {logoUrl && (
          <AvatarImage
            src={logoUrl}
            alt={companyName || 'Logo'}
            className="object-cover"
          />
        )}
        <AvatarFallback className="rounded-xl bg-primary/10 text-base font-bold text-primary">
          {getInitials(companyName)}
        </AvatarFallback>
      </Avatar>

      <div className="min-w-0 flex-1 space-y-1">
        <div className="text-sm font-medium text-foreground">
          {t('wizard.fields.logo')}
        </div>
        <div className="text-xs text-muted-foreground">
          {t('wizard.fields.logoHint')}
        </div>
      </div>

      <input
        ref={fileInputRef}
        type="file"
        accept="image/png,image/jpeg,image/webp"
        className="hidden"
        onChange={(e) => void handleFileChange(e)}
        disabled={disabled || uploadMutation.isPending}
      />

      <div className="flex items-center gap-2">
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={disabled || uploadMutation.isPending}
          onClick={() => fileInputRef.current?.click()}
        >
          {uploadMutation.isPending ? (
            <Loader2Icon className="me-1.5 size-3.5 animate-spin" />
          ) : (
            <ImagePlusIcon className="me-1.5 size-3.5" />
          )}
          {logoUrl ? t('actions.changeLogo') : t('actions.uploadLogo')}
        </Button>

        {logoUrl && (
          <Button
            type="button"
            variant="ghost"
            size="sm"
            disabled={disabled || uploadMutation.isPending}
            onClick={() => onChange(null)}
            className="text-destructive hover:text-destructive"
          >
            <Trash2Icon className="me-1 size-3.5" />
            {t('actions.removeLogo')}
          </Button>
        )}
      </div>
    </div>
  )
}
