<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { money } from '@/api/types'

const auth = useAuthStore()
const router = useRouter()
const rows = ref<any[]>([])
const selected = ref<any[]>([])
const loading = ref(false)
const creating = ref(false)
async function load() {
  loading.value = true
  try { rows.value = (await http.get('/purchase-suggestions')).data.map((r: any) => ({ ...r, qty: r.suggestedQuantity, price: r.unitPrice })) }
  catch (e) { ElMessage.error(errorMessage(e)) }
  finally { loading.value = false }
}
onMounted(load)
const total = computed(() => selected.value.reduce((t, r) => t + r.qty * r.price, 0))
const groups = computed(() => new Set(selected.value.map((r) => `${r.supplierId}-${r.warehouseId}`)).size)

async function createDrafts() {
  const items = selected.value.filter((r) => r.supplierId && r.qty > 0)
  if (!items.length) return ElMessage.warning('Chọn dòng có nhà cung cấp và số lượng > 0')
  try {
    await ElMessageBox.confirm(`Tạo ${groups.value} đơn mua nháp (mỗi NCC × kho một đơn), tổng ${money(total.value)}?`, 'Tạo đơn từ đề xuất', { type: 'info' })
  } catch { return }
  creating.value = true
  try {
    const { data } = await http.post('/purchase-suggestions/drafts', {
      items: items.map((r) => ({ productId: r.productId, supplierId: r.supplierId, warehouseId: r.warehouseId, quantity: r.qty, unitPrice: r.price }))
    })
    ElMessage.success(`Đã tạo ${data.length} đơn nháp: ${data.map((d: any) => d.code).join(', ')}`)
    router.push('/purchase-orders')
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    creating.value = false
  }
}
</script>

<template>
  <div class="page-card">
    <div class="toolbar">
      <p class="note" style="margin: 0; flex: 1 1 420px">
        Điểm đặt hàng = tốc độ xuất bình quân 90 ngày × 7 ngày chờ hàng + ngưỡng tồn tối thiểu. Khi tồn + đang về (đơn đã duyệt chưa nhập đủ) chạm điểm này,
        đề xuất mua đủ cho 30 ngày. NCC và giá lấy theo lần mua gần nhất; kho nhận là kho đang ít hàng nhất.
      </p>
      <el-button icon="Refresh" @click="load">Tải lại</el-button>
      <el-button v-if="auth.can('purchasing')" type="primary" icon="DocumentAdd" :disabled="!selected.length" :loading="creating" @click="createDrafts">
        Tạo đơn nháp ({{ selected.length }})
      </el-button>
    </div>
    <div class="table-wrap"><el-table v-loading="loading" :data="rows" @selection-change="(s: any[]) => (selected = s)">
      <el-table-column v-if="auth.can('purchasing')" type="selection" width="44" :selectable="(r: any) => !!r.supplierId" />
      <el-table-column label="Sản phẩm" min-width="220">
        <template #default="{ row }"><span class="cell-strong">{{ row.productName }}</span><span class="cell-sub">{{ row.sku }} · {{ row.categoryName }}</span></template>
      </el-table-column>
      <el-table-column label="Tồn" width="80" align="right"><template #default="{ row }"><span class="num" :class="{ neg: row.onHand <= row.reorderLevel }">{{ row.onHand }}</span></template></el-table-column>
      <el-table-column label="Đang về" width="80" align="right"><template #default="{ row }"><span class="num">{{ row.onOrder || '' }}</span></template></el-table-column>
      <el-table-column label="Xuất/ngày" width="90" align="right"><template #default="{ row }"><span class="num">{{ row.avgDailyUsage }}</span></template></el-table-column>
      <el-table-column label="Điểm đặt" width="90" align="right"><template #default="{ row }"><span class="num">{{ row.reorderPoint }}</span></template></el-table-column>
      <el-table-column label="Mua" width="130">
        <template #default="{ row }"><el-input-number v-model="row.qty" :min="0" size="small" controls-position="right" style="width: 110px" /></template>
      </el-table-column>
      <el-table-column label="Đơn giá" width="140">
        <template #default="{ row }"><el-input-number v-model="row.price" :min="0" :step="1000" size="small" :controls="false" style="width: 120px" /></template>
      </el-table-column>
      <el-table-column label="Thành tiền" width="140" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.qty * row.price) }}</span></template></el-table-column>
      <el-table-column label="NCC · kho nhận" min-width="220">
        <template #default="{ row }"><span>{{ row.supplierName ?? 'Chưa từng mua: chọn NCC trong đơn' }}</span><span class="cell-sub">{{ row.warehouseName }}</span></template>
      </el-table-column>
      <el-table-column label="Lý do" min-width="240"><template #default="{ row }"><span class="cell-sub">{{ row.reason }}</span></template></el-table-column>
    </el-table></div>
    <p v-if="selected.length" class="note" style="margin-top: 10px">Đã chọn {{ selected.length }} dòng → {{ groups }} đơn nháp, tổng {{ money(total) }}.</p>
  </div>
</template>
