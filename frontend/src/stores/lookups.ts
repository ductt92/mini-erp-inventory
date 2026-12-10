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
  const customers = ref<Lookup[]>([])
  const priceLevels = ref<Lookup[]>([])

  async function load(force = false) {
    if (!force && products.value.length) return
    const [c, s, w, p, cu, pl] = await Promise.all([
      http.get('/categories', { params: { pageSize: 200 } }),
      http.get('/suppliers', { params: { pageSize: 200, isActive: true } }),
      http.get('/warehouses', { params: { pageSize: 200, isActive: true } }),
      http.get('/products/lookup'),
      http.get('/customers', { params: { pageSize: 200, isActive: true, sortBy: 'code' } }),
      http.get('/price-levels', { params: { pageSize: 50 } })
    ])
    categories.value = c.data.items
    suppliers.value = s.data.items
    warehouses.value = w.data.items
    products.value = p.data
    customers.value = cu.data.items
    priceLevels.value = pl.data.items
  }

  return { categories, suppliers, warehouses, products, customers, priceLevels, load }
})
