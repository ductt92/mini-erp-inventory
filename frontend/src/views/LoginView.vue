<script setup lang="ts">
import { reactive, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { useAuthStore } from '@/stores/auth'
import { errorMessage } from '@/api/http'

const auth = useAuthStore()
const router = useRouter()
const route = useRoute()
const form = reactive({ username: 'admin', password: 'Password@123' })
const loading = ref(false)
const demo = [
  { u: 'admin', r: 'Quản trị – toàn quyền' },
  { u: 'manager', r: 'Quản lý – duyệt đơn, công nợ' },
  { u: 'staff', r: 'Nhân viên – tạo đơn mua' },
  { u: 'warehouse', r: 'Thủ kho – nhập / xuất kho' }
]

async function submit() {
  loading.value = true
  try {
    await auth.login(form.username, form.password)
    router.push((route.query.redirect as string) || '/')
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    loading.value = false
  }
}
</script>

<template>
  <div style="min-height: 100vh; display: grid; place-items: center; background: linear-gradient(135deg, #111827, #1e3a8a)">
    <el-card style="width: 400px">
      <h2 style="margin-top: 0">📦 Mini ERP</h2>
      <p style="color: #6b7280; margin-top: -8px">Quản lý kho &amp; mua hàng</p>
      <el-form label-position="top" @submit.prevent="submit">
        <el-form-item label="Tên đăng nhập"><el-input v-model="form.username" prefix-icon="User" /></el-form-item>
        <el-form-item label="Mật khẩu"><el-input v-model="form.password" type="password" show-password prefix-icon="Lock" /></el-form-item>
        <el-button type="primary" native-type="submit" :loading="loading" style="width: 100%">Đăng nhập</el-button>
      </el-form>
      <el-divider>Tài khoản demo (mật khẩu Password@123)</el-divider>
      <div v-for="d in demo" :key="d.u" style="font-size: 13px; margin: 4px 0">
        <el-link type="primary" @click="form.username = d.u">{{ d.u }}</el-link> – {{ d.r }}
      </div>
    </el-card>
  </div>
</template>
