<script setup lang="ts">
import { onMounted } from 'vue'
import CrudPage from '@/components/CrudPage.vue'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'
import { money } from '@/api/types'

const auth = useAuthStore()
const lookups = useLookupStore()
onMounted(() => lookups.load())
const skuRule = { pattern: /^[A-Za-z0-9_-]+$/, message: 'Chỉ gồm chữ, số, - và _', trigger: 'blur' }
const categoryOptions = () => lookups.categories.map((c) => ({ label: c.name, value: c.id }))
const activeOptions = () => [{ label: 'Đang kinh doanh', value: true }, { label: 'Ngừng', value: false }]
</script>

<template>
  <CrudPage endpoint="/products" entity-name="sản phẩm" @changed="lookups.load(true)"
    :can-create="auth.can('masterDataWrite')" :can-edit="auth.can('masterDataWrite')" :can-delete="auth.can('masterDataDelete')"
    :defaults="{ sku: '', name: '', categoryId: null, unit: 'cái', costPrice: 0, salePrice: 0, reorderLevel: 0, isActive: true, vatRate: 10 }"
    :filters="[{ prop: 'categoryId', label: 'Danh mục', options: categoryOptions }, { prop: 'isActive', label: 'Trạng thái', options: activeOptions }]"
    :columns="[
      { prop: 'sku', label: 'SKU', width: 110, sortable: true },
      { prop: 'name', label: 'Tên sản phẩm', minWidth: 220, sortable: true },
      { prop: 'categoryName', label: 'Danh mục', width: 160, sortable: true },
      { prop: 'unit', label: 'ĐVT', width: 70 },
      { prop: 'costPrice', label: 'Giá vốn BQ', width: 140, align: 'right', sortable: true, format: money },
      { prop: 'salePrice', label: 'Giá niêm yết', width: 140, align: 'right', sortable: true, format: money },
      { prop: 'vatRate', label: 'VAT', width: 70, align: 'right', format: (v: number) => `${v}%` },
      { prop: 'totalQuantity', label: 'Tồn', width: 90, align: 'right', sortable: true },
      { prop: 'isActive', label: 'TT', width: 110, tag: (r: any) => r.totalQuantity <= r.reorderLevel ? { text: 'Sắp hết', type: 'danger' } : r.isActive ? { text: 'Kinh doanh', type: 'success' } : { text: 'Ngừng', type: 'info' } }
    ]"
    :fields="[
      { prop: 'sku', label: 'SKU', required: true, rules: [skuRule] },
      { prop: 'name', label: 'Tên sản phẩm', required: true },
      { prop: 'categoryId', label: 'Danh mục', type: 'select', required: true, options: categoryOptions },
      { prop: 'unit', label: 'Đơn vị tính', required: true },
      { prop: 'costPrice', label: 'Giá vốn ban đầu', type: 'number', placeholder: 'Chỉ sửa được khi chưa có giao dịch kho' },
      { prop: 'salePrice', label: 'Giá niêm yết', type: 'number' },
      { prop: 'vatRate', label: 'Thuế suất GTGT', type: 'select', options: () => [0, 5, 8, 10].map((v) => ({ label: `${v}%`, value: v })) },
      { prop: 'reorderLevel', label: 'Ngưỡng tồn tối thiểu', type: 'number' },
      { prop: 'isActive', label: 'Đang kinh doanh', type: 'switch' }
    ]" />
</template>
