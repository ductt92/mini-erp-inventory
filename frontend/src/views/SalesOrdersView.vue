<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'
import { date, money, soStatusText, soStatusType, type SoStatus } from '@/api/types'

const auth = useAuthStore()
const lookups = useLookupStore()
const router = useRouter()
const rows = ref<any[]>([])
const total = ref(0)
const loading = ref(false)
const range = ref<[string, string] | null>(null)
const q = reactive<Record<string, any>>({ page: 1, pageSize: 10, search: '', status: undefined, customerId: undefined, sortBy: undefined, sortDesc: false })

async function load() {
  loading.value = true
  try {
    const params: Record<string, any> = { ...q, from: range.value?.[0], to: range.value?.[1] }
    Object.keys(params).forEach((k) => (params[k] === '' || params[k] == null) && delete params[k])
    const { data } = await http.get('/sales-orders', { params })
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
const overdue = (r: any) => r.status === 'Delivered' && r.paidAmount < r.totalAmount && r.dueDate && new Date(r.dueDate) < new Date()
</script>

<template>
  <div class="page-card">
    <div class="toolbar">
      <el-input v-model="q.search" placeholder="Số đơn / khách hàng" clearable style="width: 220px" prefix-icon="Search" @keyup.enter="search" @clear="search" />
      <el-select v-model="q.status" placeholder="Trạng thái" clearable style="width: 170px" @change="search">
        <el-option v-for="(t, k) in soStatusText" :key="k" :label="t" :value="k" />
      </el-select>
      <el-select v-model="q.customerId" placeholder="Khách hàng" clearable filterable style="width: 240px" @change="search">
        <el-option v-for="c in lookups.customers" :key="c.id" :label="`${c.code} · ${c.name}`" :value="c.id" />
      </el-select>
      <el-date-picker v-model="range" type="daterange" value-format="YYYY-MM-DD" start-placeholder="Từ ngày" end-placeholder="Đến ngày" style="width: 250px" @change="search" />
      <div class="spacer" />
      <el-button v-if="auth.can('sales')" type="primary" icon="Plus" @click="router.push('/sales-orders/new')">Tạo đơn bán</el-button>
    </div>
    <div class="table-wrap"><el-table v-loading="loading" :data="rows" @sort-change="onSort" @row-dblclick="(r: any) => router.push(`/sales-orders/${r.id}`)">
      <el-table-column prop="code" label="Số đơn" width="130" sortable="custom">
        <template #default="{ row }"><router-link :to="`/sales-orders/${row.id}`">{{ row.code }}</router-link></template>
      </el-table-column>
      <el-table-column prop="orderDate" label="Ngày" width="110" sortable="custom"><template #default="{ row }">{{ date(row.orderDate) }}</template></el-table-column>
      <el-table-column prop="customerName" label="Khách hàng" min-width="230" sortable="custom">
        <template #default="{ row }"><span class="cell-strong">{{ row.customerName }}</span><span class="cell-sub">{{ row.warehouseName }}</span></template>
      </el-table-column>
      <el-table-column prop="totalAmount" label="Tổng thanh toán" width="150" align="right" sortable="custom"><template #default="{ row }"><span class="num cell-strong">{{ money(row.totalAmount) }}</span></template></el-table-column>
      <el-table-column label="Lãi gộp" width="130" align="right"><template #default="{ row }"><span v-if="row.status === 'Delivered'" class="num" :class="row.grossProfit < 0 ? 'neg' : ''">{{ money(row.grossProfit) }}</span></template></el-table-column>
      <el-table-column label="Còn phải thu" width="150" align="right">
        <template #default="{ row }">
          <template v-if="row.status === 'Delivered'">
            <span class="num" :class="{ neg: overdue(row) }">{{ row.totalAmount - row.paidAmount ? money(row.totalAmount - row.paidAmount) : 'Đã thu đủ' }}</span>
            <span v-if="row.dueDate && row.totalAmount > row.paidAmount" class="cell-sub">hạn {{ date(row.dueDate) }}</span>
          </template>
        </template>
      </el-table-column>
      <el-table-column prop="status" label="Trạng thái" width="160" sortable="custom">
        <template #default="{ row }"><el-tag disable-transitions :type="soStatusType[row.status as SoStatus]">{{ soStatusText[row.status as SoStatus] }}</el-tag></template>
      </el-table-column>
      <el-table-column prop="createdBy" label="Người lập" width="100" />
    </el-table></div>
    <div class="pager">
      <el-pagination v-model:current-page="q.page" v-model:page-size="q.pageSize" :total="total" :page-sizes="[10, 20, 50]"
                     layout="total, sizes, prev, pager, next" background @current-change="load" @size-change="search" />
    </div>
  </div>
</template>
