const base = '/api/v1'
async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' }, credentials: 'same-origin',
    ...opts, body: opts.body ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text(); const data = text ? JSON.parse(text) : null
  if (!res.ok) throw new Error(data?.error || `Lỗi ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}
export const api = {
  dashboard: () => req('/dashboard'),
  accounts: () => req('/accounts'),
  entries: () => req('/entries'),
  entry: (id) => req(`/entries/${id}`),
  post: (b) => req('/entries', { method: 'POST', body: b }),
  postSale: (b) => req('/post-sale', { method: 'POST', body: b }),
  trialBalance: () => req('/trial-balance'),
  ledger: (code) => req(`/ledger/${encodeURIComponent(code)}`),
  income: () => req('/income-statement'),
  balanceSheet: () => req('/balance-sheet'),
  closing: () => req('/closing', { method: 'POST' })
}
export const fmtMoney = (n) => (n ?? 0).toLocaleString('vi-VN') + 'đ'
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
