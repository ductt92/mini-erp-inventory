<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { ElMessage } from 'element-plus'
import { http, errorMessage } from '@/api/http'
import { useLookupStore } from '@/stores/lookups'
import { amount, date, money, sourceText } from '@/api/types'

const route = useRoute()
const lookups = useLookupStore()
const accounts = ref<any[]>([])
const account = ref((route.query.account as string) || '112')
const partner = ref<string | null>(null)
const first = new Date(new Date().getFullYear(), new Date().getMonth(), 1)
const range = ref<[string, string]>([new Date(first.getTime() - first.getTimezoneOffset() * 60000).toISOString().slice(0, 10), new Date().toISOString().slice(0, 10)])
const data = ref<any>(null)
const loading = ref(false)

async function load() {
  loading.value = true
  try {
    data.value = (await http.get('/accounting/ledger', { params: { account: account.value, from: range.value[0], to: range.value[1], partner: partner.value || undefined } })).data
  } catch (e) { ElMessage.error(errorMessage(e)) } finally { loading.value = false }
}
onMounted(async () => { lookups.load(); accounts.value = (await http.get('/accounting/accounts')).data; load() })
// đối tượng công nợ theo tài khoản: 131 → khách hàng, 331 → nhà cung cấp
const partners = computed(() => account.value === '131' ? lookups.customers.map((c) => ({ code: c.code!, name: c.name }))
  : account.value === '331' ? lookups.suppliers.map((s) => ({ code: s.code!, name: s.name })) : [])
function changeAccount() { partner.value = null; load() }
const side = (v: number) => (data.value?.isDebitNormal ? (v >= 0 ? 'Nợ' : 'Có') : (v >= 0 ? 'Có' : 'Nợ'))
</script>

<template>
  <div class="page-card">
    <div class="toolbar">
      <el-select v-model="account" filterable style="width: 280px" @change="changeAccount">
        <el-option v-for="a in accounts" :key="a.code" :label="`${a.code} · ${a.name}`" :value="a.code" />
      </el-select>
      <el-select v-if="partners.length" v-model="partner" filterable clearable placeholder="Mọi đối tượng" style="width: 260px" @change="load">
        <el-option v-for="p in partners" :key="p.code" :label="`${p.code} · ${p.name}`" :value="p.code" />
      </el-select>
      <el-date-picker v-model="range" type="daterange" value-format="YYYY-MM-DD" :clearable="false" style="width: 250px" @change="load" />
    </div>
    <template v-if="data">
      <div class="ledger-sum">
        <div><span>Số dư đầu kỳ</span><b class="num">{{ money(Math.abs(data.opening)) }}</b><small>{{ side(data.opening) }}</small></div>
        <div><span>Phát sinh Nợ</span><b class="num">{{ money(data.totalDebit) }}</b></div>
        <div><span>Phát sinh Có</span><b class="num">{{ money(data.totalCredit) }}</b></div>
        <div><span>Số dư cuối kỳ</span><b class="num">{{ money(Math.abs(data.closing)) }}</b><small>{{ side(data.closing) }}</small></div>
      </div>
      <div class="table-wrap"><el-table v-loading="loading" :data="data.rows" size="small" max-height="620">
        <el-table-column label="Ngày" width="100"><template #default="{ row }">{{ date(row.date) }}</template></el-table-column>
        <el-table-column label="Số BT" width="130"><template #default="{ row }"><span class="cell-strong">{{ row.entryCode }}</span><span class="cell-sub">{{ sourceText[row.source] }}</span></template></el-table-column>
        <el-table-column prop="sourceCode" label="Chứng từ" width="120" />
        <el-table-column label="Diễn giải" min-width="260"><template #default="{ row }">{{ row.description }}<span v-if="row.partnerCode" class="cell-sub">{{ row.partnerCode }}</span></template></el-table-column>
        <el-table-column prop="counterAccounts" label="TK đối ứng" width="110" />
        <el-table-column label="Nợ" width="140" align="right"><template #default="{ row }"><span class="num">{{ amount(row.debit) }}</span></template></el-table-column>
        <el-table-column label="Có" width="140" align="right"><template #default="{ row }"><span class="num">{{ amount(row.credit) }}</span></template></el-table-column>
        <el-table-column label="Số dư" width="150" align="right"><template #default="{ row }"><span class="num cell-strong">{{ money(row.balance) }}</span></template></el-table-column>
      </el-table></div>
    </template>
  </div>
</template>

<style scoped>
.ledger-sum{display:grid;grid-template-columns:repeat(4,minmax(0,1fr));gap:12px;margin-bottom:14px}
.ledger-sum>div{border:1px solid var(--line);border-radius:10px;padding:10px 14px;display:grid;gap:2px}
.ledger-sum span{font-size:12.5px;color:var(--muted)}
.ledger-sum b{font-size:18px}
.ledger-sum small{font-size:12px;color:var(--muted)}
@media (max-width:760px){.ledger-sum{grid-template-columns:1fr 1fr}}
</style>
