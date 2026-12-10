<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { http } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { money, poStatusText, short as shortMoney, type PoStatus } from '@/api/types'
import BarChart from '@/components/BarChart.vue'

const auth = useAuthStore()
const s = ref<any>(null)
const lowStock = ref<any[]>([])
const daily = ref<{ date: string; count: number }[]>([])

const valuation = ref<any[]>([])
const orders = ref<any[]>([])
const debt = ref<any[]>([])
const sales = ref<any>(null)

onMounted(async () => {
  const [a, b, v, po] = await Promise.all([
    http.get('/reports/dashboard'), http.get('/reports/low-stock'), http.get('/reports/inventory-valuation'),
    http.get('/purchase-orders', { params: { page: 1, pageSize: 200, sortBy: 'orderDate', sortDesc: true } })
  ])
  s.value = a.data
  sales.value = (await http.get('/analytics/sales-summary')).data
  lowStock.value = b.data
  valuation.value = v.data
  orders.value = po.data.items
  if (auth.can('finance')) debt.value = (await http.get('/reports/supplier-debt')).data
  if (auth.can('approver')) daily.value = (await http.get('/audit-logs/stats', { params: { days: 14 } })).data.byDay
})
/** Tiền rút gọn cho nhãn biểu đồ: 1,2 tỷ / 350 tr / 12 k. */
const short = shortMoney
const sumBy = (rows: any[], key: (r: any) => string, val: (r: any) => number) => {
  const m = new Map<string, number>()
  for (const r of rows) m.set(key(r), (m.get(key(r)) ?? 0) + val(r))
  return [...m].map(([label, value]) => ({ label, value })).sort((x, y) => y.value - x.value)
}
const top = (rows: { label: string; value: number }[], n: number) => rows.length <= n ? rows
  : [...rows.slice(0, n - 1), { label: `Khác (${rows.length - n + 1})`, value: rows.slice(n - 1).reduce((t, r) => t + r.value, 0) }]

/** 6 tháng gần nhất (kể cả tháng hiện tại), giá trị đơn đã nhập kho theo tháng đặt hàng. */
const monthly = computed(() => {
  const now = new Date()
  const months = Array.from({ length: 6 }, (_, i) => new Date(now.getFullYear(), now.getMonth() - 5 + i, 1))
  return months.map((m) => ({
    label: `T${m.getMonth() + 1}/${String(m.getFullYear()).slice(2)}`,
    value: orders.value.filter((o) => o.status === 'Received')
      .filter((o) => { const d = new Date(o.orderDate); return d.getFullYear() === m.getFullYear() && d.getMonth() === m.getMonth() })
      .reduce((t, o) => t + o.totalAmount, 0)
  }))
})
const byWarehouse = computed(() => top(sumBy(valuation.value, (r) => r.warehouseName, (r) => r.stockValue), 6))
const byCategory = computed(() => top(sumBy(valuation.value, (r) => r.categoryName ?? 'Chưa phân nhóm', (r) => r.stockValue), 6))
const statusOrder: PoStatus[] = ['Draft', 'Submitted', 'AwaitingFinalApproval', 'Approved', 'PartiallyReceived', 'Received', 'Rejected', 'Cancelled']
const byStatus = computed(() => statusOrder
  .map((st) => ({ label: poStatusText[st], value: orders.value.filter((o) => o.status === st).length }))
  .filter((r) => r.value > 0))
const debtTop = computed(() => top(debt.value.filter((d) => d.balance > 0)
  .map((d) => ({ label: d.supplierName, value: d.balance })), 6))

