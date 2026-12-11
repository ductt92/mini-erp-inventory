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
const slow = ref(false)
const demo = [
  { u: 'admin', r: 'Quản trị – toàn quyền, khoá sổ' },
  { u: 'manager', r: 'Quản lý – duyệt đơn mua / bán, công nợ, kế toán' },
  { u: 'staff', r: 'Nhân viên – lập đơn mua, đơn bán, báo giá' },
  { u: 'warehouse', r: 'Thủ kho – nhập kho, giao hàng, kiểm kê' }
]

async function submit() {
  loading.value = true
  const timer = setTimeout(() => (slow.value = true), 4000)
  try {
    await auth.login(form.username, form.password)
    router.push((route.query.redirect as string) || '/')
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    clearTimeout(timer)
    slow.value = false
    loading.value = false
  }
}
</script>

<template>
  <main class="login">
    <section class="login__card card">
      <span class="login__seal" aria-hidden="true">仓</span>
      <h1 class="login__title">ERP</h1>
      <p class="login__meta">Mua hàng, bán hàng, kho và kế toán: duyệt đơn 2 cấp, nhập từng phần, bán theo bảng giá, công nợ có tuổi nợ và sổ kế toán kép.</p>
      <el-form label-position="top" class="login__form" @submit.prevent="submit">
        <el-form-item label="Tên đăng nhập"><el-input v-model="form.username" prefix-icon="User" size="large" autocomplete="username" /></el-form-item>
        <el-form-item label="Mật khẩu">
          <el-input v-model="form.password" type="password" show-password prefix-icon="Lock" size="large" autocomplete="current-password" />
        </el-form-item>
        <el-button type="primary" native-type="submit" size="large" :loading="loading" class="login__submit">Đăng nhập</el-button>
        <p v-if="slow" class="login__slow">Máy chủ demo đang khởi động sau thời gian nghỉ, chờ khoảng một phút nhé…</p>
      </el-form>
      <div class="login__demo">
        <div class="eyebrow">Tài khoản demo · mật khẩu <code>Password@123</code></div>
        <div class="login__who">
          <button v-for="d in demo" :key="d.u" type="button" :class="{ 'is-on': form.username === d.u }" @click="form.username = d.u">
            <b>{{ d.u }}</b><span>{{ d.r }}</span>
          </button>
        </div>
      </div>
    </section>
  </main>
</template>

<style scoped>
.login{min-height:100vh;display:grid;place-items:center;padding:32px 16px}
.login__card{width:min(440px,100%);padding:34px 30px 26px}
.login__seal{display:grid;place-items:center;width:56px;height:56px;margin:0 auto 16px;border-radius:15px;background:var(--seal);color:#FFF4EC;
  font:700 28px/1 var(--f-hz);transform:rotate(-4deg);box-shadow:0 12px 26px -12px var(--seal)}
.login__title{font:600 30px/1.14 var(--f-serif);letter-spacing:-.015em;text-align:center}
.login__meta{margin:8px auto 22px;max-width:330px;font-size:13.5px;line-height:1.6;color:var(--muted);text-align:center}
.login__submit{width:100%;margin-top:4px}
.login__slow{margin:10px 0 0;font-size:12.5px;line-height:1.5;color:var(--warn);text-align:center}
.login__demo{margin-top:22px;padding-top:18px;border-top:1px solid var(--line)}
.login__demo .eyebrow{text-align:center;text-transform:none;letter-spacing:0;font-weight:500;font-size:12.5px}
.login__who{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:8px;margin-top:12px}
.login__who button{display:flex;flex-direction:column;align-items:flex-start;gap:1px;padding:9px 12px;border-radius:11px;cursor:pointer;text-align:left;
  font:inherit;color:var(--ink-2);background:var(--gl-fill-strong);border:1px solid var(--line);transition:border-color .15s,background .15s}
.login__who button:hover{border-color:var(--line-2);background:var(--surface)}
.login__who button.is-on{border-color:var(--jade);background:var(--jade-soft);color:var(--jade-ink)}
.login__who b{font-size:13.5px}
.login__who span{font-size:12px;color:var(--muted);line-height:1.35}
@media (max-width:420px){.login__card{padding:28px 18px 20px}}
</style>
