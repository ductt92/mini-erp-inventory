export type Role = 'Admin' | 'Manager' | 'Staff' | 'Warehouse'
export type PoStatus = 'Draft' | 'Submitted' | 'Approved' | 'Rejected' | 'Received' | 'Cancelled'

export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number }
export interface CurrentUser { id: number; username: string; fullName: string; role: Role }
export interface Lookup { id: number; code?: string; sku?: string; name: string; unit?: string; costPrice?: number }

export interface PurchaseOrderLine { id?: number; productId: number; sku?: string; productName?: string; unit?: string; quantity: number; unitPrice: number; lineTotal?: number }
export interface PurchaseOrder {
  id: number; code: string; supplierId: number; supplierName: string; warehouseId: number; warehouseName: string
  orderDate: string; expectedDate?: string; status: PoStatus; totalAmount: number; note?: string
  createdBy?: string; submittedBy?: string; submittedAt?: string; approvedBy?: string; approvedAt?: string
  rejectReason?: string; receivedBy?: string; receivedAt?: string; lines: PurchaseOrderLine[]
}

export const poStatusText: Record<PoStatus, string> = {
  Draft: 'Nháp', Submitted: 'Chờ duyệt', Approved: 'Đã duyệt', Rejected: 'Từ chối', Received: 'Đã nhập kho', Cancelled: 'Đã huỷ'
}
export const poStatusType: Record<PoStatus, 'info' | 'warning' | 'success' | 'danger' | 'primary'> = {
  Draft: 'info', Submitted: 'warning', Approved: 'primary', Rejected: 'danger', Received: 'success', Cancelled: 'info'
}
export const roleText: Record<Role, string> = { Admin: 'Quản trị', Manager: 'Quản lý', Staff: 'Nhân viên mua hàng', Warehouse: 'Thủ kho' }

export const money = (v?: number) => (v ?? 0).toLocaleString('vi-VN') + ' ₫'
export const dateTime = (v?: string) => (v ? new Date(v).toLocaleString('vi-VN') : '')
export const date = (v?: string) => (v ? new Date(v).toLocaleDateString('vi-VN') : '')
