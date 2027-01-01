import { useQuery } from '@tanstack/react-query'
import { useTranslation } from 'react-i18next'
import { historyApi } from '../api/history-api'
import type { HistoryQueryParams } from '../history-types'

export const historyQueryKeys = {
  all: ['history'] as const,
  list: (lang: string, params: HistoryQueryParams) =>
    ['history', 'list', lang, params] as const,
  summary: (tzOffsetMinutes: number) =>
    ['history', 'summary', tzOffsetMinutes] as const,
  detail: (lang: string, id: string) =>
    ['history', 'detail', lang, id] as const,
  filters: (lang: string) => ['history', 'filters', lang] as const,
  actors: (search: string) => ['history', 'actors', search] as const,
}

export function useHistorySummary(enabled = true) {
  const tzOffsetMinutes = new Date().getTimezoneOffset()
  return useQuery({
    queryKey: historyQueryKeys.summary(tzOffsetMinutes),
    queryFn: () => historyApi.getSummary(tzOffsetMinutes),
    enabled,
    refetchOnMount: 'always',
  })
}

export function useHistory(params: HistoryQueryParams, enabled = true) {
  const { i18n } = useTranslation()
  const lang = i18n.language || 'en'

  return useQuery({
    queryKey: historyQueryKeys.list(lang, params),
    queryFn: () => historyApi.getHistory(params),
    enabled,
    placeholderData: (prev) => prev,
  })
}

export function useHistoryDetail(id: string | null) {
  const { i18n } = useTranslation()
  const lang = i18n.language || 'en'

  return useQuery({
    queryKey: historyQueryKeys.detail(lang, id ?? ''),
    queryFn: () => historyApi.getById(id!),
    enabled: Boolean(id),
  })
}

export function useHistoryFilters(enabled = true) {
  const { i18n } = useTranslation()
  const lang = i18n.language || 'en'

  return useQuery({
    queryKey: historyQueryKeys.filters(lang),
    queryFn: () => historyApi.getFilters(),
    enabled,
    staleTime: 60_000,
  })
}

export function useSearchHistoryActors(search: string, enabled = true) {
  return useQuery({
    queryKey: historyQueryKeys.actors(search),
    queryFn: () => historyApi.searchActors(search),
    enabled,
    staleTime: 30_000,
  })
}
