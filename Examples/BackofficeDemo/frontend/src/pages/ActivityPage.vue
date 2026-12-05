<template>
  <AppShell>
    <section class="panel p-5">
      <div class="flex items-center justify-between">
        <div>
          <p class="eyebrow">Audit trail</p>
          <h3 class="panel-title">Operational feed</h3>
        </div>
        <button class="btn" @click="load">Refresh</button>
      </div>

      <div class="mt-5 grid gap-4 lg:grid-cols-2">
        <article v-for="event in events" :key="event.id" class="tile">
          <div class="flex items-center justify-between gap-4">
            <p class="font-mono text-xs font-medium text-accent">{{ event.type }}</p>
            <p class="secondary-text">{{ shortDate(event.createdAtUtc) }}</p>
          </div>
          <h4 class="primary-text mt-2">{{ event.title }}</h4>
          <p class="mt-2 text-sm text-muted">{{ event.description }}</p>
          <p class="secondary-text mt-4">by {{ event.createdBy }}</p>
        </article>
      </div>
    </section>
  </AppShell>
</template>

<script setup lang="ts">
import { onMounted, ref } from 'vue'
import AppShell from '@/layouts/AppShell.vue'
import { api } from '@/api/backoffice'
import { shortDate } from '@/lib/format'
import type { AuditEvent } from '@/lib/types'

const events = ref<AuditEvent[]>([])

async function load() {
  events.value = (await api.activity()).items
}

onMounted(load)
</script>
