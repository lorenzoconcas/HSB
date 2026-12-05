<template>
  <AppShell>
    <section class="grid grid-cols-1 gap-6 lg:grid-cols-2">
      <article class="panel p-5">
        <p class="eyebrow">Runtime</p>
        <h3 class="panel-title">Security posture</h3>
        <div class="mt-5 space-y-3 text-sm text-muted">
          <div class="tile">Middleware pipeline enabled with request id, timing and login throttling.</div>
          <div class="tile">Security headers, request validation and token-bucket rate limiting are active.</div>
          <div class="tile">WebSocket notifications require a valid bearer token session.</div>
        </div>
      </article>

      <article class="panel p-5">
        <p class="eyebrow">Profile</p>
        <h3 class="panel-title">{{ authStore.user?.fullName }}</h3>
        <p class="mt-2 text-sm text-muted">{{ authStore.user?.username }}</p>
        <div class="mt-5 flex flex-wrap gap-2">
          <span v-for="role in authStore.roles" :key="role" class="badge tone-accent">{{ role }}</span>
        </div>
      </article>
    </section>
  </AppShell>
</template>

<script setup lang="ts">
import AppShell from '@/layouts/AppShell.vue'
import { useAuthStore } from '@/stores/auth'

const authStore = useAuthStore()
</script>
