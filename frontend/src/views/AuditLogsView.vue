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
const groups = (st: any) => [
  { title: 'Theo đối tượng', items: st.byEntity },
  { title: 'Theo hành động', items: st.byAction },
  { title: 'Theo người dùng', items: st.byUser }
].map((g) => ({ ...g, items: (g.items ?? []).slice(0, 6), max: Math.max(1, ...(g.items ?? []).map((i: any) => i.count)) }))
const actionType = (a: string) => (/delete|xo/i.test(a) ? 'danger' : /add|create|insert/i.test(a) ? 'success' : 'primary')
onMounted(async () => { load(); stats.value = (await http.get('/audit-logs/stats', { params: { days: 30 } })).data })
</script>

<template>
  <div class="stack">
    <div v-if="stats" class="grid-3">
      <section v-for="g in groups(stats)" :key="g.title" class="card">
        <h2 class="card__title">{{ g.title }}</h2>
        <p class="card__sub">30 ngày gần nhất</p>
        <ul class="counts">
          <li v-for="i in g.items" :key="i.key">
            <span>{{ i.key }}</span><b>{{ i.count }}</b>
            <span class="counts__bar"><i :style="{ width: (i.count / g.max) * 100 + '%' }" /></span>
          </li>
        </ul>
      </section>
    </div>
    <div class="page-card">
      <div class="toolbar">
        <el-select v-model="q.entity" placeholder="Đối tượng" clearable style="width: 200px" @change="search">
          <el-option v-for="e in entities" :key="e" :label="e" :value="e" />
        </el-select>
        <el-input v-model="q.userName" placeholder="Người dùng" clearable prefix-icon="User" style="width: 180px" @keyup.enter="search" @clear="search" />
        <p class="note" style="margin: 0; flex: 1 1 260px">Lưu trên MongoDB (collection <code>audit_logs</code>), ghi tự động bởi EF Core SaveChangesInterceptor.</p>
      </div>
      <div class="table-wrap"><el-table :data="rows">
        <el-table-column label="Thời gian" width="170"><template #default="{ row }"><span class="num">{{ dateTime(row.timestamp) }}</span></template></el-table-column>
        <el-table-column prop="userName" label="Người dùng" width="120">
          <template #default="{ row }"><span class="cell-strong">{{ row.userName }}</span></template>
        </el-table-column>
        <el-table-column label="Đối tượng" width="170">
          <template #default="{ row }">{{ row.entity }}<span class="cell-sub">#{{ row.entityId }}</span></template>
        </el-table-column>
        <el-table-column label="Hành động" width="130">
          <template #default="{ row }"><el-tag disable-transitions :type="actionType(String(row.action))">{{ row.action }}</el-tag></template>
        </el-table-column>
        <el-table-column label="Thay đổi" min-width="300">
          <template #default="{ row }">
            <div v-for="(v, k) in row.changes" :key="k" class="change"><b>{{ k }}</b> <span>{{ v }}</span></div>
          </template>
        </el-table-column>
      </el-table></div>
      <div class="pager">
        <el-pagination v-model:current-page="q.page" v-model:page-size="q.pageSize" :total="total" layout="total, prev, pager, next" background @current-change="load" />
      </div>
    </div>
  </div>
</template>

<style scoped>
.change{font-size:12.5px;line-height:1.5;word-break:break-word}
.change b{color:var(--ink);font-weight:600}
.change span{color:var(--muted)}
</style>
