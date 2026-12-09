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
