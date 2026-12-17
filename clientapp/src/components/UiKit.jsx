import React, { useEffect, useRef, useState } from 'react'
import { api } from '../api'

export const Icon = {
  Ledger: () => <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><path d="M4 19.5v-15A2.5 2.5 0 0 1 6.5 2H20v20H6.5a2.5 2.5 0 0 1 0-5H20"/><path d="M8 7h6"/><path d="M8 11h8"/></svg>,
  Home: () => <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><rect x="3" y="3" width="7" height="9"/><rect x="14" y="3" width="7" height="5"/><rect x="14" y="12" width="7" height="9"/><rect x="3" y="16" width="7" height="5"/></svg>,
  Journal: () => <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><polyline points="14 2 14 8 20 8"/><line x1="16" y1="13" x2="8" y2="13"/><line x1="16" y1="17" x2="8" y2="17"/></svg>,
  Chart: () => <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><line x1="18" y1="20" x2="18" y2="10"/><line x1="12" y1="20" x2="12" y2="4"/><line x1="6" y1="20" x2="6" y2="14"/></svg>,
  List: () => <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><line x1="8" y1="6" x2="21" y2="6"/><line x1="8" y1="12" x2="21" y2="12"/><line x1="8" y1="18" x2="21" y2="18"/><line x1="3" y1="6" x2="3.01" y2="6"/><line x1="3" y1="12" x2="3.01" y2="12"/><line x1="3" y1="18" x2="3.01" y2="18"/></svg>,
  Search: () => <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><circle cx="11" cy="11" r="8"/><line x1="21" y1="21" x2="16.65" y2="16.65"/></svg>,
  Menu: () => <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><line x1="3" y1="12" x2="21" y2="12"/><line x1="3" y1="6" x2="21" y2="6"/><line x1="3" y1="18" x2="21" y2="18"/></svg>,
  Plus: () => <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round"><line x1="12" y1="5" x2="12" y2="19"/><line x1="5" y1="12" x2="19" y2="12"/></svg>,
  External: () => <svg width="13" height="13" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><path d="M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6"/><polyline points="15 3 21 3 21 9"/><line x1="10" y1="14" x2="21" y2="3"/></svg>,
  Close: () => <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><line x1="18" y1="6" x2="6" y2="18"/><line x1="6" y1="6" x2="18" y2="18"/></svg>,
  Download: () => <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>,
  Xml: () => <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><polyline points="16 18 22 12 16 6"/><polyline points="8 6 2 12 8 18"/></svg>,
  PanelLeftClose: () => <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.85" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><rect width="18" height="18" x="3" y="3" rx="2"/><path d="M9 3v18"/><path d="m16 15-3-3 3-3"/></svg>,
  PanelLeftOpen: () => <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.85" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><rect width="18" height="18" x="3" y="3" rx="2"/><path d="M9 3v18"/><path d="m14 9 3 3-3 3"/></svg>,
  ChevronDown: () => <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.85" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="m6 9 6 6 6-6"/></svg>,
  ChevronRight: () => <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.85" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="m9 18 6-6-6-6"/></svg>
}

export const ACC_TYPE_VI = {
  Asset: { text: 'Tài sản', css: 'primary' },
  Liability: { text: 'Nợ phải trả', css: 'warning' },
  Equity: { text: 'Vốn CSH', css: 'success' },
  Revenue: { text: 'Doanh thu', css: 'info' },
  Expense: { text: 'Chi phí', css: 'danger' }
}

export const ENTRY_STATUS_VI = {
  Draft: { text: 'Nháp (Draft)', css: 'secondary' },
  PendingApproval: { text: 'Chờ duyệt', css: 'warning' },
  Posted: { text: 'Đã ghi sổ', css: 'success' },
  Reversed: { text: 'Đã đảo', css: 'danger' }
}

export function Flash({ msg, onClose }) {
  if (!msg) return null
  return (
    <div className={`flash ${msg.ok ? 'ok' : 'err'}`}>
      <span>{msg.text}</span>
      {onClose && <button type="button" className="btn xs gray" onClick={onClose}>Đóng</button>}
    </div>
  )
}

