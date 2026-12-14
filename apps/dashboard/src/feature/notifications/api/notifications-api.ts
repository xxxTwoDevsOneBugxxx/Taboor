import { apiClient } from '#/lib/client'
import type { ApiResponse } from '#/types/api'

export interface PlatformNotificationItem {
  id: string
  eventType: string
  moduleKey: string
  titleEn: string
  titleAr: string
  bodyEn: string
  bodyAr: string
  deepLink: string | null
  entityType: string | null
  entityId: string | null
  isRead: boolean
  readAtUtc: string | null
  createdAtUtc: string
}

export interface NotificationsResponse {
  unreadCount: number
  items: {
    items: PlatformNotificationItem[]
    pageNumber: number
    pageSize: number
    totalCount: number
    totalPages: number
  }
}

export const notificationsApi = {
  getMyNotifications: async (
    unreadOnly = false,
    pageNumber = 1,
    pageSize = 20,
  ): Promise<NotificationsResponse> => {
    const res = await apiClient.get<ApiResponse<NotificationsResponse>>(
      '/notifications',
      { params: { unreadOnly, pageNumber, pageSize } },
    )
    return res.data.data
  },

  markRead: async (id: string): Promise<void> => {
    await apiClient.post(`/notifications/${id}/read`)
  },

  markAllRead: async (): Promise<number> => {
    const res = await apiClient.post<ApiResponse<number>>(
      '/notifications/read-all',
    )
    return res.data.data
  },
}
