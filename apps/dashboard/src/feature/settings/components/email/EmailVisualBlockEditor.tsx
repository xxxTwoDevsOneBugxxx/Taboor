import { useState } from 'react'
import {
  ArrowDownIcon,
  ArrowUpIcon,
  Code2Icon,
  ImageIcon,
  LayersIcon,
  MinusIcon,
  PlusIcon,
  Trash2Icon,
  TypeIcon,
} from 'lucide-react'
import { useTranslation } from 'react-i18next'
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
import { Badge } from '#/components/ui/badge'
import { Button } from '#/components/ui/button'
import { Input } from '#/components/ui/input'
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from '#/components/ui/select'
import { Textarea } from '#/components/ui/textarea'
import type { EmailVariableContract } from '../../types/platform-settings.types'

export type EmailBlockType =
  | 'header'
  | 'logo'
  | 'heading'
  | 'paragraph'
  | 'button'
  | 'image'
  | 'divider'
  | 'spacer'
  | 'footer'

export interface EmailVisualBlock {
  id: string
  type: EmailBlockType
  text?: string
  align?: 'left' | 'center' | 'right'
  fontSize?: number
  textColor?: string
  backgroundColor?: string
  paddingY?: number
  url?: string
  alt?: string
  width?: number
  height?: number
}

export function serializeVisualBlocks(blocks: EmailVisualBlock[]): string {
  return JSON.stringify(blocks)
}

export function parseVisualBlocks(json?: string | null): EmailVisualBlock[] | null {
  if (!json) return null
  try {
    const parsed = JSON.parse(json) as unknown
    if (Array.isArray(parsed)) {
      return parsed as EmailVisualBlock[]
    }
    return null
  } catch {
    return null
  }
}

export function createDefaultBlocksForTemplate(
  templateKey: string,
  lang: 'en' | 'ar',
): EmailVisualBlock[] {
  const isAr = lang === 'ar'
  const align = isAr ? 'right' : 'left'
  const blocks: EmailVisualBlock[] = [
    {
      id: 'b-logo',
      type: 'logo',
      align,
      paddingY: 20,
      width: 140,
      alt: '{{PlatformName}}',
    },
    {
      id: 'b-heading',
      type: 'heading',
      text: isAr ? 'رسالة من {{PlatformName}}' : 'Message from {{PlatformName}}',
      align,
      fontSize: 20,
      textColor: '#1d5358',
      paddingY: 8,
    },
  ]

  if (templateKey.includes('otp')) {
    blocks.push({
      id: 'b-body',
      type: 'paragraph',
      text: isAr
        ? 'رمز التحقق الخاص بك هو: {{OtpCode}} (صالح لمدة {{ExpiryMinutes}} دقيقة).'
        : 'Your verification code is: {{OtpCode}} (valid for {{ExpiryMinutes}} minutes).',
      align,
      fontSize: 15,
      textColor: '#334155',
      paddingY: 8,
    })
  } else if (templateKey === 'invitations.user_invitation') {
    blocks.push(
      {
        id: 'b-body',
        type: 'paragraph',
        text: isAr
          ? 'مرحباً {{UserName}}، تمت دعوتك للانضمام إلى {{PlatformName}}. تنتهي صلاحية الدعوة خلال {{ExpiryHours}} ساعة.'
          : 'Hello {{UserName}}, you have been invited to join {{PlatformName}}. This invitation expires in {{ExpiryHours}} hours.',
        align,
        fontSize: 15,
        textColor: '#334155',
        paddingY: 8,
      },
      {
        id: 'b-btn',
        type: 'button',
        text: isAr ? 'قبول الدعوة' : 'Accept Invitation',
        url: '{{InvitationUrl}}',
        align: 'center',
        backgroundColor: '#1d5358',
        textColor: '#ffffff',
        paddingY: 14,
      },
    )
  } else if (templateKey === 'account.email_change_verification') {
    blocks.push(
      {
        id: 'b-body',
        type: 'paragraph',
        text: isAr
          ? 'مرحباً {{UserName}}، يرجى تأكيد تغيير بريدك الإلكتروني إلى {{NewEmail}} خلال {{ExpiryHours}} ساعة.'
          : 'Hello {{UserName}}, please confirm changing your email to {{NewEmail}} within {{ExpiryHours}} hours.',
        align,
        fontSize: 15,
        textColor: '#334155',
        paddingY: 8,
      },
      {
        id: 'b-btn',
        type: 'button',
        text: isAr ? 'تأكيد البريد الجديد' : 'Verify New Email',
        url: '{{VerifyUrl}}',
        align: 'center',
        backgroundColor: '#1d5358',
        textColor: '#ffffff',
        paddingY: 14,
      },
    )
  } else if (templateKey === 'tenants.owner_welcome') {
    blocks.push({
      id: 'b-body',
      type: 'paragraph',
      text: isAr
        ? 'أهلاً {{OwnerName}}، تم تجهيز منشأتك {{TenantName}} على {{PlatformName}}.'
        : 'Welcome {{OwnerName}}, your business {{TenantName}} is ready on {{PlatformName}}.',
      align,
      fontSize: 15,
      textColor: '#334155',
      paddingY: 8,
    })
  } else if (templateKey.includes('notification')) {
    blocks.push({
      id: 'b-body',
      type: 'paragraph',
      text: '{{Title}} — {{Message}}',
      align,
      fontSize: 15,
      textColor: '#334155',
      paddingY: 8,
    })
  } else {
    blocks.push({
      id: 'b-body',
      type: 'paragraph',
      text: isAr
        ? 'تم تحديث بيانات حسابك على {{PlatformName}}.'
        : 'Your account on {{PlatformName}} has been updated.',
      align,
      fontSize: 15,
      textColor: '#334155',
      paddingY: 8,
    })
  }

  blocks.push({
    id: 'b-footer',
    type: 'footer',
    text: '{{CopyrightText}} · {{SupportEmail}}',
    align,
    fontSize: 12,
    textColor: '#64748b',
    backgroundColor: '#faf9f4',
    paddingY: 14,
  })

  return blocks
}

