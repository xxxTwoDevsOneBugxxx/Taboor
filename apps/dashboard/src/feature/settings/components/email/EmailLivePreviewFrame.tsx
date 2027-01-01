import { useState } from 'react'
import { MonitorIcon, SmartphoneIcon, FileTextIcon } from 'lucide-react'
import { useTranslation } from 'react-i18next'
import { Button } from '#/components/ui/button'
import type { EmailTemplatePreview } from '../../types/platform-settings.types'

const PREVIEW_CSP_META =
  '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; img-src https: data:; style-src \'unsafe-inline\'; font-src https: data:; form-action \'none\'; base-uri \'none\';" />'

export function buildIsolatedPreviewSrcDoc(sanitizedHtml: string): string {
  const html = sanitizedHtml || ''
  if (/<head[^>]*>/i.test(html)) {
    return html.replace(/<head([^>]*)>/i, `<head$1>${PREVIEW_CSP_META}`)
  }
  return `<!DOCTYPE html><html><head>${PREVIEW_CSP_META}</head><body>${html}</body></html>`
}

interface EmailLivePreviewFrameProps {
  preview: EmailTemplatePreview | null
  isLoading: boolean
  error: string | null
  sourceMode: 'draft' | 'published' | 'default'
  onSourceModeChange: (mode: 'draft' | 'published' | 'default') => void
}

export function EmailLivePreviewFrame({
  preview,
  isLoading,
  error,
  sourceMode,
  onSourceModeChange,
}: EmailLivePreviewFrameProps) {
  const { t } = useTranslation('platformSettings')
  const [viewport, setViewport] = useState<'desktop' | 'mobile'>('desktop')
  const [viewFormat, setViewFormat] = useState<'html' | 'plain'>('html')

  return (
    <div className="flex flex-col rounded-xl border border-border/80 bg-card overflow-hidden">
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border/70 bg-muted/30 px-3 py-2">
        <div className="flex items-center gap-1">
          {(['draft', 'published', 'default'] as const).map((mode) => (
            <Button
              key={mode}
              type="button"
              size="xs"
              variant={sourceMode === mode ? 'default' : 'ghost'}
              onClick={() => onSourceModeChange(mode)}
            >
              {t(`email.preview.source.${mode}`)}
            </Button>
          ))}
        </div>

        <div className="flex items-center gap-1">
          <Button
            type="button"
            size="xs"
            variant={viewFormat === 'html' && viewport === 'desktop' ? 'secondary' : 'ghost'}
            onClick={() => {
              setViewFormat('html')
              setViewport('desktop')
            }}
            aria-label={t('email.preview.desktop')}
          >
            <MonitorIcon className="me-1 size-3.5" />
            620px
          </Button>
          <Button
            type="button"
            size="xs"
            variant={viewFormat === 'html' && viewport === 'mobile' ? 'secondary' : 'ghost'}
            onClick={() => {
              setViewFormat('html')
              setViewport('mobile')
            }}
            aria-label={t('email.preview.mobile')}
          >
            <SmartphoneIcon className="me-1 size-3.5" />
            375px
          </Button>
          <Button
            type="button"
            size="xs"
            variant={viewFormat === 'plain' ? 'secondary' : 'ghost'}
            onClick={() => setViewFormat('plain')}
          >
            <FileTextIcon className="me-1 size-3.5" />
            {t('email.preview.plainText')}
          </Button>
        </div>
      </div>

      {preview?.subject && (
        <div className="border-b border-border/60 bg-background px-3.5 py-2 text-xs">
          <span className="font-medium text-muted-foreground">
            {t('email.preview.subjectLabel')}:{' '}
          </span>
          <span className="font-semibold text-foreground">{preview.subject}</span>
        </div>
      )}

      <div className="flex min-h-[420px] flex-1 items-start justify-center overflow-auto bg-muted/20 p-3">
        {isLoading ? (
          <div className="py-12 text-xs text-muted-foreground">
            {t('email.preview.rendering')}
          </div>
        ) : error ? (
          <div className="rounded-lg border border-destructive/30 bg-destructive/10 p-4 text-xs text-destructive">
            {error}
          </div>
        ) : !preview ? (
          <div className="py-12 text-xs text-muted-foreground">
            {t('email.preview.empty')}
          </div>
        ) : viewFormat === 'plain' ? (
          <pre className="w-full whitespace-pre-wrap rounded-lg border border-border/70 bg-background p-4 text-xs leading-relaxed text-foreground">
            {preview.plainText}
          </pre>
        ) : (
          <iframe
            title={t('email.preview.frameTitle')}
            sandbox=""
            srcDoc={buildIsolatedPreviewSrcDoc(preview.sanitizedHtml)}
            style={{
              width: viewport === 'mobile' ? '375px' : '620px',
              maxWidth: '100%',
              height: '460px',
            }}
            className="rounded-lg border border-border/80 bg-white shadow-xs transition-[width]"
          />
        )}
      </div>
    </div>
  )
}
