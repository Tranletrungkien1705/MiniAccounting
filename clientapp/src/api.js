const base = '/api/v1'

async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' },
    credentials: 'same-origin',
    ...opts,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  let data = null
  try { data = text ? JSON.parse(text) : null } catch { data = { raw: text } }
  if (!res.ok) throw new Error(data?.error || data?.message || `Lỗi ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}

async function downloadBlob(path, fallbackFilename) {
  const res = await fetch(base + path, { method: 'GET', credentials: 'same-origin' })
  if (!res.ok) {
    let errMsg = `Lỗi tải tệp (${res.status})`
    try {
      const text = await res.text()
      if (text) {
        const parsed = JSON.parse(text)
        if (parsed?.error) errMsg = parsed.error
      }
    } catch { /* ignore */ }
    throw new Error(errMsg)
  }
  const blob = await res.blob()
  const disp = res.headers.get('Content-Disposition') || ''
  const match = /filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i.exec(disp)
  const filename = match ? decodeURIComponent(match[1] || match[2]) : fallbackFilename
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = filename
  document.body.appendChild(a)
  a.click()
  a.remove()
  setTimeout(() => URL.revokeObjectURL(url), 1000)
}

const qs = (params) => {
  const sp = new URLSearchParams()
  Object.entries(params || {}).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== '') sp.set(k, String(v))
  })
  const s = sp.toString()
  return s ? `?${s}` : ''
}

export const api = {
  org: () => req('/org'),
  updateRegime: (b) => req('/org/regime', { method: 'PUT', body: b }),
  dashboard: () => req('/dashboard'),

  // Chart of Accounts CRUD
  accounts: () => req('/accounts'),
  createAccount: (b) => req('/accounts', { method: 'POST', body: b }),
  updateAccount: (code, b) => req(`/accounts/${encodeURIComponent(code)}`, { method: 'PUT', body: b }),
  deleteAccount: (code) => req(`/accounts/${encodeURIComponent(code)}`, { method: 'DELETE' }),

  // Journal Entries & Approval Workflow
  entries: (p) => req(`/entries${qs(p)}`),
  entriesPaged: (p) => req(`/entries/paged${qs(p)}`),
  entry: (id) => req(`/entries/${id}`),
  post: (b) => req('/entries', { method: 'POST', body: b }),
  createDraft: (b) => req('/entries/draft', { method: 'POST', body: b }),
  submitEntry: (id, actor) => req(`/entries/${id}/submit`, { method: 'POST', body: { actor } }),
  approveEntry: (id, actor) => req(`/entries/${id}/approve`, { method: 'POST', body: { actor } }),
  rejectEntry: (id, actor, reason) => req(`/entries/${id}/reject`, { method: 'POST', body: { actor, reason } }),
  reverseEntry: (id, actor, reason) => req(`/entries/${id}/reverse`, { method: 'POST', body: { actor, reason } }),
  postSale: (b) => req('/post-sale', { method: 'POST', body: b }),

  // Financial Statements
  trialBalance: (p) => req(`/trial-balance${qs(p)}`),
  ledger: (code, p) => req(`/ledger/${encodeURIComponent(code)}${qs(p)}`),
  income: (p) => req(`/income-statement${qs(p)}`),
  balanceSheet: (p) => req(`/balance-sheet${qs(p)}`),
  closing: (fiscalPeriodId) => req(`/closing${qs({ fiscalPeriodId })}`, { method: 'POST' }),

  // Masters: Partners, Cost Centers, Fiscal Periods
  partners: (p) => req(`/partners${qs(p)}`),
  createPartner: (b) => req('/partners', { method: 'POST', body: b }),
  updatePartner: (id, b) => req(`/partners/${id}`, { method: 'PUT', body: b }),
  deletePartner: (id) => req(`/partners/${id}`, { method: 'DELETE' }),

  costCenters: (p) => req(`/cost-centers${qs(p)}`),
  createCostCenter: (b) => req('/cost-centers', { method: 'POST', body: b }),
  updateCostCenter: (id, b) => req(`/cost-centers/${id}`, { method: 'PUT', body: b }),
  deleteCostCenter: (id) => req(`/cost-centers/${id}`, { method: 'DELETE' }),

  fiscalPeriods: (p) => req(`/fiscal-periods${qs(p)}`),
  createFiscalPeriod: (b) => req('/fiscal-periods', { method: 'POST', body: b }),
  updateFiscalPeriod: (id, b) => req(`/fiscal-periods/${id}`, { method: 'PUT', body: b }),
  deleteFiscalPeriod: (id) => req(`/fiscal-periods/${id}`, { method: 'DELETE' }),
  periodChecklist: (id) => req(`/fiscal-periods/${id}/checklist`),
  softLockPeriod: (id, actor) => req(`/fiscal-periods/${id}/soft-lock`, { method: 'POST', body: { actor } }),
  hardLockPeriod: (id, actor) => req(`/fiscal-periods/${id}/hard-lock`, { method: 'POST', body: { actor } }),
  unlockPeriod: (id, actor, reason) => req(`/fiscal-periods/${id}/unlock`, { method: 'POST', body: { actor, reason } }),

  // AR/AP Invoices, Matching, Aging, XML TT78/Hilo
  invoices: (p) => req(`/ar-ap/invoices${qs(p)}`),
  createInvoice: (b) => req('/ar-ap/invoices', { method: 'POST', body: b }),
  issueInvoice: (id, actor) => req(`/ar-ap/invoices/${id}/issue`, { method: 'POST', body: { actor } }),
  matchPayment: (id, b) => req(`/ar-ap/invoices/${id}/match-payment`, { method: 'POST', body: b }),
  aging: (p) => req(`/ar-ap/aging${qs(p)}`),
  invoiceTt78: (id) => req(`/ar-ap/invoices/${id}/xml-tt78`),
  pushHilo: (id, actor) => req(`/ar-ap/invoices/${id}/push-hilo`, { method: 'POST', body: { actor } }),

  // Monthly VAT Worksheet
  vatWorksheet: (p) => req(`/tax/vat-worksheet${qs(p)}`),
  postVatDeduction: (b) => req('/tax/vat-deduction', { method: 'POST', body: b }),
  auditLogs: (take = 50) => req(`/audit-logs?take=${take}`),

  // Exports
  downloadBlob,
  exportLedgerXlsx: (p) => downloadBlob(`/export/ledger.xlsx${qs(p)}`, 'so-ke-toan-tt133.xlsx'),
  exportReportsPdf: (p) => downloadBlob(`/export/reports.pdf${qs(p)}`, 'bao-cao-tai-chinh-tt133.pdf'),
  exportVoucherPdf: (id, entryNo) => downloadBlob(`/export/entries/${id}/voucher.pdf`, `${entryNo || `phieu-ke-toan-${id}`}.pdf`),
  exportPartnersXlsx: () => downloadBlob('/export/partners.xlsx', 'doi-tac-cong-no.xlsx'),
  exportPartnersPdf: () => downloadBlob('/export/partners.pdf', 'doi-tac-cong-no.pdf'),
  exportAgingXlsx: (p) => downloadBlob(`/export/aging.xlsx${qs(p)}`, 'tuoi-no-cong-no.xlsx'),
  exportAgingPdf: (p) => downloadBlob(`/export/aging.pdf${qs(p)}`, 'tuoi-no-cong-no.pdf'),
  exportVatXlsx: (p) => downloadBlob(`/export/vat.xlsx${qs(p)}`, 'bang-ke-thue-gtgt.xlsx'),
  exportVatPdf: (p) => downloadBlob(`/export/vat.pdf${qs(p)}`, 'bang-ke-thue-gtgt.pdf')
}

export const fmtMoney = (n) => (Number(n ?? 0)).toLocaleString('vi-VN') + 'đ'
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