const maxDaily = computed(() => Math.max(1, ...daily.value.map((d) => d.count)))
const salesCards = computed(() => sales.value ? [
  { t: 'Doanh thu tháng này', v: money(sales.value.revenueThisMonth), icon: 'Sell', c: 'var(--jade)', link: '/accounting/revenue-cost', note: `Lãi gộp ${money(sales.value.grossProfitThisMonth)}` },
  { t: 'Phải thu khách hàng', v: money(sales.value.receivableBalance), icon: 'CreditCard', c: 'var(--blue)', link: '/receivables', note: `Quá hạn ${money(sales.value.overdueReceivable)}` },
  { t: 'Việc chờ xử lý', v: `${sales.value.pendingSalesApproval} · ${sales.value.awaitingFinalApproval} · ${sales.value.ordersToDeliver}`, icon: 'Bell', c: 'var(--warn)', link: '/sales-orders',
    note: 'Đơn bán chờ duyệt · đơn mua chờ duyệt cấp 2 · đơn chờ giao' }
] : [])
/** 12 tháng gần nhất: doanh thu và lãi gộp (từ đơn đã giao). */
const salesMonths = computed(() => (sales.value?.months ?? []).map((m: any) => ({ label: `T${Number(m.month.slice(5))}/${m.month.slice(2, 4)}`, value: m.revenue })))
const profitMonths = computed(() => (sales.value?.months ?? []).map((m: any) => ({ label: `T${Number(m.month.slice(5))}/${m.month.slice(2, 4)}`, value: m.grossProfit })))
const cards = computed(() => s.value ? [
  { t: 'Giá trị tồn kho', v: money(s.value.stockValue), icon: 'Box', c: 'var(--jade)', note: 'Theo giá vốn, mọi kho' },
  { t: 'Công nợ phải trả', v: money(s.value.payableBalance), icon: 'Money', c: 'var(--seal)', note: 'Đã nhập kho − đã chi' },
  { t: 'Nhập mua tháng này', v: money(s.value.purchasedThisMonth), icon: 'ShoppingCart', c: 'var(--ok)', note: 'Đơn đã nhập kho trong tháng' },
  { t: 'Đơn mua chờ duyệt', v: s.value.pendingApprovalCount, icon: 'Bell', c: 'var(--warn)', link: '/purchase-orders', note: 'Mở danh sách đơn mua' },
  { t: 'Sản phẩm sắp hết', v: s.value.lowStockCount, icon: 'Warning', c: 'var(--violet)', link: '/stock', note: 'Dưới ngưỡng tồn tối thiểu' },
  { t: 'SP / NCC / Kho', v: `${s.value.productCount} / ${s.value.supplierCount} / ${s.value.warehouseCount}`, icon: 'Grid', c: 'var(--blue)', note: 'Danh mục đang dùng' }
] : [])
</script>

