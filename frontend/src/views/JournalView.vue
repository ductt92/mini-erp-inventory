<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { amount, date, money, sourceText, today } from '@/api/types'

const accounts = ref<any[]>([])
const rows = ref<any[]>([])
const total = ref(0)
const loading = ref(false)
const range = ref<[string, string] | null>(null)
const q = reactive<Record<string, any>>({ page: 1, pageSize: 20, search: '', source: undefined, accountCode: undefined })

async function load() {
  loading.value = true
  try {
    const params: Record<string, any> = { ...q, from: range.value?.[0], to: range.value?.[1] }
    Object.keys(params).forEach((k) => (params[k] === '' || params[k] == null) && delete params[k])
    const { data } = await http.get('/accounting/journal', { params })
    rows.value = data.items
    total.value = data.total
  } catch (e) { ElMessage.error(errorMessage(e)) } finally { loading.value = false }
}
function search() { q.page = 1; load() }
onMounted(async () => { accounts.value = (await http.get('/accounting/accounts')).data; load() })
const postable = computed(() => accounts.value.filter((a) => !accounts.value.some((c) => c.parentCode === a.code)))
// tài khoản có sổ chi tiết chỉ ghi qua chứng từ (khớp với chặn ở API)
const locked = ['131', '156', '331']
const manualAccounts = computed(() => postable.value.filter((a) => !locked.includes(a.code)))

// một dòng / dòng bút toán: in số chứng từ ở dòng đầu
const flat = computed(() => rows.value.flatMap((e) => e.lines.map((l: any, i: number) => ({ ...l, entry: e, first: i === 0, span: e.lines.length }))))
function spans({ row, columnIndex }: any) {
  if (columnIndex > 3) return { rowspan: 1, colspan: 1 }
  return row.first ? { rowspan: row.span, colspan: 1 } : { rowspan: 0, colspan: 0 }
}

// ----- bút toán tay
const dlg = ref(false)
const saving = ref(false)
const form = reactive({ date: today(), description: '', lines: [] as { accountCode: string; debit: number; credit: number; partnerCode: string }[] })
function openManual() {
  form.date = today(); form.description = ''
  form.lines = [{ accountCode: '642', debit: 0, credit: 0, partnerCode: '' }, { accountCode: '111', debit: 0, credit: 0, partnerCode: '' }]
  dlg.value = true
}
const dr = computed(() => form.lines.reduce((t, l) => t + (l.debit || 0), 0))
const cr = computed(() => form.lines.reduce((t, l) => t + (l.credit || 0), 0))
async function saveManual() {
  if (!form.description.trim()) return ElMessage.warning('Nhập diễn giải')
  if (dr.value <= 0 || dr.value !== cr.value) return ElMessage.warning('Tổng Nợ phải bằng tổng Có và lớn hơn 0')
  saving.value = true
  try {
    const { data } = await http.post('/accounting/journal', {
      date: form.date, description: form.description,
      lines: form.lines.filter((l) => l.debit || l.credit).map((l) => ({ ...l, partnerCode: l.partnerCode || null }))
    })
    ElMessage.success(`Đã ghi ${data.code}`)
    dlg.value = false
    search()
  } catch (e) { ElMessage.error(errorMessage(e)) } finally { saving.value = false }
}
async function remove(e: any) {
  try { await ElMessageBox.confirm(`Xoá bút toán tay ${e.code}?`, 'Xác nhận', { type: 'warning' }) } catch { return }
  try { await http.delete(`/accounting/journal/${e.id}`); ElMessage.success('Đã xoá'); load() } catch (err) { ElMessage.error(errorMessage(err)) }
}
</script>

