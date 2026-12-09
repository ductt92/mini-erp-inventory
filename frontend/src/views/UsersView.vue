<script setup lang="ts">
import CrudPage from '@/components/CrudPage.vue'
import { roleText, type Role } from '@/api/types'

const roleOptions = () => (Object.keys(roleText) as Role[]).map((r) => ({ label: roleText[r], value: r }))
const usernameRule = { pattern: /^[a-zA-Z0-9_.]{3,50}$/, message: '3–50 ký tự: chữ, số, . và _', trigger: 'blur' }
const passwordRule = { min: 8, message: 'Mật khẩu tối thiểu 8 ký tự', trigger: 'blur' }

function toPayload(f: any, isEdit: boolean) {
  return isEdit
    ? { fullName: f.fullName, email: f.email || null, role: f.role, isActive: f.isActive, password: f.password || null }
    : { username: f.username, password: f.password, fullName: f.fullName, email: f.email || null, role: f.role, isActive: f.isActive }
}
</script>

<template>
  <CrudPage endpoint="/users" entity-name="người dùng" :to-payload="toPayload"
    :defaults="{ username: '', password: '', fullName: '', email: '', role: 'Staff', isActive: true }"
    :filters="[{ prop: 'role', label: 'Vai trò', options: roleOptions }]"
    :columns="[
      { prop: 'username', label: 'Tên đăng nhập', width: 160, sortable: true },
      { prop: 'fullName', label: 'Họ tên', minWidth: 200, sortable: true },
      { prop: 'email', label: 'Email', minWidth: 200 },
      { prop: 'role', label: 'Vai trò', width: 170, sortable: true, format: (v: Role) => roleText[v] },
      { prop: 'isActive', label: 'Trạng thái', width: 120, tag: (r: any) => r.isActive ? { text: 'Hoạt động', type: 'success' } : { text: 'Khoá', type: 'danger' } }
    ]"
    :fields="[
      { prop: 'username', label: 'Tên đăng nhập', required: true, disabledOnEdit: true, rules: [usernameRule] },
      { prop: 'password', label: 'Mật khẩu', type: 'password', required: true, requiredOnCreateOnly: true, rules: [passwordRule] },
      { prop: 'fullName', label: 'Họ tên', required: true },
      { prop: 'email', label: 'Email', rules: [{ type: 'email', message: 'Email không hợp lệ', trigger: 'blur' }] },
      { prop: 'role', label: 'Vai trò', type: 'select', required: true, options: roleOptions },
      { prop: 'isActive', label: 'Hoạt động', type: 'switch' }
    ]" />
</template>
