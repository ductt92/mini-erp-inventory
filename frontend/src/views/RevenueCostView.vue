<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { ElMessage } from 'element-plus'
import BarChart from '@/components/BarChart.vue'
import { http, errorMessage } from '@/api/http'
import { money, pct, short } from '@/api/types'

const y = new Date().getFullYear()
const range = ref<[string, string]>([`${y}-01-01`, new Date().toISOString().slice(0, 10)])
const groupBy = ref('month')
const data = ref<any>(null)
const loading = ref(false)
async function load() {
  loading.value = true
  try { data.value = (await http.get('/analytics/revenue-cost', { params: { from: range.value[0], to: range.value[1], groupBy: groupBy.value } })).data }
  catch (e) { ElMessage.error(errorMessage(e)) } finally { loading.value = false }
}
onMounted(load)
const groups = [{ v: 'month', t: 'Theo tháng' }, { v: 'customer', t: 'Theo khách hàng' }, { v: 'product', t: 'Theo sản phẩm' }, { v: 'category', t: 'Theo nhóm hàng' }]
const chart = computed(() => (data.value?.rows ?? []).slice(0, groupBy.value === 'month' ? 24 : 12).map((r: any) => ({ label: r.label, value: r.grossProfit })))
const summary = () => data.value ? ['Tổng cộng', String(data.value.total.orders), String(data.value.total.quantity), money(data.value.total.revenue),
  money(data.value.total.cost), money(data.value.total.grossProfit), pct(data.value.total.marginPercent)] : []
</script>

<template>
  <div class="stack">
    <div class="page-card">
      <div class="toolbar">
        <el-date-picker v-model="range" type="daterange" value-format="YYYY-MM-DD" :clearable="false" style="width: 250px" @change="load" />
        <el-radio-group v-model="groupBy" @change="load">
          <el-radio-button v-for="g in groups" :key="g.v" :value="g.v">{{ g.t }}</el-radio-button>
        </el-radio-group>
        <p class="note" style="margin: 0; flex: 1 1 260px">Đơn đã giao trong kỳ. Doanh thu chưa VAT (phí theo đơn tách dòng riêng khi xem theo sản phẩm); giá vốn = bình quân gia quyền lúc xuất.</p>
      </div>
      <div class="table-wrap"><el-table v-loading="loading" :data="data?.rows ?? []" show-summary :summary-method="summary" max-height="520">
        <el-table-column prop="label" label="Nhóm" min-width="240"><template #default="{ row }"><span class="cell-strong">{{ row.label }}</span></template></el-table-column>
        <el-table-column prop="orders" label="Số đơn" width="90" align="right" />
        <el-table-column prop="quantity" label="SL" width="90" align="right" />
        <el-table-column label="Doanh thu" width="160" align="right"><template #default="{ row }"><span class="num">{{ money(row.revenue) }}</span></template></el-table-column>
        <el-table-column label="Giá vốn" width="160" align="right"><template #default="{ row }"><span class="num">{{ money(row.cost) }}</span></template></el-table-column>
        <el-table-column label="Lãi gộp" width="160" align="right"><template #default="{ row }"><span class="num cell-strong" :class="{ neg: row.grossProfit < 0 }">{{ money(row.grossProfit) }}</span></template></el-table-column>
        <el-table-column label="Biên" width="90" align="right"><template #default="{ row }"><span class="num" :class="{ neg: row.marginPercent < 10 }">{{ pct(row.marginPercent) }}</span></template></el-table-column>
      </el-table></div>
    </div>
    <section v-if="chart.length" class="card">
      <h2 class="card__title">Lãi gộp {{ groups.find((g) => g.v === groupBy)?.t.toLowerCase() }}</h2>
      <p class="card__sub">{{ groupBy === 'month' ? 'Theo thứ tự thời gian' : '12 nhóm lãi nhiều nhất' }}</p>
      <BarChart :data="chart" :direction="groupBy === 'month' ? 'v' : 'h'" :format="short" label="Lãi gộp theo nhóm" />
    </section>
  </div>
</template>
