<script setup lang="ts">
import { onMounted, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import CrudPage from '@/components/CrudPage.vue'
import QuoteSummary from '@/components/QuoteSummary.vue'
import { http, errorMessage } from '@/api/http'
import { useAuthStore } from '@/stores/auth'
import { useLookupStore } from '@/stores/lookups'
import { date, money, today, type Quote } from '@/api/types'

const auth = useAuthStore()
const lookups = useLookupStore()
onMounted(() => lookups.load())
const tab = ref('levels')
const canEdit = auth.can('finance')

const customerOptions = () => lookups.customers.map((c) => ({ label: `${c.code} · ${c.name}`, value: c.id }))
const customerOrAll = () => [{ label: 'Mọi khách hàng', value: null }, ...customerOptions()]
const productOptions = () => lookups.products.map((p) => ({ label: `${p.sku} · ${p.name}`, value: p.id }))
const productOrNone = () => [{ label: '(Theo danh mục)', value: null }, ...productOptions()]
const categoryOrNone = () => [{ label: '(Theo sản phẩm)', value: null }, ...lookups.categories.map((c) => ({ label: c.name, value: c.id }))]
const kindPromo = () => [{ label: 'Hợp đồng', value: 'Contract' }, { label: 'Khuyến mại', value: 'Promotion' }]
const feeKinds = () => [{ label: 'Cố định / đơn', value: 'PerOrder' }, { label: '% tiền hàng', value: 'PercentOfSubtotal' }]
const validity = (_: any, r: any) => [r.validFrom ? date(r.validFrom) : '…', r.validTo ? date(r.validTo) : '…'].join(' → ')
const ruleValue = (_: any, r: any) => r.fixedPrice != null ? money(r.fixedPrice) : `−${r.discountPercent}%`
const nullable = (v: any) => (v === '' || v === undefined ? null : v)
const rulePayload = (kind?: string) => (f: any) => ({
  kind: kind ?? f.kind, name: f.name || null, customerId: nullable(f.customerId), productId: nullable(f.productId), categoryId: nullable(f.categoryId),
  fixedPrice: f.fixedPrice ? f.fixedPrice : null, discountPercent: f.discountPercent ? f.discountPercent : null, minQuantity: f.minQuantity || 1,
  validFrom: f.validFrom ? String(f.validFrom).slice(0, 10) : null, validTo: f.validTo ? String(f.validTo).slice(0, 10) : null, isActive: f.isActive
})

// ----- báo giá thử
const qCustomer = ref<number | null>(null)
const qDate = ref(today())
const qLines = ref<{ productId: number; quantity: number; unitPrice: number | null }[]>([])
const qAdd = ref<number | null>(null)
const quote = ref<Quote | null>(null)
async function requote() {
  if (!qLines.value.length) { quote.value = null; return }
  try {
    quote.value = (await http.post('/pricing/quote', { customerId: qCustomer.value, date: qDate.value, lines: qLines.value })).data
  } catch (e) { ElMessage.error(errorMessage(e)) }
}
watch([qCustomer, qDate], requote)
function addLine(id: number | null) {
  if (!id) return
  const ex = qLines.value.find((l) => l.productId === id)
  if (ex) ex.quantity++
  else qLines.value.push({ productId: id, quantity: 1, unitPrice: null })
  qAdd.value = null
  requote()
}
function setQty(id: number, q: number) { qLines.value.find((l) => l.productId === id)!.quantity = q; requote() }
function setPrice(id: number, p: number | null) { qLines.value.find((l) => l.productId === id)!.unitPrice = p; requote() }
function removeLine(id: number) { qLines.value = qLines.value.filter((l) => l.productId !== id); requote() }
</script>

<template>
  <div class="page-card tabs-card">
    <el-tabs v-model="tab">
      <el-tab-pane label="Mức giá P" name="levels">
        <p class="note">Mỗi khách gắn một mức; giá bán = giá niêm yết trừ % của mức, làm tròn tới 100 đồng. Bước đầu tiên của chuỗi tính giá.</p>
        <CrudPage endpoint="/price-levels" entity-name="mức giá" :can-create="canEdit" :can-edit="canEdit" :can-delete="canEdit" @changed="lookups.load(true)"
          :defaults="{ code: '', name: '', discountPercent: 0, description: '' }"
          :columns="[
            { prop: 'code', label: 'Mã', width: 90 }, { prop: 'name', label: 'Tên mức', minWidth: 200 },
            { prop: 'discountPercent', label: 'Giảm so với niêm yết', width: 180, align: 'right', format: (v: number) => `−${v}%` },
            { prop: 'customerCount', label: 'Số khách', width: 100, align: 'right' }, { prop: 'description', label: 'Điều kiện', minWidth: 240 }
          ]"
          :fields="[
            { prop: 'code', label: 'Mã', required: true }, { prop: 'name', label: 'Tên mức', required: true },
            { prop: 'discountPercent', label: '% giảm', type: 'number' }, { prop: 'description', label: 'Điều kiện áp dụng', type: 'textarea' }
          ]" />
      </el-tab-pane>

      <el-tab-pane label="Giá ưu tiên khách hàng" name="customer">
        <p class="note">Giá chốt riêng cho một khách × một mặt hàng, thay hẳn giá theo mức P (kể cả khi cao hơn). Có thể đặt số lượng tối thiểu và thời hạn.</p>
        <CrudPage endpoint="/price-rules" :base-params="{ kind: 'CustomerPrice' }" entity-name="giá ưu tiên" :can-create="canEdit" :can-edit="canEdit" :can-delete="canEdit"
          :defaults="{ customerId: null, productId: null, fixedPrice: 0, minQuantity: 1, validFrom: today(), validTo: null, isActive: true }"
          :filters="[{ prop: 'customerId', label: 'Khách hàng', options: customerOptions }]"
          :to-payload="rulePayload('CustomerPrice')"
          :columns="[
            { prop: 'customerName', label: 'Khách hàng', minWidth: 220 },
            { prop: 'productName', label: 'Sản phẩm', minWidth: 220, format: (v: string, r: any) => `${r.productSku} · ${v}` },
            { prop: 'listPrice', label: 'Niêm yết', width: 130, align: 'right', format: money },
            { prop: 'fixedPrice', label: 'Giá ưu tiên', width: 130, align: 'right', format: money },
            { prop: 'minQuantity', label: 'SL tối thiểu', width: 110, align: 'right' },
            { prop: 'validFrom', label: 'Hiệu lực', width: 200, format: validity },
            { prop: 'isActive', label: 'TT', width: 90, tag: (r: any) => r.isActive ? { text: 'Bật', type: 'success' } : { text: 'Tắt', type: 'info' } }
          ]"
          :fields="[
            { prop: 'customerId', label: 'Khách hàng', type: 'select', required: true, options: customerOptions },
            { prop: 'productId', label: 'Sản phẩm', type: 'select', required: true, options: productOptions },
            { prop: 'fixedPrice', label: 'Giá ưu tiên', type: 'number', required: true },
            { prop: 'minQuantity', label: 'Số lượng tối thiểu', type: 'number', min: 1 },
            { prop: 'validFrom', label: 'Từ ngày', type: 'date' }, { prop: 'validTo', label: 'Đến ngày', type: 'date' },
            { prop: 'isActive', label: 'Đang áp dụng', type: 'switch' }
          ]" />
      </el-tab-pane>

      <el-tab-pane label="Hợp đồng & khuyến mại" name="promo">
        <p class="note">Theo sản phẩm hoặc cả danh mục, giá cố định hoặc % giảm trên niêm yết. Chỉ áp khi rẻ hơn giá đang có; nhiều quy tắc cùng hợp lệ thì lấy giá thấp nhất,
          quy tắc theo sản phẩm thắng quy tắc theo danh mục.</p>
        <CrudPage endpoint="/price-rules" :base-params="{ excludeKind: 'CustomerPrice' }" entity-name="quy tắc giá" :can-create="canEdit" :can-edit="canEdit" :can-delete="canEdit"
          :defaults="{ kind: 'Promotion', name: '', customerId: null, productId: null, categoryId: null, fixedPrice: 0, discountPercent: 0, minQuantity: 1, validFrom: today(), validTo: null, isActive: true }"
          :filters="[{ prop: 'kind', label: 'Loại', options: kindPromo }, { prop: 'customerId', label: 'Khách hàng', options: customerOptions }]"
          :to-payload="rulePayload()"
          :columns="[
            { prop: 'kind', label: 'Loại', width: 110, tag: (r: any) => r.kind === 'Contract' ? { text: 'Hợp đồng', type: 'primary' } : r.kind === 'Promotion' ? { text: 'Khuyến mại', type: 'warning' } : { text: 'Giá KH', type: 'info' } },
            { prop: 'name', label: 'Tên / số HĐ', minWidth: 170 },
            { prop: 'customerName', label: 'Khách hàng', minWidth: 190, format: (v: string) => v ?? 'Mọi khách' },
            { prop: 'productName', label: 'Áp dụng cho', minWidth: 200, format: (v: string, r: any) => v ? `${r.productSku} · ${v}` : `Danh mục: ${r.categoryName}` },
            { prop: 'discountPercent', label: 'Giá / giảm', width: 120, align: 'right', format: ruleValue },
            { prop: 'minQuantity', label: 'SL từ', width: 80, align: 'right' },
            { prop: 'validFrom', label: 'Hiệu lực', width: 200, format: validity },
            { prop: 'isActive', label: 'TT', width: 80, tag: (r: any) => r.isActive ? { text: 'Bật', type: 'success' } : { text: 'Tắt', type: 'info' } }
          ]"
          :fields="[
            { prop: 'kind', label: 'Loại', type: 'select', required: true, options: kindPromo },
            { prop: 'name', label: 'Tên / số hợp đồng', required: true },
            { prop: 'customerId', label: 'Khách hàng', type: 'select', options: customerOrAll },
            { prop: 'productId', label: 'Sản phẩm', type: 'select', options: productOrNone },
            { prop: 'categoryId', label: 'Hoặc danh mục', type: 'select', options: categoryOrNone },
            { prop: 'discountPercent', label: '% giảm trên niêm yết', type: 'number' },
            { prop: 'fixedPrice', label: 'Hoặc giá cố định', type: 'number' },
            { prop: 'minQuantity', label: 'Số lượng tối thiểu', type: 'number', min: 1 },
            { prop: 'validFrom', label: 'Từ ngày', type: 'date' }, { prop: 'validTo', label: 'Đến ngày', type: 'date' },
            { prop: 'isActive', label: 'Đang áp dụng', type: 'switch' }
          ]" />
      </el-tab-pane>

      <el-tab-pane label="Phí theo đơn" name="fees">
        <p class="note">Phí chung áp cho mọi khách; phí riêng cùng tên thay phí chung cho khách đó (đặt 0 để miễn). Phí được miễn khi tiền hàng đạt ngưỡng. Phí chịu VAT 10% và tính vào doanh thu.</p>
        <CrudPage endpoint="/customer-fees" entity-name="phí" :can-create="canEdit" :can-edit="canEdit" :can-delete="canEdit"
          :defaults="{ customerId: null, name: 'Phí giao hàng', kind: 'PerOrder', value: 0, waiveFromSubtotal: null, validFrom: null, validTo: null, isActive: true }"
          :filters="[{ prop: 'customerId', label: 'Khách hàng', options: customerOptions }]"
          :to-payload="(f: any) => ({ customerId: nullable(f.customerId), name: f.name, kind: f.kind, value: f.value, waiveFromSubtotal: f.waiveFromSubtotal || null,
            validFrom: f.validFrom ? String(f.validFrom).slice(0, 10) : null, validTo: f.validTo ? String(f.validTo).slice(0, 10) : null, isActive: f.isActive })"
          :columns="[
            { prop: 'name', label: 'Tên phí', minWidth: 160 },
            { prop: 'customerName', label: 'Phạm vi', minWidth: 220, format: (v: string) => v ? `Riêng: ${v}` : 'Chung mọi khách' },
            { prop: 'value', label: 'Mức phí', width: 140, align: 'right', format: (v: number, r: any) => r.kind === 'PerOrder' ? money(v) : `${v}% tiền hàng` },
            { prop: 'waiveFromSubtotal', label: 'Miễn khi tiền hàng từ', width: 180, align: 'right', format: (v: number) => v ? money(v) : '' },
            { prop: 'validFrom', label: 'Hiệu lực', width: 200, format: validity },
            { prop: 'isActive', label: 'TT', width: 80, tag: (r: any) => r.isActive ? { text: 'Bật', type: 'success' } : { text: 'Tắt', type: 'info' } }
          ]"
          :fields="[
            { prop: 'name', label: 'Tên phí', required: true },
            { prop: 'customerId', label: 'Khách hàng', type: 'select', options: customerOrAll },
            { prop: 'kind', label: 'Cách tính', type: 'select', options: feeKinds },
            { prop: 'value', label: 'Mức phí (đồng hoặc %)', type: 'number' },
            { prop: 'waiveFromSubtotal', label: 'Miễn khi tiền hàng từ', type: 'number' },
            { prop: 'validFrom', label: 'Từ ngày', type: 'date' }, { prop: 'validTo', label: 'Đến ngày', type: 'date' },
            { prop: 'isActive', label: 'Đang áp dụng', type: 'switch' }
          ]" />
      </el-tab-pane>

      <el-tab-pane label="Báo giá thử" name="quote">
        <p class="note">Chọn khách, ngày và mặt hàng để xem giá máy tính ra, từng bước áp chính sách, phí, thuế, lãi gộp và cảnh báo hạn mức. Không lưu gì.</p>
        <div class="toolbar">
          <el-select v-model="qCustomer" filterable clearable placeholder="Khách hàng (bỏ trống = khách lẻ)" style="width: 320px">
            <el-option v-for="o in customerOptions()" :key="o.value" :label="o.label" :value="o.value" />
          </el-select>
          <el-date-picker v-model="qDate" type="date" value-format="YYYY-MM-DD" style="width: 160px" />
          <el-select v-model="qAdd" filterable placeholder="Thêm mặt hàng…" style="width: 320px" @change="addLine">
            <el-option v-for="o in productOptions()" :key="o.value" :label="o.label" :value="o.value" />
          </el-select>
        </div>
        <el-empty v-if="!quote" description="Thêm mặt hàng để xem báo giá" :image-size="70" />
        <QuoteSummary v-else :quote="quote" editable @qty="setQty" @price="setPrice" @remove="removeLine" />
      </el-tab-pane>
    </el-tabs>
  </div>
</template>

<style scoped>
.tabs-card :deep(.page-card){box-shadow:none;border:0;padding:0;background:transparent}
.tabs-card .note{margin:0 0 12px}
</style>
