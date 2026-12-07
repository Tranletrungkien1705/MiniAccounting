const base = '/api/v1'

async function req(path, opts = {}) {
  const res = await fetch(base + path, {
    headers: { 'Content-Type': 'application/json' },
    credentials: 'same-origin',
    ...opts,
    body: opts.body ? JSON.stringify(opts.body) : undefined
  })
  const text = await res.text()
  const data = text ? JSON.parse(text) : null
  if (!res.ok) throw new Error(data?.error || `Lỗi ${res.status}`)
  return { data, cache: res.headers.get('X-Cache') }
}

async function downloadBlob(path, fallbackFilename) {
  const res = await fetch(base + path, {
    method: 'GET',
    credentials: 'same-origin'
  })
  if (!res.ok) {
    let errMsg = `Lỗi tải tệp (${res.status})`
    try {
      const text = await res.text()
      if (text) {
        const parsed = JSON.parse(text)
        if (parsed?.error) errMsg = parsed.error
      }
    } catch { /* ignore parse failure */ }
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
  closing: () => req('/closing', { method: 'POST' }),
  downloadBlob,
  exportLedgerXlsx: () => downloadBlob('/export/ledger.xlsx', 'so-ke-toan-tt133.xlsx'),
  exportReportsPdf: () => downloadBlob('/export/reports.pdf', 'bao-cao-tai-chinh-tt133.pdf'),
  exportVoucherPdf: (id, entryNo) => downloadBlob(`/export/entries/${id}/voucher.pdf`, `${entryNo || `phieu-ke-toan-${id}`}.pdf`)
}

export const fmtMoney = (n) => (n ?? 0).toLocaleString('vi-VN') + 'đ'
export const fmtDate = (s) => s ? new Date(s).toLocaleDateString('vi-VN') : '—'
