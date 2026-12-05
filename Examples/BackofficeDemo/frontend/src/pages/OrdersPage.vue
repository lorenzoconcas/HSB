<template>
  <AppShell>
    <section class="grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,1.1fr)_minmax(0,0.9fr)]">
      <article class="panel overflow-hidden">
        <div class="panel-header">
          <div class="flex flex-col gap-4 lg:flex-row lg:items-end lg:justify-between">
            <div>
              <p class="eyebrow">Operations</p>
              <h3 class="panel-title">Orders</h3>
            </div>
            <div class="grid gap-3 md:grid-cols-2">
              <input v-model="search" class="input" placeholder="Search order or customer" />
              <select v-model="status" class="input">
                <option value="">All statuses</option>
                <option v-for="item in statuses" :key="item" :value="item">{{ item }}</option>
              </select>
            </div>
          </div>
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
              <tr
                v-for="order in orders"
                :key="order.id"
                class="selectable"
                @click="selectOrder(order)"
              >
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
        <div class="flex items-center justify-between">
          <div>
            <p class="eyebrow">Composer</p>
            <h3 class="panel-title">{{ selectedOrder ? 'Manage selected order' : 'Create order' }}</h3>
          </div>
          <button class="btn" @click="resetForm">Reset</button>
        </div>

        <div v-if="selectedOrder" class="mt-5 space-y-4">
          <p v-if="error" class="alert" role="alert">{{ error }}</p>
          <div class="tile">
            <p class="primary-text text-sm">{{ selectedOrder.orderNumber }}</p>
            <p class="mt-1 text-sm text-muted">{{ selectedOrder.customerName }} · {{ money(selectedOrder.total) }}</p>
          </div>
          <div>
            <label class="field-label">Update status</label>
            <select v-model="statusForm" class="input">
              <option v-for="item in statuses" :key="item" :value="item">{{ item }}</option>
            </select>
          </div>
          <div class="flex flex-wrap gap-3">
            <button class="btn btn-primary" @click="saveStatus">Save status</button>
            <button class="btn" @click="exportCsv">Export CSV</button>
          </div>
          <div class="border-t border-line pt-5">
            <p class="primary-text text-sm">Attachment</p>
            <input class="file-input mt-3" type="file" @change="uploadAttachment" />
          </div>
        </div>

        <form v-else class="mt-5 space-y-4" @submit.prevent="submitOrder">
          <div>
            <label class="field-label">Customer</label>
            <select v-model="orderForm.customerId" class="input">
              <option value="">Select customer</option>
              <option v-for="customer in customers" :key="customer.id" :value="customer.id">{{ customer.name }}</option>
            </select>
          </div>
          <div class="space-y-3">
            <div v-for="(item, index) in orderForm.items" :key="index" class="grid gap-3 md:grid-cols-[1fr_120px_auto]">
              <select v-model="item.productId" class="input">
                <option value="">Select product</option>
                <option v-for="product in products" :key="product.id" :value="product.id">{{ product.name }}</option>
              </select>
              <input v-model.number="item.quantity" class="input" type="number" min="1" />
              <button class="btn" type="button" @click="removeItem(index)">Remove</button>
            </div>
          </div>
          <button class="btn" type="button" @click="addItem">Add line</button>
          <div>
            <label class="field-label">Discount</label>
            <input v-model.number="orderForm.discount" class="input" type="number" min="0" step="0.01" />
          </div>
          <div>
            <label class="field-label">Notes</label>
            <textarea v-model="orderForm.notes" class="input min-h-24"></textarea>
          </div>
          <p v-if="error" class="alert" role="alert">{{ error }}</p>
          <button class="btn btn-primary" type="submit">Create order</button>
        </form>
      </article>
    </section>
  </AppShell>
</template>

<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import AppShell from '@/layouts/AppShell.vue'
import StatusBadge from '@/components/StatusBadge.vue'
import { api } from '@/api/backoffice'
import { money, shortDate } from '@/lib/format'
import type { Customer, OrderRecord, Product } from '@/lib/types'

const orders = ref<OrderRecord[]>([])
const customers = ref<Customer[]>([])
const products = ref<Product[]>([])
const selectedOrder = ref<OrderRecord | null>(null)
const statusForm = ref('Confirmed')
const search = ref('')
const status = ref('')
const error = ref('')

const statuses = ['Draft', 'Confirmed', 'Packed', 'Shipped', 'Completed', 'Cancelled']

const orderForm = ref({
  customerId: '',
  discount: 0,
  notes: '',
  items: [{ productId: '', quantity: 1 }],
})

async function load() {
  const query = new URLSearchParams()
  if (search.value) query.set('search', search.value)
  if (status.value) query.set('status', status.value)
  orders.value = (await api.listOrders(query.toString() ? `/?${query.toString()}` : '')).items
}

async function loadAux() {
  customers.value = (await api.listCustomers()).items
  products.value = (await api.listProducts()).result.items
}

function addItem() {
  orderForm.value.items.push({ productId: '', quantity: 1 })
}

function removeItem(index: number) {
  orderForm.value.items.splice(index, 1)
}

function resetForm() {
  selectedOrder.value = null
  statusForm.value = 'Confirmed'
  orderForm.value = {
    customerId: '',
    discount: 0,
    notes: '',
    items: [{ productId: '', quantity: 1 }],
  }
  error.value = ''
}

function selectOrder(order: OrderRecord) {
  selectedOrder.value = order
  statusForm.value = order.status
}

async function submitOrder() {
  error.value = ''
  try {
    await api.createOrder(orderForm.value)
    await load()
    resetForm()
  } catch (err) {
    error.value = err instanceof Error ? err.message : 'Unable to create order'
  }
}

async function saveStatus() {
  if (!selectedOrder.value) return
  await api.updateOrderStatus(selectedOrder.value.id, statusForm.value)
  await load()
}

async function exportCsv() {
  error.value = ''
  try {
    await api.exportOrdersCsv()
  } catch (err) {
    error.value = err instanceof Error ? err.message : 'Unable to export the orders'
  }
}

async function uploadAttachment(event: Event) {
  if (!selectedOrder.value) return
  const file = (event.target as HTMLInputElement).files?.[0]
  if (!file) return
  await api.uploadOrderAttachment(selectedOrder.value.id, file)
  await load()
}

watch([search, status], load)
onMounted(async () => {
  await Promise.all([load(), loadAux()])
})
</script>