<template>
  <div class="stack">
    <section class="kpis" aria-label="Số liệu chính">
      <component :is="c.link ? 'button' : 'div'" v-for="c in [...salesCards, ...cards]" :key="c.t" class="kpi card" :type="c.link ? 'button' : undefined"
                 :style="{ '--c': c.c }" @click="c.link && $router.push(c.link)">
        <div class="kpi__head">
          <span class="kpi__icon"><el-icon><component :is="c.icon" /></el-icon></span>
          <span class="kpi__label">{{ c.t }}</span>
          <el-icon v-if="c.link" class="kpi__go"><ArrowRight /></el-icon>
        </div>
        <div class="kpi__value">{{ c.v }}</div>
        <div class="kpi__note">{{ c.note }}</div>
      </component>
    </section>

    <div class="grid-2">
      <section v-if="salesMonths.length" class="card">
        <h2 class="card__title">Doanh thu 12 tháng</h2>
        <p class="card__sub">Đơn đã giao, chưa gồm VAT</p>
        <BarChart :data="salesMonths" direction="v" :format="short" label="Doanh thu theo tháng, 12 tháng gần nhất" />
      </section>
      <section v-if="profitMonths.length" class="card">
        <h2 class="card__title">Lãi gộp 12 tháng</h2>
        <p class="card__sub">Doanh thu − giá vốn bình quân lúc xuất</p>
        <BarChart :data="profitMonths" direction="v" color="var(--ok)" :format="short" label="Lãi gộp theo tháng, 12 tháng gần nhất" />
      </section>
      <section class="card">
        <h2 class="card__title">Nhập mua 6 tháng gần nhất</h2>
        <p class="card__sub">Tổng giá trị đơn đã nhập kho, theo tháng đặt hàng</p>
        <BarChart :data="monthly" direction="v" :format="short" label="Giá trị nhập mua theo tháng, 6 tháng gần nhất" />
      </section>
      <section class="card">
        <h2 class="card__title">Đơn mua theo trạng thái</h2>
        <p class="card__sub">{{ orders.length }} đơn gần nhất</p>
        <el-empty v-if="!byStatus.length" description="Chưa có đơn mua" :image-size="60" />
        <BarChart v-else :data="byStatus" color="var(--blue)" :format="(v) => `${v} đơn`" label="Số đơn mua theo trạng thái" />
      </section>
      <section class="card">
        <h2 class="card__title">Giá trị tồn theo kho</h2>
        <p class="card__sub">Số lượng × giá vốn</p>
        <el-empty v-if="!byWarehouse.length" description="Chưa có tồn kho" :image-size="60" />
        <BarChart v-else :data="byWarehouse" :format="short" label="Giá trị tồn kho theo kho" />
      </section>
      <section class="card">
        <h2 class="card__title">Giá trị tồn theo nhóm hàng</h2>
        <p class="card__sub">Số lượng × giá vốn, mọi kho</p>
        <el-empty v-if="!byCategory.length" description="Chưa có tồn kho" :image-size="60" />
        <BarChart v-else :data="byCategory" :format="short" label="Giá trị tồn kho theo nhóm hàng" />
      </section>
      <section v-if="auth.can('finance')" class="card">
        <div class="card__head">
          <div>
            <h2 class="card__title">Công nợ theo nhà cung cấp</h2>
            <p class="card__sub">Còn phải trả, lớn nhất trước</p>
          </div>
          <router-link to="/supplier-debt" class="top__back" style="margin: 0">Chi tiết <el-icon><ArrowRight /></el-icon></router-link>
        </div>
        <el-empty v-if="!debtTop.length" description="Không còn công nợ" :image-size="60" />
        <BarChart v-else :data="debtTop" color="var(--seal)" :format="short" label="Công nợ phải trả theo nhà cung cấp" />
      </section>
      <section class="card">
        <div class="card__head">
          <div>
            <h2 class="card__title">Sản phẩm dưới ngưỡng tồn</h2>
            <p class="card__sub">Từ view <code>vw_LowStockProducts</code></p>
          </div>
          <router-link to="/stock" class="top__back" style="margin: 0">Xem tồn kho <el-icon><ArrowRight /></el-icon></router-link>
        </div>
        <el-empty v-if="!lowStock.length" description="Không có sản phẩm nào sắp hết" :image-size="60" />
        <div v-else class="table-wrap">
          <el-table :data="lowStock" size="small">
            <el-table-column prop="sku" label="SKU" width="110" />
            <el-table-column prop="productName" label="Sản phẩm" min-width="160" />
            <el-table-column label="Tồn" width="80" align="right">
              <template #default="{ row }"><span class="num neg">{{ row.totalQuantity }}</span></template>
            </el-table-column>
            <el-table-column prop="reorderLevel" label="Ngưỡng" width="84" align="right" />
          </el-table>
        </div>
      </section>
      <section v-if="daily.length" class="card">
        <h2 class="card__title">Số thao tác 14 ngày</h2>
        <p class="card__sub">Tổng hợp từ nhật ký thao tác (MongoDB aggregation)</p>
        <div class="bars" role="img" :aria-label="`Số thao tác mỗi ngày trong 14 ngày, cao nhất ${maxDaily}`">
          <div v-for="d in daily" :key="d.date" class="bars__col" :title="`${d.date}: ${d.count} thao tác`">
            <span class="bars__n">{{ d.count || '' }}</span>
            <div class="bars__bar" :style="{ height: (d.count / maxDaily) * 130 + 'px' }" />
            <span class="bars__d">{{ d.date.slice(8) }}/{{ d.date.slice(5, 7) }}</span>
          </div>
        </div>
      </section>
    </div>
  </div>
</template>
