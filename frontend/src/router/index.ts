import { createRouter, createWebHistory } from 'vue-router'
import { useAuthStore, type Policy } from '@/stores/auth'

declare module 'vue-router' {
  interface RouteMeta { title?: string; policy?: Policy; public?: boolean }
}

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: [
    { path: '/login', component: () => import('@/views/LoginView.vue'), meta: { public: true, title: 'Đăng nhập' } },
    {
      path: '/',
      component: () => import('@/layouts/MainLayout.vue'),
      children: [
        { path: '', component: () => import('@/views/DashboardView.vue'), meta: { title: 'Tổng quan' } },
        { path: 'categories', component: () => import('@/views/CategoriesView.vue'), meta: { title: 'Danh mục sản phẩm' } },
        { path: 'products', component: () => import('@/views/ProductsView.vue'), meta: { title: 'Sản phẩm' } },
        { path: 'suppliers', component: () => import('@/views/SuppliersView.vue'), meta: { title: 'Nhà cung cấp' } },
        { path: 'warehouses', component: () => import('@/views/WarehousesView.vue'), meta: { title: 'Kho' } },
        { path: 'purchase-orders', component: () => import('@/views/PurchaseOrdersView.vue'), meta: { title: 'Đơn mua hàng' } },
        { path: 'purchase-orders/new', component: () => import('@/views/PurchaseOrderFormView.vue'), meta: { title: 'Tạo đơn mua', policy: 'purchasing' } },
        { path: 'purchase-orders/:id/edit', component: () => import('@/views/PurchaseOrderFormView.vue'), meta: { title: 'Sửa đơn mua', policy: 'purchasing' } },
        { path: 'purchase-orders/:id', component: () => import('@/views/PurchaseOrderDetailView.vue'), meta: { title: 'Chi tiết đơn mua' } },
        { path: 'purchase-suggestions', component: () => import('@/views/PurchaseSuggestionsView.vue'), meta: { title: 'Đề xuất mua hàng' } },
        { path: 'sales-orders', component: () => import('@/views/SalesOrdersView.vue'), meta: { title: 'Đơn bán hàng' } },
        { path: 'sales-orders/new', component: () => import('@/views/SalesOrderFormView.vue'), meta: { title: 'Tạo đơn bán', policy: 'sales' } },
        { path: 'sales-orders/:id/edit', component: () => import('@/views/SalesOrderFormView.vue'), meta: { title: 'Sửa đơn bán', policy: 'sales' } },
        { path: 'sales-orders/:id', component: () => import('@/views/SalesOrderDetailView.vue'), meta: { title: 'Chi tiết đơn bán' } },
        { path: 'customer-receipts', component: () => import('@/views/CustomerReceiptsView.vue'), meta: { title: 'Phiếu thu khách hàng' } },
        { path: 'receivables', component: () => import('@/views/ReceivablesView.vue'), meta: { title: 'Công nợ phải thu', policy: 'finance' } },
        { path: 'customers', component: () => import('@/views/CustomersView.vue'), meta: { title: 'Khách hàng' } },
        { path: 'pricing', component: () => import('@/views/PricingView.vue'), meta: { title: 'Bảng giá & chính sách' } },
        { path: 'accounting/journal', component: () => import('@/views/JournalView.vue'), meta: { title: 'Sổ nhật ký chung', policy: 'finance' } },
        { path: 'accounting/ledger', component: () => import('@/views/LedgerView.vue'), meta: { title: 'Sổ cái tài khoản', policy: 'finance' } },
        { path: 'accounting/reports', component: () => import('@/views/FinancialReportsView.vue'), meta: { title: 'Cân đối & kết quả kinh doanh', policy: 'finance' } },
        { path: 'accounting/revenue-cost', component: () => import('@/views/RevenueCostView.vue'), meta: { title: 'Doanh thu – giá vốn – lãi gộp', policy: 'finance' } },
        { path: 'accounting/periods', component: () => import('@/views/PeriodsView.vue'), meta: { title: 'Khoá sổ kế toán', policy: 'finance' } },
        { path: 'stock', component: () => import('@/views/StockView.vue'), meta: { title: 'Tồn kho' } },
        { path: 'stock-transactions', component: () => import('@/views/StockTransactionsView.vue'), meta: { title: 'Sổ kho' } },
        { path: 'payments', component: () => import('@/views/PaymentsView.vue'), meta: { title: 'Phiếu chi NCC' } },
        { path: 'supplier-debt', component: () => import('@/views/SupplierDebtView.vue'), meta: { title: 'Công nợ phải trả', policy: 'finance' } },
        { path: 'audit-logs', component: () => import('@/views/AuditLogsView.vue'), meta: { title: 'Nhật ký thao tác', policy: 'approver' } },
        { path: 'users', component: () => import('@/views/UsersView.vue'), meta: { title: 'Người dùng', policy: 'admin' } }
      ]
    },
    { path: '/:pathMatch(.*)*', redirect: '/' }
  ]
})

router.beforeEach((to) => {
  const auth = useAuthStore()
  if (!to.meta.public && !auth.isLoggedIn) return { path: '/login', query: { redirect: to.fullPath } }
  if (to.meta.policy && !auth.can(to.meta.policy)) return '/'
  document.title = `${to.meta.title ?? ''} · Mini ERP`
})

export default router