export function Drawer({ title, subtitle, onClose, footer, children }) {
  const downOnBackdrop = useRef(false)
  useEffect(() => {
    const h = e => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [onClose])
  return (
    <div
      className="drawer-bg"
      onMouseDown={(e) => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={(e) => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose()
        downOnBackdrop.current = false
      }}
    >
      <div className="drawer" role="dialog" aria-modal="true" aria-label={title}>
        <div className="drawer-head">
          <div>
            <h2>{title}</h2>
            {subtitle && <div className="muted" style={{ marginTop: 2 }}>{subtitle}</div>}
          </div>
          <button type="button" className="btn gray sm" onClick={onClose} aria-label="Đóng"><Icon.Close /> Đóng</button>
        </div>
        <div className="drawer-body">{children}</div>
        {footer && <div className="drawer-foot">{footer}</div>}
      </div>
    </div>
  )
}

export function Modal({ title, onClose, wide, small, children, footer }) {
  const downOnBackdrop = useRef(false)
  useEffect(() => {
    const h = e => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [onClose])
  return (
    <div
      className="modal-bg"
      onMouseDown={(e) => { downOnBackdrop.current = e.target === e.currentTarget }}
      onClick={(e) => {
        if (downOnBackdrop.current && e.target === e.currentTarget) onClose()
        downOnBackdrop.current = false
      }}
    >
      <div className={`modal ${wide ? 'wide' : ''} ${small ? 'sm' : ''}`} role="dialog" aria-modal="true" aria-label={title}>
        <div className="modal-head">
          <h2>{title}</h2>
          <button type="button" className="btn gray sm" onClick={onClose}><Icon.Close /> Đóng</button>
        </div>
        <div className="modal-body">{children}</div>
        {footer && <div className="modal-foot">{footer}</div>}
      </div>
    </div>
  )
}

export function PaginationBar({ page, pageSize, total, onPage, onPageSize }) {
  const totalPages = Math.max(1, Math.ceil(total / pageSize))
  return (
    <div className="pager-bar">
      <div className="row" style={{ gap: 8 }}>
        <span className="muted">Trang <b>{Math.min(page, totalPages)}</b> / {totalPages} · Tổng <b>{total}</b> bản ghi</span>
        <select
          value={pageSize}
          onChange={e => onPageSize(Number(e.target.value))}
          style={{ width: 'auto', padding: '4px 8px', fontSize: 12 }}
          aria-label="Số dòng mỗi trang"
        >
          <option value={15}>15 dòng/trang</option>
          <option value={25}>25 dòng/trang</option>
          <option value={50}>50 dòng/trang</option>
        </select>
      </div>
      <div className="row" style={{ gap: 6 }}>
        <button type="button" className="btn ghost xs" disabled={page <= 1} onClick={() => onPage(page - 1)}>← Trước</button>
        <button type="button" className="btn ghost xs" disabled={page >= totalPages} onClick={() => onPage(page + 1)}>Sau →</button>
      </div>
    </div>
  )
}

export function paginateClient(items, page, pageSize = 15) {
  const total = items.length
  const totalPages = Math.max(1, Math.ceil(total / pageSize))
  const safePage = Math.min(Math.max(1, page), totalPages)
  const slice = items.slice((safePage - 1) * pageSize, safePage * pageSize)
  return { slice, total, safePage }
}

export function downloadCsv(filename, headers, rows) {
  const esc = v => `"${String(v ?? '').replace(/"/g, '""')}"`
  const csv = [headers.map(esc).join(','), ...rows.map(r => r.map(esc).join(','))].join('\n')
  const blob = new Blob(['\uFEFF' + csv], { type: 'text/csv;charset=utf-8;' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url; a.download = filename; a.click()
  URL.revokeObjectURL(url)
}

export function XmlTt78Modal({ invoiceId, onClose, onPushed }) {
  const [invoices, setInvoices] = useState([])
  const [selectedId, setSelectedId] = useState(invoiceId || 0)
  const [res, setRes] = useState(null)
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState(null)

  useEffect(() => {
    api.invoices({ kind: 'AR', page: 1, pageSize: 25 }).then(r => {
      const items = r.data?.items || []
      setInvoices(items)
      if (!selectedId && items.length > 0) setSelectedId(items[0].id)
    }).catch(e => setMsg({ ok: false, text: e.message }))
  }, [])

  useEffect(() => {
    if (!selectedId) return
    setBusy(true)
    api.invoiceTt78(selectedId)
      .then(r => { setRes(r.data); setMsg(null) })
      .catch(e => setMsg({ ok: false, text: e.message }))
      .finally(() => setBusy(false))
  }, [selectedId])

  const pushHilo = async () => {
    if (!selectedId) return
    setBusy(true)
    try {
      const r = await api.pushHilo(selectedId, 'tax_acc')
      setMsg({ ok: true, text: `Đã phát hành & đẩy Hilo CQT thành công! Mã CQT: ${r.data.cqtCode}` })
      const fresh = await api.invoiceTt78(selectedId)
      setRes(fresh.data)
      onPushed?.()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const downloadXml = () => {
    if (!res?.xmlContent) return
    const blob = new Blob([res.xmlContent], { type: 'application/xml;charset=utf-8' })
    const a = document.createElement('a')
    a.href = URL.createObjectURL(blob)
    a.download = `TT78_HDon_${selectedId}.xml`
    a.click()
  }

  return (
    <Modal title="Hóa đơn Điện tử XML TT78 2.1.0 · XAdES-BES · Hilo CQT" onClose={onClose} wide>
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="row" style={{ marginBottom: 12 }}>
        <div style={{ flex: 1 }}>
          <label>Chọn Hóa đơn bán ra (AR)</label>
          <select value={selectedId} onChange={e => setSelectedId(Number(e.target.value))}>
            {invoices.length === 0 && <option value={0}>-- Chưa có hóa đơn bán ra (AR) --</option>}
            {invoices.map(i => (
              <option key={i.id} value={i.id}>{i.invoiceNo} — {i.partnerName} ({Number(i.totalAmount).toLocaleString('vi-VN')}đ)</option>
            ))}
          </select>
        </div>
        <div style={{ display: 'flex', gap: 8, alignSelf: 'flex-end' }}>
          <button type="button" className="btn ghost sm" onClick={downloadXml} disabled={!res?.xmlContent}><Icon.Download /> Tải XML (.xml)</button>
          <button type="button" className="btn sm" onClick={pushHilo} disabled={busy || !selectedId}>{busy ? 'Đang gửi Hilo...' : 'Đẩy Hilo UAT / CQT'}</button>
        </div>
      </div>

      {res && (
        <>
          <div className="dl">
            <div className="dl-item"><span className="k">Kiểm định TT78 2.1.0</span><span className="v" style={{ color: res.valid ? 'var(--ok)' : 'var(--err)' }}>{res.passedCount} / {res.totalCount} Tiêu chí Đạt</span></div>
            <div className="dl-item" style={{ gridColumn: 'span 2' }}><span className="k">Số tiền bằng chữ (&lt;TgTTTBChu&gt;)</span><span className="v">{res.amountInWords}</span></div>
          </div>

          <div className="table-wrap" style={{ maxHeight: 210, marginBottom: 12 }}>
            <table>
              <thead><tr><th>#</th><th>Tiêu chí TT78 2.1.0</th><th>Giá trị</th><th>Kết quả</th></tr></thead>
              <tbody>
                {res.checks.map(c => (
                  <tr key={c.index}>
                    <td>{c.index}</td>
                    <td>{c.label}</td>
                    <td className="mono" style={{ fontSize: 11.5 }}>{c.detail}</td>
                    <td><span className={`badge ${c.passed ? 'success' : 'danger'}`}>{c.passed ? 'Đạt' : 'Lỗi'}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <label>Nội dung XML TT78 2.1.0 &amp; Chữ ký XAdES-BES</label>
          <pre style={{ maxHeight: 200, overflow: 'auto', background: '#0f172a', color: '#e2e8f0', padding: 12, borderRadius: 8, fontSize: 11.5, margin: 0 }}>{res.xmlContent}</pre>
        </>
      )}
    </Modal>
  )
}