export function blocksToEmailHtml(
  blocks: EmailVisualBlock[],
  lang: 'en' | 'ar',
): string {
  const dir = lang === 'ar' ? 'rtl' : 'ltr'
  const defaultAlign = lang === 'ar' ? 'right' : 'left'

  const rowsHtml = blocks
    .map((b) => {
      const align = b.align ?? defaultAlign
      const py = b.paddingY ?? 10
      const color = b.textColor ?? '#334155'
      const fontSize = b.fontSize ?? 15

      switch (b.type) {
        case 'logo':
          return `<tr><td style="padding:${py}px 28px;border-bottom:1px solid #efede3;text-align:${align};"><img src="{{PlatformLogoUrl}}" alt="${b.alt ?? '{{PlatformName}}'}" width="${b.width ?? 140}" style="height:36px;width:auto;max-width:${b.width ?? 140}px;vertical-align:middle;" /></td></tr>`
        case 'header':
          return `<tr><td style="padding:${py}px 28px;background:${b.backgroundColor ?? '#1d5358'};color:${b.textColor ?? '#ffffff'};font-size:${fontSize}px;font-weight:700;text-align:${align};">${b.text ?? '{{PlatformName}}'}</td></tr>`
        case 'heading':
          return `<tr><td style="padding:${py}px 28px;text-align:${align};"><h1 style="margin:0;font-size:${fontSize}px;line-height:1.4;color:${b.textColor ?? '#1d5358'};font-weight:700;">${b.text ?? ''}</h1></td></tr>`
        case 'paragraph':
          return `<tr><td style="padding:${py}px 28px;text-align:${align};font-size:${fontSize}px;line-height:1.65;color:${color};"><p style="margin:0;">${b.text ?? ''}</p></td></tr>`
        case 'button':
          return `<tr><td style="padding:${py}px 28px;text-align:${align};"><a href="${b.url ?? '{{OfficialWebsite}}'}" style="display:inline-block;padding:12px 28px;border-radius:10px;background:${b.backgroundColor ?? '#1d5358'};color:${b.textColor ?? '#ffffff'};font-weight:700;font-size:15px;text-decoration:none;">${b.text ?? 'Open'}</a></td></tr>`
        case 'image':
          return `<tr><td style="padding:${py}px 28px;text-align:${align};"><img src="${b.url ?? '{{PlatformLogoUrl}}'}" alt="${b.alt ?? 'Email image'}" width="${b.width ?? 320}" style="max-width:100%;height:auto;border-radius:8px;" /></td></tr>`
        case 'divider':
          return `<tr><td style="padding:${py}px 28px;"><hr style="border:none;border-top:1px solid #e5e2d7;margin:0;" /></td></tr>`
        case 'spacer':
          return `<tr><td style="height:${b.height ?? 16}px;line-height:${b.height ?? 16}px;font-size:1px;">&nbsp;</td></tr>`
        case 'footer':
          return `<tr><td style="padding:${py}px 28px;background:${b.backgroundColor ?? '#faf9f4'};border-top:1px solid #efede3;font-size:${fontSize}px;color:${color};text-align:${align};">${b.text ?? '{{CopyrightText}}'}</td></tr>`
      }
    })
    .join('\n          ')

  return `<!DOCTYPE html>
<html lang="${lang}" dir="${dir}">
<body style="margin:0;padding:0;background-color:#f7f5ec;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,Arial,sans-serif;">
  <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background-color:#f7f5ec;padding:24px 12px;">
    <tr>
      <td align="center">
        <table role="presentation" width="600" cellpadding="0" cellspacing="0" style="max-width:600px;width:100%;background:#ffffff;border:1px solid #e5e2d7;border-radius:16px;overflow:hidden;">
          ${rowsHtml}
        </table>
      </td>
    </tr>
  </table>
</body>
</html>`
}

