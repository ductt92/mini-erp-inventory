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
  { t: 'Giá trị tồn kho', v: money(s.value.stockValue), icon: 'Box', c: '#2563eb' },
  { t: 'Công nợ phải trả', v: money(s.value.payableBalance), icon: 'Money', c: '#dc2626' },
  { t: 'Nhập mua tháng này', v: money(s.value.purchasedThisMonth), icon: 'ShoppingCart', c: '#16a34a' },
  { t: 'Đơn chờ duyệt', v: s.value.pendingApprovalCount, icon: 'Bell', c: '#d97706', link: '/purchase-orders' },
  { t: 'Sản phẩm sắp hết', v: s.value.lowStockCount, icon: 'Warning', c: '#9333ea', link: '/stock' },
  { t: 'SP / NCC / Kho', v: `${s.value.productCount} / ${s.value.supplierCount} / ${s.value.warehouseCount}`, icon: 'Grid', c: '#0f766e' }
] : [])
</script>

<template>
  <div>
    <el-row :gutter="16">
      <el-col v-for="c in cards" :key="c.t" :xs="24" :sm="12" :md="8" style="margin-bottom: 16px">
        <el-card shadow="hover" :body-style="{ display: 'flex', alignItems: 'center', gap: '16px' }" @click="c.link && $router.push(c.link)">
          <el-icon :size="36" :color="c.c"><component :is="c.icon" /></el-icon>
          <div><div style="color: #6b7280; font-size: 13px">{{ c.t }}</div><div class="num" style="font-size: 22px; font-weight: 700">{{ c.v }}</div></div>
        </el-card>
      </el-col>
    </el-row>
    <el-row :gutter="16">
      <el-col :md="12" :xs="24">
        <div class="page-card">
          <h4 style="margin-top: 0">Sản phẩm dưới ngưỡng tồn (view vw_LowStockProducts)</h4>
          <el-empty v-if="!lowStock.length" description="Không có sản phẩm nào sắp hết" :image-size="60" />
          <el-table v-else :data="lowStock" size="small" border>
            <el-table-column prop="sku" label="SKU" width="110" />
            <el-table-column prop="productName" label="Sản phẩm" />
            <el-table-column prop="totalQuantity" label="Tồn" width="80" align="right" />
            <el-table-column prop="reorderLevel" label="Ngưỡng" width="80" align="right" />
          </el-table>
        </div>
      </el-col>
      <el-col v-if="daily.length" :md="12" :xs="24">
        <div class="page-card">
          <h4 style="margin-top: 0">Số thao tác 14 ngày (MongoDB aggregation)</h4>
          <div style="display: flex; align-items: flex-end; gap: 6px; height: 160px">
            <div v-for="d in daily" :key="d.date" style="flex: 1; text-align: center">
              <div :title="`${d.date}: ${d.count}`" :style="{ height: (d.count / maxDaily) * 130 + 'px', background: '#3b82f6', borderRadius: '4px 4px 0 0' }" />
              <div style="font-size: 10px; color: #6b7280">{{ d.date.slice(5) }}</div>
            </div>
          </div>
        </div>
      </el-col>
    </el-row>
  </div>
</template>
