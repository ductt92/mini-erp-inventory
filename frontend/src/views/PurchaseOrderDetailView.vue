<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { useMobile } from '@/composables/useMobile'
import { date, dateTime, money, poStatusText, poStatusType, type PurchaseOrder } from '@/api/types'

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()
const mobile = useMobile()
const po = ref<PurchaseOrder | null>(null)
const busy = ref(false)
const id = Number(route.params.id)

async function load() { po.value = (await http.get(`/purchase-orders/${id}`)).data }
onMounted(load)

const isAdmin = computed(() => auth.user?.role === 'Admin')
// Nút thao tác hiện theo trạng thái đơn + vai trò người dùng
const actions = computed(() => {
  const s = po.value?.status ?? ''
  return [
    { key: 'edit', label: 'Sửa', type: 'default', show: s === 'Draft' && auth.can('purchasing') },
    { key: 'submit', label: 'Gửi duyệt', type: 'primary', show: s === 'Draft' && auth.can('purchasing') },
    { key: 'approve', label: 'Duyệt', type: 'success', show: s === 'Submitted' && auth.can('approver') },
    { key: 'approve', label: 'Duyệt cấp 2', type: 'success', show: s === 'AwaitingFinalApproval' && isAdmin.value },
    { key: 'reject', label: 'Từ chối', type: 'danger', show: (s === 'Submitted' && auth.can('approver')) || (s === 'AwaitingFinalApproval' && isAdmin.value) },
    { key: 'receive', label: s === 'PartiallyReceived' ? 'Nhập đợt tiếp' : 'Nhập kho', type: 'success', show: ['Approved', 'PartiallyReceived'].includes(s) && auth.can('stockOperator') },
    { key: 'close-short', label: 'Chốt đơn thiếu', type: 'warning', show: s === 'PartiallyReceived' && auth.can('stockOperator') },
    { key: 'reopen', label: 'Mở lại để sửa', type: 'warning', show: s === 'Rejected' && auth.can('purchasing') },
    { key: 'cancel', label: 'Huỷ đơn', type: 'danger', show: ['Draft', 'Submitted', 'AwaitingFinalApproval', 'Approved'].includes(s) && auth.can('purchasing') },
    { key: 'delete', label: 'Xoá', type: 'danger', show: ['Draft', 'Rejected', 'Cancelled'].includes(s) && auth.can('purchasing') }
  ].filter((a) => a.show)
})

async function run(key: string) {
  if (key === 'edit') return router.push(`/purchase-orders/${id}/edit`)
  if (key === 'receive') return openReceive()
  let body: any = undefined
  try {
    if (key === 'reject' || key === 'close-short') {
      const title = key === 'reject' ? 'Từ chối đơn' : 'Chốt đơn ở số đã giao'
      const { value } = await ElMessageBox.prompt(key === 'reject' ? 'Lý do từ chối' : 'Lý do NCC không giao nốt', title,
        { inputValidator: (v) => !!v?.trim() || 'Bắt buộc nhập lý do' })
      body = { reason: value }
    } else {
      const big = po.value!.requiresSecondApproval && po.value!.status === 'Submitted'
      const text: Record<string, string> = {
        submit: 'Gửi đơn cho quản lý duyệt?',
        approve: big ? `Đơn trên ${money(po.value!.secondApprovalThreshold)}: sau bước này cần giám đốc (Admin khác) duyệt cấp 2. Tiếp tục?` : 'Duyệt đơn này?',
        reopen: 'Đưa đơn về Nháp để sửa?', cancel: 'Huỷ đơn này?', delete: 'Xoá vĩnh viễn đơn này?'
      }
      await ElMessageBox.confirm(text[key], po.value?.code ?? '', { type: key === 'delete' || key === 'cancel' ? 'warning' : 'info' })
    }
  } catch { return }
  busy.value = true
  try {
    if (key === 'delete') { await http.delete(`/purchase-orders/${id}`); ElMessage.success('Đã xoá'); return router.push('/purchase-orders') }
    po.value = (await http.post(`/purchase-orders/${id}/${key}`, body)).data
    ElMessage.success('Đã cập nhật: ' + poStatusText[po.value!.status])
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    busy.value = false
  }
}

