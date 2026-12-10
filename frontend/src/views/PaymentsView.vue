<script setup lang="ts">
import { onMounted, ref } from 'vue'
import CrudPage from '@/components/CrudPage.vue'
import AllocationDialog from '@/components/AllocationDialog.vue'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'
import { date, money } from '@/api/types'

const auth = useAuthStore()
const lookups = useLookupStore()
onMounted(() => lookups.load())
const supplierOptions = () => lookups.suppliers.map((s) => ({ label: s.name, value: s.id }))
const page = ref<InstanceType<typeof CrudPage>>()
const open = ref(false)
const allocText = (_: any, r: any) => r.allocations.map((a: any) => `${a.receiptCode} (${money(a.amount)})`).join(', ')
</script>

<template>
  <CrudPage ref="page" endpoint="/supplier-payments" entity-name="phiếu chi"
    :can-create="false" :can-edit="false" :can-delete="auth.can('finance')"
    :defaults="{}" :fields="[]"
    :filters="[{ prop: 'supplierId', label: 'Nhà cung cấp', options: supplierOptions }]"
    :columns="[
      { prop: 'code', label: 'Số phiếu', width: 130, sortable: true },
      { prop: 'supplierName', label: 'Nhà cung cấp', minWidth: 220, sortable: true },
      { prop: 'paidAt', label: 'Ngày chi', width: 110, sortable: true, format: date },
      { prop: 'amount', label: 'Số tiền', width: 150, align: 'right', sortable: true, format: money },
      { prop: 'method', label: 'Hình thức', width: 120 },
      { prop: 'allocations', label: 'Phân bổ vào phiếu nhập', minWidth: 260, format: allocText },
      { prop: 'note', label: 'Ghi chú', minWidth: 180 }
    ]">
    <template #toolbar>
      <el-button v-if="auth.can('finance')" type="primary" icon="Plus" @click="open = true">Lập phiếu chi</el-button>
    </template>
  </CrudPage>
  <AllocationDialog v-model="open" title="Lập phiếu chi nhà cung cấp" party-label="Nhà cung cấp" party-key="supplierId" date-key="paidAt"
    :parties="supplierOptions()" open-endpoint="/supplier-payments/open-receipts" save-endpoint="/supplier-payments"
    @saved="page?.load()" />
</template>