<template>
  <div class="page-card">
    <div class="toolbar">
      <el-input v-model="q.search" placeholder="Số BT / chứng từ / diễn giải" clearable style="width: 240px" prefix-icon="Search" @keyup.enter="search" @clear="search" />
      <el-select v-model="q.source" placeholder="Nguồn" clearable style="width: 160px" @change="search">
        <el-option v-for="(t, k) in sourceText" :key="k" :label="t" :value="k" />
      </el-select>
      <el-select v-model="q.accountCode" placeholder="Tài khoản" clearable filterable style="width: 230px" @change="search">
        <el-option v-for="a in accounts" :key="a.code" :label="`${a.code} · ${a.name}`" :value="a.code" />
      </el-select>
      <el-date-picker v-model="range" type="daterange" value-format="YYYY-MM-DD" start-placeholder="Từ ngày" end-placeholder="Đến ngày" style="width: 250px" @change="search" />
      <div class="spacer" />
      <el-button type="primary" icon="Plus" @click="openManual">Bút toán tay</el-button>
    </div>
    <div class="table-wrap"><el-table v-loading="loading" :data="flat" :span-method="spans" size="small" border>
      <el-table-column label="Ngày" width="100"><template #default="{ row }">{{ date(row.entry.date) }}</template></el-table-column>
      <el-table-column label="Số BT" width="140">
        <template #default="{ row }"><span class="cell-strong">{{ row.entry.code }}</span><span class="cell-sub">{{ sourceText[row.entry.source] }}</span></template>
      </el-table-column>
      <el-table-column label="Chứng từ" width="130"><template #default="{ row }">{{ row.entry.sourceCode }}</template></el-table-column>
      <el-table-column label="Diễn giải" min-width="260">
        <template #default="{ row }">{{ row.entry.description }}
          <el-button v-if="row.entry.source === 'Manual'" link type="danger" size="small" icon="Delete" @click="remove(row.entry)">Xoá</el-button>
          <span class="cell-sub">{{ row.entry.createdBy }}</span></template>
      </el-table-column>
      <el-table-column label="Tài khoản" min-width="220">
        <template #default="{ row }"><span :style="{ paddingLeft: row.credit ? '18px' : 0 }">{{ row.accountCode }} · {{ row.accountName }}</span>
          <span v-if="row.partnerCode" class="cell-sub" :style="{ paddingLeft: row.credit ? '18px' : 0 }">Đối tượng: {{ row.partnerCode }}</span></template>
      </el-table-column>
      <el-table-column label="Nợ" width="140" align="right"><template #default="{ row }"><span class="num">{{ amount(row.debit) }}</span></template></el-table-column>
      <el-table-column label="Có" width="140" align="right"><template #default="{ row }"><span class="num">{{ amount(row.credit) }}</span></template></el-table-column>
    </el-table></div>
    <div class="pager">
      <el-pagination v-model:current-page="q.page" v-model:page-size="q.pageSize" :total="total" :page-sizes="[20, 50, 100]"
                     layout="total, sizes, prev, pager, next" background @current-change="load" @size-change="search" />
    </div>

    <el-dialog append-to-body v-model="dlg" title="Bút toán tay" width="760px" destroy-on-close>
      <p class="note" style="margin-top: -8px">Cho chi phí, thu nhập, tiền, thuế, vốn… TK 131, 156, 331 chỉ ghi qua chứng từ (phiếu nhập, đơn bán, phiếu thu chi) để sổ cái luôn khớp sổ chi tiết.
        Không ghi được vào kỳ đã khoá.</p>
      <div class="toolbar">
        <el-date-picker v-model="form.date" type="date" value-format="YYYY-MM-DD" style="width: 160px" />
        <el-input v-model="form.description" placeholder="Diễn giải (VD: Chi tiếp khách, trả tiền điện tháng 11)" style="flex: 1" />
      </div>
      <el-table :data="form.lines" size="small">
        <el-table-column label="Tài khoản" min-width="230">
          <template #default="{ row }"><el-select v-model="row.accountCode" filterable size="small" style="width: 100%">
            <el-option v-for="a in manualAccounts" :key="a.code" :label="`${a.code} · ${a.name}`" :value="a.code" /></el-select></template>
        </el-table-column>
        <el-table-column label="Nợ" width="150"><template #default="{ row }"><el-input-number v-model="row.debit" :min="0" :controls="false" size="small" style="width: 100%" @change="row.debit && (row.credit = 0)" /></template></el-table-column>
        <el-table-column label="Có" width="150"><template #default="{ row }"><el-input-number v-model="row.credit" :min="0" :controls="false" size="small" style="width: 100%" @change="row.credit && (row.debit = 0)" /></template></el-table-column>
        <el-table-column width="46"><template #default="{ $index }"><el-button link type="danger" icon="Delete" :disabled="form.lines.length <= 2" @click="form.lines.splice($index, 1)" /></template></el-table-column>
      </el-table>
      <el-button link type="primary" icon="Plus" style="margin-top: 8px" @click="form.lines.push({ accountCode: '', debit: 0, credit: 0, partnerCode: '' })">Thêm dòng</el-button>
      <template #footer><div class="dlg-foot">
        <span class="note" :class="{ neg: dr !== cr }">Nợ {{ money(dr) }} · Có {{ money(cr) }}{{ dr !== cr ? ' · chưa cân' : '' }}</span>
        <el-button @click="dlg = false">Huỷ</el-button>
        <el-button type="primary" :loading="saving" @click="saveManual">Ghi sổ</el-button>
      </div></template>
    </el-dialog>
  </div>
</template>
