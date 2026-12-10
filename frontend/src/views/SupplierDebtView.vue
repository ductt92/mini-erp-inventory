<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import AgingTable from '@/components/AgingTable.vue'
import { http } from '@/api/http'
import { date, money } from '@/api/types'

const tab = ref('summary')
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
  <div class="page-card tabs-card">
    <el-tabs v-model="tab">
      <el-tab-pane label="Theo nhà cung cấp" name="summary">
        <div class="toolbar">
          <span class="toolbar__label">Tính đến ngày</span>
          <el-date-picker v-model="asOf" value-format="YYYY-MM-DD" @change="load" />
          <p class="note" style="margin: 0; flex: 1 1 280px">Stored procedure <code>sp_GetSupplierDebt</code>: tổng phiếu nhập − tổng phiếu chi; quá hạn là phần chưa trả của các phiếu nhập đã qua hạn.</p>
        </div>
        <div class="table-wrap"><el-table v-loading="loading" :data="rows" show-summary :summary-method="() => summary">
          <el-table-column prop="supplierCode" label="Mã" width="100" />
          <el-table-column prop="supplierName" label="Nhà cung cấp" min-width="220">
            <template #default="{ row }"><span class="cell-strong">{{ row.supplierName }}</span></template>
          </el-table-column>
          <el-table-column label="Đã nhập" width="150" align="right"><template #default="{ row }"><span class="num">{{ money(row.totalPurchased) }}</span></template></el-table-column>
          <el-table-column label="Đã trả" width="150" align="right"><template #default="{ row }"><span class="num">{{ money(row.totalPaid) }}</span></template></el-table-column>
          <el-table-column label="Còn nợ" width="150" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.balance) }}</span></template></el-table-column>
          <el-table-column label="Quá hạn" width="150" align="right">
            <template #default="{ row }"><span class="num" :class="{ neg: row.overdueAmount > 0 }">{{ money(row.overdueAmount) }}</span></template>
          </el-table-column>
          <el-table-column label="Nhập gần nhất" width="130"><template #default="{ row }">{{ date(row.lastReceiptDate) }}</template></el-table-column>
        </el-table></div>
      </el-tab-pane>
      <el-tab-pane label="Tuổi nợ" name="aging" lazy>
        <p class="note" style="margin: 0 0 12px">Phần còn nợ của từng phiếu nhập, xếp theo số ngày quá hạn. Khớp số dư TK 331 trên bảng cân đối.</p>
        <AgingTable kind="payable" />
      </el-tab-pane>
    </el-tabs>
  </div>
</template>
