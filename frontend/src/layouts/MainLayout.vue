<script setup lang="ts">
import { computed } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useAuthStore, type Policy } from '@/stores/auth'
import { roleText } from '@/api/types'

const auth = useAuthStore()
const route = useRoute()
const router = useRouter()

const menu: { group: string; items: { path: string; title: string; icon: string; policy?: Policy }[] }[] = [
  { group: '', items: [{ path: '/', title: 'Tổng quan', icon: 'DataBoard' }] },
  { group: 'Mua hàng', items: [
    { path: '/purchase-orders', title: 'Đơn mua hàng', icon: 'Document' },
    { path: '/payments', title: 'Phiếu chi NCC', icon: 'Wallet' },
    { path: '/supplier-debt', title: 'Công nợ phải trả', icon: 'Money', policy: 'finance' }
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
const active = computed(() => '/' + (route.path.split('/')[1] ?? ''))

function logout() {
  auth.logout()
  router.push('/login')
}
</script>

<template>
  <el-container style="min-height: 100vh">
    <el-aside width="220px" style="background: #111827">
      <div style="color: #fff; font-weight: 700; font-size: 18px; padding: 18px 20px">📦 Mini ERP</div>
      <el-menu :default-active="active" router background-color="#111827" text-color="#cbd5e1" active-text-color="#fff">
        <template v-for="g in visibleMenu" :key="g.group">
          <el-menu-item-group v-if="g.group" :title="g.group">
            <el-menu-item v-for="i in g.items" :key="i.path" :index="i.path">
              <el-icon><component :is="i.icon" /></el-icon><span>{{ i.title }}</span>
            </el-menu-item>
          </el-menu-item-group>
          <template v-else>
            <el-menu-item v-for="i in g.items" :key="i.path" :index="i.path">
              <el-icon><component :is="i.icon" /></el-icon><span>{{ i.title }}</span>
            </el-menu-item>
          </template>
        </template>
      </el-menu>
    </el-aside>
    <el-container>
      <el-header style="background: #fff; display: flex; align-items: center; justify-content: space-between; border-bottom: 1px solid #e5e7eb">
        <h3 style="margin: 0">{{ route.meta.title }}</h3>
        <el-dropdown @command="logout">
          <span style="cursor: pointer">
            <el-icon><User /></el-icon> {{ auth.user?.fullName }}
            <el-tag size="small" style="margin-left: 6px">{{ auth.user ? roleText[auth.user.role] : '' }}</el-tag>
          </span>
          <template #dropdown>
            <el-dropdown-menu><el-dropdown-item command="logout" icon="SwitchButton">Đăng xuất</el-dropdown-item></el-dropdown-menu>
          </template>
        </el-dropdown>
      </el-header>
      <el-main><router-view /></el-main>
    </el-container>
  </el-container>
</template>

<style scoped>
:deep(.el-menu) { border-right: none; }
:deep(.el-menu-item-group__title) { color: #64748b; }
</style>
