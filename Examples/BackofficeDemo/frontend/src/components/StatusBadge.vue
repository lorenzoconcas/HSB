<template>
  <span class="badge" :class="tone">{{ value }}</span>
</template>

<script setup lang="ts">
import { computed } from 'vue'

const props = defineProps<{ value: string }>()

const tone = computed(() => {
  switch (props.value.toLowerCase()) {
    case 'confirmed':
    case 'completed':
      return 'tone-ok'
    case 'packed':
    case 'shipped':
      return 'tone-info'
    case 'cancelled':
      return 'tone-bad'
    default:
      return 'tone-warn'
  }
})
</script>
