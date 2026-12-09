<script setup lang="ts">
import CrudPage from '@/components/CrudPage.vue'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'

const auth = useAuthStore()
const lookups = useLookupStore()
const codeRule = { pattern: /^[A-Za-z0-9_-]+$/, message: 'Chỉ gồm chữ, số, - và _', trigger: 'blur' }
</script>

<template>
  <CrudPage endpoint="/warehouses" entity-name="kho" @changed="lookups.load(true)"
    :can-create="auth.can('masterDataWrite')" :can-edit="auth.can('masterDataWrite')" :can-delete="auth.can('masterDataDelete')"
    :defaults="{ code: '', name: '', address: '', isActive: true }"
    :columns="[
      { prop: 'code', label: 'Mã', width: 110, sortable: true },
      { prop: 'name', label: 'Tên kho', minWidth: 200, sortable: true },
      { prop: 'address', label: 'Địa chỉ', minWidth: 220 },
      { prop: 'totalQuantity', label: 'Tổng tồn', width: 120, align: 'right', sortable: true, format: (v: number) => v.toLocaleString('vi-VN') },
      { prop: 'isActive', label: 'Trạng thái', width: 120, tag: (r: any) => r.isActive ? { text: 'Hoạt động', type: 'success' } : { text: 'Ngừng', type: 'info' } }
    ]"
    :fields="[
      { prop: 'code', label: 'Mã', required: true, rules: [codeRule] },
      { prop: 'name', label: 'Tên kho', required: true },
      { prop: 'address', label: 'Địa chỉ', type: 'textarea' },
      { prop: 'isActive', label: 'Hoạt động', type: 'switch' }
    ]" />
</template>
