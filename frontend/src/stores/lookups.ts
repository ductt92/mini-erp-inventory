import { defineStore } from 'pinia'
import { ref } from 'vue'
import { http } from '@/api/http'
import type { Lookup } from '@/api/types'

/** Danh mục dùng chung cho dropdown, tải 1 lần và làm mới khi dữ liệu gốc thay đổi. */
export const useLookupStore = defineStore('lookups', () => {
  const categories = ref<Lookup[]>([])
  const suppliers = ref<Lookup[]>([])
  const warehouses = ref<Lookup[]>([])
  const products = ref<Lookup[]>([])

  async function load(force = false) {
    if (!force && products.value.length) return
    const [c, s, w, p] = await Promise.all([
      http.get('/categories', { params: { pageSize: 200 } }),
      http.get('/suppliers', { params: { pageSize: 200, isActive: true } }),
      http.get('/warehouses', { params: { pageSize: 200, isActive: true } }),
      http.get('/products/lookup')
    ])
    categories.value = c.data.items
    suppliers.value = s.data.items
    warehouses.value = w.data.items
    products.value = p.data
  }

  return { categories, suppliers, warehouses, products, load }
})
