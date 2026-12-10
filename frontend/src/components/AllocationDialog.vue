<!--
  Lập phiếu thu / phiếu chi có phân bổ vào chứng từ còn nợ (đơn bán đã giao / phiếu nhập kho).
  Để trống số phân bổ thì máy chủ trả dần theo hạn nợ cũ nhất trước (FIFO); bấm "Trả theo hạn" để xem trước.
-->
<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { date, money, today, type OpenDocument } from '@/api/types'

const props = defineProps<{
  modelValue: boolean
  title: string
  partyLabel: string
  partyKey: 'supplierId' | 'customerId'
  dateKey: 'paidAt' | 'receivedAt'
  parties: { label: string; value: number }[]
  openEndpoint: string
  saveEndpoint: string
}>()
const emit = defineEmits<{ (e: 'update:modelValue', v: boolean): void; (e: 'saved'): void }>()

const party = ref<number | null>(null)
const amount = ref(0)
const day = ref(today())
const method = ref('Chuyển khoản')
const note = ref('')
const docs = ref<OpenDocument[]>([])
const alloc = ref<Record<number, number>>({})
const saving = ref(false)
const loading = ref(false)

watch(() => props.modelValue, (v) => { if (v) { party.value = null; amount.value = 0; docs.value = []; alloc.value = {}; note.value = ''; day.value = today() } })
watch(party, async (id) => {
  docs.value = []
  alloc.value = {}
  if (!id) return
  loading.value = true
  try { docs.value = (await http.get(props.openEndpoint, { params: { [props.partyKey]: id } })).data }
  finally { loading.value = false }
})
const openTotal = computed(() => docs.value.reduce((t, d) => t + d.openAmount, 0))
const allocated = computed(() => Object.values(alloc.value).reduce((t, v) => t + (v || 0), 0))
const manual = computed(() => allocated.value > 0)

function fifo() {
  let left = amount.value
  const next: Record<number, number> = {}
  for (const d of [...docs.value].sort((a, b) => a.dueDate.localeCompare(b.dueDate))) {
    if (left <= 0) break
    const take = Math.min(left, d.openAmount)
    next[d.id] = take
    left -= take
  }
  alloc.value = next
}
function payAll() { amount.value = openTotal.value; fifo() }

async function save() {
  if (!party.value) return ElMessage.warning(`Chọn ${props.partyLabel.toLowerCase()}`)
  if (amount.value <= 0) return ElMessage.warning('Số tiền phải lớn hơn 0')
  if (manual.value && Math.abs(allocated.value - amount.value) > 0.5) return ElMessage.warning('Tổng phân bổ phải bằng số tiền')
  saving.value = true
  try {
    const allocations = manual.value ? Object.entries(alloc.value).filter(([, v]) => v > 0).map(([k, v]) => ({ documentId: Number(k), amount: v })) : []
    const { data } = await http.post(props.saveEndpoint, {
      [props.partyKey]: party.value, amount: amount.value, [props.dateKey]: day.value, method: method.value, note: note.value || null, allocations
    })
    ElMessage.success(`Đã lập ${data.code}, phân bổ vào ${data.allocations.length} chứng từ`)
    emit('update:modelValue', false)
    emit('saved')
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    saving.value = false
  }
}
</script>

<template>
  <el-dialog append-to-body :model-value="modelValue" :title="title" width="820px" destroy-on-close @update:model-value="(v: boolean) => emit('update:modelValue', v)">
    <el-form label-width="120px" label-position="top" class="alloc-form">
      <el-form-item :label="partyLabel" required>
        <el-select v-model="party" filterable style="width: 100%">
          <el-option v-for="o in parties" :key="o.value" :label="o.label" :value="o.value" />
        </el-select>
      </el-form-item>
      <el-form-item label="Số tiền" required>
        <el-input-number v-model="amount" :min="0" :step="1000000" controls-position="right" style="width: 100%" />
      </el-form-item>
      <el-form-item label="Ngày"><el-date-picker v-model="day" type="date" value-format="YYYY-MM-DD" style="width: 100%" /></el-form-item>
      <el-form-item label="Hình thức">
        <el-select v-model="method" style="width: 100%">
          <el-option v-for="m in ['Chuyển khoản', 'Tiền mặt', 'Bù trừ công nợ']" :key="m" :label="m" :value="m" />
        </el-select>
      </el-form-item>
    </el-form>

    <div class="card__head" style="margin: 6px 0 8px">
      <div>
        <h3 class="section-title" style="margin: 0">Chứng từ còn nợ</h3>
        <p class="note" style="margin: 0">Còn nợ {{ money(openTotal) }} · {{ docs.length }} chứng từ. Để trống cột phân bổ thì trả theo hạn cũ nhất trước.</p>
      </div>
      <div>
        <el-button size="small" :disabled="!docs.length" @click="payAll">Trả hết</el-button>
        <el-button size="small" :disabled="!docs.length || amount <= 0" @click="fifo">Phân bổ theo hạn</el-button>
        <el-button size="small" :disabled="!manual" @click="alloc = {}">Xoá phân bổ</el-button>
      </div>
    </div>
    <div class="table-wrap">
      <el-table v-loading="loading" :data="docs" size="small" max-height="300" empty-text="Chọn đối tượng để xem chứng từ còn nợ">
        <el-table-column prop="code" label="Chứng từ" width="130">
          <template #default="{ row }"><span class="cell-strong">{{ row.code }}</span><span v-if="row.purchaseOrderCode" class="cell-sub">{{ row.purchaseOrderCode }}</span></template>
        </el-table-column>
        <el-table-column label="Ngày" width="100"><template #default="{ row }">{{ date(row.receivedAt ?? row.deliveredAt) }}</template></el-table-column>
        <el-table-column label="Hạn" width="120">
          <template #default="{ row }">{{ date(row.dueDate) }}<span v-if="row.daysOverdue > 0" class="cell-sub neg">quá {{ row.daysOverdue }} ngày</span></template>
        </el-table-column>
        <el-table-column label="Giá trị" width="130" align="right"><template #default="{ row }"><span class="num">{{ money(row.totalAmount) }}</span></template></el-table-column>
        <el-table-column label="Còn nợ" width="130" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.openAmount) }}</span></template></el-table-column>
        <el-table-column label="Phân bổ" min-width="150">
          <template #default="{ row }">
            <el-input-number v-model="alloc[row.id]" :min="0" :max="row.openAmount" size="small" :controls="false" style="width: 100%" />
          </template>
        </el-table-column>
      </el-table>
    </div>
    <el-input v-model="note" placeholder="Ghi chú" style="margin-top: 12px" />
    <template #footer><div class="dlg-foot">
      <span class="note" :class="{ neg: manual && Math.abs(allocated - amount) > 0.5 }">
        {{ manual ? `Đã phân bổ ${money(allocated)} / ${money(amount)}` : 'Tự phân bổ theo hạn (FIFO)' }}
      </span>
      <el-button @click="emit('update:modelValue', false)">Huỷ</el-button>
      <el-button type="primary" :loading="saving" @click="save">Lưu phiếu</el-button>
    </div></template>
  </el-dialog>
</template>

<style scoped>
.alloc-form{display:grid;grid-template-columns:2fr 1.2fr 1fr 1fr;gap:0 12px}
@media (max-width:760px){.alloc-form{grid-template-columns:1fr 1fr}}
</style>
