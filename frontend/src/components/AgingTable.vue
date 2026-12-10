<!-- Tuổi nợ theo đối tác: chưa đến hạn / quá hạn 1–30 / 31–60 / 61–90 / trên 90 ngày, tính trên phần còn nợ của từng chứng từ. -->
<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { http } from '@/api/http'
import { money, pct } from '@/api/types'

const props = defineProps<{ kind: 'payable' | 'receivable' }>()
const data = ref<any>(null)
const loading = ref(false)
onMounted(async () => {
  loading.value = true
  try { data.value = (await http.get('/analytics/aging', { params: { kind: props.kind } })).data } finally { loading.value = false }
})
const buckets = [
  { key: 'notDue', label: 'Chưa đến hạn', color: 'var(--ok)' },
  { key: 'days1To30', label: 'Quá 1–30 ngày', color: 'var(--warn)' },
  { key: 'days31To60', label: 'Quá 31–60', color: '#d9822b' },
  { key: 'days61To90', label: 'Quá 61–90', color: 'var(--seal)' },
  { key: 'over90', label: 'Trên 90 ngày', color: '#7a1f1f' }
]
const summary = computed(() => data.value ? ['Tổng', '', ...buckets.map((b) => money(data.value.total[b.key])), money(data.value.total.total)] : [])
const share = (k: string) => (data.value?.total.total ? (data.value.total[k] / data.value.total.total) * 100 : 0)
</script>

<template>
  <div v-loading="loading">
    <template v-if="data">
      <div class="aging-bar" role="img" :aria-label="`Cơ cấu tuổi nợ, tổng ${money(data.total.total)}`">
        <span v-for="b in buckets" :key="b.key" :style="{ width: share(b.key) + '%', background: b.color }" :title="`${b.label}: ${money(data.total[b.key])}`" />
      </div>
      <div class="aging-legend">
        <span v-for="b in buckets" :key="b.key"><i :style="{ background: b.color }" />{{ b.label }} <b>{{ money(data.total[b.key]) }}</b> · {{ pct(share(b.key)) }}</span>
      </div>
      <div class="table-wrap"><el-table :data="data.rows" show-summary :summary-method="() => summary" size="small">
        <el-table-column label="Đối tác" min-width="240">
          <template #default="{ row }"><span class="cell-strong">{{ row.partnerName }}</span><span class="cell-sub">{{ row.partnerCode }} · {{ row.documents }} chứng từ</span></template>
        </el-table-column>
        <el-table-column label="" width="1" />
        <el-table-column v-for="b in buckets" :key="b.key" :label="b.label" width="130" align="right">
          <template #default="{ row }"><span class="num" :class="{ neg: b.key !== 'notDue' && row[b.key] > 0 }">{{ row[b.key] ? money(row[b.key]) : '' }}</span></template>
        </el-table-column>
        <el-table-column label="Còn nợ" width="150" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.total) }}</span></template></el-table-column>
      </el-table></div>
    </template>
  </div>
</template>

<style scoped>
.aging-bar{display:flex;height:14px;border-radius:7px;overflow:hidden;background:var(--line);margin-bottom:10px}
.aging-bar span{display:block;height:100%}
.aging-legend{display:flex;flex-wrap:wrap;gap:6px 18px;font-size:13px;color:var(--ink-2);margin-bottom:14px}
.aging-legend i{display:inline-block;width:10px;height:10px;border-radius:3px;margin-right:6px;vertical-align:-1px}
</style>
