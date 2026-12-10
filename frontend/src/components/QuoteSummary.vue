<!-- Kết quả báo giá: giá từng dòng kèm các bước tính (niêm yết → mức P → giá ưu tiên → hợp đồng/KM), phí, thuế, lãi gộp, cảnh báo. -->
<script setup lang="ts">
import { money, pct, type Quote } from '@/api/types'

defineProps<{ quote: Quote; editable?: boolean }>()
const emit = defineEmits<{ (e: 'price', productId: number, price: number | null): void; (e: 'qty', productId: number, qty: number): void; (e: 'remove', productId: number): void }>()
</script>

<template>
  <div class="qs">
    <div class="table-wrap">
      <el-table :data="quote.lines" size="small">
        <el-table-column label="Sản phẩm" min-width="200">
          <template #default="{ row }"><span class="cell-strong">{{ row.productName }}</span><span class="cell-sub">{{ row.sku }} · {{ row.unit }} · VAT {{ row.vatRate }}%</span></template>
        </el-table-column>
        <el-table-column label="SL" width="130" align="right">
          <template #default="{ row }">
            <el-input-number v-if="editable" :model-value="row.quantity" :min="1" size="small" controls-position="right" style="width: 110px"
                             @change="(v: number | undefined) => emit('qty', row.productId, v ?? 1)" />
            <span v-else class="num">{{ row.quantity }}</span>
          </template>
        </el-table-column>
        <el-table-column label="Niêm yết" width="120" align="right"><template #default="{ row }"><span class="num muted">{{ money(row.listPrice) }}</span></template></el-table-column>
        <el-table-column label="Giá chính sách" width="170" align="right">
          <template #default="{ row }">
            <el-popover trigger="hover" placement="top" :width="300">
              <template #reference><span class="num link">{{ money(row.policyPrice) }}<el-icon><InfoFilled /></el-icon></span></template>
              <div class="steps-pop">
                <div class="eyebrow">Cách tính · {{ row.source }}</div>
                <div v-for="s in row.steps" :key="s.label" :class="{ off: !s.applied }"><span>{{ s.label }}</span><b class="num">{{ money(s.price) }}</b></div>
              </div>
            </el-popover>
          </template>
        </el-table-column>
        <el-table-column label="Đơn giá bán" width="150" align="right">
          <template #default="{ row }">
            <el-input-number v-if="editable" :model-value="row.unitPrice" :min="0" :step="1000" size="small" :controls="false" style="width: 130px"
                             :class="{ manual: row.isManualPrice }" @change="(v: number | undefined) => emit('price', row.productId, v ?? null)" />
            <span v-else class="num cell-strong">{{ money(row.unitPrice) }}</span>
          </template>
        </el-table-column>
        <el-table-column label="Thành tiền" width="140" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.lineTotal) }}</span></template></el-table-column>
        <el-table-column label="Lãi gộp" width="130" align="right">
          <template #default="{ row }">
            <span class="num" :class="row.margin < 0 ? 'neg' : 'pos'">{{ money(row.margin * row.quantity) }}</span>
            <span class="cell-sub">vốn {{ money(row.unitCost) }}</span>
          </template>
        </el-table-column>
        <el-table-column v-if="editable" width="50">
          <template #default="{ row }"><el-button link type="danger" icon="Delete" aria-label="Bỏ dòng" @click="emit('remove', row.productId)" /></template>
        </el-table-column>
      </el-table>
    </div>
    <ul v-if="quote.lines.some((l) => l.warnings.length)" class="warn-list" style="margin-top: 8px">
      <template v-for="l in quote.lines" :key="l.productId"><li v-for="w in l.warnings" :key="w">{{ l.sku }}: {{ w }}</li></template>
    </ul>

    <div class="qs__foot">
      <div class="qs__credit">
        <template v-if="quote.customerId">
          <div><span>Mức giá</span><b>{{ quote.priceLevel ?? 'Niêm yết' }}</b></div>
          <div><span>Đang nợ</span><b class="num">{{ money(quote.outstanding) }}</b></div>
          <div><span>Nợ quá hạn</span><b class="num" :class="{ neg: quote.overdueAmount > 0 }">{{ money(quote.overdueAmount) }}</b></div>
          <div><span>Hạn mức còn lại</span><b class="num" :class="{ neg: (quote.availableCredit ?? 1) < 0 }">{{ quote.availableCredit == null ? 'Không giới hạn' : money(quote.availableCredit) }}</b></div>
        </template>
        <el-alert v-for="w in quote.warnings" :key="w" :title="w" type="warning" :closable="false" show-icon />
        <p v-if="quote.warnings.length || quote.lines.some((l) => l.warnings.length)" class="note">Khi xác nhận, đơn có cảnh báo sẽ chuyển sang chờ quản lý duyệt ngoại lệ.</p>
      </div>
      <dl class="qs__totals">
        <div><dt>Tiền hàng</dt><dd class="num">{{ money(quote.subtotal) }}</dd></div>
        <div v-for="f in quote.fees" :key="f.name"><dt>{{ f.name }} <small>{{ f.note }}</small></dt><dd class="num">{{ money(f.amount) }}</dd></div>
        <div><dt>Thuế GTGT</dt><dd class="num">{{ money(quote.vatAmount) }}</dd></div>
        <div class="total"><dt>Tổng thanh toán</dt><dd class="num">{{ money(quote.totalAmount) }}</dd></div>
        <div><dt>Giá vốn</dt><dd class="num">{{ money(quote.costAmount) }}</dd></div>
        <div><dt>Lãi gộp</dt><dd class="num" :class="quote.grossProfit < 0 ? 'neg' : 'pos'">
          {{ money(quote.grossProfit) }} · {{ pct(quote.subtotal + quote.feeAmount ? (quote.grossProfit / (quote.subtotal + quote.feeAmount)) * 100 : 0) }}</dd></div>
      </dl>
    </div>
  </div>
</template>

<style scoped>
.muted{color:var(--muted)}
.link{display:inline-flex;align-items:center;gap:4px;cursor:help;border-bottom:1px dashed var(--line)}
.steps-pop{display:grid;gap:6px;font-size:13px}
.steps-pop>div:not(.eyebrow){display:flex;justify-content:space-between;gap:12px}
.steps-pop .off{color:var(--muted);text-decoration:line-through}
.manual :deep(input){color:var(--seal);font-weight:600}
.qs__foot{display:grid;grid-template-columns:minmax(0,1fr) 340px;gap:20px;margin-top:16px;align-items:start}
.qs__credit{display:grid;gap:8px}
.qs__credit>div{display:flex;justify-content:space-between;font-size:13.5px;border-bottom:1px dashed var(--line);padding-bottom:4px}
.qs__credit span{color:var(--muted)}
.qs__totals{margin:0;display:grid;gap:6px}
.qs__totals>div{display:flex;justify-content:space-between;gap:12px;font-size:14px}
.qs__totals dt{color:var(--ink-2)}
.qs__totals dt small{display:block;color:var(--muted);font-size:12px}
.qs__totals dd{margin:0}
.qs__totals .total{border-top:1px solid var(--line);padding-top:8px;font-weight:700;font-size:16px}
@media (max-width:900px){.qs__foot{grid-template-columns:1fr}}
</style>
