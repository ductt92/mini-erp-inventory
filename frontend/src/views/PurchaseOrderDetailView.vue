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

// Nút thao tác hiện theo trạng thái đơn + vai trò người dùng
const actions = computed(() => {
  const s = po.value?.status
  return [
    { key: 'edit', label: 'Sửa', type: 'default', show: s === 'Draft' && auth.can('purchasing') },
    { key: 'submit', label: 'Gửi duyệt', type: 'primary', show: s === 'Draft' && auth.can('purchasing') },
    { key: 'approve', label: 'Duyệt', type: 'success', show: s === 'Submitted' && auth.can('approver') },
    { key: 'reject', label: 'Từ chối', type: 'danger', show: s === 'Submitted' && auth.can('approver') },
    { key: 'receive', label: 'Nhập kho', type: 'success', show: s === 'Approved' && auth.can('stockOperator') },
    { key: 'reopen', label: 'Mở lại để sửa', type: 'warning', show: s === 'Rejected' && auth.can('purchasing') },
    { key: 'cancel', label: 'Huỷ đơn', type: 'danger', show: ['Draft', 'Submitted', 'Approved'].includes(s ?? '') && auth.can('purchasing') },
    { key: 'delete', label: 'Xoá', type: 'danger', show: ['Draft', 'Rejected', 'Cancelled'].includes(s ?? '') && auth.can('purchasing') }
  ].filter((a) => a.show)
})

async function run(key: string) {
  if (key === 'edit') return router.push(`/purchase-orders/${id}/edit`)
  let body: any = undefined
  try {
    if (key === 'reject') {
      const { value } = await ElMessageBox.prompt('Lý do từ chối', 'Từ chối đơn', { inputValidator: (v) => !!v?.trim() || 'Bắt buộc nhập lý do' })
      body = { reason: value }
    } else {
      const text: Record<string, string> = { submit: 'Gửi đơn cho quản lý duyệt?', approve: 'Duyệt đơn này?', receive: 'Xác nhận đã nhận đủ hàng và nhập kho?',
        reopen: 'Đưa đơn về Nháp để sửa?', cancel: 'Huỷ đơn này?', delete: 'Xoá vĩnh viễn đơn này?' }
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

const timeline = computed(() => {
  const p = po.value
  if (!p) return []
  return [
    { t: 'Tạo đơn', by: p.createdBy, at: undefined as string | undefined, ok: true, bad: false },
    { t: 'Gửi duyệt', by: p.submittedBy, at: p.submittedAt, ok: !!p.submittedAt, bad: false },
    { t: p.status === 'Rejected' ? `Từ chối: ${p.rejectReason}` : 'Duyệt', by: p.approvedBy, at: p.approvedAt, ok: !!p.approvedAt, bad: p.status === 'Rejected' },
    { t: 'Nhập kho', by: p.receivedBy, at: p.receivedAt, ok: !!p.receivedAt, bad: false }
  ]
})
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
        <div class="po__actions">
          <el-button v-for="a in actions" :key="a.key" :type="a.type as any" :loading="busy" @click="run(a.key)">{{ a.label }}</el-button>
        </div>
      </div>
      <el-descriptions :column="mobile ? 1 : 2" border>
        <el-descriptions-item label="Nhà cung cấp">{{ po.supplierName }}</el-descriptions-item>
        <el-descriptions-item label="Kho nhận">{{ po.warehouseName }}</el-descriptions-item>
        <el-descriptions-item label="Ngày đặt">{{ date(po.orderDate) }}</el-descriptions-item>
        <el-descriptions-item label="Dự kiến nhận">{{ date(po.expectedDate) }}</el-descriptions-item>
        <el-descriptions-item label="Ghi chú" :span="mobile ? 1 : 2">{{ po.note }}</el-descriptions-item>
      </el-descriptions>
      <h3 class="section-title" style="margin-top: 22px">Dòng hàng</h3>
      <div class="table-wrap">
        <el-table :data="po.lines" show-summary :summary-method="() => ['', 'Tổng cộng', '', '', '', money(po!.totalAmount)]">
          <el-table-column type="index" label="#" width="50" />
          <el-table-column label="Sản phẩm" min-width="220">
            <template #default="{ row }"><span class="cell-strong">{{ row.productName }}</span><span class="cell-sub">{{ row.sku }}</span></template>
          </el-table-column>
          <el-table-column prop="unit" label="ĐVT" width="80" />
          <el-table-column prop="quantity" label="SL" width="80" align="right" />
          <el-table-column label="Đơn giá" width="140" align="right"><template #default="{ row }"><span class="num">{{ money(row.unitPrice) }}</span></template></el-table-column>
          <el-table-column label="Thành tiền" width="160" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.lineTotal) }}</span></template></el-table-column>
        </el-table>
      </div>
    </section>
    <aside class="card po__side">
      <h3 class="card__title">Quy trình duyệt</h3>
      <p class="card__sub">Mỗi bước ghi người làm và thời điểm</p>
      <ol class="steps">
        <li v-for="st in timeline" :key="st.t" :class="{ 'is-done': st.ok && !st.bad, 'is-bad': st.bad }">
          <span class="steps__dot"><el-icon><CloseBold v-if="st.bad" /><Select v-else-if="st.ok" /></el-icon></span>
          <div>
            <div class="steps__t">{{ st.t }}</div>
            <div v-if="st.by || st.at" class="steps__m">{{ [st.by, dateTime(st.at)].filter(Boolean).join(' · ') }}</div>
          </div>
        </li>
      </ol>
    </aside>
  </div>
</template>

<style scoped>
.po{display:grid;grid-template-columns:minmax(0,1fr) 300px;gap:20px;align-items:start}
.po__head{display:flex;align-items:center;gap:12px 14px;flex-wrap:wrap;margin-bottom:18px}
.po__title h2{font:600 26px/1.15 var(--f-serif);letter-spacing:-.01em}
.po__actions{margin-left:auto;display:flex;gap:8px;flex-wrap:wrap}
.po__actions .el-button+.el-button{margin-left:0}
@media (max-width:1100px){.po{grid-template-columns:1fr}}
@media (max-width:640px){.po__actions{margin-left:0;width:100%}.po__actions .el-button{flex:1}}
</style>
