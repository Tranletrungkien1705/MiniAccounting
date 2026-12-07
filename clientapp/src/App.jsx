import React, { useEffect, useMemo, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { api, fmtMoney, fmtDate } from './api'

const Icon = {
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
  Download: () => <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>
}

const MODULES = [
  {
    key: 'overview', label: 'Tổng quan', to: '/', icon: Icon.Home,
    items: [
      { label: 'Bảng điều khiển', to: '/' },
      { label: 'Sổ nhật ký gần đây', to: '/journal' }
    ]
  },
  {
    key: 'journal', label: 'Sổ kế toán', to: '/journal', icon: Icon.Journal,
    items: [
      { label: 'Sổ nhật ký chung', to: '/journal' },
      { label: 'Ghi bút toán mới', action: 'newEntry' },
      { label: 'Ghi doanh thu bán hàng', action: 'newSale' }
    ]
  },
  {
    key: 'reports', label: 'Báo cáo tài chính', to: '/trial', icon: Icon.Chart,
    items: [
      { label: 'Cân đối phát sinh', to: '/trial' },
      { label: 'Báo cáo B01 & B02', to: '/reports' }
    ]
  },
  {
    key: 'accounts', label: 'Hệ thống TK', to: '/accounts', icon: Icon.List,
    items: [
      { label: 'Danh mục tài khoản TT133', to: '/accounts' }
    ]
  }
]

const ACC_TYPE_VI = {
  Asset: { text: 'Tài sản', css: 'primary' },
  Liability: { text: 'Nợ phải trả', css: 'warning' },
  Equity: { text: 'Vốn CSH', css: 'success' },
  Revenue: { text: 'Doanh thu', css: 'info' },
  Expense: { text: 'Chi phí', css: 'danger' }
}

function Flash({ msg }) { return msg ? <div className={`flash ${msg.ok ? 'ok' : 'err'}`}>{msg.text}</div> : null }

function Drawer({ title, subtitle, onClose, footer, children }) {
  useEffect(() => {
    const h = e => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [onClose])
  return (
    <div className="drawer-bg" onClick={onClose}>
      <div className="drawer" role="dialog" aria-modal="true" aria-label={title} onClick={e => e.stopPropagation()}>
        <div className="drawer-head">
          <div>
            <h2>{title}</h2>
            {subtitle && <div className="muted" style={{ marginTop: 2 }}>{subtitle}</div>}
          </div>
          <button className="btn gray sm" onClick={onClose} aria-label="Đóng"><Icon.Close /> Đóng</button>
        </div>
        <div className="drawer-body">{children}</div>
        {footer && <div className="drawer-foot">{footer}</div>}
      </div>
    </div>
  )
}

function Modal({ title, onClose, wide, children }) {
  useEffect(() => {
    const h = e => { if (e.key === 'Escape') onClose() }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [onClose])
  return (
    <div className="modal-bg" onClick={onClose}>
      <div className={`modal ${wide ? 'wide' : ''}`} role="dialog" aria-modal="true" aria-label={title} onClick={e => e.stopPropagation()}>
        <div className="modal-head">
          <h2>{title}</h2>
          <button className="btn gray sm" onClick={onClose}><Icon.Close /> Đóng</button>
        </div>
        <div className="modal-body">{children}</div>
      </div>
    </div>
  )
}

function downloadCsv(filename, headers, rows) {
  const esc = v => `"${String(v ?? '').replace(/"/g, '""')}"`
  const csv = [headers.map(esc).join(','), ...rows.map(r => r.map(esc).join(','))].join('\n')
  const blob = new Blob(['\uFEFF' + csv], { type: 'text/csv;charset=utf-8;' })
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url; a.download = filename; a.click()
  URL.revokeObjectURL(url)
}

function EntryDrawer({ id, onClose, onSelectAccount, onDownload }) {
  const [e, setE] = useState(null)
  useEffect(() => { api.entry(id).then(r => setE(r.data)) }, [id])
  if (!e) return <Drawer title="Đang tải chứng từ..." onClose={onClose}><p className="muted">Đang truy xuất chi tiết bút toán...</p></Drawer>
  return (
    <Drawer
      title={`Chứng từ ${e.entryNo}`}
      subtitle={`Ngày hạch toán ${fmtDate(e.date)} · ${e.refNo ? `Số CT: ${e.refNo}` : 'Ghi sổ nội bộ'}`}
      onClose={onClose}
      footer={
        <>
          <span className="badge success">Đã ghi sổ cân đối Nợ = Có</span>
          <div className="row">
            <button className="btn ghost sm" onClick={() => downloadCsv(`${e.entryNo}.csv`, ['TaiKhoan', 'No', 'Co', 'GhiChu'], e.lines.map(l => [l.accountCode, l.debit, l.credit, l.note || '']))}><Icon.Download /> Xuất CSV</button>
            <button className="btn sm" onClick={() => onDownload(() => api.exportVoucherPdf(e.id, e.entryNo))}><Icon.Download /> In Phiếu (.pdf)</button>
          </div>
        </>
      }
    >
      <div className="dl">
        <div className="dl-item"><span className="k">Số bút toán</span><span className="v mono">{e.entryNo}</span></div>
        <div className="dl-item"><span className="k">Ngày ghi sổ</span><span className="v">{fmtDate(e.date)}</span></div>
        <div className="dl-item"><span className="k">Chứng từ gốc</span><span className="v mono">{e.refNo || '—'}</span></div>
        <div className="dl-item"><span className="k">Tổng phát sinh</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(e.totalDebit)}</span></div>
      </div>
      <div className="dl-item" style={{ marginBottom: 14 }}>
        <span className="k">Diễn giải nghiệp vụ</span>
        <span className="v">{e.description || '—'}</span>
      </div>
      <div className="section-h"><span>Chi tiết định khoản ({e.lines.length} dòng)</span><span className="muted">Nhấn mã TK để xem Sổ cái</span></div>
      <div className="table-wrap">
        <table>
          <thead><tr><th>Tài khoản</th><th className="right">Phát sinh Nợ</th><th className="right">Phát sinh Có</th><th>Ghi chú</th></tr></thead>
          <tbody>
            {e.lines.map((l, i) => (
              <tr key={i} className="clickable" onClick={() => onSelectAccount(l.accountCode)}>
                <td><span className="badge primary mono">{l.accountCode}</span></td>
                <td className="right tnum">{l.debit ? fmtMoney(l.debit) : '—'}</td>
                <td className="right tnum">{l.credit ? fmtMoney(l.credit) : '—'}</td>
                <td className="muted">{l.note || '—'}</td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <td className="right">Tổng cộng</td>
              <td className="right tnum">{fmtMoney(e.totalDebit)}</td>
              <td className="right tnum">{fmtMoney(e.totalCredit)}</td>
              <td></td>
            </tr>
          </tfoot>
        </table>
      </div>
    </Drawer>
  )
}

function LedgerDrawer({ code, onClose }) {
  const [ledger, setLedger] = useState(null)
  useEffect(() => { api.ledger(code).then(r => setLedger(r.data)) }, [code])
  if (!ledger) return <Drawer title={`Sổ cái TK ${code}`} onClose={onClose}><p className="muted">Đang tải phát sinh tài khoản...</p></Drawer>
  const lastBal = ledger.rows.length ? ledger.rows[ledger.rows.length - 1].running : 0
  return (
    <Drawer
      title={`Sổ cái TK ${ledger.account.code} — ${ledger.account.name}`}
      subtitle={`Số lượng giao dịch: ${ledger.rows.length} · Số dư cuối kỳ: ${fmtMoney(lastBal)}`}
      onClose={onClose}
      footer={
        <>
          <span className="muted">Chuẩn phân hệ kế toán TT133</span>
          <button className="btn ghost sm" onClick={() => downloadCsv(`socai-${ledger.account.code}.csv`, ['Ngay', 'SoBT', 'DienGiai', 'No', 'Co', 'LuyKe'], ledger.rows.map(r => [fmtDate(r.date), r.entryNo, r.description, r.debit, r.credit, r.running]))}><Icon.Download /> Xuất Sổ cái CSV</button>
        </>
      }
    >
      <div className="dl">
        <div className="dl-item"><span className="k">Mã tài khoản</span><span className="v mono">{ledger.account.code}</span></div>
        <div className="dl-item"><span className="k">Tên tài khoản</span><span className="v">{ledger.account.name}</span></div>
        <div className="dl-item"><span className="k">Số dư lũy kế</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(lastBal)}</span></div>
      </div>
      <div className="table-wrap">
        <table>
          <thead><tr><th>Ngày</th><th>Số BT</th><th>Diễn giải</th><th className="right">Nợ</th><th className="right">Có</th><th className="right">Lũy kế</th></tr></thead>
          <tbody>
            {ledger.rows.map((r, i) => (
              <tr key={i}>
                <td>{fmtDate(r.date)}</td>
                <td className="mono">{r.entryNo}</td>
                <td>{r.description}</td>
                <td className="right tnum">{r.debit ? fmtMoney(r.debit) : '—'}</td>
                <td className="right tnum">{r.credit ? fmtMoney(r.credit) : '—'}</td>
                <td className="right tnum"><b>{fmtMoney(r.running)}</b></td>
              </tr>
            ))}
            {ledger.rows.length === 0 && <tr><td colSpan={6} className="muted center" style={{ padding: 24 }}>Chưa có phát sinh trên tài khoản này.</td></tr>}
          </tbody>
        </table>
      </div>
    </Drawer>
  )
}

function EntryForm({ onClose, onSaved }) {
  const [accounts, setAccounts] = useState([])
  const [desc, setDesc] = useState('')
  const [refNo, setRefNo] = useState('')
  const [lines, setLines] = useState([{ accountCode: '111', debit: 0, credit: 0 }, { accountCode: '511', debit: 0, credit: 0 }])
  const [err, setErr] = useState('')
  const [saving, setSaving] = useState(false)
  useEffect(() => { api.accounts().then(r => setAccounts(r.data)) }, [])
  const setLine = (i, k, v) => setLines(lines.map((l, j) => j === i ? { ...l, [k]: v } : l))
  const totalD = lines.reduce((s, l) => s + (Number(l.debit) || 0), 0)
  const totalC = lines.reduce((s, l) => s + (Number(l.credit) || 0), 0)
  const save = async () => {
    setErr(''); setSaving(true)
    try {
      await api.post({
        description: desc || 'Bút toán tổng hợp', refNo,
        lines: lines.filter(l => l.accountCode).map(l => ({ accountCode: l.accountCode, debit: Number(l.debit) || 0, credit: Number(l.credit) || 0 }))
      })
      onSaved('Đã ghi sổ bút toán cân đối thành công.')
    } catch (e) { setErr(e.message) } finally { setSaving(false) }
  }
  return (
    <Modal title="Ghi bút toán tổng hợp (Nợ = Có)" onClose={onClose} wide>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="row" style={{ marginBottom: 12 }}>
        <div style={{ flex: 2 }}><label>Diễn giải nghiệp vụ *</label><input placeholder="VD: Chi tiền văn phòng phẩm tháng 5" value={desc} onChange={e => setDesc(e.target.value)} /></div>
        <div style={{ flex: 1 }}><label>Số chứng từ gốc</label><input placeholder="VD: PC-2026-01" value={refNo} onChange={e => setRefNo(e.target.value)} /></div>
      </div>
      <div className="table-wrap">
        <table>
          <thead><tr><th>Tài khoản</th><th style={{ width: 140 }}>Phát sinh Nợ</th><th style={{ width: 140 }}>Phát sinh Có</th><th style={{ width: 52 }}></th></tr></thead>
          <tbody>
            {lines.map((l, i) => (
              <tr key={i}>
                <td>
                  <select value={l.accountCode} onChange={e => setLine(i, 'accountCode', e.target.value)}>
                    <option value="">— Chọn tài khoản —</option>
                    {accounts.map(a => <option key={a.code} value={a.code}>{a.code} — {a.name}</option>)}
                  </select>
                </td>
                <td><input type="number" min="0" value={l.debit} onChange={e => setLine(i, 'debit', e.target.value)} /></td>
                <td><input type="number" min="0" value={l.credit} onChange={e => setLine(i, 'credit', e.target.value)} /></td>
                <td className="center">{lines.length > 2 && <button className="btn gray xs" onClick={() => setLines(lines.filter((_, j) => j !== i))}>×</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="row" style={{ marginTop: 12, justifyContent: 'space-between' }}>
        <button className="btn ghost sm" onClick={() => setLines([...lines, { accountCode: '', debit: 0, credit: 0 }])}>+ Thêm dòng định khoản</button>
        <div className="tnum" style={{ fontWeight: 700, color: totalD === totalC && totalD > 0 ? 'var(--ok)' : 'var(--err)' }}>
          Nợ: {fmtMoney(totalD)} / Có: {fmtMoney(totalC)}
        </div>
      </div>
      <div style={{ marginTop: 16, display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
        <button className="btn gray sm" onClick={onClose}>Hủy</button>
        <button className="btn sm" onClick={save} disabled={saving || totalD !== totalC || totalD === 0}>{saving ? 'Đang ghi sổ...' : 'Ghi sổ bút toán'}</button>
      </div>
    </Modal>
  )
}

function SaleForm({ onClose, onSaved }) {
  const [f, setF] = useState({ customer: '', netAmount: 10000000, vatAmount: 1000000, refNo: '' })
  const [err, setErr] = useState('')
  const [saving, setSaving] = useState(false)
  const up = (k, v) => setF({ ...f, [k]: v })
  const save = async () => {
    setErr(''); setSaving(true)
    try {
      await api.postSale({ ...f, netAmount: Number(f.netAmount), vatAmount: Number(f.vatAmount) })
      onSaved('Đã hạch toán doanh thu Nợ 131 / Có 511 + Có 3331.')
    } catch (e) { setErr(e.message) } finally { setSaving(false) }
  }
  return (
    <Modal title="Ghi doanh thu bán hàng (Nợ 131 / Có 511 / Có 3331)" onClose={onClose}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div style={{ marginBottom: 10 }}><label>Tên khách hàng</label><input placeholder="VD: Công ty TNHH Thành Đạt" value={f.customer} onChange={e => up('customer', e.target.value)} /></div>
      <div className="row" style={{ marginBottom: 10 }}>
        <div style={{ flex: 1 }}><label>Tiền hàng trước thuế (TK 511)</label><input type="number" value={f.netAmount} onChange={e => up('netAmount', e.target.value)} /></div>
        <div style={{ flex: 1 }}><label>Thuế GTGT đầu ra (TK 3331)</label><input type="number" value={f.vatAmount} onChange={e => up('vatAmount', e.target.value)} /></div>
      </div>
      <div style={{ marginBottom: 14 }}><label>Số hóa đơn / Chứng từ</label><input placeholder="VD: HD-2026-088" value={f.refNo} onChange={e => up('refNo', e.target.value)} /></div>
      <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
        <button className="btn gray sm" onClick={onClose}>Hủy</button>
        <button className="btn sm" onClick={save} disabled={saving}>{saving ? 'Đang hạch toán...' : 'Ghi doanh thu'}</button>
      </div>
    </Modal>
  )
}

function Dashboard({ onOpenEntry, onOpenSale, onOpenNewEntry, onDownload }) {
  const [d, setD] = useState(null)
  const [entries, setEntries] = useState([])
  useEffect(() => {
    api.dashboard().then(r => setD(r.data))
    api.entries().then(r => setEntries(r.data.slice(0, 6)))
  }, [])
  if (!d) return <div className="card"><p className="muted">Đang tải số liệu tài chính...</p></div>
  const bars = [
    { label: 'Doanh thu (511)', val: d.revenue, color: '#059669' },
    { label: 'Chi phí (632/642)', val: d.expense, color: '#dc2626' },
    { label: 'Lợi nhuận gộp/ròng', val: Math.max(0, d.profit), color: '#1e3a8a' },
    { label: 'Tiền mặt & NH', val: d.cash, color: '#0284c7' },
    { label: 'Phải thu KH (131)', val: d.receivable, color: '#d97706' }
  ]
  const maxVal = Math.max(1, ...bars.map(b => b.val))

  return (
    <>
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Doanh thu thuần</span><span className="kpi-icon"><Icon.Chart /></span></div>
          <div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtMoney(d.revenue)}</div>
          <div className="kpi-sub"><span>TK 511 &amp; 515</span><span className="delta-up">Hoạt động</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng chi phí</span><span className="kpi-icon"><Icon.Journal /></span></div>
          <div className="kpi-val" style={{ color: 'var(--err)' }}>{fmtMoney(d.expense)}</div>
          <div className="kpi-sub"><span>Giá vốn &amp; Quản lý</span><span className="badge secondary">TT133</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Lợi nhuận thuần</span><span className="kpi-icon"><Icon.Ledger /></span></div>
          <div className="kpi-val" style={{ color: d.profit >= 0 ? 'var(--brand)' : 'var(--err)' }}>{fmtMoney(d.profit)}</div>
          <div className="kpi-sub"><span>Biên lợi nhuận</span><span className="delta-up">{d.revenue > 0 ? Math.round((d.profit / d.revenue) * 100) : 0}%</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tiền mặt &amp; Ngân hàng</span><span className="kpi-icon"><Icon.Home /></span></div>
          <div className="kpi-val">{fmtMoney(d.cash)}</div>
          <div className="kpi-sub"><span>TK 111 + TK 112</span><span className="badge primary">Thanh khoản</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Phải thu khách hàng</span><span className="kpi-icon"><Icon.List /></span></div>
          <div className="kpi-val" style={{ color: 'var(--warn)' }}>{fmtMoney(d.receivable)}</div>
          <div className="kpi-sub"><span>TK 131</span><span className="delta-warn">Theo dõi</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng số bút toán</span><span className="kpi-icon"><Icon.Journal /></span></div>
          <div className="kpi-val">{d.entries}</div>
          <div className="kpi-sub"><span>Cân đối 100% Nợ=Có</span><span className="badge success">Khớp</span></div>
        </div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Cơ cấu dòng tiền &amp; Kết quả tài chính</h2>
            <div className="row">
              <button className="btn ghost sm" onClick={onOpenSale}>+ Ghi doanh thu</button>
              <button className="btn sm" onClick={onOpenNewEntry}>+ Định khoản mới</button>
            </div>
          </div>
          {bars.map((b, i) => (
            <div className="bar-row" key={i}>
              <div className="bar-lbl">{b.label}</div>
              <div className="bar-track"><div className="bar-fill" style={{ width: `${Math.max(4, (b.val / maxVal) * 100)}%`, background: b.color }} /></div>
              <div className="bar-val">{fmtMoney(b.val)}</div>
            </div>
          ))}
        </div>

        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Trạng thái khóa sổ &amp; Kiểm soát</h2>
            <span className="badge primary">Kế toán kép</span>
          </div>
          <div className="dl">
            <div className="dl-item"><span className="k">Chế độ kế toán</span><span className="v">Thông tư 133</span></div>
            <div className="dl-item"><span className="k">Tiền tệ hạch toán</span><span className="v">VND</span></div>
            <div className="dl-item"><span className="k">Tỷ lệ tiền / phải thu</span><span className="v">{d.receivable > 0 ? (d.cash / d.receivable).toFixed(2) : '—'}x</span></div>
            <div className="dl-item"><span className="k">Trạng thái cân đối</span><span className="v" style={{ color: 'var(--ok)' }}>An toàn</span></div>
          </div>
          <p className="muted" style={{ margin: 0 }}>Nhấn vào bất kỳ dòng bút toán bên dưới để mở ngăn chi tiết định khoản, in chứng từ hoặc truy xuất sổ cái từng tài khoản.</p>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">Bút toán phát sinh gần đây</h2>
          <span className="muted">Nhấn vào dòng để xem chi tiết Nợ/Có</span>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Số BT</th><th>Ngày</th><th>Diễn giải</th><th>Chứng từ</th><th className="center">Số dòng</th><th className="right">Giá trị phát sinh</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {entries.map(e => (
                <tr key={e.id} className="clickable" onClick={() => onOpenEntry(e.id)}>
                  <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{e.entryNo}</td>
                  <td>{fmtDate(e.date)}</td>
                  <td>{e.description}</td>
                  <td className="mono muted">{e.refNo || '—'}</td>
                  <td className="center"><span className="badge secondary">{e.lines} dòng</span></td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(e.totalDebit)}</td>
                  <td className="right">
                    <button className="btn ghost xs" onClick={ev => { ev.stopPropagation(); onDownload(() => api.exportVoucherPdf(e.id, e.entryNo)) }}>
                      <Icon.Download /> In Phiếu (.pdf)
                    </button>
                  </td>
                </tr>
              ))}
              {entries.length === 0 && <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Chưa có bút toán phát sinh.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
    </>
  )
}

function Journal({ refreshKey, onOpenEntry, onOpenSale, onOpenNewEntry, onDownload }) {
  const [rows, setRows] = useState([])
  const [q, setQ] = useState('')
  const load = () => api.entries().then(r => setRows(r.data))
  useEffect(() => { load() }, [refreshKey])
  const filtered = useMemo(() => {
    const s = q.trim().toLowerCase()
    if (!s) return rows
    return rows.filter(r => r.entryNo.toLowerCase().includes(s) || (r.description || '').toLowerCase().includes(s) || (r.refNo || '').toLowerCase().includes(s))
  }, [rows, q])

  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Sổ nhật ký chung</h2>
          <div className="muted">Tổng cộng {filtered.length} bút toán · Nhấn vào dòng để mở chi tiết</div>
        </div>
        <div className="row">
          <input style={{ width: 220 }} placeholder="Tìm số BT, diễn giải, CT..." value={q} onChange={e => setQ(e.target.value)} />
          <button className="btn ghost sm" onClick={onOpenSale}>+ Ghi doanh thu</button>
          <button className="btn sm" onClick={onOpenNewEntry}><Icon.Plus /> Định khoản mới</button>
        </div>
      </div>
      <div className="table-wrap">
        <table>
          <thead><tr><th>Số bút toán</th><th>Ngày hạch toán</th><th>Diễn giải nghiệp vụ</th><th>Chứng từ</th><th className="center">Dòng</th><th className="right">Số tiền Nợ/Có</th><th className="right">Thao tác</th></tr></thead>
          <tbody>
            {filtered.map(e => (
              <tr key={e.id} className="clickable" onClick={() => onOpenEntry(e.id)}>
                <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{e.entryNo}</td>
                <td>{fmtDate(e.date)}</td>
                <td>{e.description}</td>
                <td className="mono muted">{e.refNo || '—'}</td>
                <td className="center"><span className="badge secondary">{e.lines}</span></td>
                <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(e.totalDebit)}</td>
                <td className="right">
                  <button className="btn ghost xs" onClick={ev => { ev.stopPropagation(); onDownload(() => api.exportVoucherPdf(e.id, e.entryNo)) }}>
                    <Icon.Download /> In Phiếu (.pdf)
                  </button>
                </td>
              </tr>
            ))}
            {filtered.length === 0 && <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Không tìm thấy bút toán phù hợp.</td></tr>}
          </tbody>
        </table>
      </div>
    </div>
  )
}

function Trial({ onSelectAccount }) {
  const [rows, setRows] = useState([])
  useEffect(() => { api.trialBalance().then(r => setRows(r.data)) }, [])
  const td = rows.reduce((s, r) => s + r.debit, 0)
  const tc = rows.reduce((s, r) => s + r.credit, 0)
  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Bảng cân đối phát sinh tài khoản</h2>
          <div className="muted">Nhấn vào bất kỳ tài khoản để mở chi tiết Sổ cái</div>
        </div>
        <div className="row">
          <span className={`badge ${td === tc ? 'success' : 'danger'}`}>{td === tc ? 'Cân đối Nợ = Có' : 'Lệch cân đối'}</span>
          <button className="btn ghost sm" onClick={() => downloadCsv('can-doi-phat-sinh.csv', ['MaTK', 'TenTK', 'PhatSinhNo', 'PhatSinhCo', 'SoDu'], rows.map(r => [r.code, r.name, r.debit, r.credit, r.balance]))}><Icon.Download /> Xuất CSV</button>
        </div>
      </div>
      <div className="table-wrap">
        <table>
          <thead><tr><th>Mã TK</th><th>Tên tài khoản</th><th>Phân loại</th><th className="right">Phát sinh Nợ</th><th className="right">Phát sinh Có</th><th className="right">Số dư cuối kỳ</th></tr></thead>
          <tbody>
            {rows.map(r => {
              const t = ACC_TYPE_VI[r.type] || { text: r.type, css: 'secondary' }
              return (
                <tr key={r.code} className="clickable" onClick={() => onSelectAccount(r.code)}>
                  <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{r.code}</td>
                  <td>{r.name}</td>
                  <td><span className={`badge ${t.css}`}>{t.text}</span></td>
                  <td className="right tnum">{fmtMoney(r.debit)}</td>
                  <td className="right tnum">{fmtMoney(r.credit)}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(r.balance)}</td>
                </tr>
              )
            })}
          </tbody>
          <tfoot>
            <tr>
              <td colSpan={3} className="right">TỔNG CỘNG PHÁT SINH</td>
              <td className="right tnum" style={{ color: td === tc ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(td)}</td>
              <td className="right tnum" style={{ color: td === tc ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(tc)}</td>
              <td></td>
            </tr>
          </tfoot>
        </table>
      </div>
    </div>
  )
}

function Reports({ onSelectAccount, onDownload }) {
  const [inc, setInc] = useState(null)
  const [bs, setBs] = useState(null)
  const [msg, setMsg] = useState(null)
  const load = () => { api.income().then(r => setInc(r.data)); api.balanceSheet().then(r => setBs(r.data)) }
  useEffect(() => { load() }, [])
  const close = async () => {
    try { await api.closing(); setMsg({ ok: true, text: 'Đã kết chuyển xác định kết quả kinh doanh (911 → 421).' }); load() }
    catch (e) { setMsg({ ok: false, text: e.message }) }
  }
  return (
    <>
      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Báo cáo tài chính (B01 &amp; B02)</h2>
            <div className="muted">Nhấn vào từng dòng tài khoản để mở chi tiết Sổ cái</div>
          </div>
          <div className="row">
            <button className="btn ghost sm" onClick={() => onDownload(() => api.exportLedgerXlsx())}><Icon.Download /> Xuất Excel Sổ kế toán (.xlsx)</button>
            <button className="btn ghost sm" onClick={() => onDownload(() => api.exportReportsPdf())}><Icon.Download /> In / Tải Báo cáo Tài chính (.pdf)</button>
            <button className="btn sm" onClick={close}>Kết chuyển cuối kỳ (911 → 421)</button>
          </div>
        </div>
        <Flash msg={msg} />
        <div className="two-col">
          {inc && (
            <div className="table-wrap">
              <table>
                <thead><tr><th colSpan={2}>Báo cáo Kết quả kinh doanh (B02-DNN)</th></tr></thead>
                <tbody>
                  <tr className="clickable" onClick={() => onSelectAccount('511')}><td>Doanh thu bán hàng (TK 511)</td><td className="right tnum">{fmtMoney(inc.revenue)}</td></tr>
                  <tr className="clickable" onClick={() => onSelectAccount('632')}><td>Giá vốn hàng bán (TK 632)</td><td className="right tnum">({fmtMoney(inc.cogs)})</td></tr>
                  <tr><td style={{ fontWeight: 700 }}>Lợi nhuận gộp</td><td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(inc.grossProfit)}</td></tr>
                  <tr className="clickable" onClick={() => onSelectAccount('515')}><td>Doanh thu hoạt động tài chính (TK 515)</td><td className="right tnum">{fmtMoney(inc.finRevenue)}</td></tr>
                  <tr className="clickable" onClick={() => onSelectAccount('635')}><td>Chi phí tài chính (TK 635)</td><td className="right tnum">({fmtMoney(inc.finExpense)})</td></tr>
                  <tr className="clickable" onClick={() => onSelectAccount('642')}><td>Chi phí quản lý doanh nghiệp (TK 642)</td><td className="right tnum">({fmtMoney(inc.adminExpense)})</td></tr>
                </tbody>
                <tfoot>
                  <tr>
                    <td>LỢI NHUẬN THUẦN TỪ HĐKD</td>
                    <td className="right tnum" style={{ color: inc.netProfit >= 0 ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(inc.netProfit)}</td>
                  </tr>
                </tfoot>
              </table>
            </div>
          )}
          {bs && (
            <div className="table-wrap">
              <table>
                <thead><tr><th colSpan={2}>Bảng Cân đối kế toán (B01-DNN)</th></tr></thead>
                <tbody>
                  <tr><td colSpan={2} style={{ background: '#f8fafc', fontWeight: 700, fontSize: 12 }}>TÀI SẢN</td></tr>
                  {bs.assets.map((a, i) => (
                    <tr key={i} className="clickable" onClick={() => onSelectAccount(a.code)}>
                      <td><span className="mono">{a.code}</span> {a.name}</td>
                      <td className="right tnum">{fmtMoney(a.amount)}</td>
                    </tr>
                  ))}
                  <tr><td style={{ fontWeight: 700 }}>Tổng cộng Tài sản</td><td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(bs.totalAssets)}</td></tr>
                  <tr><td colSpan={2} style={{ background: '#f8fafc', fontWeight: 700, fontSize: 12 }}>NGUỒN VỐN (NỢ PHẢI TRẢ + VỐN CSH)</td></tr>
                  {[...bs.liabilities, ...bs.equity].map((a, i) => (
                    <tr key={i} className="clickable" onClick={() => onSelectAccount(a.code)}>
                      <td><span className="mono">{a.code}</span> {a.name}</td>
                      <td className="right tnum">{fmtMoney(a.amount)}</td>
                    </tr>
                  ))}
                </tbody>
                <tfoot>
                  <tr>
                    <td>Tổng cộng Nguồn vốn</td>
                    <td className="right tnum" style={{ color: bs.totalLiab + bs.totalEquity === bs.totalAssets ? 'var(--ok)' : 'var(--err)' }}>
                      {fmtMoney(bs.totalLiab + bs.totalEquity)}
                    </td>
                  </tr>
                </tfoot>
              </table>
            </div>
          )}
        </div>
      </div>
    </>
  )
}

function Accounts({ onSelectAccount }) {
  const [rows, setRows] = useState([])
  const [q, setQ] = useState('')
  useEffect(() => { api.accounts().then(r => setRows(r.data)) }, [])
  const filtered = rows.filter(a => !q.trim() || a.code.includes(q.trim()) || a.name.toLowerCase().includes(q.trim().toLowerCase()))
  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Hệ thống tài khoản kế toán (Thông tư 133)</h2>
          <div className="muted">Nhấn vào bất kỳ tài khoản để mở Sổ cái chi tiết</div>
        </div>
        <input style={{ width: 240 }} placeholder="Lọc mã hoặc tên tài khoản..." value={q} onChange={e => setQ(e.target.value)} />
      </div>
      <div className="table-wrap">
        <table>
          <thead><tr><th>Mã TK</th><th>Tên tài khoản</th><th>Phân loại</th><th className="right">Thao tác</th></tr></thead>
          <tbody>
            {filtered.map(a => {
              const t = ACC_TYPE_VI[a.type] || { text: a.type, css: 'secondary' }
              return (
                <tr key={a.code} className="clickable" onClick={() => onSelectAccount(a.code)}>
                  <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{a.code}</td>
                  <td>{a.name}</td>
                  <td><span className={`badge ${t.css}`}>{t.text}</span></td>
                  <td className="right"><button className="btn ghost xs" onClick={e => { e.stopPropagation(); onSelectAccount(a.code) }}>Xem Sổ cái</button></td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
    </div>
  )
}

function Layout({ children }) {
  const location = useLocation()
  const navigate = useNavigate()
  const [collapsed, setCollapsed] = useState(false)
  const [subFilter, setSubFilter] = useState('')
  const [cmdOpen, setCmdOpen] = useState(false)
  const [cmdQ, setCmdQ] = useState('')

  useEffect(() => {
    const onKey = e => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); setCmdOpen(v => !v) }
      if (e.key === 'Escape') setCmdOpen(false)
    }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [])

  const activeModule = useMemo(() => {
    const p = location.pathname
    if (p.startsWith('/journal')) return MODULES[1]
    if (p.startsWith('/trial') || p.startsWith('/reports')) return MODULES[2]
    if (p.startsWith('/accounts')) return MODULES[3]
    return MODULES[0]
  }, [location.pathname])

  const allCommands = [
    { label: 'Tổng quan tài chính', group: 'Tổng quan', to: '/' },
    { label: 'Sổ nhật ký chung', group: 'Sổ kế toán', to: '/journal' },
    { label: 'Bảng cân đối phát sinh', group: 'Báo cáo', to: '/trial' },
    { label: 'Báo cáo KQKD (B02) & CĐKT (B01)', group: 'Báo cáo', to: '/reports' },
    { label: 'Hệ thống tài khoản TT133', group: 'Danh mục', to: '/accounts' }
  ]
  const filteredCmds = allCommands.filter(c => c.label.toLowerCase().includes(cmdQ.toLowerCase()) || c.group.toLowerCase().includes(cmdQ.toLowerCase()))

  return (
    <div className="vc-shell">
      <header className="vc-topbar">
        <NavLink to="/" className="vc-brand">
          <div className="vc-brand-mark"><Icon.Ledger /></div>
          <div>
            <div className="vc-brand-name">MiniAccounting</div>
            <div className="vc-brand-sub">Kế toán Doanh nghiệp TT133</div>
          </div>
        </NavLink>

        <nav className="vc-top-tabs" aria-label="Phân hệ chính">
          {MODULES.map(m => {
            const MIcon = m.icon
            const active = activeModule.key === m.key
            return (
              <NavLink key={m.key} to={m.to} className={`vc-top-tab ${active ? 'active' : ''}`}>
                <MIcon /> <span>{m.label}</span>
              </NavLink>
            )
          })}
        </nav>

        <div className="vc-top-right">
          <button className="vc-top-btn" onClick={() => setCmdOpen(true)} title="Tìm nhanh (Ctrl+K)">
            <Icon.Search /> <span>Tìm nhanh</span> <span className="vc-kbd">Ctrl+K</span>
          </button>
          <a className="vc-top-btn" href="https://minisso.onrender.com/portal" target="_blank" rel="noreferrer">
            Portal <Icon.External />
          </a>
        </div>
      </header>

      <div className="vc-body">
        <aside className={`vc-sidebar ${collapsed ? 'collapsed' : ''}`}>
          <div className="vc-sidebar-head">
            <span className="vc-sidebar-title">{activeModule.label}</span>
            <button className="vc-collapse-btn" onClick={() => setCollapsed(v => !v)} aria-label="Thu gọn menu"><Icon.Menu /></button>
          </div>
          <div className="vc-sidebar-search">
            <input placeholder="Lọc chức năng..." value={subFilter} onChange={e => setSubFilter(e.target.value)} />
          </div>
          <div className="vc-subnav">
            {activeModule.items
              .filter(it => it.label.toLowerCase().includes(subFilter.trim().toLowerCase()))
              .map((it, idx) => it.to ? (
                <NavLink key={idx} to={it.to} end={it.to === '/'} className={({ isActive }) => `vc-sublink ${isActive ? 'active' : ''}`}>
                  <Icon.List /> <span>{it.label}</span>
                </NavLink>
              ) : (
                <button key={idx} className="vc-sublink" onClick={() => children.onTrigger(it.action)}>
                  <Icon.Plus /> <span>{it.label}</span>
                </button>
              ))}
          </div>
          <div className="vc-sidebar-foot">
            <span>Chuẩn TT133</span>
            <span className="badge primary">Sẵn sàng</span>
          </div>
        </aside>

        <main className="vc-main">
          <div className="vc-subbar">
            <div className="breadcrumb">
              <span>{activeModule.label}</span>
              <span>/</span>
              <strong>{allCommands.find(c => c.to === location.pathname)?.label || activeModule.label}</strong>
            </div>
            <div className="row">
              <button className="btn ghost sm" onClick={() => children.onTrigger('exportXlsx')}><Icon.Download /> Xuất Excel Sổ kế toán (.xlsx)</button>
              <button className="btn ghost sm" onClick={() => children.onTrigger('exportReportsPdf')}><Icon.Download /> In / Tải Báo cáo Tài chính (.pdf)</button>
              <button className="btn ghost sm" onClick={() => children.onTrigger('newSale')}>+ Ghi doanh thu</button>
              <button className="btn sm" onClick={() => children.onTrigger('newEntry')}><Icon.Plus /> Ghi bút toán</button>
            </div>
          </div>
          <div className="content-body">{children.content}</div>
        </main>
      </div>

      {cmdOpen && (
        <div className="modal-bg" onClick={() => setCmdOpen(false)}>
          <div className="modal cmd-modal" onClick={e => e.stopPropagation()}>
            <input className="cmd-input" autoFocus placeholder="Nhập tên màn hình hoặc nghiệp vụ..." value={cmdQ} onChange={e => setCmdQ(e.target.value)} />
            <div className="cmd-list">
              {filteredCmds.map((c, i) => (
                <button key={i} className="cmd-item" onClick={() => { navigate(c.to); setCmdOpen(false); setCmdQ('') }}>
                  <span>{c.label}</span>
                  <span className="badge secondary">{c.group}</span>
                </button>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  )
}

export default function App() {
  const [openEntryId, setOpenEntryId] = useState(null)
  const [openAccountCode, setOpenAccountCode] = useState(null)
  const [showNewEntry, setShowNewEntry] = useState(false)
  const [showNewSale, setShowNewSale] = useState(false)
  const [refreshKey, setRefreshKey] = useState(0)
  const [flash, setFlash] = useState(null)

  const notify = (text) => {
    setFlash({ ok: true, text })
    setRefreshKey(k => k + 1)
    setTimeout(() => setFlash(null), 4000)
  }

  const handleDownload = async (fn) => {
    try {
      await fn()
    } catch (e) {
      setFlash({ ok: false, text: e.message || 'Không thể tải tệp xuất.' })
      setTimeout(() => setFlash(null), 5000)
    }
  }

  const handleTrigger = (action) => {
    if (action === 'newEntry') setShowNewEntry(true)
    if (action === 'newSale') setShowNewSale(true)
    if (action === 'exportXlsx') handleDownload(() => api.exportLedgerXlsx())
    if (action === 'exportReportsPdf') handleDownload(() => api.exportReportsPdf())
  }

  const routes = (
    <>
      <Flash msg={flash} />
      <Routes>
        <Route path="/" element={<Dashboard key={refreshKey} onOpenEntry={setOpenEntryId} onOpenSale={() => setShowNewSale(true)} onOpenNewEntry={() => setShowNewEntry(true)} onDownload={handleDownload} />} />
        <Route path="/journal" element={<Journal refreshKey={refreshKey} onOpenEntry={setOpenEntryId} onOpenSale={() => setShowNewSale(true)} onOpenNewEntry={() => setShowNewEntry(true)} onDownload={handleDownload} />} />
        <Route path="/trial" element={<Trial key={refreshKey} onSelectAccount={setOpenAccountCode} />} />
        <Route path="/reports" element={<Reports key={refreshKey} onSelectAccount={setOpenAccountCode} onDownload={handleDownload} />} />
        <Route path="/accounts" element={<Accounts onSelectAccount={setOpenAccountCode} />} />
      </Routes>
    </>
  )

  return (
    <>
      <Layout>{{ content: routes, onTrigger: handleTrigger }}</Layout>
      {openEntryId && <EntryDrawer id={openEntryId} onClose={() => setOpenEntryId(null)} onSelectAccount={c => { setOpenEntryId(null); setOpenAccountCode(c) }} onDownload={handleDownload} />}
      {openAccountCode && <LedgerDrawer code={openAccountCode} onClose={() => setOpenAccountCode(null)} />}
      {showNewEntry && <EntryForm onClose={() => setShowNewEntry(false)} onSaved={m => { setShowNewEntry(false); notify(m) }} />}
      {showNewSale && <SaleForm onClose={() => setShowNewSale(false)} onSaved={m => { setShowNewSale(false); notify(m) }} />}
    </>
  )
}
