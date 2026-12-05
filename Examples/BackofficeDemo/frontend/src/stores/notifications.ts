import { defineStore } from 'pinia'
import type { NotificationEnvelope } from '@/lib/types'

export const useNotificationsStore = defineStore('notifications', {
  state: () => ({
    connected: false,
    items: [] as NotificationEnvelope[],
    socket: null as WebSocket | null,
  }),
  actions: {
    connect(token: string) {
      if (!token || this.socket) {
        return
      }

      const protocol = window.location.protocol === 'https:' ? 'wss:' : 'ws:'
      const socket = new WebSocket(`${protocol}//${window.location.host}/ws/notifications?token=${encodeURIComponent(token)}`)

      socket.onopen = () => {
        this.connected = true
      }

      socket.onclose = () => {
        this.connected = false
        this.socket = null
      }

      socket.onerror = () => {
        this.connected = false
      }

      socket.onmessage = (event) => {
        try {
          const message = JSON.parse(event.data) as NotificationEnvelope
          this.items.unshift(message)
          this.items = this.items.slice(0, 50)
        } catch {
          // ignored
        }
      }

      this.socket = socket
    },
    disconnect() {
      if (this.socket) {
        // closing takes a moment: without this, its late onclose would forget the socket opened in the meantime
        this.socket.onopen = this.socket.onclose = this.socket.onerror = this.socket.onmessage = null
        this.socket.close()
      }
      this.socket = null
      this.connected = false
    },
  },
})
