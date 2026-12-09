<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { http } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { money } from '@/api/types'

const auth = useAuthStore()
const s = ref<any>(null)
const lowStock = ref<any[]>([])
const daily = ref<{ date: string; count: number }[]>([])

onMounted(async () => {
  const [a, b] = await Promise.all([http.get('/reports/dashboard'), http.get('/reports/low-stock')])
  s.value = a.data
  lowStock.value = b.data
  if (auth.can('approver')) daily.value = (await http.get('/audit-logs/stats', { params: { days: 14 } })).data.byDay
})
const maxDaily = computed(() => Math.max(1, ...daily.value.map((d) => d.count)))
const cards = computed(() => s.value ? [
  { t: 'Giá trị tồn kho', v: money(s.value.stockValue), icon: 'Box', c: 'var(--jade)', note: 'Theo giá vốn, mọi kho' },
  { t: 'Công nợ phải trả', v: money(s.value.payableBalance), icon: 'Money', c: 'var(--seal)', note: 'Đã nhập kho − đã chi' },
  { t: 'Nhập mua tháng này', v: money(s.value.purchasedThisMonth), icon: 'ShoppingCart', c: 'var(--ok)', note: 'Đơn đã nhập kho trong tháng' },
  { t: 'Đơn chờ duyệt', v: s.value.pendingApprovalCount, icon: 'Bell', c: 'var(--warn)', link: '/purchase-orders', note: 'Mở danh sách đơn mua' },
  { t: 'Sản phẩm sắp hết', v: s.value.lowStockCount, icon: 'Warning', c: 'var(--violet)', link: '/stock', note: 'Dưới ngưỡng tồn tối thiểu' },
  { t: 'SP / NCC / Kho', v: `${s.value.productCount} / ${s.value.supplierCount} / ${s.value.warehouseCount}`, icon: 'Grid', c: 'var(--blue)', note: 'Danh mục đang dùng' }
] : [])
</script>

<template>
  <div class="stack">
    <section class="kpis" aria-label="Số liệu chính">
      <component :is="c.link ? 'button' : 'div'" v-for="c in cards" :key="c.t" class="kpi card" :type="c.link ? 'button' : undefined"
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
