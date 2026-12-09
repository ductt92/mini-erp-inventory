<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { date, dateTime, money, poStatusText, poStatusType, type PurchaseOrder } from '@/api/types'

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()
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
    { t: 'Tạo đơn', by: p.createdBy, at: undefined as string | undefined, ok: true },
    { t: 'Gửi duyệt', by: p.submittedBy, at: p.submittedAt, ok: !!p.submittedAt },
    { t: p.status === 'Rejected' ? `Từ chối: ${p.rejectReason}` : 'Duyệt', by: p.approvedBy, at: p.approvedAt, ok: !!p.approvedAt },
    { t: 'Nhập kho', by: p.receivedBy, at: p.receivedAt, ok: !!p.receivedAt }
  ]
})
</script>

<template>
  <div v-if="po" class="page-card">
    <div class="toolbar">
      <h2 style="margin: 0">{{ po.code }}</h2>
      <el-tag :type="poStatusType[po.status]" size="large">{{ poStatusText[po.status] }}</el-tag>
      <div class="spacer" />
      <el-button v-for="a in actions" :key="a.key" :type="a.type as any" :loading="busy" @click="run(a.key)">{{ a.label }}</el-button>
    </div>
    <el-row :gutter="24">
      <el-col :span="16">
        <el-descriptions :column="2" border>
          <el-descriptions-item label="Nhà cung cấp">{{ po.supplierName }}</el-descriptions-item>
          <el-descriptions-item label="Kho nhận">{{ po.warehouseName }}</el-descriptions-item>
          <el-descriptions-item label="Ngày đặt">{{ date(po.orderDate) }}</el-descriptions-item>
          <el-descriptions-item label="Dự kiến nhận">{{ date(po.expectedDate) }}</el-descriptions-item>
          <el-descriptions-item label="Ghi chú" :span="2">{{ po.note }}</el-descriptions-item>
        </el-descriptions>
        <el-table :data="po.lines" border style="margin-top: 16px" show-summary :summary-method="() => ['', 'Tổng cộng', '', '', '', money(po!.totalAmount)]">
          <el-table-column type="index" label="#" width="50" />
          <el-table-column label="Sản phẩm" min-width="240"><template #default="{ row }">{{ row.sku }} – {{ row.productName }}</template></el-table-column>
          <el-table-column prop="unit" label="ĐVT" width="80" />
          <el-table-column prop="quantity" label="SL" width="90" align="right" />
          <el-table-column label="Đơn giá" width="150" align="right"><template #default="{ row }">{{ money(row.unitPrice) }}</template></el-table-column>
          <el-table-column label="Thành tiền" width="170" align="right"><template #default="{ row }">{{ money(row.lineTotal) }}</template></el-table-column>
        </el-table>
      </el-col>
      <el-col :span="8">
        <h4 style="margin-top: 0">Quy trình duyệt</h4>
        <el-timeline>
          <el-timeline-item v-for="s in timeline" :key="s.t" :type="s.ok ? 'success' : undefined" :hollow="!s.ok" :timestamp="dateTime(s.at)">
            {{ s.t }} <span v-if="s.by" style="color: #6b7280">– {{ s.by }}</span>
          </el-timeline-item>
        </el-timeline>
      </el-col>
    </el-row>
  </div>
</template>