interface EmailVisualBlockEditorProps {
  templateKey: string
  language: 'en' | 'ar'
  blocks: EmailVisualBlock[] | null
  isSourceCustomized: boolean
  variables: EmailVariableContract[]
  disabled?: boolean
  onBlocksChange: (nextBlocks: EmailVisualBlock[], generatedHtml: string) => void
  onConvertFromCustomSource: (nextBlocks: EmailVisualBlock[], generatedHtml: string) => void
  onSwitchToSource: () => void
}

export function EmailVisualBlockEditor({
  templateKey,
  language,
  blocks,
  isSourceCustomized,
  variables,
  disabled,
  onBlocksChange,
  onConvertFromCustomSource,
  onSwitchToSource,
}: EmailVisualBlockEditorProps) {
  const { t } = useTranslation('platformSettings')
  const [selectedBlockId, setSelectedBlockId] = useState<string | null>(
    blocks?.[0]?.id ?? null,
  )
  const [convertDialogOpen, setConvertDialogOpen] = useState(false)

  if (isSourceCustomized || !blocks) {
    return (
      <div className="rounded-xl border border-amber-500/40 bg-amber-500/5 p-6 space-y-4">
        <div className="flex items-start gap-3">
          <Code2Icon className="mt-0.5 size-5 shrink-0 text-amber-600" />
          <div className="space-y-1.5">
            <h4 className="text-sm font-semibold text-foreground">
              {t('email.editor.sourceOnlyNoticeTitle')}
            </h4>
            <p className="text-xs leading-relaxed text-muted-foreground">
              {t('email.editor.sourceOnlyNoticeDescription')}
            </p>
          </div>
        </div>
        <div className="flex flex-wrap gap-2">
          <Button
            type="button"
            size="sm"
            variant="default"
            onClick={onSwitchToSource}
          >
            {t('email.editor.openSourceMode')}
          </Button>
          {!disabled && (
            <Button
              type="button"
              size="sm"
              variant="outline"
              onClick={() => setConvertDialogOpen(true)}
            >
              {t('email.editor.convertToVisual')}
            </Button>
          )}
        </div>

        <AlertDialog open={convertDialogOpen} onOpenChange={setConvertDialogOpen}>
          <AlertDialogContent>
            <AlertDialogHeader>
              <AlertDialogTitle>
                {t('email.editor.convertConfirmTitle')}
              </AlertDialogTitle>
              <AlertDialogDescription>
                {t('email.editor.convertConfirmDescription')}
              </AlertDialogDescription>
            </AlertDialogHeader>
            <AlertDialogFooter>
              <AlertDialogCancel>{t('actions.cancel')}</AlertDialogCancel>
              <AlertDialogAction
                onClick={() => {
                  const fresh = createDefaultBlocksForTemplate(templateKey, language)
                  setSelectedBlockId(fresh[0]?.id ?? null)
                  onConvertFromCustomSource(
                    fresh,
                    blocksToEmailHtml(fresh, language),
                  )
                  setConvertDialogOpen(false)
                }}
              >
                {t('email.editor.confirmConvert')}
              </AlertDialogAction>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      </div>
    )
  }

  const updateBlocks = (next: EmailVisualBlock[]) => {
    onBlocksChange(next, blocksToEmailHtml(next, language))
  }

  const addBlock = (type: EmailBlockType) => {
    const id = `b-${Date.now().toString(36)}`
    const align = language === 'ar' ? 'right' : 'left'
    const newBlock: EmailVisualBlock =
      type === 'heading'
        ? { id, type, text: language === 'ar' ? 'عنوان جديد' : 'New Heading', align, fontSize: 18, textColor: '#1d5358', paddingY: 8 }
        : type === 'paragraph'
          ? { id, type, text: language === 'ar' ? 'نص الفقرة...' : 'Paragraph text...', align, fontSize: 15, textColor: '#334155', paddingY: 8 }
          : type === 'button'
            ? { id, type, text: language === 'ar' ? 'فتح الرابط' : 'Take Action', url: '{{OfficialWebsite}}', align: 'center', backgroundColor: '#1d5358', textColor: '#ffffff', paddingY: 14 }
            : type === 'image'
              ? { id, type, url: '{{PlatformLogoUrl}}', alt: '{{PlatformName}}', align: 'center', width: 200, paddingY: 10 }
              : type === 'divider'
                ? { id, type, paddingY: 10 }
                : type === 'spacer'
                  ? { id, type, height: 16 }
                  : type === 'header'
                    ? { id, type, text: '{{PlatformName}}', align, fontSize: 16, backgroundColor: '#1d5358', textColor: '#ffffff', paddingY: 14 }
                    : type === 'logo'
                      ? { id, type, align, width: 140, alt: '{{PlatformName}}', paddingY: 16 }
                      : { id, type: 'footer', text: '{{CopyrightText}}', align, fontSize: 12, textColor: '#64748b', backgroundColor: '#faf9f4', paddingY: 14 }

    const next = [...blocks, newBlock]
    setSelectedBlockId(id)
    updateBlocks(next)
  }

  const moveBlock = (index: number, delta: -1 | 1) => {
    const target = index + delta
    if (target < 0 || target >= blocks.length) return
    const next = [...blocks]
    const [item] = next.splice(index, 1)
    next.splice(target, 0, item)
    updateBlocks(next)
  }

  const removeBlock = (id: string) => {
    const next = blocks.filter((b) => b.id !== id)
    if (selectedBlockId === id) {
      setSelectedBlockId(next[0]?.id ?? null)
    }
    updateBlocks(next)
  }

  const patchBlock = (id: string, patch: Partial<EmailVisualBlock>) => {
    const next = blocks.map((b) => (b.id === id ? { ...b, ...patch } : b))
    updateBlocks(next)
  }

  const selected = blocks.find((b) => b.id === selectedBlockId) ?? blocks[0]

  return (
    <div className="grid min-w-0 gap-4 xl:grid-cols-[minmax(0,1fr)_260px]">
      <div className="min-w-0 space-y-3">
        <div className="flex flex-wrap items-center gap-1.5 rounded-lg border border-border/70 bg-muted/30 p-2">
          <span className="px-1.5 text-xs font-medium text-muted-foreground">
            <LayersIcon className="me-1 inline size-3.5" />
            {t('email.editor.addBlock')}:
          </span>
          {(
            [
              ['heading', TypeIcon],
              ['paragraph', TypeIcon],
              ['button', PlusIcon],
              ['image', ImageIcon],
              ['divider', MinusIcon],
              ['spacer', PlusIcon],
              ['logo', ImageIcon],
              ['footer', TypeIcon],
            ] as const
          ).map(([type]) => (
            <Button
              key={type}
              type="button"
              size="xs"
              variant="outline"
              disabled={disabled}
              onClick={() => addBlock(type)}
            >
              + {t(`email.editor.blocks.${type}`)}
            </Button>
          ))}
        </div>

        <div className="space-y-2">
          {blocks.map((block, idx) => {
            const isSelected = selected.id === block.id
            return (
              <div
                key={block.id}
                onClick={() => setSelectedBlockId(block.id)}
                className={`flex items-center justify-between gap-2 rounded-lg border p-3 transition-colors cursor-pointer ${
                  isSelected
                    ? 'border-primary bg-primary/5'
                    : 'border-border/70 bg-card hover:border-border'
                }`}
              >
                <div className="min-w-0 space-y-0.5">
                  <div className="flex items-center gap-2">
                    <Badge variant="secondary" className="text-[10px]">
                      {t(`email.editor.blocks.${block.type}`)}
                    </Badge>
                    {block.align && (
                      <span className="text-[11px] text-muted-foreground">
                        {block.align}
                      </span>
                    )}
                  </div>
                  {block.text && (
                    <p className="truncate text-xs text-foreground">
                      {block.text}
                    </p>
                  )}
                  {block.url && (
                    <p className="truncate text-[11px] text-muted-foreground" dir="ltr">
                      {block.url}
                    </p>
                  )}
                </div>

                {!disabled && (
                  <div className="flex shrink-0 items-center gap-1">
                    <Button
                      type="button"
                      size="icon-xs"
                      variant="ghost"
                      disabled={idx === 0}
                      aria-label={t('email.editor.moveUp')}
                      onClick={(e) => {
                        e.stopPropagation()
                        moveBlock(idx, -1)
                      }}
                    >
                      <ArrowUpIcon className="size-3.5" />
                    </Button>
                    <Button
                      type="button"
                      size="icon-xs"
                      variant="ghost"
                      disabled={idx === blocks.length - 1}
                      aria-label={t('email.editor.moveDown')}
                      onClick={(e) => {
                        e.stopPropagation()
                        moveBlock(idx, 1)
                      }}
                    >
                      <ArrowDownIcon className="size-3.5" />
                    </Button>
                    <Button
                      type="button"
                      size="icon-xs"
                      variant="ghost"
                      aria-label={t('email.editor.removeBlock')}
                      onClick={(e) => {
                        e.stopPropagation()
                        removeBlock(block.id)
                      }}
                    >
                      <Trash2Icon className="size-3.5 text-destructive" />
                    </Button>
                  </div>
                )}
              </div>
            )
          })}
        </div>
      </div>

      <div className="rounded-xl border border-border/80 bg-card p-3.5 space-y-3 h-fit">
          <div className="text-xs font-semibold text-foreground">
            {t('email.editor.blockProperties')} — {t(`email.editor.blocks.${selected.type}`)}
          </div>

          {selected.type !== 'divider' &&
            selected.type !== 'spacer' &&
            selected.type !== 'logo' &&
            selected.type !== 'image' && (
              <div className="space-y-1.5">
                <label className="text-[11px] font-medium text-muted-foreground">
                  {t('email.editor.textContent')}
                </label>
                <Textarea
                  value={selected.text ?? ''}
                  disabled={disabled}
                  rows={3}
                  onChange={(e) => patchBlock(selected.id, { text: e.target.value })}
                />
                <div className="flex flex-wrap gap-1 pt-1">
                  {variables.slice(0, 6).map((v) => (
                    <Button
                      key={v.name}
                      type="button"
                      size="xs"
                      variant="outline"
                      disabled={disabled}
                      className="h-6 px-1.5 text-[10px] font-mono"
                      onClick={() =>
                        patchBlock(selected.id, {
                          text: `${selected.text ?? ''}{{${v.name}}}`,
                        })
                      }
                    >
                      +{v.name}
                    </Button>
                  ))}
                </div>
              </div>
            )}

          {(selected.type === 'button' || selected.type === 'image') && (
            <div className="space-y-1.5">
              <label className="text-[11px] font-medium text-muted-foreground">
                {t('email.editor.destinationUrl')}
              </label>
              <Input
                dir="ltr"
                value={selected.url ?? ''}
                disabled={disabled}
                onChange={(e) => patchBlock(selected.id, { url: e.target.value })}
              />
            </div>
          )}

          {(selected.type === 'image' || selected.type === 'logo') && (
            <div className="space-y-1.5">
              <label className="text-[11px] font-medium text-muted-foreground">
                {t('email.editor.imageAlt')}
              </label>
              <Input
                value={selected.alt ?? ''}
                disabled={disabled}
                onChange={(e) => patchBlock(selected.id, { alt: e.target.value })}
              />
            </div>
          )}

          {selected.type !== 'divider' && selected.type !== 'spacer' && (
            <div className="grid grid-cols-2 gap-2">
              <div className="space-y-1">
                <label className="text-[11px] font-medium text-muted-foreground">
                  {t('email.editor.alignment')}
                </label>
                <Select
                  value={selected.align ?? 'left'}
                  disabled={disabled}
                  onValueChange={(val) =>
                    patchBlock(selected.id, {
                      align: val as 'left' | 'center' | 'right',
                    })
                  }
                >
                  <SelectTrigger className="h-8 text-xs">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="left">Left</SelectItem>
                    <SelectItem value="center">Center</SelectItem>
                    <SelectItem value="right">Right</SelectItem>
                  </SelectContent>
                </Select>
              </div>
              <div className="space-y-1">
                <label className="text-[11px] font-medium text-muted-foreground">
                  {t('email.editor.paddingY')}
                </label>
                <Input
                  type="number"
                  min={0}
                  max={64}
                  value={selected.paddingY ?? 10}
                  disabled={disabled}
                  onChange={(e) =>
                    patchBlock(selected.id, {
                      paddingY: Number(e.target.value || 0),
                    })
                  }
                  className="h-8 text-xs"
                />
              </div>
            </div>
          )}

          {(selected.type === 'heading' ||
            selected.type === 'paragraph' ||
            selected.type === 'button' ||
            selected.type === 'header' ||
            selected.type === 'footer') && (
            <div className="grid grid-cols-2 gap-2">
              <div className="space-y-1">
                <label className="text-[11px] font-medium text-muted-foreground">
                  {t('email.editor.textColor')}
                </label>
                <Input
                  type="color"
                  value={selected.textColor ?? '#1d5358'}
                  disabled={disabled}
                  onChange={(e) =>
                    patchBlock(selected.id, { textColor: e.target.value })
                  }
                  className="h-8 p-1"
                />
              </div>
              {(selected.type === 'button' ||
                selected.type === 'header' ||
                selected.type === 'footer') && (
                <div className="space-y-1">
                  <label className="text-[11px] font-medium text-muted-foreground">
                    {t('email.editor.bgColor')}
                  </label>
                  <Input
                    type="color"
                    value={selected.backgroundColor ?? '#1d5358'}
                    disabled={disabled}
                    onChange={(e) =>
                      patchBlock(selected.id, { backgroundColor: e.target.value })
                    }
                    className="h-8 p-1"
                  />
                </div>
              )}
            </div>
          )}
        </div>
    </div>
  )
}
