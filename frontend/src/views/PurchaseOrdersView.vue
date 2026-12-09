<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'
import { date, money, poStatusText, poStatusType, type PoStatus } from '@/api/types'

const auth = useAuthStore()
const lookups = useLookupStore()
const router = useRouter()
const rows = ref<any[]>([])
const total = ref(0)
const loading = ref(false)
const range = ref<[string, string] | null>(null)
const q = reactive<Record<string, any>>({ page: 1, pageSize: 10, search: '', status: undefined, supplierId: undefined, sortBy: undefined, sortDesc: false })

async function load() {
  loading.value = true
  try {
    const params: Record<string, any> = { ...q, from: range.value?.[0], to: range.value?.[1] }
    Object.keys(params).forEach((k) => (params[k] === '' || params[k] == null) && delete params[k])
    const { data } = await http.get('/purchase-orders', { params })
    rows.value = data.items
    total.value = data.total
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    loading.value = false
  }
}
function search() { q.page = 1; load() }
function onSort({ prop, order }: any) { q.sortBy = order ? prop : undefined; q.sortDesc = order === 'descending'; load() }
onMounted(() => { lookups.load(); load() })
</script>

<template>
  <div class="page-card">
    <div class="toolbar">
      <el-input v-model="q.search" placeholder="Số đơn / nhà cung cấp" clearable style="width: 220px" prefix-icon="Search" @keyup.enter="search" @clear="search" />
      <el-select v-model="q.status" placeholder="Trạng thái" clearable style="width: 150px" @change="search">
        <el-option v-for="(t, k) in poStatusText" :key="k" :label="t" :value="k" />
      </el-select>
      <el-select v-model="q.supplierId" placeholder="Nhà cung cấp" clearable filterable style="width: 220px" @change="search">
        <el-option v-for="s in lookups.suppliers" :key="s.id" :label="s.name" :value="s.id" />
      </el-select>
      <el-date-picker v-model="range" type="daterange" value-format="YYYY-MM-DD" start-placeholder="Từ ngày" end-placeholder="Đến ngày" style="width: 250px" @change="search" />
      <div class="spacer" />
      <el-button v-if="auth.can('purchasing')" type="primary" icon="Plus" @click="router.push('/purchase-orders/new')">Tạo đơn mua</el-button>
    </div>
    <div class="table-wrap"><el-table v-loading="loading" :data="rows" @sort-change="onSort" @row-dblclick="(r: any) => router.push(`/purchase-orders/${r.id}`)">
      <el-table-column prop="code" label="Số đơn" width="130" sortable="custom">
        <template #default="{ row }"><router-link :to="`/purchase-orders/${row.id}`">{{ row.code }}</router-link></template>
      </el-table-column>
      <el-table-column prop="orderDate" label="Ngày đặt" width="120" sortable="custom"><template #default="{ row }">{{ date(row.orderDate) }}</template></el-table-column>
      <el-table-column prop="supplierName" label="Nhà cung cấp" min-width="220" sortable="custom">
        <template #default="{ row }"><span class="cell-strong">{{ row.supplierName }}</span></template>
      </el-table-column>
      <el-table-column prop="warehouseName" label="Kho nhận" width="140" />
      <el-table-column prop="lineCount" label="Số dòng" width="80" align="right" />
      <el-table-column prop="totalAmount" label="Tổng tiền" width="160" align="right" sortable="custom"><template #default="{ row }"><span class="num cell-strong">{{ money(row.totalAmount) }}</span></template></el-table-column>
      <el-table-column prop="status" label="Trạng thái" width="140" sortable="custom">
        <template #default="{ row }"><el-tag disable-transitions :type="poStatusType[row.status as PoStatus]">{{ poStatusText[row.status as PoStatus] }}</el-tag></template>
      </el-table-column>
      <el-table-column prop="createdBy" label="Người tạo" width="100" />
    </el-table></div>
    <div class="pager">
      <el-pagination v-model:current-page="q.page" v-model:page-size="q.pageSize" :total="total" :page-sizes="[10, 20, 50]"
                     layout="total, sizes, prev, pager, next" background @current-change="load" @size-change="search" />
    </div>
  </div>
</template>
