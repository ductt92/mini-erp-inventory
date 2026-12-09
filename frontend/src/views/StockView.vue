<script setup lang="ts">
import { useMobile } from '@/composables/useMobile'
import { onMounted, reactive, ref } from 'vue'
import { ElMessage, type FormInstance } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'

const auth = useAuthStore()
const lookups = useLookupStore()
const rows = ref<any[]>([])
const total = ref(0)
const loading = ref(false)
const q = reactive<Record<string, any>>({ page: 1, pageSize: 20, search: '', warehouseId: undefined, lowStockOnly: false, sortBy: undefined, sortDesc: false })

async function load() {
  loading.value = true
  try {
    const params = Object.fromEntries(Object.entries(q).filter(([, v]) => v !== '' && v != null))
    const { data } = await http.get('/inventory/stock', { params })
    rows.value = data.items
    total.value = data.total
  } finally {
    loading.value = false
  }
}
function search() { q.page = 1; load() }
onMounted(() => { lookups.load(); load() })

// ----- Nhập/xuất/chuyển kho
type Mode = 'adjust' | 'issue' | 'transfer'
const dialog = ref(false)
const mode = ref<Mode>('issue')
const formRef = ref<FormInstance>()
const form = ref<Record<string, any>>({})
const titles: Record<Mode, string> = { adjust: 'Điều chỉnh tồn (kiểm kê)', issue: 'Xuất kho', transfer: 'Chuyển kho' }

function open(m: Mode, row?: any) {
  mode.value = m
  form.value = { warehouseId: row?.warehouseId, productId: row?.productId, quantity: 1, fromWarehouseId: row?.warehouseId,
    toWarehouseId: undefined, reason: '', referenceCode: '', note: '' }
  dialog.value = true
}
async function submit() {
  if (!(await formRef.value?.validate().catch(() => false))) return
  const f = form.value
  try {
    if (mode.value === 'adjust') await http.post('/inventory/adjust', { warehouseId: f.warehouseId, productId: f.productId, quantity: f.quantity, reason: f.reason })
    if (mode.value === 'issue') await http.post('/inventory/issue', { warehouseId: f.warehouseId, productId: f.productId, quantity: f.quantity, referenceCode: f.referenceCode, note: f.note })
    if (mode.value === 'transfer') await http.post('/inventory/transfer', { fromWarehouseId: f.fromWarehouseId, toWarehouseId: f.toWarehouseId, productId: f.productId, quantity: f.quantity, note: f.note })
    ElMessage.success('Đã ghi sổ kho')
    dialog.value = false
    load()
  } catch (e) {
    ElMessage.error(errorMessage(e))
  }
}
const req = (m: string) => [{ required: true, message: m }]
const mobile = useMobile()
</script>

