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

async function fetchBlob(path, opts = {}) {
  const headers = opts.body !== undefined ? { 'Content-Type': 'application/json' } : {}
  const res = await fetch(base + path, {
    method: opts.method || 'GET',
    credentials: 'same-origin',
    headers,
    body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined
  })
  if (!res.ok) {
    let errMsg = `Lỗi tải tệp (${res.status})`
    try {
      const text = await res.text()
      if (text) {
        const parsed = JSON.parse(text)
        if (parsed?.error) errMsg = parsed.error
      }
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    throw new Error(errMsg)
  }
  const blob = await res.blob()
  const disp = res.headers.get('Content-Disposition') || ''
  const match = /filename\*=UTF-8''([^;]+)|filename="?([^";]+)"?/i.exec(disp)
  const filename = match ? decodeURIComponent(match[1] || match[2]) : ''
  return { blob, filename }
}

async function downloadBlob(path, fallbackFilename, opts = {}) {
  const { blob, filename } = await fetchBlob(path, opts)
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = filename || fallbackFilename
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
  workflowSummary: () => req('/workflow-summary'),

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
  cashFlow: (p) => req(`/reports/cash-flow${qs(p)}`),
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
  invoiceDetail: (id) => req(`/ar-ap/invoices/${id}`),
  createInvoice: (b) => req('/ar-ap/invoices', { method: 'POST', body: b }),
  issueInvoice: (id, actor) => req(`/ar-ap/invoices/${id}/issue`, { method: 'POST', body: { actor } }),
  matchPayment: (id, b) => req(`/ar-ap/invoices/${id}/match-payment`, { method: 'POST', body: b }),
  aging: (p) => req(`/ar-ap/aging${qs(p)}`),
  invoiceTt78: (id) => req(`/ar-ap/invoices/${id}/xml-tt78`),
  pushHilo: (id, actor) => req(`/ar-ap/invoices/${id}/push-hilo`, { method: 'POST', body: { actor } }),

  // Automated Multi-Stage Dunning & VietQR Overdue Chase (/api/v1/dunning-chase)
  dunningChaseList: (p) => req(`/dunning-chase${qs(p)}`),
  dunningChaseCreate: (b) => req('/dunning-chase', { method: 'POST', body: b }),
  dunningChaseSendReminder: (id, b = {}) => req(`/dunning-chase/${encodeURIComponent(id)}/send-reminder`, { method: 'POST', body: b }),
  dunningChaseBatchChase: (b = {}) => req('/dunning-chase/batch-chase', { method: 'POST', body: b }),

  // Monthly VAT Worksheet & Declarations
  vatWorksheet: (p) => req(`/tax/vat-worksheet${qs(p)}`),
  postVatDeduction: (b) => req('/tax/vat-deduction', { method: 'POST', body: b }),
  taxDeclarations: () => req('/tax/declarations'),
  generateTaxDecl: (b) => req('/tax/declarations/generate', { method: 'POST', body: b }),
  submitTaxDecl: (id, actor) => req(`/tax/declarations/${id}/submit`, { method: 'POST', body: { actor } }),

  // Automated 01/GTGT 3-Way Cross-Check (Ledger 133/3331 <-> CQT E-Invoice <-> Tax Risk Watchlist) & HTKK XML
  vatCrossCheckSummary: (p) => req(`/vat-crosscheck/summary${qs(p)}`),
  vatCrossCheckItems: (p) => req(`/vat-crosscheck/items${qs(p)}`),
  vatCrossCheckReconcile: (b = {}) => req('/vat-crosscheck/reconcile', { method: 'POST', body: b }),
  vatCrossCheckExcludeRisk: (id, b = {}) => req(`/vat-crosscheck/items/${encodeURIComponent(id)}/exclude-risk`, { method: 'POST', body: b }),
  vatCrossCheckBatchExclude: (b = {}) => req('/vat-crosscheck/items/batch-exclude', { method: 'POST', body: b }),
  vatCrossCheckExportHtkkXml: (p) => downloadBlob(`/vat-crosscheck/export-htkk-xml${qs(p)}`, `ToKhai_01GTGT_HTKK_${p?.period || '2026-12'}.xml`),
  vatCrossCheckFetchHtkkXmlBlob: (p) => fetchBlob(`/vat-crosscheck/export-htkk-xml${qs(p)}`),
  auditLogs: (take = 50) => req(`/audit-logs?take=${take}`),

  // Wave 2 & 3: Treasury S07/S08 & Bank Feed
  bankAccounts: (p) => req(`/bank-accounts${qs(p)}`),
  createBankAccount: (b) => req('/bank-accounts', { method: 'POST', body: b }),
  updateBankAccount: (id, b) => req(`/bank-accounts/${id}`, { method: 'PUT', body: b }),
  deleteBankAccount: (id) => req(`/bank-accounts/${id}`, { method: 'DELETE' }),
  cashBankBook: (p) => req(`/treasury/cash-bank-book${qs(p)}`),
  importBankFeed: (b) => req('/treasury/bank-feed/import', { method: 'POST', body: b }),
  matchBankFeedLine: (id, b) => req(`/treasury/bank-feed/${id}/match`, { method: 'POST', body: b }),

  // Bank Auto-Clearing Rules & VietQR Credit Webhook
  bankClearingRules: (p) => req(`/bank-clearing-rules${qs(p)}`),
  saveBankClearingRule: (b) => b.id ? req(`/bank-clearing-rules/${b.id}`, { method: 'PUT', body: b }) : req('/bank-clearing-rules', { method: 'POST', body: b }),
  deleteBankClearingRule: (id) => req(`/bank-clearing-rules/${id}`, { method: 'DELETE' }),
  bankCreditAutoClear: (b) => req('/webhooks/bank-credit-auto-clear', { method: 'POST', body: b }),

  // AR Aging Dunning Schedules & Batch VietQR Dispatch
  arDunningSchedules: (p) => req(`/ar-aging/dunning-schedules${qs(p)}`),
  sendArDunningBatch: (b = {}) => req('/ar-aging/send-dunning-batch', { method: 'POST', body: b }),

  // Automated Dunning Cadence, Late Fee & Invoice Pause (/api/v1/dunning/*)
  dunningSchedules: (p) => req(`/dunning/schedules${qs(p)}`),
  saveDunningPolicy: (b) => b?.id ? req(`/dunning/schedules/${b.id}`, { method: 'PUT', body: b }) : req('/dunning/schedules', { method: 'POST', body: b }),
  dunningRunPreview: (b = {}) => req('/dunning/run-preview', { method: 'POST', body: b }),
  dunningExecute: (b = {}) => req('/dunning/execute', { method: 'POST', body: b }),
  pauseInvoiceDunning: (invoiceId, b = {}) => req(`/invoices/${invoiceId}/dunning/pause`, { method: 'POST', body: b }),
  dunningLogs: (p) => req(`/dunning/logs${qs(p)}`),

  // Recurring Billing & Subscriptions (/api/v1/recurring-schedules/*)
  recurringSchedules: (p) => req(`/recurring-schedules${qs(p)}`),
  saveRecurringSchedule: (b) => b?.id ? req(`/recurring-schedules/${b.id}`, { method: 'PUT', body: b }) : req('/recurring-schedules', { method: 'POST', body: b }),
  pauseRecurringSchedule: (id, b = {}) => req(`/recurring-schedules/${id}/pause`, { method: 'POST', body: b }),
  resumeRecurringSchedule: (id, b = {}) => req(`/recurring-schedules/${id}/resume`, { method: 'POST', body: b }),
  runNowRecurringSchedule: (id) => req(`/recurring-schedules/${id}/run-now`, { method: 'POST', body: {} }),
  recurringForecast: (months = 6) => req(`/recurring-schedules/forecast${qs({ months })}`),
  recurringPlans: () => req('/recurring-schedules/plans'),
  saveRecurringPlan: (b) => req('/recurring-schedules/plans', { method: 'POST', body: b }),

  // Wave 2 & 3: Fixed Assets TSCĐ TT45 & Depreciation
  fixedAssets: (p) => req(`/fixed-assets${qs(p)}`),
  createFixedAsset: (b) => req('/fixed-assets', { method: 'POST', body: b }),
  updateFixedAsset: (id, b) => req(`/fixed-assets/${id}`, { method: 'PUT', body: b }),
  deleteFixedAsset: (id) => req(`/fixed-assets/${id}`, { method: 'DELETE' }),
  disposeFixedAsset: (id, b) => req(`/fixed-assets/${id}/dispose`, { method: 'POST', body: b }),
  depreciationRuns: () => req('/depreciation-runs'),
  runDepreciation: (b) => req('/depreciation-runs/execute', { method: 'POST', body: b }),

  // Wave 2 & 3: Multi-Currency FX 413 & Cost Center Budget BI
  currencies: (p) => req(`/currencies${qs(p)}`),
  createCurrency: (b) => req('/currencies', { method: 'POST', body: b }),
  updateCurrency: (id, b) => req(`/currencies/${id}`, { method: 'PUT', body: b }),
  deleteCurrency: (id) => req(`/currencies/${id}`, { method: 'DELETE' }),
  fxRevalPreview: (periodCode) => req(`/fx/revaluation${qs({ periodCode })}`),
  executeFxReval: (b) => req('/fx/revaluate', { method: 'POST', body: b }),
  costCenterBudgetBi: (p) => req(`/bi/cost-center-budget${qs(p)}`),

  // Wave 2 & 3: Extended Masters & Control Tower
  taxCodes: (p) => req(`/tax-codes${qs(p)}`),
  saveTaxCode: (b) => b.id ? req(`/tax-codes/${b.id}`, { method: 'PUT', body: b }) : req('/tax-codes', { method: 'POST', body: b }),
  deleteTaxCode: (id) => req(`/tax-codes/${id}`, { method: 'DELETE' }),
  openingBalances: (p) => req(`/opening-balances${qs(p)}`),
  saveOpeningBalance: (b) => req('/opening-balances', { method: 'POST', body: b }),
  deleteOpeningBalance: (id) => req(`/opening-balances/${id}`, { method: 'DELETE' }),
  items: (p) => req(`/items${qs(p)}`),
  saveItem: (b) => b.id ? req(`/items/${b.id}`, { method: 'PUT', body: b }) : req('/items', { method: 'POST', body: b }),
  deleteItem: (id) => req(`/items/${id}`, { method: 'DELETE' }),
  postingTemplates: (p) => req(`/posting-templates${qs(p)}`),
  savePostingTemplate: (b) => req('/posting-templates', { method: 'POST', body: b }),
  deletePostingTemplate: (id) => req(`/posting-templates/${id}`, { method: 'DELETE' }),
  controlTower: () => req('/control-tower'),
  ingestEvent: (b) => req('/integrations/events', { method: 'POST', body: b }),

  // Exports (ClosedXML + PdfSharpCore 1.3.65)
  fetchBlob,
  downloadBlob,
  exportLedgerXlsx: (p) => downloadBlob(`/export/ledger.xlsx${qs(p)}`, 'so-ke-toan-tt133.xlsx'),
  exportReportsPdf: (p) => downloadBlob(`/export/reports.pdf${qs(p)}`, 'bao-cao-tai-chinh-tt133.pdf'),
  exportVoucherPdf: (id, entryNo) => downloadBlob(`/export/entries/${id}/voucher.pdf`, `${entryNo || `phieu-ke-toan-${id}`}.pdf`),
  fetchVoucherPdfBlob: (id) => fetchBlob(`/export/entries/${id}/voucher.pdf`),
  fetchTablePdfBlob: (title, columns, rows, customFileBase) => {
    const slug = (customFileBase || title || 'du-lieu-ke-toan')
      .toLowerCase()
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .replace(/đ/g, 'd')
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/(^-|-$)/g, '')
    const fileName = `${slug || 'du-lieu-ke-toan'}.pdf`
    return fetchBlob('/export/table.pdf', {
      method: 'POST',
      body: { title, sheetName: slug || 'DuLieuKeToan', fileName, columns, rows }
    })
  },
  exportPartnersXlsx: () => downloadBlob('/export/partners.xlsx', 'doi-tac-cong-no.xlsx'),
  exportPartnersPdf: () => downloadBlob('/export/partners.pdf', 'doi-tac-cong-no.pdf'),
  exportAgingXlsx: (p) => downloadBlob(`/export/aging.xlsx${qs(p)}`, 'tuoi-no-cong-no.xlsx'),
  exportAgingPdf: (p) => downloadBlob(`/export/aging.pdf${qs(p)}`, 'tuoi-no-cong-no.pdf'),
  exportVatXlsx: (p) => downloadBlob(`/export/vat.xlsx${qs(p)}`, 'bang-ke-thue-gtgt.xlsx'),
  exportVatPdf: (p) => downloadBlob(`/export/vat.pdf${qs(p)}`, 'bang-ke-thue-gtgt.pdf'),
  exportFixedAssetsXlsx: () => downloadBlob('/export/fixed-assets.xlsx', 'tscd-khau-hao-tt45.xlsx'),
  exportFixedAssetsPdf: () => downloadBlob('/export/fixed-assets.pdf', 'tscd-khau-hao-tt45.pdf'),
  exportCashBankXlsx: (p) => downloadBlob(`/export/cash-bank.xlsx${qs(p)}`, 'so-quy-tien-gui-s07-s08.xlsx'),
  exportCashBankPdf: (p) => downloadBlob(`/export/cash-bank.pdf${qs(p)}`, 'so-quy-tien-gui-s07-s08.pdf'),
  exportCashFlowXlsx: (p) => downloadBlob(`/export/cash-flow.xlsx${qs(p)}`, 'luu-chuyen-tien-te-b03.xlsx'),
  exportCashFlowPdf: (p) => downloadBlob(`/export/cash-flow.pdf${qs(p)}`, 'luu-chuyen-tien-te-b03.pdf'),
  exportChannelPnlXlsx: (p) => downloadBlob(`/export/channel-pnl.xlsx${qs(p)}`, 'lai-lo-ngan-sach-cost-center.xlsx'),
  exportChannelPnlPdf: (p) => downloadBlob(`/export/channel-pnl.pdf${qs(p)}`, 'lai-lo-ngan-sach-cost-center.pdf'),
  exportFxXlsx: (p) => downloadBlob(`/export/fx.xlsx${qs(p)}`, 'danh-gia-ty-gia-tk413.xlsx'),
  exportFxPdf: (p) => downloadBlob(`/export/fx.pdf${qs(p)}`, 'danh-gia-ty-gia-tk413.pdf'),
  exportTax01GtgtXlsx: (p) => downloadBlob(`/export/tax-01gtgt.xlsx${qs(p)}`, 'to-khai-01-gtgt-tt78.xlsx'),
  exportTax01GtgtPdf: (p) => downloadBlob(`/export/tax-01gtgt.pdf${qs(p)}`, 'to-khai-01-gtgt-tt78.pdf'),
  exportCurrentTable: (kind, title, columns, rows, customFileBase) => {
    const ext = kind === 'xlsx' ? 'xlsx' : 'pdf'
    const slug = (customFileBase || title || 'du-lieu-ke-toan')
      .toLowerCase()
      .normalize('NFD')
      .replace(/[\u0300-\u036f]/g, '')
      .replace(/đ/g, 'd')
      .replace(/[^a-z0-9]+/g, '-')
      .replace(/(^-|-$)/g, '')
    const fileName = `${slug || 'du-lieu-ke-toan'}.${ext}`
    return downloadBlob(`/export/table.${ext}`, fileName, {
      method: 'POST',
      body: { title, sheetName: slug || 'DuLieuKeToan', fileName, columns, rows }
    })
  }
}

export const fmtMoney = (n) => (Number(n ?? 0)).toLocaleString('vi-VN') + 'đ'
/** Ngày hôm nay theo giờ máy (toISOString lùi một ngày trước 7 giờ sáng ở Việt Nam). */
export const todayIso = () => new Date().toLocaleDateString('sv-SE')
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
