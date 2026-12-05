<template>
  <article class="panel p-5">
    <div class="flex items-start justify-between gap-3">
      <p class="eyebrow">{{ label }}</p>
      <div class="badge tone-accent !rounded-lg !p-2">
        <component :is="icon" class="h-4 w-4" />
      </div>
    </div>
    <p class="mt-1 font-display text-3xl font-extrabold">{{ value }}</p>
    <p v-if="hint" class="mt-1 text-sm text-muted">{{ hint }}</p>
  </article>
</template>

<script setup lang="ts">
import type { Component } from 'vue'

defineProps<{
  label: string
  value: string | number
  hint?: string
  icon: Component
}>()
</script>
