<script setup lang="ts">
import { onMounted } from 'vue'
import CrudPage from '@/components/CrudPage.vue'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'
import { date, money } from '@/api/types'

const auth = useAuthStore()
const lookups = useLookupStore()
onMounted(() => lookups.load())
const supplierOptions = () => lookups.suppliers.map((s) => ({ label: s.name, value: s.id }))
const methodOptions = () => ['Chuyển khoản', 'Tiền mặt', 'Bù trừ công nợ'].map((m) => ({ label: m, value: m }))
const amountRule = { type: 'number', min: 1, message: 'Số tiền phải lớn hơn 0', trigger: 'blur' }
</script>

<template>
  <CrudPage endpoint="/supplier-payments" entity-name="phiếu chi"
    :can-create="auth.can('finance')" :can-edit="auth.can('finance')" :can-delete="auth.can('finance')"
    :defaults="{ supplierId: null, amount: 0, paidAt: new Date().toISOString().slice(0, 10), method: 'Chuyển khoản', note: '' }"
    :filters="[{ prop: 'supplierId', label: 'Nhà cung cấp', options: supplierOptions }]"
    :to-payload="(f: any) => ({ supplierId: f.supplierId, amount: f.amount, paidAt: f.paidAt, method: f.method, note: f.note })"
    :columns="[
      { prop: 'code', label: 'Số phiếu', width: 140, sortable: true },
      { prop: 'supplierName', label: 'Nhà cung cấp', minWidth: 240, sortable: true },
      { prop: 'paidAt', label: 'Ngày chi', width: 120, sortable: true, format: date },
      { prop: 'amount', label: 'Số tiền', width: 160, align: 'right', sortable: true, format: money },
      { prop: 'method', label: 'Hình thức', width: 140 },
      { prop: 'note', label: 'Ghi chú', minWidth: 200 }
    ]"
    :fields="[
      { prop: 'supplierId', label: 'Nhà cung cấp', type: 'select', required: true, options: supplierOptions },
      { prop: 'amount', label: 'Số tiền', type: 'number', required: true, rules: [amountRule] },
      { prop: 'paidAt', label: 'Ngày chi', type: 'date', required: true },
      { prop: 'method', label: 'Hình thức', type: 'select', options: methodOptions },
      { prop: 'note', label: 'Ghi chú', type: 'textarea' }
    ]" />
</template>
