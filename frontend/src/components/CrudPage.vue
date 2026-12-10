<!--
  Màn hình CRUD dùng chung: tìm kiếm, lọc, sắp xếp, phân trang (server-side), form thêm / sửa có validate, xoá có xác nhận.
  Mỗi màn hình chỉ cần khai báo cột (columns) và trường nhập liệu (fields).
-->
<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { ElMessage, ElMessageBox, type FormInstance, type FormRules } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useMobile } from '@/composables/useMobile'

export interface Column {
  prop: string
  label: string
  width?: number
  minWidth?: number
  sortable?: boolean
  align?: 'left' | 'right' | 'center'
  format?: (value: any, row: any) => string
  tag?: (row: any) => { text: string; type: any }
}
export interface Field {
  prop: string
  label: string
  type?: 'text' | 'number' | 'textarea' | 'switch' | 'select' | 'date' | 'password'
  options?: () => { label: string; value: any }[]
  required?: boolean
  rules?: any[]
  min?: number
  disabledOnEdit?: boolean
  hideOnEdit?: boolean
  requiredOnCreateOnly?: boolean
  placeholder?: string
}
export interface Filter { prop: string; label: string; options: () => { label: string; value: any }[] }

const props = withDefaults(defineProps<{
  endpoint: string
  columns: Column[]
  fields: Field[]
  filters?: Filter[]
  defaults: Record<string, any>
  canCreate?: boolean
  canEdit?: boolean
  canDelete?: boolean
  entityName: string
  toPayload?: (form: Record<string, any>, isEdit: boolean) => any
  /** Tham số lọc cố định gửi kèm khi tải danh sách (không hiện trên thanh lọc). */
  baseParams?: Record<string, any>
}>(), { canCreate: true, canEdit: true, canDelete: true, filters: () => [] })

const mobile = useMobile()
const emit = defineEmits<{ (e: 'changed'): void }>()

const rows = ref<any[]>([])
const total = ref(0)
const loading = ref(false)
const query = reactive<Record<string, any>>({ page: 1, pageSize: 10, search: '', sortBy: undefined, sortDesc: false })

async function load() {
  loading.value = true
  try {
    const params = Object.fromEntries(Object.entries(query).filter(([, v]) => v !== '' && v !== undefined && v !== null))
    const { data } = await http.get(props.endpoint, { params: { ...props.baseParams, ...params } })
    rows.value = data.items
    total.value = data.total
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    loading.value = false
  }
}

function onSort({ prop, order }: { prop: string | null; order: string | null }) {
  query.sortBy = order ? prop : undefined
  query.sortDesc = order === 'descending'
  load()
}
function onSearch() { query.page = 1; load() }

// ----- form
const dialog = ref(false)
const saving = ref(false)
const editingId = ref<number | null>(null)
const form = ref<Record<string, any>>({})
const formRef = ref<FormInstance>()
const isEdit = computed(() => editingId.value !== null)
const visibleFields = computed(() => props.fields.filter((f) => !(isEdit.value && f.hideOnEdit)))

const rules = computed<FormRules>(() => Object.fromEntries(props.fields.map((f) => {
  const required = f.required && !(isEdit.value && f.requiredOnCreateOnly)
  return [f.prop, [
    ...(required ? [{ required: true, message: `Vui lòng nhập ${f.label.toLowerCase()}`, trigger: ['blur', 'change'] }] : []),
    ...(f.rules ?? [])
  ]]
})))

function openCreate() {
  editingId.value = null
  form.value = structuredClone(props.defaults)
  dialog.value = true
  formRef.value?.clearValidate()
}
function openEdit(row: any) {
  editingId.value = row.id
  form.value = { ...structuredClone(props.defaults), ...row }
  dialog.value = true
  formRef.value?.clearValidate()
}

async function save() {
  if (!(await formRef.value?.validate().catch(() => false))) return
  saving.value = true
  try {
    const payload = props.toPayload ? props.toPayload(form.value, isEdit.value) : form.value
    if (isEdit.value) await http.put(`${props.endpoint}/${editingId.value}`, payload)
    else await http.post(props.endpoint, payload)
    ElMessage.success(isEdit.value ? 'Đã cập nhật' : 'Đã thêm mới')
    dialog.value = false
    emit('changed')
    load()
  } catch (e) {
    ElMessage.error(errorMessage(e))
  } finally {
    saving.value = false
  }
}

