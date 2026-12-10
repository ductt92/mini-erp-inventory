<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { useMobile } from '@/composables/useMobile'
import { date, dateTime, money, pct, soStatusText, soStatusType, type SalesOrder } from '@/api/types'

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()
const mobile = useMobile()
const so = ref<SalesOrder | null>(null)
const journal = ref<any[]>([])
const busy = ref(false)
const id = Number(route.params.id)

async function load() {
  so.value = (await http.get(`/sales-orders/${id}`)).data
  if (auth.can('finance') && so.value?.status === 'Delivered')
    journal.value = (await http.get('/accounting/journal', { params: { search: so.value.code, pageSize: 10 } })).data.items
}
onMounted(load)

const actions = computed(() => {
  const s = so.value?.status ?? ''
  return [
    { key: 'edit', label: 'Sửa', type: 'default', show: s === 'Draft' && auth.can('sales') },
    { key: 'confirm', label: 'Xác nhận', type: 'primary', show: s === 'Draft' && auth.can('sales') },
    { key: 'approve', label: 'Duyệt ngoại lệ', type: 'success', show: s === 'PendingApproval' && auth.can('approver') },
    { key: 'reject', label: 'Trả về nháp', type: 'danger', show: s === 'PendingApproval' && auth.can('approver') },
    { key: 'deliver', label: 'Xuất kho & giao', type: 'success', show: s === 'Confirmed' && auth.can('stockOperator') },
    { key: 'cancel', label: 'Huỷ đơn', type: 'danger', show: ['Draft', 'PendingApproval', 'Confirmed'].includes(s) && auth.can('sales') },
    { key: 'delete', label: 'Xoá', type: 'danger', show: ['Draft', 'Cancelled'].includes(s) && auth.can('sales') }
  ].filter((a) => a.show)
})

async function run(key: string) {
  if (key === 'edit') return router.push(`/sales-orders/${id}/edit`)
  let body: any
  try {
    if (key === 'reject') {
      const { value } = await ElMessageBox.prompt('Lý do trả về', 'Trả đơn về nháp', { inputValidator: (v) => !!v?.trim() || 'Bắt buộc nhập lý do' })
      body = { reason: value }
    } else {
      const text: Record<string, string> = {
        confirm: 'Xác nhận đơn? Giá được tính lại theo chính sách hiện hành; đơn vượt hạn mức, có nợ quá hạn hoặc bán dưới giá vốn sẽ chờ quản lý duyệt.',
        approve: 'Duyệt ngoại lệ cho đơn này?',
        deliver: 'Xuất kho và giao hàng? Hệ thống trừ tồn theo giá vốn bình quân, ghi doanh thu (Nợ 131 / Có 511, 33311) và giá vốn (Nợ 632 / Có 156).',
        cancel: 'Huỷ đơn này?', delete: 'Xoá vĩnh viễn đơn này?'
      }
      await ElMessageBox.confirm(text[key], so.value?.code ?? '', { type: ['cancel', 'delete'].includes(key) ? 'warning' : 'info' })
    }
  } catch { return }
  busy.value = true
  try {
    if (key === 'delete') { await http.delete(`/sales-orders/${id}`); ElMessage.success('Đã xoá'); return router.push('/sales-orders') }
    so.value = (await http.post(`/sales-orders/${id}/${key}`, body)).data
    ElMessage.success('Đã cập nhật: ' + soStatusText[so.value!.status])
    if (key === 'deliver') load()
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    busy.value = false
  }
}

