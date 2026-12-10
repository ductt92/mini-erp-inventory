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
const customerOptions = () => lookups.customers.map((c) => ({ label: `${c.code} · ${c.name}`, value: c.id }))
const page = ref<InstanceType<typeof CrudPage>>()
const open = ref(false)
const allocText = (_: any, r: any) => r.allocations.map((a: any) => `${a.salesOrderCode} (${money(a.amount)})`).join(', ')
</script>

<template>
  <CrudPage ref="page" endpoint="/customer-receipts" entity-name="phiếu thu"
    :can-create="false" :can-edit="false" :can-delete="auth.can('finance')"
    :defaults="{}" :fields="[]"
    :filters="[{ prop: 'customerId', label: 'Khách hàng', options: customerOptions }]"
    :columns="[
      { prop: 'code', label: 'Số phiếu', width: 130, sortable: true },
      { prop: 'customerName', label: 'Khách hàng', minWidth: 230, sortable: true },
      { prop: 'receivedAt', label: 'Ngày thu', width: 110, sortable: true, format: date },
      { prop: 'amount', label: 'Số tiền', width: 150, align: 'right', sortable: true, format: money },
      { prop: 'method', label: 'Hình thức', width: 120 },
      { prop: 'allocations', label: 'Phân bổ vào đơn bán', minWidth: 260, format: allocText },
      { prop: 'note', label: 'Ghi chú', minWidth: 180 }
    ]">
    <template #toolbar>
      <el-button v-if="auth.can('finance')" type="primary" icon="Plus" @click="open = true">Lập phiếu thu</el-button>
    </template>
  </CrudPage>
  <AllocationDialog v-model="open" title="Lập phiếu thu khách hàng" party-label="Khách hàng" party-key="customerId" date-key="receivedAt"
    :parties="customerOptions()" open-endpoint="/customer-receipts/open-invoices" save-endpoint="/customer-receipts"
    @saved="page?.load()" />
</template>
