<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useAuthStore, type Policy } from '@/stores/auth'
import { roleText } from '@/api/types'
import AppNav from '@/components/AppNav.vue'

const auth = useAuthStore()
const route = useRoute()
const router = useRouter()
const menuOpen = ref(false)

const menu: { group: string; items: { path: string; title: string; icon: string; policy?: Policy }[] }[] = [
  { group: '', items: [{ path: '/', title: 'Tổng quan', icon: 'DataBoard' }] },
  { group: 'Mua hàng', items: [
    { path: '/purchase-orders', title: 'Đơn mua hàng', icon: 'Document' },
    { path: '/purchase-suggestions', title: 'Đề xuất mua', icon: 'MagicStick' },
    { path: '/payments', title: 'Phiếu chi NCC', icon: 'Wallet' },
    { path: '/supplier-debt', title: 'Công nợ phải trả', icon: 'Money', policy: 'finance' }
  ] },
  { group: 'Bán hàng', items: [
    { path: '/sales-orders', title: 'Đơn bán hàng', icon: 'Sell' },
    { path: '/customer-receipts', title: 'Phiếu thu KH', icon: 'Coin' },
    { path: '/receivables', title: 'Công nợ phải thu', icon: 'CreditCard', policy: 'finance' },
    { path: '/customers', title: 'Khách hàng', icon: 'Avatar' },
    { path: '/pricing', title: 'Bảng giá', icon: 'PriceTag' }
  ] },
  { group: 'Kế toán', items: [
    { path: '/accounting/journal', title: 'Sổ nhật ký chung', icon: 'Reading', policy: 'finance' },
    { path: '/accounting/ledger', title: 'Sổ cái', icon: 'Collection', policy: 'finance' },
    { path: '/accounting/reports', title: 'Cân đối & KQKD', icon: 'ScaleToOriginal', policy: 'finance' },
    { path: '/accounting/revenue-cost', title: 'DT – GV – Lãi gộp', icon: 'TrendCharts', policy: 'finance' },
    { path: '/accounting/periods', title: 'Khoá sổ', icon: 'Lock', policy: 'finance' }
  ] },
  { group: 'Kho', items: [
    { path: '/stock', title: 'Tồn kho', icon: 'Box' },
    { path: '/stock-transactions', title: 'Sổ kho', icon: 'Tickets' }
  ] },
  { group: 'Danh mục', items: [
    { path: '/products', title: 'Sản phẩm', icon: 'Goods' },
    { path: '/categories', title: 'Danh mục SP', icon: 'Menu' },
    { path: '/suppliers', title: 'Nhà cung cấp', icon: 'OfficeBuilding' },
    { path: '/warehouses', title: 'Kho', icon: 'House' }
  ] },
  { group: 'Hệ thống', items: [
    { path: '/audit-logs', title: 'Nhật ký thao tác', icon: 'Notebook', policy: 'approver' },
    { path: '/users', title: 'Người dùng', icon: 'User', policy: 'admin' }
  ] }
]
const visibleMenu = computed(() => menu.map((g) => ({ ...g, items: g.items.filter((i) => !i.policy || auth.can(i.policy)) }))
  .filter((g) => g.items.length))
// mục đang chọn: mục menu dài nhất là tiền tố của đường dẫn (/accounting/ledger, /sales-orders/12)
const active = computed(() => {
  const paths = menu.flatMap((g) => g.items.map((i) => i.path))
  return paths.filter((p) => p !== '/' && (route.path === p || route.path.startsWith(p + '/'))).sort((a, b) => b.length - a.length)[0]
    ?? '/' + (route.path.split('/')[1] ?? '')
})

// thanh tab dưới cùng trên điện thoại: bốn màn hay dùng + nút mở menu đầy đủ
const tabs = [
  { path: '/', title: 'Tổng quan', icon: 'DataBoard' },
  { path: '/sales-orders', title: 'Đơn bán', icon: 'Sell' },
  { path: '/purchase-orders', title: 'Đơn mua', icon: 'Document' },
  { path: '/products', title: 'Sản phẩm', icon: 'Goods' }
]

