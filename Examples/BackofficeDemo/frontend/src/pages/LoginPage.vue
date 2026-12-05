<template>
  <div class="dotted flex min-h-screen flex-col">
    <div class="flex justify-end p-4">
      <ThemeToggle />
    </div>

    <div class="flex flex-1 items-center justify-center px-4 pb-8">
      <section class="panel w-full max-w-md overflow-hidden shadow-xl">
        <div class="glow flex flex-col items-center px-8 pb-5 pt-8 text-center">
          <img src="@/assets/logo.svg" alt="HSB" class="logo-glow h-28 w-28" />
          <p class="eyebrow mt-3">Backoffice demo</p>
          <h1 class="mt-2 text-3xl font-extrabold">Sign in</h1>
          <p class="mt-2 max-w-sm text-sm leading-6 text-muted">
            A compact operational workspace showcasing middleware, auth, uploads, and live updates.
          </p>
        </div>

        <div class="px-8 pb-8">
          <form class="space-y-4" @submit.prevent="submit">
            <div>
              <label class="field-label" for="username">Username</label>
              <input id="username" v-model="username" class="input" autocomplete="username" placeholder="admin" />
            </div>
            <div>
              <label class="field-label" for="password">Password</label>
              <input id="password" v-model="password" class="input" type="password" autocomplete="current-password" placeholder="admin123" />
            </div>
            <p v-if="error" class="alert" role="alert">{{ error }}</p>
            <button class="btn btn-primary w-full py-2.5" :disabled="authStore.loading">
              {{ authStore.loading ? 'Signing in…' : 'Login' }}
            </button>
          </form>

          <div class="mt-6">
            <p class="eyebrow">Demo accounts</p>
            <div class="mt-3 space-y-2">
              <button
                v-for="account in accounts"
                :key="account"
                type="button"
                class="btn w-full justify-between font-normal"
                @click="use(account)"
              >
                <span class="font-mono text-xs">{{ account }} / {{ account }}123</span>
                <span class="badge tone-accent">{{ account }}</span>
              </button>
            </div>
          </div>
        </div>
      </section>
    </div>

    <SiteFooter />
  </div>
</template>

<script setup lang="ts">
import { ref } from 'vue'
import { useRouter } from 'vue-router'
import SiteFooter from '@/components/SiteFooter.vue'
import ThemeToggle from '@/components/ThemeToggle.vue'
import { useAuthStore } from '@/stores/auth'

const authStore = useAuthStore()
const router = useRouter()

const username = ref('admin')
const password = ref('admin123')
const error = ref('')

// each demo account has its role as name
const accounts = ['admin', 'manager', 'operator']

function use(account: string) {
  username.value = account
  password.value = `${account}123`
}

async function submit() {
  error.value = ''
  try {
    await authStore.login(username.value, password.value)
    await router.push({ name: 'dashboard' })
  } catch (err) {
    error.value = err instanceof Error ? err.message : 'Unable to login'
  }
}
</script>