const timeline = computed(() => {
  const o = so.value
  if (!o) return []
  return [
    { t: 'Lập đơn', by: o.createdBy, at: undefined as string | undefined, ok: true, bad: false },
    { t: 'Xác nhận', by: o.confirmedBy, at: o.confirmedAt, ok: !!o.confirmedAt, bad: false },
    ...(o.approvalReason || o.approvedAt || o.rejectReason ? [{ t: o.rejectReason && !o.approvedAt ? `Trả về: ${o.rejectReason}` : 'Duyệt ngoại lệ',
      by: o.approvedBy, at: o.approvedAt, ok: !!o.approvedAt, bad: !!o.rejectReason && !o.approvedAt }] : []),
    { t: 'Xuất kho & giao', by: o.deliveredBy, at: o.deliveredAt, ok: !!o.deliveredAt, bad: false },
    { t: o.openAmount === 0 && o.status === 'Delivered' ? 'Đã thu đủ' : 'Thu tiền', by: undefined, at: undefined, ok: o.status === 'Delivered' && o.openAmount === 0, bad: false }
  ]
})
const margin = computed(() => so.value && so.value.subtotal + so.value.feeAmount ? (so.value.grossProfit / (so.value.subtotal + so.value.feeAmount)) * 100 : 0)
</script>

