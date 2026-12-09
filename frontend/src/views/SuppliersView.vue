<script setup lang="ts">
import CrudPage from '@/components/CrudPage.vue'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'

const auth = useAuthStore()
const lookups = useLookupStore()
const codeRule = { pattern: /^[A-Za-z0-9_-]+$/, message: 'Chỉ gồm chữ, số, - và _', trigger: 'blur' }
const emailRule = { type: 'email', message: 'Email không hợp lệ', trigger: 'blur' }
const activeOptions = () => [{ label: 'Đang hợp tác', value: true }, { label: 'Ngừng', value: false }]
</script>

<template>
  <CrudPage endpoint="/suppliers" entity-name="nhà cung cấp" @changed="lookups.load(true)"
    :can-create="auth.can('masterDataWrite')" :can-edit="auth.can('masterDataWrite')" :can-delete="auth.can('masterDataDelete')"
    :defaults="{ code: '', name: '', taxCode: '', phone: '', email: '', address: '', paymentTermDays: 30, isActive: true }"
    :filters="[{ prop: 'isActive', label: 'Trạng thái', options: activeOptions }]"
    :columns="[
      { prop: 'code', label: 'Mã', width: 110, sortable: true },
      { prop: 'name', label: 'Tên nhà cung cấp', minWidth: 240, sortable: true },
      { prop: 'taxCode', label: 'MST', width: 130 },
      { prop: 'phone', label: 'Điện thoại', width: 130 },
      { prop: 'paymentTermDays', label: 'Hạn nợ (ngày)', width: 130, align: 'right', sortable: true },
      { prop: 'isActive', label: 'Trạng thái', width: 120, tag: (r: any) => r.isActive ? { text: 'Hợp tác', type: 'success' } : { text: 'Ngừng', type: 'info' } }
    ]"
    :fields="[
      { prop: 'code', label: 'Mã', required: true, rules: [codeRule] },
      { prop: 'name', label: 'Tên', required: true },
      { prop: 'taxCode', label: 'Mã số thuế' },
      { prop: 'phone', label: 'Điện thoại' },
      { prop: 'email', label: 'Email', rules: [emailRule] },
      { prop: 'address', label: 'Địa chỉ', type: 'textarea' },
      { prop: 'paymentTermDays', label: 'Hạn thanh toán (ngày)', type: 'number' },
      { prop: 'isActive', label: 'Đang hợp tác', type: 'switch' }
    ]" />
</template>
