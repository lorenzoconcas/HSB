<template>
  <AppShell>
    <section class="grid gap-4 md:grid-cols-2 xl:grid-cols-4">
      <StatCard label="Products" :value="summary?.totalProducts ?? '—'" hint="Catalog currently loaded" :icon="Boxes" />
      <StatCard label="Customers" :value="summary?.totalCustomers ?? '—'" hint="Accounts tracked in CRM" :icon="Users" />
      <StatCard label="Orders" :value="summary?.totalOrders ?? '—'" hint="Operational order volume" :icon="ShoppingCart" />
      <StatCard label="Monthly revenue" :value="money(summary?.revenueMonth ?? 0)" hint="Completed and active orders" :icon="Wallet" />
    </section>

    <section class="mt-6 grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,1.15fr)_minmax(0,0.85fr)]">
      <article class="panel p-5">
        <div class="flex items-center justify-between">
          <div>
            <p class="eyebrow">Last 7 days</p>
            <h3 class="panel-title">Sales trend</h3>
          </div>
          <span class="badge">{{ summary?.ordersToday ?? 0 }} orders today</span>
        </div>

        <div class="mt-6 flex h-64 items-end gap-1.5 sm:gap-3">
          <div v-for="point in sales" :key="point.label" class="flex min-w-0 flex-1 flex-col items-center gap-3" :title="`${point.label}: ${money(point.value)}`">
            <div class="flex w-full items-end justify-center rounded-t-lg bg-linear-to-b from-accent to-accent/40" :style="{ height: `${Math.max(16, point.value * scale)}px` }"></div>
            <div class="text-center">
              <p class="hidden text-sm font-semibold sm:block">{{ money(point.value) }}</p>
              <p class="secondary-text">{{ point.label }}</p>
            </div>
          </div>
        </div>
      </article>

      <article class="panel p-5">
        <div class="flex items-center justify-between">
          <div>
            <p class="eyebrow">Attention</p>
            <h3 class="panel-title">Low stock</h3>
          </div>
          <span class="badge tone-warn">{{ summary?.lowStockItems ?? 0 }} items</span>
        </div>

        <div class="mt-4 space-y-3">
          <article v-for="product in lowStock" :key="product.id" class="tile">
            <div class="flex items-center justify-between gap-4">
              <div>
                <p class="primary-text">{{ product.name }}</p>
                <p class="text-sm text-muted">{{ product.category }} · {{ product.sku }}</p>
              </div>
              <span class="badge tone-bad">{{ product.stockQuantity }} left</span>
            </div>
          </article>
        </div>
      </article>
    </section>

    <section class="mt-6 grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,1fr)_380px]">
      <article class="panel overflow-hidden">
        <div class="panel-header">
          <p class="eyebrow">Operations</p>
          <h3 class="panel-title">Recent orders</h3>
        </div>
        <div class="table-scroll">
          <table class="table">
            <thead>
              <tr>
                <th>Order</th>
                <th>Customer</th>
                <th>Total</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              <tr v-for="order in recentOrders" :key="order.id">
                <td>
                  <p class="primary-text">{{ order.orderNumber }}</p>
                  <p class="secondary-text">{{ shortDate(order.createdAtUtc) }}</p>
                </td>
                <td>{{ order.customerName }}</td>
                <td class="font-medium">{{ money(order.total) }}</td>
                <td><StatusBadge :value="order.status" /></td>
              </tr>
            </tbody>
          </table>
        </div>
      </article>

      <article class="panel p-5">
        <p class="eyebrow">Activity</p>
        <h3 class="panel-title">Recent audit trail</h3>
        <div class="mt-4 space-y-3">
          <article v-for="event in activity" :key="event.id" class="tile">
            <p class="font-mono text-xs font-medium text-accent">{{ event.type }}</p>
            <p class="primary-text mt-1">{{ event.title }}</p>
            <p class="mt-2 text-sm text-muted">{{ event.description }}</p>
            <p class="secondary-text mt-3">{{ event.createdBy }} · {{ shortDate(event.createdAtUtc) }}</p>
          </article>
        </div>
      </article>
    </section>
  </AppShell>
</template>

<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { Boxes, ShoppingCart, Users, Wallet } from '@lucide/vue'
import AppShell from '@/layouts/AppShell.vue'
import StatCard from '@/components/StatCard.vue'
import StatusBadge from '@/components/StatusBadge.vue'
import { api } from '@/api/backoffice'
import type { AuditEvent, DashboardSummary, MetricPoint, OrderRecord, Product } from '@/lib/types'
import { money, shortDate } from '@/lib/format'

const summary = ref<DashboardSummary | null>(null)
const sales = ref<MetricPoint[]>([])
const lowStock = ref<Product[]>([])
const recentOrders = ref<OrderRecord[]>([])
const activity = ref<AuditEvent[]>([])

const scale = computed(() => {
  const max = Math.max(...sales.value.map((item) => item.value), 1)
  return 220 / max
})

onMounted(async () => {
  summary.value = await api.dashboardSummary()
  sales.value = await api.dashboardSales()
  lowStock.value = await api.dashboardLowStock()
  recentOrders.value = await api.dashboardRecentOrders()
  activity.value = (await api.dashboardActivity()).items
})
</script>
