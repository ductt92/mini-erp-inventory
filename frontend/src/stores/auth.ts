import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { http } from '@/api/http'
import type { CurrentUser, Role } from '@/api/types'

/** Quyền ở FE trùng với policy ở API (MiniErp.Api/Extensions/Policies.cs). */
const policies = {
  masterDataWrite: ['Admin', 'Manager', 'Staff'],
  masterDataDelete: ['Admin', 'Manager'],
  purchasing: ['Admin', 'Manager', 'Staff'],
  sales: ['Admin', 'Manager', 'Staff'],
  approver: ['Admin', 'Manager'],
  stockOperator: ['Admin', 'Warehouse'],
  finance: ['Admin', 'Manager'],
  admin: ['Admin']
} satisfies Record<string, Role[]>
export type Policy = keyof typeof policies

export const useAuthStore = defineStore('auth', () => {
  const token = ref<string | null>(localStorage.getItem('token'))
  const user = ref<CurrentUser | null>(JSON.parse(localStorage.getItem('user') || 'null'))
  const isLoggedIn = computed(() => !!token.value)

  async function login(username: string, password: string) {
    // máy chủ demo (gói miễn phí) ngủ khi vắng khách, lần gọi đầu có thể mất gần một phút
    const { data } = await http.post('/auth/login', { username, password }, { timeout: 90000 })
    token.value = data.accessToken
    user.value = data.user
    localStorage.setItem('token', data.accessToken)
    localStorage.setItem('user', JSON.stringify(data.user))
  }

  function logout() {
    token.value = null
    user.value = null
    localStorage.removeItem('token')
    localStorage.removeItem('user')
  }

  const can = (policy: Policy) => !!user.value && (policies[policy] as Role[]).includes(user.value.role)

  return { token, user, isLoggedIn, login, logout, can }
})
