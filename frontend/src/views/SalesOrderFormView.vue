<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import QuoteSummary from '@/components/QuoteSummary.vue'
import { http, errorMessage } from '@/api/http'
import { useLookupStore } from '@/stores/lookups'
import { useMobile } from '@/composables/useMobile'
import { today, type Quote, type SalesOrder } from '@/api/types'

const route = useRoute()
const router = useRouter()
const lookups = useLookupStore()
const mobile = useMobile()
const id = route.params.id ? Number(route.params.id) : null
const customerId = ref<number | null>(null)
const warehouseId = ref<number | null>(null)
const orderDate = ref(today())
const note = ref('')
const lines = ref<{ productId: number; quantity: number; unitPrice: number | null }[]>([])
const add = ref<number | null>(null)
const quote = ref<Quote | null>(null)
const saving = ref(false)
const stock = ref<Record<number, number>>({})

onMounted(async () => {
  await lookups.load()
  if (id) {
    const o: SalesOrder = (await http.get(`/sales-orders/${id}`)).data
    if (o.status !== 'Draft') { ElMessage.warning('Chỉ sửa được đơn nháp'); return router.replace(`/sales-orders/${id}`) }
    customerId.value = o.customerId
    warehouseId.value = o.warehouseId
    orderDate.value = o.orderDate.slice(0, 10)
    note.value = o.note ?? ''
    // giữ giá sửa tay; dòng theo chính sách thì để máy tính lại
    lines.value = o.lines.map((l) => ({ productId: l.productId, quantity: l.quantity, unitPrice: l.unitPrice !== l.policyPrice ? l.unitPrice : null }))
  } else warehouseId.value = lookups.warehouses[0]?.id ?? null
})

let timer: number | undefined
async function requote() {
  if (!lines.value.length) { quote.value = null; return }
  try { quote.value = (await http.post('/pricing/quote', { customerId: customerId.value, date: orderDate.value, lines: lines.value })).data }
  catch (e) { ElMessage.error(errorMessage(e)) }
}
watch([customerId, orderDate, lines], () => { clearTimeout(timer); timer = window.setTimeout(requote, 200) }, { deep: true })
watch(warehouseId, async (w) => {
  if (!w) return
  const { data } = await http.get('/stock', { params: { warehouseId: w, pageSize: 200 } })
  stock.value = Object.fromEntries(data.items.map((s: any) => [s.productId, s.quantity]))
})

function addLine(pid: number | null) {
  if (!pid) return
  const ex = lines.value.find((l) => l.productId === pid)
  if (ex) ex.quantity++
  else lines.value.push({ productId: pid, quantity: 1, unitPrice: null })
  add.value = null
}
const shortages = computed(() => lines.value.filter((l) => (stock.value[l.productId] ?? 0) < l.quantity)
  .map((l) => `${lookups.products.find((p) => p.id === l.productId)?.sku}: cần ${l.quantity}, kho có ${stock.value[l.productId] ?? 0}`))

async function save(confirm: boolean) {
  if (!customerId.value || !warehouseId.value) return ElMessage.warning('Chọn khách hàng và kho xuất')
  if (!lines.value.length) return ElMessage.warning('Đơn chưa có mặt hàng')
  saving.value = true
  try {
    const body = { customerId: customerId.value, warehouseId: warehouseId.value, orderDate: orderDate.value, note: note.value || null, lines: lines.value }
    const o = id ? (await http.put(`/sales-orders/${id}`, body)).data : (await http.post('/sales-orders', body)).data
    if (confirm) {
      const c = (await http.post(`/sales-orders/${o.id}/confirm`)).data
      ElMessage[c.status === 'PendingApproval' ? 'warning' : 'success'](c.status === 'PendingApproval' ? 'Đơn có ngoại lệ, đã chuyển quản lý duyệt' : 'Đã xác nhận đơn')
    } else ElMessage.success('Đã lưu nháp')
    router.push(`/sales-orders/${o.id}`)
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <div class="stack">
    <section class="card">
      <el-form :label-position="mobile ? 'top' : 'top'" class="so-form">
        <el-form-item label="Khách hàng" required>
          <el-select v-model="customerId" filterable placeholder="Chọn khách hàng" style="width: 100%">
            <el-option v-for="c in lookups.customers" :key="c.id" :label="`${c.code} · ${c.name}`" :value="c.id">
              <span>{{ c.code }} · {{ c.name }}</span><span class="opt-tag">{{ c.priceLevelCode ?? 'Niêm yết' }}</span>
            </el-option>
          </el-select>
        </el-form-item>
        <el-form-item label="Kho xuất" required>
          <el-select v-model="warehouseId" style="width: 100%"><el-option v-for="w in lookups.warehouses" :key="w.id" :label="w.name" :value="w.id" /></el-select>
        </el-form-item>
        <el-form-item label="Ngày đơn"><el-date-picker v-model="orderDate" type="date" value-format="YYYY-MM-DD" style="width: 100%" /></el-form-item>
        <el-form-item label="Ghi chú"><el-input v-model="note" /></el-form-item>
      </el-form>
      <div class="toolbar" style="margin: 4px 0 12px">
        <el-select v-model="add" filterable placeholder="Thêm mặt hàng (gõ SKU hoặc tên)…" style="width: 380px" @change="addLine">
          <el-option v-for="p in lookups.products" :key="p.id" :label="`${p.sku} · ${p.name}`" :value="p.id">
            <span>{{ p.sku }} · {{ p.name }}</span><span class="opt-tag">tồn {{ stock[p.id] ?? 0 }}</span>
          </el-option>
        </el-select>
        <span class="note">Giá tự áp theo mức giá, giá ưu tiên, hợp đồng và khuyến mại tại ngày đơn. Sửa đơn giá thấp hơn chính sách cần quản lý duyệt.</span>
      </div>
      <el-empty v-if="!quote" description="Chưa có mặt hàng" :image-size="70" />
      <QuoteSummary v-else :quote="quote" editable
        @qty="(p, q) => (lines.find((l) => l.productId === p)!.quantity = q)"
        @price="(p, v) => (lines.find((l) => l.productId === p)!.unitPrice = v)"
        @remove="(p) => (lines = lines.filter((l) => l.productId !== p))" />
      <el-alert v-if="shortages.length" type="error" :closable="false" show-icon style="margin-top: 12px" title="Kho xuất không đủ hàng (giao sẽ bị chặn)"
                :description="shortages.join(' · ')" />
      <div class="so-actions">
        <el-button @click="router.back()">Huỷ</el-button>
        <el-button :loading="saving" @click="save(false)">Lưu nháp</el-button>
        <el-button type="primary" :loading="saving" @click="save(true)">Lưu và xác nhận</el-button>
      </div>
    </section>
  </div>
</template>

<style scoped>
.so-form{display:grid;grid-template-columns:2fr 1fr 1fr 2fr;gap:0 14px}
.opt-tag{float:right;color:var(--muted);font-size:12px;margin-left:12px}
.so-actions{display:flex;justify-content:flex-end;gap:8px;margin-top:18px;flex-wrap:wrap}
.so-actions .el-button+.el-button{margin-left:0}
@media (max-width:900px){.so-form{grid-template-columns:1fr 1fr}}
</style>