async function remove(row: any) {
  try {
    await ElMessageBox.confirm(`Xoá ${props.entityName} "${row.name ?? row.code ?? row.username ?? row.id}"?`, 'Xác nhận xoá', {
      type: 'warning', confirmButtonText: 'Xoá', cancelButtonText: 'Huỷ'
    })
  } catch { return }
  try {
    await http.delete(`${props.endpoint}/${row.id}`)
    ElMessage.success('Đã xoá')
    emit('changed')
    if (rows.value.length === 1 && query.page > 1) query.page--
    load()
  } catch (e) {
    ElMessage.error(errorMessage(e))
  }
}

onMounted(load)
defineExpose({ load })
</script>

<template>
  <div class="page-card">
    <div class="toolbar">
      <el-input v-model="query.search" placeholder="Tìm kiếm…" clearable style="width: 260px" prefix-icon="Search"
                @keyup.enter="onSearch" @clear="onSearch" />
      <el-select v-for="f in filters" :key="f.prop" v-model="query[f.prop]" :placeholder="f.label" clearable
                 style="width: 180px" @change="onSearch">
        <el-option v-for="o in f.options()" :key="String(o.value)" :label="o.label" :value="o.value" />
      </el-select>
      <slot name="toolbar" />
      <div class="spacer" />
      <el-button icon="Refresh" @click="load">Tải lại</el-button>
      <el-button v-if="canCreate" type="primary" icon="Plus" @click="openCreate">Thêm {{ entityName }}</el-button>
    </div>

    <div class="table-wrap"><el-table v-loading="loading" :data="rows" @sort-change="onSort">
      <el-table-column v-for="c in columns" :key="c.prop" :prop="c.prop" :label="c.label" :width="c.width"
                       :min-width="c.minWidth" :align="c.align" :sortable="c.sortable ? 'custom' : false">
        <template #default="{ row }">
          <el-tag disable-transitions v-if="c.tag" :type="c.tag(row).type">{{ c.tag(row).text }}</el-tag>
          <span v-else :class="{ num: c.align === 'right' }">{{ c.format ? c.format(row[c.prop], row) : row[c.prop] }}</span>
        </template>
      </el-table-column>
      <el-table-column v-if="canEdit || canDelete || $slots.actions" label="Thao tác" width="150" :fixed="mobile ? false : 'right'">
        <template #default="{ row }">
          <slot name="actions" :row="row" />
          <el-button v-if="canEdit" link type="primary" icon="Edit" @click="openEdit(row)">Sửa</el-button>
          <el-button v-if="canDelete" link type="danger" icon="Delete" @click="remove(row)">Xoá</el-button>
        </template>
      </el-table-column>
    </el-table></div>

    <div class="pager">
      <el-pagination v-model:current-page="query.page" v-model:page-size="query.pageSize" :total="total"
                     :page-sizes="[10, 20, 50]" layout="total, sizes, prev, pager, next" background
                     @current-change="load" @size-change="onSearch" />
    </div>

    <el-dialog append-to-body v-model="dialog" :title="(isEdit ? 'Sửa ' : 'Thêm ') + entityName" width="560px" destroy-on-close>
      <el-form ref="formRef" :model="form" :rules="rules" label-width="150px" :label-position="mobile ? 'top' : 'right'" @submit.prevent="save">
        <el-form-item v-for="f in visibleFields" :key="f.prop" :label="f.label" :prop="f.prop">
          <el-input-number v-if="f.type === 'number'" v-model="form[f.prop]" :min="f.min ?? 0" controls-position="right" style="width: 100%" />
          <el-switch v-else-if="f.type === 'switch'" v-model="form[f.prop]" />
          <el-select v-else-if="f.type === 'select'" v-model="form[f.prop]" filterable style="width: 100%" :disabled="isEdit && f.disabledOnEdit">
            <el-option v-for="o in f.options?.() ?? []" :key="String(o.value)" :label="o.label" :value="o.value" />
          </el-select>
          <el-date-picker v-else-if="f.type === 'date'" v-model="form[f.prop]" type="date" value-format="YYYY-MM-DD" style="width: 100%" />
          <el-input v-else v-model="form[f.prop]" :type="f.type === 'textarea' ? 'textarea' : f.type === 'password' ? 'password' : 'text'"
                    :show-password="f.type === 'password'" :disabled="isEdit && f.disabledOnEdit"
                    :placeholder="f.placeholder ?? (isEdit && f.requiredOnCreateOnly ? 'Để trống nếu không đổi' : '')" />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="dialog = false">Huỷ</el-button>
        <el-button type="primary" :loading="saving" @click="save">Lưu</el-button>
      </template>
    </el-dialog>
  </div>
</template>
