import { useMutation, useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { exportsApi } from '../api/exports-api'
import type { DownloadExportPayload } from '../api/exports-api'

export const exportsKeys = {
  all: ['exports'] as const,
  metadata: (moduleKey: string, subTab?: string, lang?: string) =>
    [...exportsKeys.all, 'metadata', moduleKey, subTab ?? null, lang ?? null] as const,
}

export function useExportMetadata(
  moduleKey: string,
  subTab?: string,
  enabled = true,
) {
  const { i18n } = useTranslation()
  return useQuery({
    queryKey: exportsKeys.metadata(moduleKey, subTab, i18n.language),
    queryFn: () => exportsApi.getMetadata(moduleKey, subTab),
    enabled: Boolean(moduleKey) && enabled,
  })
}

export function useDownloadExport() {
  return useMutation({
    mutationFn: ({
      payload,
      signal,
    }: {
      payload: DownloadExportPayload
      signal?: AbortSignal
    }) => exportsApi.downloadDirect(payload, signal),
  })
}
