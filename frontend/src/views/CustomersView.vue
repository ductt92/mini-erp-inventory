<script setup lang="ts">
import { onMounted } from 'vue'
import CrudPage from '@/components/CrudPage.vue'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'
import { money } from '@/api/types'

const auth = useAuthStore()
const lookups = useLookupStore()
onMounted(() => lookups.load())
const levelOptions = () => [{ label: 'Giá niêm yết (không mức)', value: null }, ...lookups.priceLevels.map((l: any) => ({ label: `${l.code} · ${l.name} (−${l.discountPercent}%)`, value: l.id }))]
const filterLevels = () => lookups.priceLevels.map((l: any) => ({ label: `${l.code} · ${l.name}`, value: l.id }))
const activeOptions = () => [{ label: 'Đang giao dịch', value: true }, { label: 'Ngừng', value: false }]
const codeRule = { pattern: /^[A-Za-z0-9_-]+$/, message: 'Chỉ gồm chữ, số, - và _', trigger: 'blur' }
</script>

<template>
  <CrudPage endpoint="/customers" entity-name="khách hàng" @changed="lookups.load(true)"
    :can-create="auth.can('masterDataWrite')" :can-edit="auth.can('masterDataWrite')" :can-delete="auth.can('masterDataDelete')"
    :defaults="{ code: '', name: '', taxCode: '', phone: '', email: '', address: '', priceLevelId: null, paymentTermDays: 30, creditLimit: 0, isActive: true }"
    :filters="[{ prop: 'priceLevelId', label: 'Mức giá', options: filterLevels }, { prop: 'isActive', label: 'Trạng thái', options: activeOptions }]"
    :to-payload="(f: any) => ({ code: f.code, name: f.name, taxCode: f.taxCode || null, phone: f.phone || null, email: f.email || null, address: f.address || null,
      priceLevelId: f.priceLevelId, paymentTermDays: f.paymentTermDays, creditLimit: f.creditLimit, isActive: f.isActive })"
    :columns="[
      { prop: 'code', label: 'Mã', width: 90, sortable: true },
      { prop: 'name', label: 'Khách hàng', minWidth: 260, sortable: true },
      { prop: 'taxCode', label: 'MST', width: 120 },
      { prop: 'priceLevelCode', label: 'Mức giá', width: 90, tag: (r: any) => r.priceLevelCode ? { text: r.priceLevelCode, type: 'primary' } : { text: 'Niêm yết', type: 'info' } },
      { prop: 'paymentTermDays', label: 'Hạn TT', width: 90, align: 'right', format: (v: number) => `${v} ngày` },
      { prop: 'creditLimit', label: 'Hạn mức nợ', width: 150, align: 'right', format: (v: number) => v ? money(v) : 'Không giới hạn' },
      { prop: 'phone', label: 'Điện thoại', width: 130 },
      { prop: 'isActive', label: 'TT', width: 110, tag: (r: any) => r.isActive ? { text: 'Giao dịch', type: 'success' } : { text: 'Ngừng', type: 'info' } }
    ]"
    :fields="[
      { prop: 'code', label: 'Mã khách hàng', required: true, rules: [codeRule], disabledOnEdit: true },
      { prop: 'name', label: 'Tên khách hàng', required: true },
      { prop: 'taxCode', label: 'Mã số thuế' },
      { prop: 'priceLevelId', label: 'Mức giá', type: 'select', options: levelOptions },
      { prop: 'paymentTermDays', label: 'Hạn thanh toán (ngày)', type: 'number' },
      { prop: 'creditLimit', label: 'Hạn mức công nợ (0 = không giới hạn)', type: 'number' },
      { prop: 'phone', label: 'Điện thoại' },
      { prop: 'email', label: 'Email' },
      { prop: 'address', label: 'Địa chỉ', type: 'textarea' },
      { prop: 'isActive', label: 'Đang giao dịch', type: 'switch' }
    ]" />
</template>