// ----- nhập kho từng đợt: mặc định nhập hết phần còn thiếu, sửa số theo hàng thực nhận
const receiveOpen = ref(false)
const receiveQty = ref<Record<number, number>>({})
const receiveNote = ref('')
function openReceive() {
  receiveQty.value = Object.fromEntries(po.value!.lines.map((l) => [l.productId, l.remainingQuantity ?? l.quantity]))
  receiveNote.value = ''
  receiveOpen.value = true
}
const receiveTotal = computed(() => po.value?.lines.reduce((t, l) => t + (receiveQty.value[l.productId] ?? 0) * l.unitPrice, 0) ?? 0)
const receiveAll = computed(() => po.value?.lines.every((l) => (receiveQty.value[l.productId] ?? 0) === (l.remainingQuantity ?? 0)) ?? false)
async function submitReceive() {
  const lines = po.value!.lines.filter((l) => (receiveQty.value[l.productId] ?? 0) > 0)
    .map((l) => ({ productId: l.productId, quantity: receiveQty.value[l.productId] }))
  if (!lines.length) return ElMessage.warning('Chưa nhập số lượng nào')
  busy.value = true
  try {
    po.value = (await http.post(`/purchase-orders/${id}/receive`, { lines, note: receiveNote.value || null })).data
    receiveOpen.value = false
    ElMessage.success(`Đã nhập kho, ghi Nợ 156 / Có 331: ${poStatusText[po.value!.status]}`)
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    busy.value = false
  }
}

const timeline = computed(() => {
  const p = po.value
  if (!p) return []
  const rejected = p.status === 'Rejected'
  const steps = [
    { t: 'Tạo đơn', by: p.createdBy, at: undefined as string | undefined, ok: true, bad: false },
    { t: 'Gửi duyệt', by: p.submittedBy, at: p.submittedAt, ok: !!p.submittedAt, bad: false }
  ]
  if (p.requiresSecondApproval) {
    const firstRejected = rejected && !p.firstApprovedAt
    steps.push({ t: firstRejected ? `Từ chối: ${p.rejectReason}` : 'Duyệt cấp 1 (quản lý)', by: firstRejected ? p.approvedBy : p.firstApprovedBy,
      at: firstRejected ? p.approvedAt : p.firstApprovedAt, ok: !!p.firstApprovedAt, bad: firstRejected })
    if (!firstRejected)
      steps.push({ t: rejected ? `Từ chối: ${p.rejectReason}` : 'Duyệt cấp 2 (giám đốc)', by: p.approvedBy, at: p.approvedAt, ok: !!p.approvedAt, bad: rejected })
  } else {
    steps.push({ t: rejected ? `Từ chối: ${p.rejectReason}` : 'Duyệt', by: p.approvedBy, at: p.approvedAt, ok: !!p.approvedAt, bad: rejected })
  }
  for (const [i, r] of p.receipts.entries()) steps.push({ t: `Nhập đợt ${i + 1}: ${r.code}`, by: r.receivedBy, at: r.receivedAt, ok: true, bad: false })
  if (p.shortCloseReason) steps.push({ t: `Chốt thiếu: ${p.shortCloseReason}`, by: undefined, at: undefined, ok: true, bad: false })
  else if (!p.receipts.length) steps.push({ t: 'Nhập kho', by: undefined, at: undefined, ok: false, bad: false })
  return steps
})
const progress = computed(() => po.value && po.value.totalAmount ? Math.round((po.value.receivedAmount / po.value.totalAmount) * 100) : 0)
</script>

