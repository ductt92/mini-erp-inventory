<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { http } from '@/api/http'
import { date, money } from '@/api/types'

const asOf = ref(new Date().toISOString().slice(0, 10))
const rows = ref<any[]>([])
const loading = ref(false)
async function load() {
  loading.value = true
  try { rows.value = (await http.get('/reports/supplier-debt', { params: { asOf: asOf.value + 'T23:59:59' } })).data }
  finally { loading.value = false }
}
onMounted(load)
const sum = (k: string) => rows.value.reduce((s, r) => s + r[k], 0)
const summary = computed(() => ['Tổng', '', money(sum('totalPurchased')), money(sum('totalPaid')), money(sum('balance')), money(sum('overdueAmount')), ''])
</script>

<template>
  <div class="page-card">
    <div class="toolbar">
      <span>Tính đến ngày</span>
      <el-date-picker v-model="asOf" value-format="YYYY-MM-DD" @change="load" />
      <el-text type="info">Dữ liệu từ stored procedure <code>sp_GetSupplierDebt</code>: đã nhập kho − đã chi; quá hạn theo hạn nợ của từng NCC.</el-text>
    </div>
    <el-table v-loading="loading" :data="rows" border stripe show-summary :summary-method="() => summary">
      <el-table-column prop="supplierCode" label="Mã" width="100" />
      <el-table-column prop="supplierName" label="Nhà cung cấp" min-width="240" />
      <el-table-column label="Đã mua" width="170" align="right"><template #default="{ row }">{{ money(row.totalPurchased) }}</template></el-table-column>
      <el-table-column label="Đã trả" width="170" align="right"><template #default="{ row }">{{ money(row.totalPaid) }}</template></el-table-column>
      <el-table-column label="Còn nợ" width="170" align="right"><template #default="{ row }"><b>{{ money(row.balance) }}</b></template></el-table-column>
      <el-table-column label="Quá hạn" width="170" align="right">
        <template #default="{ row }"><span :style="{ color: row.overdueAmount > 0 ? '#dc2626' : undefined }">{{ money(row.overdueAmount) }}</span></template>
      </el-table-column>
      <el-table-column label="Nhập gần nhất" width="130"><template #default="{ row }">{{ date(row.lastReceiptDate) }}</template></el-table-column>
    </el-table>
  </div>
</template>
