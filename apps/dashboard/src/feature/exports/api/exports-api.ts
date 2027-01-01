import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'
import type {
  ExportFormat,
  ExportMetadata,
  ExportRequestParameters,
  ExportScope,
} from '../types/export-types'

export interface DownloadExportPayload {
  moduleKey: string
  format: ExportFormat
  scope: ExportScope
  language: string
  parameters: ExportRequestParameters
}

const FORMAT_EXTENSION: Record<ExportFormat, string> = {
  Csv: 'csv',
  Excel: 'xlsx',
  Pdf: 'pdf',
  Word: 'docx',
}

export function extractFilenameFromContentDisposition(
  header: string | undefined,
  fallbackBase: string,
  format: ExportFormat,
): string {
  if (header) {
    // RFC 5987 UTF-8 filename*=UTF-8''...
    const utf8Match = /filename\*\s*=\s*UTF-8''([^;\s]+)/i.exec(header)
    if (utf8Match?.[1]) {
      try {
        const decoded = decodeURIComponent(utf8Match[1].replace(/^["']|["']$/g, ''))
        if (decoded.trim()) return decoded.trim()
      } catch {
        // fall through to standard filename
      }
    }

    const asciiMatch = /filename\s*=\s*"?([^";]+)"?/i.exec(header)
    if (asciiMatch?.[1]?.trim()) {
      return asciiMatch[1].trim()
    }
  }

  const safeBase = fallbackBase.replace(/[^a-zA-Z0-9._-]+/g, '_') || 'export'
  return `${safeBase}.${FORMAT_EXTENSION[format]}`
}

export async function extractExportErrorMessage(
  err: unknown,
  fallbackMessage: string,
): Promise<string> {
  if (typeof err !== 'object' || err === null || !('response' in err)) {
    return fallbackMessage
  }

  const response = (err as { response?: { data?: unknown } }).response
  const data = response?.data

  let parsed: Record<string, unknown> | null = null
  if (data instanceof Blob) {
    try {
      const text = await data.text()
      if (text) {
        parsed = JSON.parse(text) as Record<string, unknown>
      }
    } catch {
      parsed = null
    }
  } else if (typeof data === 'object' && data !== null) {
    parsed = data as Record<string, unknown>
  }

  if (parsed) {
    if (typeof parsed.detail === 'string' && parsed.detail.trim()) {
      return parsed.detail.trim()
    }
    if (typeof parsed.message === 'string' && parsed.message.trim()) {
      return parsed.message.trim()
    }
    if (typeof parsed.title === 'string' && parsed.title.trim()) {
      return parsed.title.trim()
    }
  }

  return fallbackMessage
}

export const exportsApi = {
  getMetadata: async (
    moduleKey: string,
    subTab?: string,
  ): Promise<ExportMetadata> => {
    const response = await apiClient.get<ApiResponse<ExportMetadata>>(
      `/exports/metadata/${encodeURIComponent(moduleKey)}`,
      { params: subTab ? { subTab } : undefined },
    )
    return response.data.data
  },

  downloadDirect: async (
    payload: DownloadExportPayload,
    signal?: AbortSignal,
  ): Promise<{ fileName: string }> => {
    const response = await apiClient.post<Blob>('/exports/download', payload, {
      responseType: 'blob',
      signal,
    })

    const headers = response.headers as Record<string, string | undefined> | undefined
    const disposition =
      headers?.['content-disposition'] ?? headers?.['Content-Disposition']
    const fileName = extractFilenameFromContentDisposition(
      disposition,
      payload.moduleKey,
      payload.format,
    )

    const blob = response.data
    const url = URL.createObjectURL(blob)
    try {
      const a = document.createElement('a')
      a.href = url
      a.download = fileName
      document.body.appendChild(a)
      a.click()
      a.remove()
    } finally {
      URL.revokeObjectURL(url)
    }

    return { fileName }
  },
}