<template>
  <div v-if="po" class="po">
    <section class="card po__main">
      <div class="po__head">
        <div class="po__title">
          <span class="eyebrow">Đơn mua hàng</span>
          <h2>{{ po.code }}</h2>
        </div>
        <el-tag disable-transitions :type="poStatusType[po.status]" size="large" class="status">{{ poStatusText[po.status] }}</el-tag>
        <el-tag v-if="po.requiresSecondApproval" disable-transitions type="warning" effect="plain">Trên {{ money(po.secondApprovalThreshold) }}: duyệt 2 cấp</el-tag>
        <div class="po__actions">
          <el-button v-for="a in actions" :key="a.key + a.label" :type="a.type as any" :loading="busy" @click="run(a.key)">{{ a.label }}</el-button>
        </div>
      </div>
      <el-alert v-if="po.status === 'AwaitingFinalApproval' && !isAdmin" type="warning" :closable="false" show-icon style="margin-bottom: 16px"
                :title="`Đã qua quản lý (${po.firstApprovedBy}); chờ giám đốc (Admin) duyệt cấp 2.`" />
      <el-descriptions :column="mobile ? 1 : 2" border>
        <el-descriptions-item label="Nhà cung cấp">{{ po.supplierName }}</el-descriptions-item>
        <el-descriptions-item label="Kho nhận">{{ po.warehouseName }}</el-descriptions-item>
        <el-descriptions-item label="Ngày đặt">{{ date(po.orderDate) }}</el-descriptions-item>
        <el-descriptions-item label="Dự kiến nhận">{{ date(po.expectedDate) }}</el-descriptions-item>
        <el-descriptions-item label="Đã nhập">
          <div class="recv"><el-progress :percentage="progress" :stroke-width="8" style="flex: 1" />
          <span class="num">{{ money(po.receivedAmount) }}</span></div>
        </el-descriptions-item>
        <el-descriptions-item label="Ghi chú">{{ po.note }}</el-descriptions-item>
      </el-descriptions>
      <h3 class="section-title" style="margin-top: 22px">Dòng hàng</h3>
      <div class="table-wrap">
        <el-table :data="po.lines" show-summary :summary-method="() => ['', 'Tổng cộng', '', '', '', '', money(po!.totalAmount)]">
          <el-table-column type="index" label="#" width="50" />
          <el-table-column label="Sản phẩm" min-width="220">
            <template #default="{ row }"><span class="cell-strong">{{ row.productName }}</span><span class="cell-sub">{{ row.sku }} · {{ row.unit }}</span></template>
          </el-table-column>
          <el-table-column prop="quantity" label="Đặt" width="80" align="right" />
          <el-table-column label="Đã nhập" width="90" align="right">
            <template #default="{ row }"><span class="num" :class="{ pos: row.remainingQuantity === 0 && row.receivedQuantity > 0 }">{{ row.receivedQuantity }}</span></template>
          </el-table-column>
          <el-table-column label="Còn thiếu" width="96" align="right">
            <template #default="{ row }"><span class="num" :class="{ neg: row.remainingQuantity > 0 && po!.status === 'PartiallyReceived' }">{{ row.remainingQuantity || '' }}</span></template>
          </el-table-column>
          <el-table-column label="Đơn giá" width="140" align="right"><template #default="{ row }"><span class="num">{{ money(row.unitPrice) }}</span></template></el-table-column>
          <el-table-column label="Thành tiền" width="160" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.lineTotal) }}</span></template></el-table-column>
        </el-table>
      </div>

      <template v-if="po.receipts.length">
        <h3 class="section-title" style="margin-top: 22px">Phiếu nhập kho ({{ po.receipts.length }})</h3>
        <p class="note" style="margin: -6px 0 10px">Mỗi đợt nhập là một chứng từ công nợ: hạn trả tính từ ngày nhập, phiếu chi phân bổ vào từng phiếu.</p>
        <div class="table-wrap">
          <el-table :data="po.receipts">
            <el-table-column type="expand">
              <template #default="{ row }">
                <ul class="rlines"><li v-for="l in row.lines" :key="l.sku">{{ l.sku }} · {{ l.productName }}: <b>{{ l.quantity }}</b> × {{ money(l.unitCost) }}</li></ul>
              </template>
            </el-table-column>
            <el-table-column prop="code" label="Số phiếu" width="130" />
            <el-table-column label="Ngày nhập" width="150"><template #default="{ row }">{{ dateTime(row.receivedAt) }}</template></el-table-column>
            <el-table-column prop="receivedBy" label="Thủ kho" width="110" />
            <el-table-column label="Giá trị" width="150" align="right"><template #default="{ row }"><span class="num">{{ money(row.totalAmount) }}</span></template></el-table-column>
            <el-table-column label="Đã trả" width="150" align="right"><template #default="{ row }"><span class="num">{{ money(row.paidAmount) }}</span></template></el-table-column>
            <el-table-column label="Hạn trả" width="110"><template #default="{ row }">{{ date(row.dueDate) }}</template></el-table-column>
            <el-table-column prop="note" label="Ghi chú" min-width="160" />
          </el-table>
        </div>
      </template>
    </section>
    <aside class="card po__side">
      <h3 class="card__title">Quy trình</h3>
      <p class="card__sub">Mỗi bước ghi người làm và thời điểm</p>
      <ol class="steps">
        <li v-for="(st, i) in timeline" :key="i" :class="{ 'is-done': st.ok && !st.bad, 'is-bad': st.bad }">
          <span class="steps__dot"><el-icon><CloseBold v-if="st.bad" /><Select v-else-if="st.ok" /></el-icon></span>
          <div>
            <div class="steps__t">{{ st.t }}</div>
            <div v-if="st.by || st.at" class="steps__m">{{ [st.by, dateTime(st.at)].filter(Boolean).join(' · ') }}</div>
          </div>
        </li>
      </ol>
    </aside>

    <el-dialog append-to-body v-model="receiveOpen" :title="`Nhập kho ${po.code}`" width="720px" destroy-on-close>
      <p class="note" style="margin-top: -8px">Ghi số thực nhận. Nhận thiếu thì đơn chuyển "Nhập một phần", phần còn lại nhập đợt sau hoặc chốt thiếu.
        Giá vốn bình quân của mặt hàng được tính lại theo giá nhập.</p>
      <div class="table-wrap">
        <el-table :data="po.lines.filter((l) => (l.remainingQuantity ?? 0) > 0)" size="small">
          <el-table-column label="Sản phẩm" min-width="200">
            <template #default="{ row }"><span class="cell-strong">{{ row.productName }}</span><span class="cell-sub">{{ row.sku }}</span></template>
          </el-table-column>
          <el-table-column label="Còn thiếu" width="90" align="right"><template #default="{ row }">{{ row.remainingQuantity }}</template></el-table-column>
          <el-table-column label="Thực nhận" width="150">
            <template #default="{ row }">
              <el-input-number v-model="receiveQty[row.productId]" :min="0" :max="row.remainingQuantity" size="small" controls-position="right" style="width: 120px" />
            </template>
          </el-table-column>
          <el-table-column label="Giá trị" width="140" align="right">
            <template #default="{ row }"><span class="num">{{ money((receiveQty[row.productId] ?? 0) * row.unitPrice) }}</span></template>
          </el-table-column>
        </el-table>
      </div>
      <el-input v-model="receiveNote" placeholder="Ghi chú đợt nhập (VD: NCC giao thiếu, hẹn tuần sau)" style="margin-top: 12px" />
      <template #footer><div class="dlg-foot">
        <span class="note">{{ receiveAll ? 'Nhập đủ' : 'Nhập một phần' }} · {{ money(receiveTotal) }}</span>
        <el-button @click="receiveOpen = false">Huỷ</el-button>
        <el-button type="primary" :loading="busy" @click="submitReceive">Xác nhận nhập kho</el-button>
      </div></template>
    </el-dialog>
  </div>
</template>

<style scoped>
.po{display:grid;grid-template-columns:minmax(0,1fr) 300px;gap:20px;align-items:start}
.po__head{display:flex;align-items:center;gap:12px 14px;flex-wrap:wrap;margin-bottom:18px}
.po__title h2{font:600 26px/1.15 var(--f-serif);letter-spacing:-.01em}
.po__actions{margin-left:auto;display:flex;gap:8px;flex-wrap:wrap}
.po__actions .el-button+.el-button{margin-left:0}
.recv{display:flex;align-items:center;gap:12px}
.rlines{margin:4px 0 4px 56px;padding:0;list-style:none;font-size:13px;line-height:1.8;color:var(--ink-2)}
@media (max-width:1100px){.po{grid-template-columns:1fr}}
@media (max-width:640px){.po__actions{margin-left:0;width:100%}.po__actions .el-button{flex:1}}
</style>