<template>
  <div class="page-card">
    <div class="toolbar">
      <el-input v-model="q.search" placeholder="SKU / tên sản phẩm" clearable style="width: 220px" prefix-icon="Search" @keyup.enter="search" @clear="search" />
      <el-select v-model="q.warehouseId" placeholder="Kho" clearable style="width: 180px" @change="search">
        <el-option v-for="w in lookups.warehouses" :key="w.id" :label="w.name" :value="w.id" />
      </el-select>
      <el-checkbox v-model="q.lowStockOnly" @change="search">Chỉ hàng sắp hết</el-checkbox>
      <div class="spacer" />
      <template v-if="auth.can('stockOperator')">
        <el-button icon="Upload" @click="open('issue')">Xuất kho</el-button>
        <el-button icon="Sort" @click="open('transfer')">Chuyển kho</el-button>
        <el-button icon="EditPen" @click="open('adjust')">Điều chỉnh</el-button>
      </template>
    </div>
    <div class="table-wrap"><el-table v-loading="loading" :data="rows"
              @sort-change="({ prop, order }: any) => { q.sortBy = order ? prop : undefined; q.sortDesc = order === 'descending'; load() }">
      <el-table-column prop="warehouseName" label="Kho" width="150" sortable="custom" />
      <el-table-column prop="sku" label="SKU" width="100" sortable="custom" />
      <el-table-column prop="productName" label="Sản phẩm" min-width="220" sortable="custom">
        <template #default="{ row }"><span class="cell-strong">{{ row.productName }}</span></template>
      </el-table-column>
      <el-table-column prop="unit" label="ĐVT" width="70" />
      <el-table-column prop="quantity" label="Tồn" width="110" align="right" sortable="custom">
        <template #default="{ row }"><span class="num" :class="row.isLowStock ? 'neg' : 'cell-strong'">{{ row.quantity }}</span></template>
      </el-table-column>
      <el-table-column prop="reorderLevel" label="Ngưỡng" width="90" align="right" />
      <el-table-column label="Tình trạng" width="124">
        <template #default="{ row }"><el-tag disable-transitions :type="row.isLowStock ? 'danger' : 'success'">{{ row.isLowStock ? 'Sắp hết' : 'Đủ hàng' }}</el-tag></template>
      </el-table-column>
      <el-table-column v-if="auth.can('stockOperator')" label="Thao tác" width="220" :fixed="mobile ? false : 'right'">
        <template #default="{ row }">
          <el-button link type="primary" @click="open('issue', row)">Xuất</el-button>
          <el-button link type="primary" @click="open('transfer', row)">Chuyển</el-button>
          <el-button link type="primary" @click="open('adjust', row)">Điều chỉnh</el-button>
        </template>
      </el-table-column>
    </el-table></div>
    <div class="pager">
      <el-pagination v-model:current-page="q.page" v-model:page-size="q.pageSize" :total="total" :page-sizes="[20, 50, 100]"
                     layout="total, sizes, prev, pager, next" background @current-change="load" @size-change="search" />
    </div>

    <el-dialog append-to-body v-model="dialog" :title="titles[mode]" width="520px" destroy-on-close>
      <el-form ref="formRef" :model="form" label-width="140px" :label-position="mobile ? 'top' : 'right'">
        <el-form-item v-if="mode !== 'transfer'" label="Kho" prop="warehouseId" :rules="req('Chọn kho')">
          <el-select v-model="form.warehouseId" style="width: 100%"><el-option v-for="w in lookups.warehouses" :key="w.id" :label="w.name" :value="w.id" /></el-select>
        </el-form-item>
        <template v-else>
          <el-form-item label="Từ kho" prop="fromWarehouseId" :rules="req('Chọn kho nguồn')">
            <el-select v-model="form.fromWarehouseId" style="width: 100%"><el-option v-for="w in lookups.warehouses" :key="w.id" :label="w.name" :value="w.id" /></el-select>
          </el-form-item>
          <el-form-item label="Đến kho" prop="toWarehouseId" :rules="req('Chọn kho đích')">
            <el-select v-model="form.toWarehouseId" style="width: 100%">
              <el-option v-for="w in lookups.warehouses.filter((x) => x.id !== form.fromWarehouseId)" :key="w.id" :label="w.name" :value="w.id" />
            </el-select>
          </el-form-item>
        </template>
        <el-form-item label="Sản phẩm" prop="productId" :rules="req('Chọn sản phẩm')">
          <el-select v-model="form.productId" filterable style="width: 100%"><el-option v-for="p in lookups.products" :key="p.id" :label="`${p.sku} – ${p.name}`" :value="p.id" /></el-select>
        </el-form-item>
        <el-form-item :label="mode === 'adjust' ? 'Chênh lệch (+/-)' : 'Số lượng'" prop="quantity" :rules="req('Nhập số lượng')">
          <el-input-number v-model="form.quantity" :min="mode === 'adjust' ? undefined : 1" style="width: 100%" />
        </el-form-item>
        <el-form-item v-if="mode === 'adjust'" label="Lý do" prop="reason" :rules="req('Nhập lý do điều chỉnh')"><el-input v-model="form.reason" /></el-form-item>
        <el-form-item v-if="mode === 'issue'" label="Số chứng từ"><el-input v-model="form.referenceCode" placeholder="VD: PX-0001 / đơn bán" /></el-form-item>
        <el-form-item v-if="mode !== 'adjust'" label="Ghi chú"><el-input v-model="form.note" type="textarea" /></el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialog = false">Huỷ</el-button>
        <el-button type="primary" icon="Check" @click="submit">Ghi sổ</el-button>
      </template>
    </el-dialog>
  </div>
</template>
