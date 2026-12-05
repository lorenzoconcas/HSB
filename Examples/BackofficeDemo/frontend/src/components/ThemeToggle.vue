<template>
  <button class="btn btn-small aspect-square !p-2" type="button" :title="label" :aria-label="label" @click="toggle">
    <component :is="dark ? Sun : Moon" class="h-4 w-4" />
  </button>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import { Moon, Sun } from '@lucide/vue'

// the initial theme is applied by index.html; the choice is shared with the HSB site when served from the same origin
const dark = ref(document.documentElement.classList.contains('dark'))
const label = computed(() => (dark.value ? 'Switch to the light theme' : 'Switch to the dark theme'))

function toggle() {
  dark.value = !dark.value
  document.documentElement.classList.toggle('dark', dark.value)
  localStorage.theme = dark.value ? 'dark' : 'light'
}
</script>
