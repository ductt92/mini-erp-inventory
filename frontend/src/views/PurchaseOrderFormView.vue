<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, type FormInstance } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useLookupStore } from '@/stores/lookups'
import { useMobile } from '@/composables/useMobile'
import { money, type PurchaseOrderLine } from '@/api/types'

const route = useRoute()
const router = useRouter()
const lookups = useLookupStore()
const mobile = useMobile()
const id = computed(() => (route.params.id ? Number(route.params.id) : null))
const formRef = ref<FormInstance>()
const saving = ref(false)
const form = ref({
  supplierId: null as number | null,
  warehouseId: null as number | null,
  orderDate: new Date().toISOString().slice(0, 10),
  expectedDate: null as string | null,
  note: '',
  lines: [] as PurchaseOrderLine[]
})
const total = computed(() => form.value.lines.reduce((s, l) => s + l.quantity * l.unitPrice, 0))
const rules = {
  supplierId: [{ required: true, message: 'Chọn nhà cung cấp' }],
  warehouseId: [{ required: true, message: 'Chọn kho nhận' }],
  orderDate: [{ required: true, message: 'Chọn ngày đặt' }]
}

function addLine() { form.value.lines.push({ productId: 0, quantity: 1, unitPrice: 0 }) }
function onProduct(line: PurchaseOrderLine) {
  const p = lookups.products.find((x) => x.id === line.productId)
  if (p && !line.unitPrice) line.unitPrice = p.costPrice ?? 0
}
const unitOf = (pid: number) => lookups.products.find((x) => x.id === pid)?.unit

onMounted(async () => {
  await lookups.load()
  if (id.value) {
    const { data } = await http.get(`/purchase-orders/${id.value}`)
    if (data.status !== 'Draft') { ElMessage.warning('Chỉ sửa được đơn ở trạng thái Nháp'); router.replace(`/purchase-orders/${id.value}`); return }
    form.value = { supplierId: data.supplierId, warehouseId: data.warehouseId, orderDate: data.orderDate.slice(0, 10),
      expectedDate: data.expectedDate?.slice(0, 10) ?? null, note: data.note ?? '',
      lines: data.lines.map((l: any) => ({ productId: l.productId, quantity: l.quantity, unitPrice: l.unitPrice })) }
  } else addLine()
})

async function save() {
  if (!(await formRef.value?.validate().catch(() => false))) return
  const lines = form.value.lines.filter((l) => l.productId)
  if (!lines.length) return ElMessage.warning('Đơn phải có ít nhất 1 dòng hàng')
  if (new Set(lines.map((l) => l.productId)).size !== lines.length) return ElMessage.warning('Mỗi sản phẩm chỉ chọn 1 lần')
  saving.value = true
  try {
    const payload = { ...form.value, lines }
    const { data } = id.value ? await http.put(`/purchase-orders/${id.value}`, payload) : await http.post('/purchase-orders', payload)
    ElMessage.success('Đã lưu đơn ' + data.code)
    router.push(`/purchase-orders/${data.id}`)
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <div class="page-card">
    <h3 class="section-title" style="margin-top: 0">Thông tin đơn</h3>
    <el-form ref="formRef" :model="form" :rules="rules" label-width="140px" :label-position="mobile ? 'top' : 'right'">
      <el-row :gutter="16">
        <el-col :xs="24" :md="12"><el-form-item label="Nhà cung cấp" prop="supplierId">
          <el-select v-model="form.supplierId" filterable style="width: 100%"><el-option v-for="s in lookups.suppliers" :key="s.id" :label="s.name" :value="s.id" /></el-select>
        </el-form-item></el-col>
        <el-col :xs="24" :md="12"><el-form-item label="Kho nhận" prop="warehouseId">
          <el-select v-model="form.warehouseId" style="width: 100%"><el-option v-for="w in lookups.warehouses" :key="w.id" :label="w.name" :value="w.id" /></el-select>
        </el-form-item></el-col>
        <el-col :xs="24" :md="12"><el-form-item label="Ngày đặt" prop="orderDate"><el-date-picker v-model="form.orderDate" value-format="YYYY-MM-DD" style="width: 100%" /></el-form-item></el-col>
        <el-col :xs="24" :md="12"><el-form-item label="Ngày dự kiến nhận"><el-date-picker v-model="form.expectedDate" value-format="YYYY-MM-DD" style="width: 100%" /></el-form-item></el-col>
        <el-col :xs="24"><el-form-item label="Ghi chú"><el-input v-model="form.note" type="textarea" :rows="2" /></el-form-item></el-col>
      </el-row>
    </el-form>

    <h3 class="section-title" style="margin-top: 10px">Dòng hàng</h3>
    <div class="table-wrap"><el-table :data="form.lines">
      <el-table-column label="#" type="index" width="50" />
      <el-table-column label="Sản phẩm" min-width="260">
        <template #default="{ row }">
          <el-select v-model="row.productId" filterable placeholder="Chọn sản phẩm" style="width: 100%" @change="onProduct(row as PurchaseOrderLine)">
            <el-option v-for="p in lookups.products" :key="p.id" :label="`${p.sku} – ${p.name}`" :value="p.id" />
          </el-select>
        </template>
      </el-table-column>
      <el-table-column label="ĐVT" width="80"><template #default="{ row }">{{ unitOf(row.productId) }}</template></el-table-column>
      <el-table-column label="Số lượng" width="150"><template #default="{ row }"><el-input-number v-model="row.quantity" :min="1" controls-position="right" style="width: 100%" /></template></el-table-column>
      <el-table-column label="Đơn giá" width="190"><template #default="{ row }"><el-input-number v-model="row.unitPrice" :min="0" :step="1000" controls-position="right" style="width: 100%" /></template></el-table-column>
      <el-table-column label="Thành tiền" width="160" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.quantity * row.unitPrice) }}</span></template></el-table-column>
      <el-table-column width="60"><template #default="{ $index }"><el-button link type="danger" icon="Delete" @click="form.lines.splice($index, 1)" /></template></el-table-column>
    </el-table></div>
    <div class="toolbar" style="margin: 14px 0 0">
      <el-button icon="Plus" @click="addLine">Thêm dòng</el-button>
      <div class="spacer" />
      <div class="total-box"><span>Tổng cộng</span><b>{{ money(total) }}</b></div>
    </div>
    <div class="form-actions">
      <el-button @click="router.back()">Huỷ</el-button>
      <el-button type="primary" icon="Check" :loading="saving" @click="save">Lưu đơn (Nháp)</el-button>
    </div>
  </div>
</template>