<template>
  <div v-if="so" class="po">
    <section class="card">
      <div class="po__head">
        <div class="po__title"><span class="eyebrow">Đơn bán hàng</span><h2>{{ so.code }}</h2></div>
        <el-tag disable-transitions :type="soStatusType[so.status]" size="large">{{ soStatusText[so.status] }}</el-tag>
        <div class="po__actions">
          <el-button v-for="a in actions" :key="a.key" :type="a.type as any" :loading="busy" @click="run(a.key)">{{ a.label }}</el-button>
        </div>
      </div>
      <el-alert v-if="so.approvalReason && so.status === 'PendingApproval'" type="warning" :closable="false" show-icon style="margin-bottom: 16px" title="Lý do cần duyệt">
        <ul class="warn-list"><li v-for="r in so.approvalReason.split('; ')" :key="r">{{ r }}</li></ul>
      </el-alert>
      <el-alert v-if="so.rejectReason && so.status === 'Draft'" type="error" :closable="false" show-icon style="margin-bottom: 16px" :title="`Bị trả về: ${so.rejectReason}`" />
      <el-descriptions :column="mobile ? 1 : 3" border>
        <el-descriptions-item label="Khách hàng">{{ so.customerCode }} · {{ so.customerName }}</el-descriptions-item>
        <el-descriptions-item label="Kho xuất">{{ so.warehouseName }}</el-descriptions-item>
        <el-descriptions-item label="Ngày đơn">{{ date(so.orderDate) }}</el-descriptions-item>
        <el-descriptions-item label="Hạn thanh toán">{{ date(so.dueDate) }}</el-descriptions-item>
        <el-descriptions-item label="Đã thu">{{ money(so.paidAmount) }}</el-descriptions-item>
        <el-descriptions-item label="Còn phải thu"><span :class="{ neg: so.openAmount > 0 && so.dueDate && new Date(so.dueDate) < new Date() }">{{ money(so.openAmount) }}</span></el-descriptions-item>
        <el-descriptions-item v-if="so.note" label="Ghi chú" :span="mobile ? 1 : 3">{{ so.note }}</el-descriptions-item>
      </el-descriptions>

      <h3 class="section-title" style="margin-top: 22px">Dòng hàng</h3>
      <div class="table-wrap">
        <el-table :data="so.lines">
          <el-table-column type="index" label="#" width="46" />
          <el-table-column label="Sản phẩm" min-width="180">
            <template #default="{ row }"><span class="cell-strong">{{ row.productName }}</span><span class="cell-sub">{{ row.sku }} · VAT {{ row.vatRate }}%</span></template>
          </el-table-column>
          <el-table-column prop="quantity" label="SL" width="70" align="right" />
          <el-table-column label="Niêm yết" width="120" align="right"><template #default="{ row }"><span class="num cell-sub">{{ money(row.listPrice) }}</span></template></el-table-column>
          <el-table-column label="Đơn giá" width="140" align="right">
            <template #default="{ row }">
              <el-tooltip :content="row.pricingNote || ''" :disabled="!row.pricingNote" placement="top">
                <span class="num" :class="{ neg: row.unitPrice < row.policyPrice }">{{ money(row.unitPrice) }}</span>
              </el-tooltip>
            </template>
          </el-table-column>
          <el-table-column label="Thành tiền" width="140" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.lineTotal) }}</span></template></el-table-column>
          <el-table-column label="Giá vốn" width="140" align="right">
            <template #default="{ row }"><span class="num">{{ so!.status === 'Delivered' ? money(row.costTotal) : '' }}</span>
              <span v-if="so!.status === 'Delivered'" class="cell-sub">{{ money(row.unitCost) }}/đv</span></template>
          </el-table-column>
          <el-table-column label="Cách tính giá" min-width="180"><template #default="{ row }"><span class="cell-sub">{{ row.pricingNote }}</span></template></el-table-column>
        </el-table>
      </div>
      <div class="totals">
        <dl>
          <div><dt>Tiền hàng</dt><dd>{{ money(so.subtotal) }}</dd></div>
          <div v-for="f in so.fees" :key="f.name"><dt>{{ f.name }} <small>{{ f.note }}</small></dt><dd>{{ money(f.amount) }}</dd></div>
          <div><dt>Thuế GTGT</dt><dd>{{ money(so.vatAmount) }}</dd></div>
          <div class="total"><dt>Tổng thanh toán</dt><dd>{{ money(so.totalAmount) }}</dd></div>
          <template v-if="so.status === 'Delivered'">
            <div><dt>Giá vốn (bình quân lúc xuất)</dt><dd>{{ money(so.costAmount) }}</dd></div>
            <div><dt>Lãi gộp</dt><dd :class="so.grossProfit < 0 ? 'neg' : 'pos'">{{ money(so.grossProfit) }} · {{ pct(margin) }}</dd></div>
          </template>
        </dl>
      </div>

      <template v-if="journal.length">
        <h3 class="section-title" style="margin-top: 22px">Bút toán đã sinh</h3>
        <div class="table-wrap">
          <el-table :data="journal.flatMap((j) => j.lines.map((l: any, i: number) => ({ ...l, code: i ? '' : j.code, desc: i ? '' : j.description })))" size="small">
            <el-table-column prop="code" label="Số BT" width="140" />
            <el-table-column prop="desc" label="Diễn giải" min-width="180" />
            <el-table-column label="Tài khoản" min-width="180"><template #default="{ row }">{{ row.accountCode }} · {{ row.accountName }}</template></el-table-column>
            <el-table-column label="Nợ" width="125" align="right"><template #default="{ row }"><span class="num">{{ row.debit ? money(row.debit) : '' }}</span></template></el-table-column>
            <el-table-column label="Có" width="125" align="right"><template #default="{ row }"><span class="num">{{ row.credit ? money(row.credit) : '' }}</span></template></el-table-column>
          </el-table>
        </div>
      </template>
    </section>
    <aside class="card">
      <h3 class="card__title">Quy trình</h3>
      <p class="card__sub">Ngoại lệ chính sách cần người khác duyệt</p>
      <ol class="steps">
        <li v-for="(st, i) in timeline" :key="i" :class="{ 'is-done': st.ok && !st.bad, 'is-bad': st.bad }">
          <span class="steps__dot"><el-icon><CloseBold v-if="st.bad" /><Select v-else-if="st.ok" /></el-icon></span>
          <div><div class="steps__t">{{ st.t }}</div>
            <div v-if="st.by || st.at" class="steps__m">{{ [st.by, dateTime(st.at)].filter(Boolean).join(' · ') }}</div></div>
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
.totals{display:flex;justify-content:flex-end;margin-top:14px}
.totals dl{margin:0;display:grid;gap:6px;min-width:340px}
.totals dl>div{display:flex;justify-content:space-between;gap:16px;font-size:14px;font-variant-numeric:tabular-nums}
.totals dd{margin:0}
.totals dt small{display:block;color:var(--muted);font-size:12px}
.totals .total{border-top:1px solid var(--line);padding-top:8px;font-weight:700;font-size:16px}
@media (max-width:1100px){.po{grid-template-columns:1fr}}
@media (max-width:640px){.po__actions{margin-left:0;width:100%}.po__actions .el-button{flex:1}.totals dl{min-width:0;width:100%}}
</style>