const subtitles: Record<string, string> = {
  '/': 'Số liệu kho, mua hàng và công nợ hôm nay',
  '/purchase-orders': 'Lập đơn, duyệt (2 cấp với đơn trên 50 triệu) và nhập kho từng đợt',
  '/purchase-suggestions': 'Hàng chạm điểm đặt hàng theo tốc độ xuất 90 ngày; tạo đơn nháp theo nhà cung cấp',
  '/payments': 'Chi trả nhà cung cấp, phân bổ vào từng phiếu nhập',
  '/supplier-debt': 'Còn phải trả theo nhà cung cấp và tuổi nợ của từng phiếu nhập',
  '/sales-orders': 'Báo giá theo chính sách, xác nhận, duyệt ngoại lệ và giao hàng',
  '/customer-receipts': 'Thu tiền khách hàng, phân bổ vào từng đơn đã giao',
  '/receivables': 'Còn phải thu, hạn mức tín dụng và tuổi nợ',
  '/customers': 'Mức giá, hạn thanh toán và hạn mức công nợ',
  '/pricing': 'Mức giá P, giá ưu tiên khách hàng, hợp đồng, khuyến mại, phí và báo giá thử',
  '/accounting': 'Sổ kép tự sinh từ chứng từ: nhập, xuất, bán, thu, chi',
  '/stock': 'Tồn theo kho; xuất, chuyển và điều chỉnh kiểm kê',
  '/stock-transactions': 'Mọi lần nhập, xuất, chuyển kho và tồn sau mỗi lần',
  '/products': 'Mã hàng, giá vốn, giá bán và ngưỡng tồn tối thiểu',
  '/categories': 'Nhóm sản phẩm',
  '/suppliers': 'Thông tin liên hệ và hạn thanh toán',
  '/warehouses': 'Các kho đang quản lý',
  '/audit-logs': 'Ai đã thêm, sửa, xoá gì và lúc nào',
  '/users': 'Tài khoản đăng nhập và vai trò'
}
const isChild = computed(() => route.path !== active.value && route.path.startsWith(active.value + '/'))
const subtitle = computed(() => (isChild.value ? '' : subtitles[active.value] ?? subtitles['/' + (route.path.split('/')[1] ?? '')] ?? ''))
// màn con (chi tiết, tạo, sửa đơn) có đường quay về danh sách
const back = computed(() => (isChild.value
  ? visibleMenu.value.flatMap((g) => g.items).find((i) => i.path === active.value)
  : undefined))

const initials = computed(() => (auth.user?.fullName ?? '?').split(/\s+/).filter(Boolean).slice(-2).map((w) => w[0]).join('').toUpperCase())
const role = computed(() => (auth.user ? roleText[auth.user.role] : ''))

function logout() {
  auth.logout()
  router.push('/login')
}
</script>

<template>
  <div class="app">
    <aside class="side">
      <router-link to="/" class="brand">
        <span class="brand__mark" aria-hidden="true">仓</span>
        <span><b>Mini ERP</b><small>Kho &amp; mua hàng</small></span>
      </router-link>
      <AppNav :groups="visibleMenu" :active="active" />
      <div class="side__foot">
        <div class="who">
          <span class="who__avatar" aria-hidden="true">{{ initials }}</span>
          <span class="who__text"><b>{{ auth.user?.fullName }}</b><small>{{ role }}</small></span>
          <el-tooltip content="Đăng xuất" placement="top">
            <el-button circle text icon="SwitchButton" aria-label="Đăng xuất" @click="logout" />
          </el-tooltip>
        </div>
      </div>
    </aside>

    <div class="main">
      <div class="main__inner">
        <header class="mbar">
          <router-link to="/" class="brand">
            <span class="brand__mark" aria-hidden="true">仓</span>
            <span><b>Mini ERP</b></span>
          </router-link>
          <button class="who__avatar" style="border: 0; cursor: pointer" :aria-label="`Tài khoản ${auth.user?.fullName ?? ''}`"
                  @click="menuOpen = true">{{ initials }}</button>
        </header>

        <header class="top">
          <div>
            <router-link v-if="back" :to="back.path" class="top__back">
              <el-icon><ArrowLeft /></el-icon>{{ back.title }}
            </router-link>
            <h1>{{ route.meta.title }}</h1>
            <p v-if="subtitle" class="top__sub">{{ subtitle }}</p>
          </div>
        </header>

        <router-view />
      </div>
    </div>

    <nav class="tabbar" aria-label="Điều hướng nhanh">
      <router-link v-for="t in tabs" :key="t.path" :to="t.path" :class="{ 'is-on': active === t.path }">
        <el-icon><component :is="t.icon" /></el-icon>{{ t.title }}
      </router-link>
      <button type="button" @click="menuOpen = true"><el-icon><Operation /></el-icon>Menu</button>
    </nav>

    <el-drawer v-model="menuOpen" direction="ltr" size="min(300px, 86vw)" class="drawer-nav" :with-header="true">
      <template #header>
        <span class="brand">
          <span class="brand__mark" aria-hidden="true">仓</span>
          <span><b>Mini ERP</b><small>Kho &amp; mua hàng</small></span>
        </span>
      </template>
      <AppNav :groups="visibleMenu" :active="active" @navigate="menuOpen = false" />
      <div class="who" style="margin-top: auto">
        <span class="who__avatar" aria-hidden="true">{{ initials }}</span>
        <span class="who__text"><b>{{ auth.user?.fullName }}</b><small>{{ role }}</small></span>
        <el-button text icon="SwitchButton" @click="logout">Đăng xuất</el-button>
      </div>
    </el-drawer>
  </div>
</template>
