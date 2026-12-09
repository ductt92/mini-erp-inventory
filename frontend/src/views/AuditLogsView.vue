<script setup lang="ts">
import { onMounted, reactive, ref } from 'vue'
import { http } from '@/api/http'
import { dateTime } from '@/api/types'

const rows = ref<any[]>([])
const total = ref(0)
const stats = ref<any>(null)
const q = reactive<Record<string, any>>({ page: 1, pageSize: 20, entity: undefined, userName: '' })
const entities = ['PurchaseOrder', 'Product', 'StockItem', 'StockTransaction', 'Supplier', 'Category', 'Warehouse', 'SupplierPayment', 'AppUser']

async function load() {
  const params = Object.fromEntries(Object.entries(q).filter(([, v]) => v !== '' && v != null))
  const { data } = await http.get('/audit-logs', { params })
  rows.value = data.items
  total.value = data.total
}
function search() { q.page = 1; load() }
onMounted(async () => { load(); stats.value = (await http.get('/audit-logs/stats', { params: { days: 30 } })).data })
</script>

<template>
  <div>
    <el-row v-if="stats" :gutter="16" style="margin-bottom: 16px">
      <el-col v-for="(g, title) in { 'Theo đối tượng': stats.byEntity, 'Theo hành động': stats.byAction, 'Theo người dùng': stats.byUser }" :key="title" :span="8">
        <div class="page-card">
          <h4 style="margin-top: 0">{{ title }} (30 ngày)</h4>
          <div v-for="i in g.slice(0, 6)" :key="i.key" style="display: flex; justify-content: space-between; font-size: 13px; padding: 2px 0">
            <span>{{ i.key }}</span><b>{{ i.count }}</b>
          </div>
        </div>
      </el-col>
    </el-row>
    <div class="page-card">
      <div class="toolbar">
        <el-select v-model="q.entity" placeholder="Đối tượng" clearable style="width: 200px" @change="search">
          <el-option v-for="e in entities" :key="e" :label="e" :value="e" />
        </el-select>
        <el-input v-model="q.userName" placeholder="Người dùng" clearable style="width: 160px" @keyup.enter="search" @clear="search" />
        <el-text type="info">Lưu trên MongoDB (collection audit_logs), ghi tự động bởi EF Core SaveChangesInterceptor.</el-text>
      </div>
      <el-table :data="rows" border size="small">
        <el-table-column label="Thời gian" width="170"><template #default="{ row }">{{ dateTime(row.timestamp) }}</template></el-table-column>
        <el-table-column prop="userName" label="Người dùng" width="110" />
        <el-table-column prop="entity" label="Đối tượng" width="150" />
        <el-table-column prop="entityId" label="ID" width="70" />
        <el-table-column prop="action" label="Hành động" width="120" />
        <el-table-column label="Thay đổi" min-width="300">
          <template #default="{ row }">
            <div v-for="(v, k) in row.changes" :key="k" style="font-size: 12px"><b>{{ k }}</b>: {{ v }}</div>
          </template>
        </el-table-column>
      </el-table>
      <div class="pager">
        <el-pagination v-model:current-page="q.page" v-model:page-size="q.pageSize" :total="total" layout="total, prev, pager, next" background @current-change="load" />
      </div>
    </div>
  </div>
</template>
