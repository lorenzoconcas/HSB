<template>
  <AppShell>
    <section class="grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,1fr)_380px]">
      <div class="space-y-6">
        <article class="panel overflow-hidden">
          <div class="panel-header">
            <p class="eyebrow">Warehouse</p>
            <h3 class="panel-title">Low stock watchlist</h3>
          </div>
          <div class="table-scroll">
            <table class="table">
              <thead>
                <tr>
                  <th>Product</th>
                  <th>Stock</th>
                  <th>Reorder</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="product in lowStock" :key="product.id">
                  <td>
                    <p class="primary-text">{{ product.name }}</p>
                    <p class="secondary-text">{{ product.category }}</p>
                  </td>
                  <td>
                    <span class="badge tone-bad">{{ product.stockQuantity }}</span>
                  </td>
                  <td>{{ product.reorderLevel }}</td>
                </tr>
              </tbody>
            </table>
          </div>
        </article>

        <article class="panel overflow-hidden">
          <div class="panel-header">
            <p class="eyebrow">Audit</p>
            <h3 class="panel-title">Inventory adjustments</h3>
          </div>
          <div class="table-scroll">
            <table class="table">
              <thead>
                <tr>
                  <th>Product</th>
                  <th>Type</th>
                  <th>Delta</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="adjustment in adjustments" :key="adjustment.id">
                  <td>
                    <p class="primary-text">{{ adjustment.productName }}</p>
                    <p class="secondary-text">{{ shortDate(adjustment.createdAtUtc) }}</p>
                  </td>
                  <td>{{ adjustment.type }}</td>
                  <td>
                    <span class="badge" :class="adjustment.quantityDelta >= 0 ? 'tone-ok' : 'tone-warn'">
                      {{ adjustment.quantityDelta }}
                    </span>
                  </td>
                </tr>
              </tbody>
            </table>
          </div>
        </article>
      </div>

      <article class="panel p-5">
        <p class="eyebrow">Movement</p>
        <h3 class="panel-title">New adjustment</h3>
        <form class="mt-5 space-y-4" @submit.prevent="submit">
          <div>
            <label class="field-label">Product</label>
            <select v-model="form.productId" class="input">
              <option value="">Select product</option>
              <option v-for="product in products" :key="product.id" :value="product.id">{{ product.name }}</option>
            </select>
          </div>
          <div>
            <label class="field-label">Type</label>
            <select v-model="form.type" class="input">
              <option value="Restock">Restock</option>
              <option value="Correction">Correction</option>
              <option value="Damage">Damage</option>
              <option value="ManualDecrease">Manual decrease</option>
            </select>
          </div>
          <div>
            <label class="field-label">Quantity delta</label>
            <input v-model.number="form.quantityDelta" class="input" type="number" />
          </div>
          <div>
            <label class="field-label">Reason</label>
            <textarea v-model="form.reason" class="input min-h-24"></textarea>
          </div>
          <p v-if="error" class="alert" role="alert">{{ error }}</p>
          <button class="btn btn-primary" type="submit">Save adjustment</button>
        </form>
      </article>
    </section>
  </AppShell>
</template>

<script setup lang="ts">
import { onMounted, ref } from 'vue'
import AppShell from '@/layouts/AppShell.vue'
import { api } from '@/api/backoffice'
import { shortDate } from '@/lib/format'
import type { InventoryAdjustment, Product } from '@/lib/types'

const lowStock = ref<Product[]>([])
const products = ref<Product[]>([])
const adjustments = ref<InventoryAdjustment[]>([])
const error = ref('')
const form = ref({
  productId: '',
  type: 'Restock',
  quantityDelta: 1,
  reason: '',
})

async function load() {
  ;[lowStock.value, adjustments.value] = await Promise.all([
    api.inventoryLowStock(),
    api.inventoryAdjustments(),
  ])
  products.value = (await api.listProducts()).result.items
}

async function submit() {
  error.value = ''
  try {
    await api.createAdjustment(form.value)
    form.value = { productId: '', type: 'Restock', quantityDelta: 1, reason: '' }
    await load()
  } catch (err) {
    error.value = err instanceof Error ? err.message : 'Unable to create adjustment'
  }
}

onMounted(load)
</script>
