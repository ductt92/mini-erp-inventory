<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { dateTime, money } from '@/api/types'

const auth = useAuthStore()
const rows = ref<any[]>([])
const loading = ref(false)
async function load() {
  loading.value = true
  try { rows.value = (await http.get('/accounting/periods')).data } finally { loading.value = false }
}
onMounted(load)
const isAdmin = computed(() => auth.user?.role === 'Admin')
const label = (r: any) => `${String(r.month).padStart(2, '0')}/${r.year}`
// chỉ khoá được tháng sớm nhất còn mở đã kết thúc; chỉ mở lại được tháng khoá gần nhất
const nextClose = computed(() => {
  const now = new Date()
  return [...rows.value].filter((r) => !r.isClosed && (r.year < now.getFullYear() || (r.year === now.getFullYear() && r.month < now.getMonth() + 1)))
    .sort((a, b) => a.year - b.year || a.month - b.month)[0]
})
const lastClosed = computed(() => [...rows.value].filter((r) => r.isClosed).sort((a, b) => b.year - a.year || b.month - a.month)[0])
async function act(r: any, kind: 'close' | 'reopen') {
  const msg = kind === 'close'
    ? `Khoá sổ tháng ${label(r)}? Sau khi khoá, không lập, sửa hay xoá chứng từ (nhập, xuất, bán, thu, chi, bút toán tay) có ngày trong tháng này.`
    : `Mở lại tháng ${label(r)}? Chứng từ trong tháng sẽ sửa được trở lại.`
  try { await ElMessageBox.confirm(msg, kind === 'close' ? 'Khoá sổ' : 'Mở sổ', { type: 'warning' }) } catch { return }
  try {
    rows.value = (await http.post(`/accounting/periods/${kind}`, { year: r.year, month: r.month })).data
    ElMessage.success(kind === 'close' ? `Đã khoá ${label(r)}` : `Đã mở lại ${label(r)}`)
  } catch (e) { ElMessage.error(errorMessage(e)) }
}
</script>

<template>
  <div class="page-card">
    <p class="note" style="margin: 0 0 14px">Khoá tuần tự từng tháng đã kết thúc; chỉ Admin được khoá hoặc mở lại, và chỉ mở được tháng khoá gần nhất.
      Mọi thao tác sinh chứng từ đều kiểm tra kỳ trước khi ghi.</p>
    <div class="table-wrap"><el-table v-loading="loading" :data="rows">
      <el-table-column label="Kỳ" width="110"><template #default="{ row }"><span class="cell-strong">{{ label(row) }}</span></template></el-table-column>
      <el-table-column prop="entryCount" label="Số bút toán" width="120" align="right" />
      <el-table-column label="Tổng phát sinh" width="180" align="right"><template #default="{ row }"><span class="num">{{ money(row.amount) }}</span></template></el-table-column>
      <el-table-column label="Trạng thái" width="140">
        <template #default="{ row }"><el-tag disable-transitions :type="row.isClosed ? 'info' : 'success'"><el-icon><Lock v-if="row.isClosed" /><Unlock v-else /></el-icon> {{ row.isClosed ? 'Đã khoá' : 'Đang mở' }}</el-tag></template>
      </el-table-column>
      <el-table-column label="Khoá bởi" min-width="200"><template #default="{ row }">{{ row.closedBy ? `${row.closedBy} · ${dateTime(row.closedAt)}` : '' }}</template></el-table-column>
      <el-table-column v-if="isAdmin" label="Thao tác" width="140">
        <template #default="{ row }">
          <el-button v-if="nextClose && row === nextClose" type="primary" size="small" icon="Lock" @click="act(row, 'close')">Khoá sổ</el-button>
          <el-button v-if="lastClosed && row === lastClosed" size="small" icon="Unlock" @click="act(row, 'reopen')">Mở lại</el-button>
        </template>
      </el-table-column>
    </el-table></div>
  </div>
</template>
