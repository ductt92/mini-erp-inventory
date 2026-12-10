<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { http } from '@/api/http'
import { useLookupStore } from '@/stores/lookups'
import { dateTime, money } from '@/api/types'

const lookups = useLookupStore()
const types: Record<string, string> = { PurchaseReceipt: 'Nhập mua', Issue: 'Xuất kho', TransferIn: 'Chuyển đến', TransferOut: 'Chuyển đi',
  AdjustIncrease: 'Điều chỉnh tăng', AdjustDecrease: 'Điều chỉnh giảm', SalesDelivery: 'Giao hàng bán' }
const rows = ref<any[]>([])
const total = ref(0)
const loading = ref(false)
const range = ref<[string, string] | null>(null)
const q = reactive<Record<string, any>>({ page: 1, pageSize: 20, search: '', warehouseId: undefined, type: undefined })

async function load() {
  loading.value = true
  try {
    const params: Record<string, any> = { ...q, from: range.value?.[0], to: range.value?.[1] }
    Object.keys(params).forEach((k) => (params[k] === '' || params[k] == null) && delete params[k])
    const { data } = await http.get('/inventory/transactions', { params })
    rows.value = data.items
    total.value = data.total
  } finally {
    loading.value = false
  }
}
function search() { q.page = 1; load() }
onMounted(() => { lookups.load(); load() })
</script>

<template>
  <div class="page-card">
    <div class="toolbar">
      <el-input v-model="q.search" placeholder="SKU / sản phẩm / chứng từ" clearable style="width: 240px" prefix-icon="Search" @keyup.enter="search" @clear="search" />
      <el-select v-model="q.warehouseId" placeholder="Kho" clearable style="width: 170px" @change="search">
        <el-option v-for="w in lookups.warehouses" :key="w.id" :label="w.name" :value="w.id" />
      </el-select>
      <el-select v-model="q.type" placeholder="Loại" clearable style="width: 170px" @change="search">
        <el-option v-for="(t, k) in types" :key="k" :label="t" :value="k" />
      </el-select>
      <el-date-picker v-model="range" type="daterange" value-format="YYYY-MM-DD" start-placeholder="Từ ngày" end-placeholder="Đến ngày" style="width: 250px" @change="search" />
    </div>
    <div class="table-wrap"><el-table v-loading="loading" :data="rows">
      <el-table-column label="Thời gian" width="170"><template #default="{ row }">{{ dateTime(row.createdAt) }}</template></el-table-column>
      <el-table-column prop="warehouseName" label="Kho" width="150" />
      <el-table-column label="Sản phẩm" min-width="220"><template #default="{ row }"><span class="cell-strong">{{ row.productName }}</span><span class="cell-sub">{{ row.sku }}</span></template></el-table-column>
      <el-table-column label="Loại" width="160"><template #default="{ row }"><el-tag disable-transitions :type="row.quantity > 0 ? 'success' : 'warning'">{{ types[row.type] }}</el-tag></template></el-table-column>
      <el-table-column label="SL" width="90" align="right">
        <template #default="{ row }"><span class="num" :class="row.quantity > 0 ? 'pos' : 'neg'">{{ row.quantity > 0 ? '+' : '' }}{{ row.quantity }}</span></template>
      </el-table-column>
      <el-table-column prop="balanceAfter" label="Tồn sau" width="100" align="right" />
      <el-table-column label="Giá vốn" width="120" align="right"><template #default="{ row }"><span class="num">{{ money(row.unitCost) }}</span></template></el-table-column>
      <el-table-column label="Giá trị" width="140" align="right"><template #default="{ row }"><span class="num" :class="{ neg: row.value < 0 }">{{ money(row.value) }}</span></template></el-table-column>
      <el-table-column prop="referenceCode" label="Chứng từ" width="170" />
      <el-table-column prop="note" label="Ghi chú" min-width="160" />
      <el-table-column prop="createdBy" label="Người ghi" width="110" />
    </el-table></div>
    <div class="pager">
      <el-pagination v-model:current-page="q.page" v-model:page-size="q.pageSize" :total="total" :page-sizes="[20, 50, 100]"
                     layout="total, sizes, prev, pager, next" background @current-change="load" @size-change="search" />
    </div>
  </div>
</template>
