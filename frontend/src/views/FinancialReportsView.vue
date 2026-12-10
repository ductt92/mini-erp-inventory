<script setup lang="ts">
import { onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { amount, money, pct } from '@/api/types'

const router = useRouter()
const tab = ref('tb')
const y = new Date().getFullYear()
const range = ref<[string, string]>([`${y}-01-01`, new Date().toISOString().slice(0, 10)])
const tb = ref<any>(null)
const is = ref<any>(null)
const loading = ref(false)
async function load() {
  loading.value = true
  try {
    const params = { from: range.value[0], to: range.value[1] }
    const [a, b] = await Promise.all([http.get('/accounting/trial-balance', { params }), http.get('/accounting/income-statement', { params })])
    tb.value = a.data
    is.value = b.data
  } catch (e) { ElMessage.error(errorMessage(e)) } finally { loading.value = false }
}
onMounted(load)
const presets = [
  { label: 'Tháng này', r: (): [string, string] => [new Date(y, new Date().getMonth(), 1, 12).toISOString().slice(0, 10), new Date().toISOString().slice(0, 10)] },
  { label: 'Năm nay', r: (): [string, string] => [`${y}-01-01`, new Date().toISOString().slice(0, 10)] },
  { label: `Năm ${y - 1}`, r: (): [string, string] => [`${y - 1}-01-01`, `${y - 1}-12-31`] },
  { label: `Năm ${y - 2}`, r: (): [string, string] => [`${y - 2}-01-01`, `${y - 2}-12-31`] }
]
const tbSummary = () => tb.value ? ['', 'Tổng cộng', ...['openingDebit', 'openingCredit', 'periodDebit', 'periodCredit', 'closingDebit', 'closingCredit'].map((k) => amount(tb.value.total[k]))] : []
</script>

<template>
  <div class="page-card tabs-card">
    <div class="toolbar">
      <el-date-picker v-model="range" type="daterange" value-format="YYYY-MM-DD" :clearable="false" style="width: 250px" @change="load" />
      <el-button v-for="p in presets" :key="p.label" size="small" @click="range = p.r(); load()">{{ p.label }}</el-button>
    </div>
    <el-tabs v-model="tab" v-loading="loading">
      <el-tab-pane label="Bảng cân đối phát sinh" name="tb">
        <template v-if="tb">
          <el-alert :type="tb.total.periodDebit === tb.total.periodCredit ? 'success' : 'error'" :closable="false" show-icon style="margin-bottom: 12px"
            :title="tb.total.periodDebit === tb.total.periodCredit ? `Cân: tổng phát sinh Nợ = Có = ${money(tb.total.periodDebit)}` : 'Lệch: tổng Nợ khác tổng Có'" />
          <div class="table-wrap"><el-table :data="tb.rows" size="small" border show-summary :summary-method="tbSummary" :row-class-name="({ row }: any) => (row.isParent ? 'is-parent' : '')"
                    @row-click="(r: any) => !r.isParent && router.push({ path: '/accounting/ledger', query: { account: r.code } })">
            <el-table-column prop="code" label="TK" width="80" />
            <el-table-column prop="name" label="Tên tài khoản" min-width="230" />
            <el-table-column label="Số dư đầu kỳ" align="center">
              <el-table-column label="Nợ" width="135" align="right"><template #default="{ row }"><span class="num">{{ amount(row.openingDebit) }}</span></template></el-table-column>
              <el-table-column label="Có" width="135" align="right"><template #default="{ row }"><span class="num">{{ amount(row.openingCredit) }}</span></template></el-table-column>
            </el-table-column>
            <el-table-column label="Phát sinh trong kỳ" align="center">
              <el-table-column label="Nợ" width="135" align="right"><template #default="{ row }"><span class="num">{{ amount(row.periodDebit) }}</span></template></el-table-column>
              <el-table-column label="Có" width="135" align="right"><template #default="{ row }"><span class="num">{{ amount(row.periodCredit) }}</span></template></el-table-column>
            </el-table-column>
            <el-table-column label="Số dư cuối kỳ" align="center">
              <el-table-column label="Nợ" width="135" align="right"><template #default="{ row }"><span class="num cell-strong">{{ amount(row.closingDebit) }}</span></template></el-table-column>
              <el-table-column label="Có" width="135" align="right"><template #default="{ row }"><span class="num cell-strong">{{ amount(row.closingCredit) }}</span></template></el-table-column>
            </el-table-column>
          </el-table></div>
          <p class="note" style="margin-top: 8px">Bấm một dòng để mở sổ cái tài khoản đó.</p>

          <template v-if="tb.reconciliations.length">
            <h3 class="section-title" style="margin-top: 20px">Đối chiếu sổ cái với sổ chi tiết</h3>
            <div class="table-wrap"><el-table :data="tb.reconciliations" size="small">
              <el-table-column prop="name" label="Nội dung" min-width="300" />
              <el-table-column label="Sổ cái" width="160" align="right"><template #default="{ row }"><span class="num">{{ money(row.ledgerBalance) }}</span></template></el-table-column>
              <el-table-column label="Sổ chi tiết" width="160" align="right"><template #default="{ row }"><span class="num">{{ money(row.subledgerBalance) }}</span></template></el-table-column>
              <el-table-column label="Chênh lệch" width="130" align="right">
                <template #default="{ row }"><span class="num" :class="Math.abs(row.difference) < 1 ? 'pos' : Math.abs(row.difference) < 1000 ? '' : 'neg'">{{ money(row.difference) }}</span></template>
              </el-table-column>
              <el-table-column prop="note" label="Ghi chú" min-width="240"><template #default="{ row }"><span class="cell-sub">{{ row.note }}</span></template></el-table-column>
            </el-table></div>
          </template>
          <p v-else class="note" style="margin-top: 14px">Đối chiếu với sổ chi tiết chỉ hiện khi kỳ báo cáo kết thúc ở hôm nay (sổ chi tiết là số hiện tại).</p>
        </template>
      </el-tab-pane>
      <el-tab-pane label="Kết quả kinh doanh" name="is">
        <div v-if="is" class="is">
          <div v-for="l in is.lines" :key="l.name" class="is__row" :class="{ 'is__total': l.isTotal }">
            <span class="is__code">{{ l.code }}</span><span>{{ l.name }}</span>
            <b class="num" :class="{ neg: l.amount < 0 }">{{ money(l.amount) }}</b>
          </div>
          <p class="note" style="margin-top: 12px">Biên lãi gộp: <b>{{ pct(is.grossMargin) }}</b>. Doanh thu gồm phí theo đơn, chưa gồm VAT; giá vốn theo bình quân gia quyền tại thời điểm xuất.</p>
        </div>
      </el-tab-pane>
    </el-tabs>
  </div>
</template>

<style scoped>
:deep(.is-parent td){background:var(--paper-2,#f6f3ee);font-weight:600}
:deep(.el-table__row){cursor:pointer}
.is{max-width:720px}
.is__row{display:grid;grid-template-columns:60px 1fr auto;gap:12px;padding:10px 4px;border-bottom:1px solid var(--line);font-size:14.5px}
.is__code{color:var(--muted);font-variant-numeric:tabular-nums}
.is__total{font-weight:700;background:color-mix(in srgb,var(--jade) 6%,transparent)}
</style>
