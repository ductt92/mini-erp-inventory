<script setup lang="ts">
import CrudPage from '@/components/CrudPage.vue'
import { useAuthStore } from '@/stores/auth'
import { dateTime } from '@/api/types'

const auth = useAuthStore()
const codeRule = { pattern: /^[A-Za-z0-9_-]+$/, message: 'Chỉ gồm chữ, số, - và _', trigger: 'blur' }
</script>

<template>
  <CrudPage endpoint="/categories" entity-name="danh mục"
    :can-create="auth.can('masterDataWrite')" :can-edit="auth.can('masterDataWrite')" :can-delete="auth.can('masterDataDelete')"
    :defaults="{ code: '', name: '', description: '' }"
    :columns="[
      { prop: 'code', label: 'Mã', width: 120, sortable: true },
      { prop: 'name', label: 'Tên danh mục', minWidth: 200, sortable: true },
      { prop: 'description', label: 'Mô tả', minWidth: 200 },
      { prop: 'productCount', label: 'Số SP', width: 100, align: 'right', sortable: true },
      { prop: 'createdAt', label: 'Ngày tạo', width: 170, sortable: true, format: dateTime }
    ]"
    :fields="[
      { prop: 'code', label: 'Mã', required: true, rules: [codeRule] },
      { prop: 'name', label: 'Tên danh mục', required: true },
      { prop: 'description', label: 'Mô tả', type: 'textarea' }
    ]" />
</template>
