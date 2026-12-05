<template>
  <AppShell>
    <section class="grid grid-cols-1 gap-6 xl:grid-cols-[minmax(0,1.15fr)_minmax(0,0.85fr)]">
      <article class="panel overflow-hidden">
        <div class="panel-header">
          <div class="flex flex-col gap-4 lg:flex-row lg:items-end lg:justify-between">
            <div>
              <p class="eyebrow">CRM</p>
              <h3 class="panel-title">Customers</h3>
            </div>
            <input v-model="search" class="input max-w-sm" placeholder="Search name, email or code" />
          </div>
        </div>

        <div class="table-scroll">
          <table class="table">
            <thead>
              <tr>
                <th>Customer</th>
                <th>Contact</th>
                <th>City</th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="customer in customers"
                :key="customer.id"
                class="selectable"
                @click="selectCustomer(customer)"
              >
                <td>
                  <p class="primary-text">{{ customer.name }}</p>
                  <p class="secondary-text">{{ customer.code }}</p>
                </td>
                <td>
                  <p class="text-text">{{ customer.email }}</p>
                  <p class="secondary-text">{{ customer.phone }}</p>
                </td>
                <td>{{ customer.city }}, {{ customer.country }}</td>
              </tr>
            </tbody>
          </table>
        </div>
      </article>

      <article class="panel p-5">
        <div class="flex items-center justify-between">
          <div>
            <p class="eyebrow">Editor</p>
            <h3 class="panel-title">{{ selectedCustomerId ? 'Update customer' : 'Create customer' }}</h3>
          </div>
          <button class="btn" @click="resetForm">Reset</button>
        </div>

        <form class="mt-5 space-y-4" @submit.prevent="submit">
          <div>
            <label class="field-label">Name</label>
            <input v-model="form.name" class="input" />
          </div>
          <div class="grid gap-4 md:grid-cols-2">
            <div>
              <label class="field-label">Email</label>
              <input v-model="form.email" class="input" />
            </div>
            <div>
              <label class="field-label">Phone</label>
              <input v-model="form.phone" class="input" />
            </div>
          </div>
          <div class="grid gap-4 md:grid-cols-2">
            <div>
              <label class="field-label">VAT number</label>
              <input v-model="form.vatNumber" class="input" />
            </div>
            <div>
              <label class="field-label">City</label>
              <input v-model="form.city" class="input" />
            </div>
          </div>
          <div>
            <label class="field-label">Country</label>
            <input v-model="form.country" class="input" />
          </div>
          <div>
            <label class="field-label">Notes</label>
            <textarea v-model="form.notes" class="input min-h-24"></textarea>
          </div>
          <p v-if="error" class="alert" role="alert">{{ error }}</p>
          <button class="btn btn-primary" type="submit">{{ selectedCustomerId ? 'Save changes' : 'Create customer' }}</button>
        </form>
      </article>
    </section>
  </AppShell>
</template>

<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import AppShell from '@/layouts/AppShell.vue'
import { api } from '@/api/backoffice'
import type { Customer } from '@/lib/types'

const customers = ref<Customer[]>([])
const search = ref('')
const selectedCustomerId = ref('')
const error = ref('')

const emptyForm = (): Customer => ({
  id: '',
  code: '',
  name: '',
  email: '',
  phone: '',
  vatNumber: '',
  city: '',
  country: '',
  notes: '',
  createdAtUtc: '',
})

const form = ref<Customer>(emptyForm())

async function load() {
  const query = search.value ? `/?search=${encodeURIComponent(search.value)}` : ''
  const result = await api.listCustomers(query)
  customers.value = result.items
}

function selectCustomer(customer: Customer) {
  selectedCustomerId.value = customer.id
  form.value = { ...customer }
}

function resetForm() {
  selectedCustomerId.value = ''
  form.value = emptyForm()
  error.value = ''
}

async function submit() {
  error.value = ''
  try {
    if (selectedCustomerId.value) {
      await api.updateCustomer(selectedCustomerId.value, form.value)
    } else {
      await api.createCustomer(form.value)
    }

    await load()
    resetForm()
  } catch (err) {
    error.value = err instanceof Error ? err.message : 'Unable to save customer'
  }
}

watch(search, load)
onMounted(load)
</script>
