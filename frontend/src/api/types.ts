export type Role = 'Admin' | 'Manager' | 'Staff' | 'Warehouse'
export type PoStatus = 'Draft' | 'Submitted' | 'AwaitingFinalApproval' | 'Approved' | 'PartiallyReceived' | 'Received' | 'Rejected' | 'Cancelled'
export type SoStatus = 'Draft' | 'PendingApproval' | 'Confirmed' | 'Delivered' | 'Cancelled'

export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number }
export interface CurrentUser { id: number; username: string; fullName: string; role: Role }
export interface Lookup { id: number; code?: string; sku?: string; name: string; unit?: string; costPrice?: number; salePrice?: number; vatRate?: number; categoryId?: number; priceLevelCode?: string }

export interface PurchaseOrderLine {
  id?: number; productId: number; sku?: string; productName?: string; unit?: string; quantity: number; unitPrice: number; lineTotal?: number
  receivedQuantity?: number; remainingQuantity?: number
}
export interface GoodsReceipt {
  id: number; code: string; receivedAt: string; receivedBy?: string; dueDate: string; totalAmount: number; paidAmount: number; note?: string
  lines: { sku: string; productName: string; quantity: number; unitCost: number }[]
}
export interface PurchaseOrder {
  id: number; code: string; supplierId: number; supplierName: string; warehouseId: number; warehouseName: string
  orderDate: string; expectedDate?: string; status: PoStatus; totalAmount: number; note?: string
  createdBy?: string; submittedBy?: string; submittedAt?: string; approvedBy?: string; approvedAt?: string
  rejectReason?: string; receivedBy?: string; receivedAt?: string; lines: PurchaseOrderLine[]
  firstApprovedBy?: string; firstApprovedAt?: string; requiresSecondApproval: boolean; secondApprovalThreshold: number
  receivedAmount: number; shortCloseReason?: string; receipts: GoodsReceipt[]
}

export interface PricingStep { label: string; price: number; applied: boolean }
export interface QuoteLine {
  productId: number; sku: string; productName: string; unit: string; quantity: number; listPrice: number; policyPrice: number; unitPrice: number
  isManualPrice: boolean; lineTotal: number; vatRate: number; vatAmount: number; unitCost: number; margin: number; source: string
  steps: PricingStep[]; warnings: string[]
}
export interface Quote {
  customerId?: number; customerName?: string; priceLevel?: string; date: string; lines: QuoteLine[]; fees: { name: string; amount: number; note: string }[]
  subtotal: number; feeAmount: number; vatAmount: number; totalAmount: number; costAmount: number; grossProfit: number
  creditLimit: number; outstanding: number; availableCredit?: number; overdueAmount: number; warnings: string[]
}
export interface SalesOrderLine {
  id: number; productId: number; sku: string; productName: string; unit: string; quantity: number; listPrice: number; policyPrice: number
  unitPrice: number; vatRate: number; lineTotal: number; vatAmount: number; unitCost: number; costTotal: number; pricingNote?: string
}
export interface SalesOrder {
  id: number; code: string; customerId: number; customerCode: string; customerName: string; warehouseId: number; warehouseName: string
  orderDate: string; status: SoStatus; subtotal: number; feeAmount: number; vatAmount: number; totalAmount: number; costAmount: number
  grossProfit: number; paidAmount: number; openAmount: number; dueDate?: string; note?: string; approvalReason?: string; rejectReason?: string
  createdBy?: string; confirmedBy?: string; confirmedAt?: string; approvedBy?: string; approvedAt?: string; deliveredBy?: string; deliveredAt?: string
  lines: SalesOrderLine[]; fees: { name: string; amount: number; note?: string }[]
}
/** Chứng từ còn nợ để phân bổ phiếu thu / phiếu chi. */
export interface OpenDocument {
  id: number; code: string; purchaseOrderCode?: string; receivedAt?: string; deliveredAt?: string; dueDate: string
  totalAmount: number; paidAmount: number; openAmount: number; daysOverdue: number
}

export type TagType = 'info' | 'warning' | 'success' | 'danger' | 'primary'
export const poStatusText: Record<PoStatus, string> = {
  Draft: 'Nháp', Submitted: 'Chờ duyệt', AwaitingFinalApproval: 'Chờ duyệt cấp 2', Approved: 'Đã duyệt', PartiallyReceived: 'Nhập một phần',
  Received: 'Đã nhập kho', Rejected: 'Từ chối', Cancelled: 'Đã huỷ'
}
export const poStatusType: Record<PoStatus, TagType> = {
  Draft: 'info', Submitted: 'warning', AwaitingFinalApproval: 'warning', Approved: 'primary', PartiallyReceived: 'primary',
  Received: 'success', Rejected: 'danger', Cancelled: 'info'
}
export const soStatusText: Record<SoStatus, string> = {
  Draft: 'Nháp', PendingApproval: 'Chờ duyệt ngoại lệ', Confirmed: 'Đã xác nhận', Delivered: 'Đã giao', Cancelled: 'Đã huỷ'
}
export const soStatusType: Record<SoStatus, TagType> = {
  Draft: 'info', PendingApproval: 'warning', Confirmed: 'primary', Delivered: 'success', Cancelled: 'info'
}
export const sourceText: Record<string, string> = {
  Manual: 'Bút toán tay', GoodsReceipt: 'Phiếu nhập', SupplierPayment: 'Phiếu chi', SalesDelivery: 'Giao hàng bán',
  CustomerReceipt: 'Phiếu thu', StockIssue: 'Xuất dùng', StockAdjust: 'Kiểm kê', Opening: 'Số dư đầu kỳ'
}
export const roleText: Record<Role, string> = { Admin: 'Quản trị', Manager: 'Quản lý', Staff: 'Nhân viên mua hàng', Warehouse: 'Thủ kho' }

export const money = (v?: number) => Math.round(v ?? 0).toLocaleString('vi-VN') + ' ₫'
/** Số tiền không kèm ký hiệu, dùng trong bảng kế toán nhiều cột; 0 để trống cho dễ đọc. */
export const amount = (v?: number) => (v ? Math.round(v).toLocaleString('vi-VN') : '')
export const pct = (v?: number) => `${(v ?? 0).toLocaleString('vi-VN', { maximumFractionDigits: 1 })}%`
export const today = () => new Date().toISOString().slice(0, 10)
/** Tiền rút gọn cho nhãn biểu đồ: 1,2 tỷ / 350 tr / 12 k. */
export const short = (v: number) => {
  const a = Math.abs(v)
  const f = (n: number) => n.toLocaleString('vi-VN', { maximumFractionDigits: 1 })
  return a >= 1e9 ? `${f(v / 1e9)} tỷ` : a >= 1e6 ? `${f(v / 1e6)} tr` : a >= 1e3 ? `${f(v / 1e3)} k` : `${v}`
}
export const dateTime = (v?: string) => (v ? new Date(v).toLocaleString('vi-VN') : '')
export const date = (v?: string) => (v ? new Date(v).toLocaleDateString('vi-VN') : '')
