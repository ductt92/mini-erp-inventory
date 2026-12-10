<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import AgingTable from '@/components/AgingTable.vue'
import { http } from '@/api/http'
import { date, money } from '@/api/types'

const tab = ref('summary')
const rows = ref<any[]>([])
const loading = ref(false)
onMounted(async () => {
  loading.value = true
  try { rows.value = (await http.get('/analytics/customer-debt')).data } finally { loading.value = false }
})
const sum = (k: string) => rows.value.reduce((s, r) => s + (r[k] ?? 0), 0)
const summary = computed(() => ['Tổng', '', money(sum('totalSold')), money(sum('totalReceived')), money(sum('balance')), money(sum('overdueAmount')), '', ''])
const used = (r: any) => (r.creditLimit ? Math.min(100, Math.round((r.balance / r.creditLimit) * 100)) : 0)
</script>

<template>
  <div class="page-card tabs-card">
    <el-tabs v-model="tab">
      <el-tab-pane label="Theo khách hàng" name="summary">
        <p class="note" style="margin: 0 0 12px">Đã giao (tổng thanh toán gồm VAT) − đã thu. Đơn mới bị chặn ở bước xác nhận nếu vượt hạn mức hoặc khách đang có nợ quá hạn.</p>
        <div class="table-wrap"><el-table v-loading="loading" :data="rows" show-summary :summary-method="() => summary">
          <el-table-column prop="customerCode" label="Mã" width="90" />
          <el-table-column label="Khách hàng" min-width="240">
            <template #default="{ row }"><span class="cell-strong">{{ row.customerName }}</span><span class="cell-sub">{{ row.priceLevel ?? 'Giá niêm yết' }}</span></template>
          </el-table-column>
          <el-table-column label="Đã bán" width="150" align="right"><template #default="{ row }"><span class="num">{{ money(row.totalSold) }}</span></template></el-table-column>
          <el-table-column label="Đã thu" width="150" align="right"><template #default="{ row }"><span class="num">{{ money(row.totalReceived) }}</span></template></el-table-column>
          <el-table-column label="Còn phải thu" width="150" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.balance) }}</span></template></el-table-column>
          <el-table-column label="Quá hạn" width="140" align="right">
            <template #default="{ row }"><span class="num" :class="{ neg: row.overdueAmount > 0 }">{{ row.overdueAmount ? money(row.overdueAmount) : '' }}</span></template>
          </el-table-column>
          <el-table-column label="Hạn mức đã dùng" width="190">
            <template #default="{ row }">
              <template v-if="row.creditLimit">
                <el-progress :percentage="used(row)" :stroke-width="6" :status="used(row) >= 100 ? 'exception' : used(row) >= 80 ? 'warning' : undefined" />
                <span class="cell-sub">còn {{ money(row.availableCredit) }} / {{ money(row.creditLimit) }}</span>
              </template>
              <span v-else class="cell-sub">Không giới hạn</span>
            </template>
          </el-table-column>
          <el-table-column label="Giao gần nhất" width="120"><template #default="{ row }">{{ date(row.lastDeliveryDate) }}</template></el-table-column>
        </el-table></div>
      </el-tab-pane>
      <el-tab-pane label="Tuổi nợ" name="aging" lazy>
        <p class="note" style="margin: 0 0 12px">Phần chưa thu của từng đơn đã giao theo số ngày quá hạn. Khớp số dư TK 131 trên bảng cân đối.</p>
        <AgingTable kind="receivable" />
      </el-tab-pane>
    </el-tabs>
  </div>
</template>
