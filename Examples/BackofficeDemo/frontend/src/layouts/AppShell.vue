<template>
  <div class="flex min-h-screen">
    <aside class="sticky top-0 hidden h-screen w-64 shrink-0 flex-col border-r border-line bg-surface p-4 lg:flex">
      <div class="flex items-center gap-3 px-1">
        <img src="@/assets/logo.svg" alt="" class="h-12 w-12" />
        <div>
          <p class="font-display text-lg font-extrabold leading-tight">HSB</p>
          <p class="text-xs text-muted">Backoffice demo</p>
        </div>
      </div>

      <nav class="mt-6 space-y-1">
        <RouterLink v-for="item in navItems" :key="item.name" :to="{ name: item.name }" class="nav-link">
          <component :is="item.icon" class="h-4 w-4" />
          <span>{{ item.label }}</span>
        </RouterLink>
      </nav>

      <div class="tile mt-auto">
        <p class="eyebrow">Session</p>
        <p class="mt-2 font-display font-bold">{{ authStore.user?.fullName }}</p>
        <div class="mt-2 flex flex-wrap gap-1">
          <span v-for="role in authStore.roles" :key="role" class="badge tone-accent">{{ role }}</span>
        </div>
      </div>
    </aside>

    <div class="flex min-w-0 flex-1 flex-col">
      <header class="sticky top-0 z-10 border-b border-line bg-bg/85 backdrop-blur">
        <div class="flex flex-wrap items-center justify-between gap-3 px-4 py-3 sm:px-6">
          <div class="flex items-center gap-3">
            <img src="@/assets/logo.svg" alt="HSB" class="h-9 w-9 lg:hidden" />
            <h1 class="text-xl font-extrabold">{{ pageTitle }}</h1>
          </div>

          <div class="flex flex-wrap items-center gap-2">
            <span class="badge" :class="notifications.connected ? 'tone-ok' : 'tone-warn'">
              <span class="h-1.5 w-1.5 rounded-full bg-current"></span>
              {{ notifications.connected ? 'Live' : 'Reconnecting' }}
            </span>
            <button class="btn btn-small" type="button" @click="refreshPage"><RefreshCw class="h-3.5 w-3.5" />Refresh</button>
            <ThemeToggle />
            <button class="btn btn-primary btn-small" type="button" @click="logout"><LogOut class="h-3.5 w-3.5" />Logout</button>
          </div>
        </div>

        <nav class="flex gap-1 overflow-x-auto px-3 pb-2 lg:hidden">
          <RouterLink v-for="item in navItems" :key="item.name" :to="{ name: item.name }" class="nav-link">
            <component :is="item.icon" class="h-4 w-4" />
            <span>{{ item.label }}</span>
          </RouterLink>
        </nav>
      </header>

      <div class="grid flex-1 grid-cols-1 content-start gap-6 p-4 sm:p-6 2xl:grid-cols-[minmax(0,1fr)_300px]">
        <main class="min-w-0">
          <slot />
        </main>

        <aside class="grid grid-cols-1 content-start gap-6 md:grid-cols-2 2xl:grid-cols-1">
          <section class="panel p-5">
            <div class="flex items-center justify-between">
              <div>
                <p class="eyebrow">Live feed</p>
                <h3 class="panel-title">Notifications</h3>
              </div>
              <button class="btn btn-small" type="button" @click="pingSocket">Ping</button>
            </div>

            <div class="mt-4 space-y-2">
              <article v-for="item in notifications.items.slice(0, 8)" :key="`${item.type}-${item.timestampUtc}`" class="tile !p-3">
                <p class="font-mono text-xs font-medium text-accent">{{ item.type }}</p>
                <p class="secondary-text mt-1">{{ shortDate(item.timestampUtc) }}</p>
              </article>
              <p v-if="notifications.items.length === 0" class="empty">
                No events yet. Notifications appear when orders, products, or inventory records change.
              </p>
            </div>
          </section>

          <section class="panel p-5">
            <p class="eyebrow">Shortcuts</p>
            <div class="mt-4 grid gap-2">
              <RouterLink class="btn justify-start" :to="{ name: 'products' }">Create product</RouterLink>
              <RouterLink class="btn justify-start" :to="{ name: 'orders' }">Create order</RouterLink>
              <RouterLink class="btn justify-start" :to="{ name: 'inventory' }">Log adjustment</RouterLink>
              <a class="btn justify-start" href="/swagger/index.html" target="_blank">API reference</a>
            </div>
          </section>
        </aside>
      </div>

      <SiteFooter />
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, onUnmounted, type Component } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { Activity, Boxes, LayoutDashboard, LogOut, PackageCheck, RefreshCw, Settings, ShoppingCart, Users } from '@lucide/vue'
import SiteFooter from '@/components/SiteFooter.vue'
import ThemeToggle from '@/components/ThemeToggle.vue'
import { useAuthStore } from '@/stores/auth'
import { useNotificationsStore } from '@/stores/notifications'
import { shortDate } from '@/lib/format'

const authStore = useAuthStore()
const notifications = useNotificationsStore()
const route = useRoute()
const router = useRouter()

const navItems: { label: string; name: string; icon: Component }[] = [
  { label: 'Dashboard', name: 'dashboard', icon: LayoutDashboard },
  { label: 'Products', name: 'products', icon: Boxes },
  { label: 'Customers', name: 'customers', icon: Users },
  { label: 'Orders', name: 'orders', icon: ShoppingCart },
  { label: 'Inventory', name: 'inventory', icon: PackageCheck },
  { label: 'Activity', name: 'activity', icon: Activity },
  { label: 'Settings', name: 'settings', icon: Settings },
]

const pageTitle = computed(() => navItems.find((item) => item.name === route.name)?.label ?? 'Backoffice')

function refreshPage() {
  router.go(0)
}

async function logout() {
  notifications.disconnect()
  await authStore.logout()
  await router.push({ name: 'login' })
}

function pingSocket() {
  notifications.socket?.send('ping')
}

onMounted(() => {
  if (authStore.token) {
    notifications.connect(authStore.token)
  }
})

onUnmounted(() => {
  notifications.disconnect()
})
</script>
