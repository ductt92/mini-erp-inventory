<script setup lang="ts">
/**
 * Biểu đồ cột một chuỗi, vẽ bằng SVG/HTML (không thêm thư viện).
 * - direction 'h': thanh ngang, nhãn bên trái, giá trị bên phải (hợp tên dài: kho, nhóm, NCC).
 * - direction 'v': cột đứng theo thời gian, nhãn dưới trục.
 * Rê chuột / focus vào thanh để xem tooltip; có bảng số liệu ẩn cho trình đọc màn hình.
 */
import { computed, ref } from 'vue'

const props = withDefaults(defineProps<{
  data: { label: string; value: number }[]
  format?: (v: number) => string
  direction?: 'h' | 'v'
  color?: string
  label: string
}>(), { format: (v: number) => v.toLocaleString('vi-VN'), direction: 'h', color: 'var(--jade)' })

const max = computed(() => Math.max(1, ...props.data.map((d) => d.value)))
const pct = (v: number) => (Math.max(0, v) / max.value) * 100
const hover = ref<number | null>(null)
const peak = computed(() => props.data.reduce((m, d, i) => (d.value > (props.data[m]?.value ?? -Infinity) ? i : m), 0))
</script>

<template>
  <figure class="bc" :class="`bc--${direction}`" :style="{ '--bc': color }">
    <div v-if="direction === 'h'" class="bc__rows" role="img" :aria-label="label">
      <div v-for="(d, i) in data" :key="d.label" class="bc__row" tabindex="0"
           @mouseenter="hover = i" @mouseleave="hover = null" @focus="hover = i" @blur="hover = null">
        <span class="bc__lbl" :title="d.label">{{ d.label }}</span>
        <span class="bc__track"><span class="bc__bar" :class="{ on: hover === i }" :style="{ width: pct(d.value) + '%' }" /></span>
        <span class="bc__val">{{ format(d.value) }}</span>
      </div>
    </div>

    <div v-else class="bc__cols" role="img" :aria-label="label">
      <div class="bc__grid" aria-hidden="true"><span /><span /><span /></div>
      <div v-for="(d, i) in data" :key="d.label" class="bc__col" tabindex="0"
           @mouseenter="hover = i" @mouseleave="hover = null" @focus="hover = i" @blur="hover = null">
        <div class="bc__plot">
          <div v-if="hover === i" class="bc__tip" :style="{ bottom: `calc(${pct(d.value)}% + 6px)` }">
            <strong>{{ format(d.value) }}</strong><span>{{ d.label }}</span>
          </div>
          <span v-else-if="i === peak && d.value > 0" class="bc__peak">{{ format(d.value) }}</span>
          <div class="bc__colbar" :class="{ on: hover === i }" :style="{ height: pct(d.value) + '%' }" />
        </div>
        <span class="bc__x">{{ d.label }}</span>
      </div>
    </div>

    <table class="sr-only">
      <caption>{{ label }}</caption>
      <tbody><tr v-for="d in data" :key="d.label"><th scope="row">{{ d.label }}</th><td>{{ format(d.value) }}</td></tr></tbody>
    </table>
  </figure>
</template>

<style scoped>
.bc{margin:0}
.bc__rows{display:flex;flex-direction:column;gap:10px}
.bc__row{display:grid;grid-template-columns:minmax(90px,42%) 1fr auto;align-items:center;gap:10px;border-radius:8px;outline:none}
.bc__row:focus-visible{box-shadow:0 0 0 2px var(--jade)}
.bc__lbl{font-size:13px;color:var(--ink-2);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}
.bc__track{height:12px;border-radius:999px;background:var(--surface-2);overflow:hidden}
.bc__bar{display:block;height:100%;min-width:3px;border-radius:999px;background:var(--bc);opacity:.85;transition:width .5s cubic-bezier(.2,.8,.2,1),opacity .15s}
.bc__bar.on{opacity:1}
.bc__val{font-size:12.5px;font-weight:600;color:var(--ink);font-variant-numeric:tabular-nums;text-align:right;min-width:72px}

.bc__cols{position:relative;display:flex;align-items:stretch;gap:10px;height:200px}
.bc__grid{position:absolute;inset:0 0 22px 0;display:flex;flex-direction:column;justify-content:space-between;pointer-events:none}
.bc__grid span{border-top:1px dashed var(--line)}
.bc__grid span:last-child{border-top:1px solid var(--line-2)}
.bc__col{position:relative;flex:1;min-width:0;display:flex;flex-direction:column;outline:none;cursor:default}
.bc__col:focus-visible .bc__colbar{box-shadow:0 0 0 2px var(--surface),0 0 0 4px var(--jade)}
.bc__plot{position:relative;flex:1;display:flex;flex-direction:column;justify-content:flex-end;align-items:center}
.bc__colbar{width:100%;max-width:40px;min-height:2px;border-radius:4px 4px 0 0;background:var(--bc);opacity:.85;transition:height .5s cubic-bezier(.2,.8,.2,1),opacity .15s}
.bc__colbar.on{opacity:1}
.bc__x{height:22px;line-height:22px;font-size:11.5px;color:var(--muted);text-align:center;white-space:nowrap}
.bc__peak{font-size:11.5px;font-weight:600;color:var(--ink-2);margin-bottom:4px;white-space:nowrap;font-variant-numeric:tabular-nums}
.bc__tip{position:absolute;z-index:2;display:flex;flex-direction:column;align-items:center;gap:1px;padding:6px 9px;border-radius:8px;
  background:var(--ink);color:#fff;font-size:12px;white-space:nowrap;pointer-events:none;box-shadow:var(--el-box-shadow-light)}
.bc__tip strong{font-variant-numeric:tabular-nums}
.bc__tip span{opacity:.75;font-size:11px}
.sr-only{position:absolute;width:1px;height:1px;padding:0;margin:-1px;overflow:hidden;clip:rect(0 0 0 0);white-space:nowrap;border:0}
</style>
