<template>
  <AppShell>
    <section class="grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,1.15fr)_minmax(0,0.85fr)]">
      <article class="panel overflow-hidden">
        <div class="panel-header">
          <div class="flex flex-col gap-4 lg:flex-row lg:items-end lg:justify-between">
            <div>
              <p class="eyebrow">Catalog</p>
              <h3 class="panel-title">Products</h3>
            </div>
            <div class="grid gap-3 md:grid-cols-3">
              <input v-model="search" class="input" placeholder="Search name or SKU" />
              <select v-model="category" class="input">
                <option value="">All categories</option>
                <option v-for="item in categories" :key="item" :value="item">{{ item }}</option>
              </select>
              <label class="input flex items-center gap-2">
                <input v-model="lowStockOnly" type="checkbox" />
                Low stock only
              </label>
            </div>
          </div>
        </div>

        <div class="table-scroll">
          <table class="table">
            <thead>
              <tr>
                <th>Product</th>
                <th>Category</th>
                <th>Price</th>
                <th>Stock</th>
                <th>Status</th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="product in products"
                :key="product.id"
                class="selectable"
                @click="selectProduct(product)"
              >
                <td>
                  <div class="flex items-center gap-3">
                    <img
                      v-if="product.imageUrl"
                      :src="product.imageUrl"
                      :alt="product.name"
                      class="h-12 w-12 rounded-xl object-cover"
                    />
                    <div v-else class="flex h-12 w-12 items-center justify-center rounded-xl border border-line bg-subtle text-xs font-semibold text-muted">IMG</div>
                    <div>
                      <p class="primary-text">{{ product.name }}</p>
                      <p class="secondary-text">{{ product.sku }}</p>
                    </div>
                  </div>
                </td>
                <td>{{ product.category }}</td>
                <td class="font-medium">{{ money(product.price) }}</td>
                <td>
                  <span class="badge" :class="product.stockQuantity <= product.reorderLevel ? 'tone-bad' : 'tone-ok'">
                    {{ product.stockQuantity }} / reorder {{ product.reorderLevel }}
                  </span>
                </td>
                <td>
                  <span class="badge" :class="product.isActive ? '' : 'tone-warn'">
                    {{ product.isActive ? 'Active' : 'Inactive' }}
                  </span>
                </td>
              </tr>
            </tbody>
          </table>
        </div>
      </article>

      <article class="panel p-5">
        <div class="flex items-center justify-between">
          <div>
            <p class="eyebrow">Editor</p>
            <h3 class="panel-title">{{ selectedProductId ? 'Update product' : 'Create product' }}</h3>
          </div>
          <button class="btn" @click="resetForm">Reset</button>
        </div>

        <form class="mt-5 space-y-4" @submit.prevent="submit">
          <div class="grid gap-4 md:grid-cols-2">
            <div>
              <label class="field-label">SKU</label>
              <input v-model="form.sku" class="input" />
            </div>
            <div>
              <label class="field-label">Category</label>
              <input v-model="form.category" class="input" />
            </div>
          </div>
          <div>
            <label class="field-label">Name</label>
            <input v-model="form.name" class="input" />
          </div>
          <div>
            <label class="field-label">Description</label>
            <textarea v-model="form.description" class="input min-h-24"></textarea>
          </div>
          <div class="grid gap-4 md:grid-cols-3">
            <div>
              <label class="field-label">Price</label>
              <input v-model.number="form.price" class="input" type="number" min="0" step="0.01" />
            </div>
            <div>
              <label class="field-label">Stock</label>
              <input v-model.number="form.stockQuantity" class="input" type="number" min="0" />
            </div>
            <div>
              <label class="field-label">Reorder level</label>
              <input v-model.number="form.reorderLevel" class="input" type="number" min="0" />
            </div>
          </div>
          <label class="flex items-center gap-2 text-sm">
            <input v-model="form.isActive" type="checkbox" />
            Active
          </label>
          <p v-if="error" class="alert" role="alert">{{ error }}</p>
          <div class="flex flex-wrap gap-3">
            <button class="btn btn-primary" type="submit">{{ selectedProductId ? 'Save changes' : 'Create product' }}</button>
            <button v-if="selectedProductId" class="btn" type="button" @click="adjustStock(1)">+1 stock</button>
            <button v-if="selectedProductId" class="btn" type="button" @click="adjustStock(-1)">-1 stock</button>
          </div>
        </form>

        <div v-if="selectedProductId" class="mt-6 border-t border-line pt-5">
          <p class="primary-text text-sm">Product image</p>
          <input class="file-input mt-3" type="file" accept="image/*" @change="uploadImage" />
        </div>
      </article>
    </section>
  </AppShell>
</template>

<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import AppShell from '@/layouts/AppShell.vue'
import { api } from '@/api/backoffice'
import { money } from '@/lib/format'
import type { Product } from '@/lib/types'

const products = ref<Product[]>([])
const categories = ref<string[]>([])
const selectedProductId = ref('')
const search = ref('')
const category = ref('')
const lowStockOnly = ref(false)
const error = ref('')

const emptyForm = (): Product => ({
  id: '',
  sku: '',
  name: '',
  description: '',
  category: '',
  price: 0,
  stockQuantity: 0,
  reorderLevel: 0,
  isActive: true,
  imageUrl: '',
  createdAtUtc: '',
  updatedAtUtc: '',
})

const form = ref<Product>(emptyForm())

async function load() {
  const query = new URLSearchParams()
  if (search.value) query.set('search', search.value)
  if (category.value) query.set('category', category.value)
  if (lowStockOnly.value) query.set('lowStockOnly', 'true')

  const data = await api.listProducts(query.toString() ? `/?${query.toString()}` : '')
  products.value = data.result.items
  categories.value = data.categories
}

function resetForm() {
  selectedProductId.value = ''
  form.value = emptyForm()
  error.value = ''
}

function selectProduct(product: Product) {
  selectedProductId.value = product.id
  form.value = { ...product }
}

async function submit() {
  error.value = ''
  try {
    if (selectedProductId.value) {
      await api.updateProduct(selectedProductId.value, form.value)
    } else {
      await api.createProduct(form.value)
    }

    await load()
    resetForm()
  } catch (err) {
    error.value = err instanceof Error ? err.message : 'Unable to save product'
  }
}

async function adjustStock(quantityDelta: number) {
  if (!selectedProductId.value) return
  const updated = await api.updateProductStock(selectedProductId.value, quantityDelta)
  form.value.stockQuantity = updated.stockQuantity
  await load()
}

async function uploadImage(event: Event) {
  const file = (event.target as HTMLInputElement).files?.[0]
  if (!file || !selectedProductId.value) return
  await api.uploadProductImage(selectedProductId.value, file)
  await load()
}

watch([search, category, lowStockOnly], load)
onMounted(load)
</script>
