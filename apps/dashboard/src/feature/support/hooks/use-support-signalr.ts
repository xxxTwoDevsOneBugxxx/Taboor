import { useEffect, useRef, useState } from 'react'
import * as signalR from '@microsoft/signalr'
import { useQueryClient } from '@tanstack/react-query'
import { useAuthStore } from '#/feature/auth/auth-store'
import { notificationKeys } from '#/feature/notifications/hooks/use-notifications'
import { supportApi } from '../api/support-api'
import { supportKeys } from './use-support'

export function useSupportSignalR(activeTicketId: string | null) {
  const queryClient = useQueryClient()
  const accessToken = useAuthStore((s) => s.accessToken)
  const connectionRef = useRef<signalR.HubConnection | null>(null)
  const activeTicketRef = useRef<string | null>(activeTicketId)
  const lastSyncUtcRef = useRef<string>(new Date().toISOString())
  const [typingUsers, setTypingUsers] = useState<Record<string, boolean>>({})

  activeTicketRef.current = activeTicketId

  useEffect(() => {
    if (!accessToken) return

    const apiBase = (import.meta.env.VITE_API_URL as string | undefined) ?? ''
    const hubOrigin = apiBase.replace(/\/api\/?$/i, '').replace(/\/$/, '')
    const hubUrl = `${hubOrigin}/hubs/support`

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl, {
        accessTokenFactory: () => useAuthStore.getState().accessToken ?? '',
        withCredentials: true,
      })
      .withAutomaticReconnect([0, 2000, 5000, 15000])
      .configureLogging(signalR.LogLevel.Warning)
      .build()

    connection.on('TicketCreated', () => {
      void queryClient.invalidateQueries({ queryKey: ['support', 'tickets'] })
    })

    connection.on('TicketUpdated', (payload?: { ticketId?: string }) => {
      void queryClient.invalidateQueries({ queryKey: ['support', 'tickets'] })
      if (payload?.ticketId) {
        void queryClient.invalidateQueries({
          queryKey: supportKeys.ticketDetail(payload.ticketId),
        })
      }
    })

    connection.on('MessageCreated', (payload?: { ticketId?: string }) => {
      lastSyncUtcRef.current = new Date().toISOString()
      void queryClient.invalidateQueries({ queryKey: ['support', 'tickets'] })
      if (payload?.ticketId) {
        void queryClient.invalidateQueries({
          queryKey: supportKeys.messages(payload.ticketId),
        })
        void queryClient.invalidateQueries({
          queryKey: supportKeys.ticketDetail(payload.ticketId),
        })
      }
    })

    connection.on('TicketActivityPing', () => {
      void queryClient.invalidateQueries({ queryKey: ['support', 'tickets'] })
    })

    connection.on('ReadReceiptUpdated', (payload?: { ticketId?: string }) => {
      if (payload?.ticketId) {
        void queryClient.invalidateQueries({
          queryKey: supportKeys.ticketDetail(payload.ticketId),
        })
      }
    })

    connection.on('AgentPresenceUpdated', () => {
      void queryClient.invalidateQueries({ queryKey: supportKeys.agents() })
      void queryClient.invalidateQueries({ queryKey: supportKeys.myPresence() })
    })

    connection.on('NotificationCreated', () => {
      void queryClient.invalidateQueries({ queryKey: notificationKeys.all })
    })

    connection.on(
      'TypingIndicator',
      (payload?: { ticketId?: string; isTyping?: boolean }) => {
        if (!payload?.ticketId) return
        setTypingUsers((prev) => ({
          ...prev,
          [payload.ticketId!]: Boolean(payload.isTyping),
        }))
      },
    )

    connection.onreconnected(() => {
      void queryClient.invalidateQueries({ queryKey: ['support', 'tickets'] })
      void queryClient.invalidateQueries({ queryKey: notificationKeys.all })
      const currentTicketId = activeTicketRef.current
      if (currentTicketId) {
        void connection.invoke('SubscribeTicket', currentTicketId).catch(() => {})
        void supportApi
          .syncTicket(currentTicketId, lastSyncUtcRef.current)
          .then(() => {
            lastSyncUtcRef.current = new Date().toISOString()
            void queryClient.invalidateQueries({
              queryKey: supportKeys.messages(currentTicketId),
            })
            void queryClient.invalidateQueries({
              queryKey: supportKeys.ticketDetail(currentTicketId),
            })
          })
          .catch(() => {})
      }
    })

    connection
      .start()
      .then(() => {
        const currentTicketId = activeTicketRef.current
        if (currentTicketId) {
          void connection
            .invoke('SubscribeTicket', currentTicketId)
            .catch(() => {})
        }
      })
      .catch(() => {
        // Fallback gracefully when SignalR is temporarily unavailable
      })

    connectionRef.current = connection

    return () => {
      connectionRef.current = null
      void connection.stop()
    }
  }, [accessToken, queryClient])

  useEffect(() => {
    const conn = connectionRef.current
    if (
      !conn ||
      !activeTicketId ||
      conn.state !== signalR.HubConnectionState.Connected
    ) {
      return
    }
    void conn.invoke('SubscribeTicket', activeTicketId).catch(() => {})
    return () => {
      if (conn.state === signalR.HubConnectionState.Connected) {
        void conn.invoke('UnsubscribeTicket', activeTicketId).catch(() => {})
      }
    }
  }, [activeTicketId])

  const sendTyping = (
    ticketId: string,
    isTyping: boolean,
    isInternalNote = false,
  ) => {
    const conn = connectionRef.current
    if (conn && conn.state === signalR.HubConnectionState.Connected) {
      void conn
        .invoke('SendTyping', ticketId, isInternalNote, isTyping)
        .catch(() => {})
    }
  }

  return {
    isTicketTyping: activeTicketId ? Boolean(typingUsers[activeTicketId]) : false,
    sendTyping,
  }
}
