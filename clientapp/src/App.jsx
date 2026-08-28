import React, { useEffect, useState } from 'react'
import { Routes, Route, NavLink, Outlet } from 'react-router-dom'
import { api, fmtMoney, fmtDate } from './api'

function Flash({ msg }) { return msg ? <div className={`flash ${msg.ok ? 'ok' : 'err'}`}>{msg.text}</div> : null }
function Modal({ title, onClose, wide, children }) {
  return (
    <div className="modal-bg" onClick={onClose}>
      <div className="modal" style={wide ? { maxWidth: 720 } : undefined} onClick={e => e.stopPropagation()}>
        <div className="row" style={{ marginBottom: 12 }}><h2 style={{ flex: 1, margin: 0 }}>{title}</h2>
          <button className="btn gray sm" style={{ flex: 'none' }} onClick={onClose}>Đóng</button></div>{children}
      </div>
    </div>
  )
}
function Field({ label, children }) { return <div style={{ flex: 1 }}><label>{label}</label>{children}</div> }

function Layout() {
  return (
    <>
      <nav className="nav"><span className="brand">📒 MiniAccounting</span>
        <NavLink to="/" end>Tổng quan</NavLink><NavLink to="/journal">Sổ nhật ký</NavLink>
        <NavLink to="/trial">CĐ phát sinh</NavLink><NavLink to="/reports">Báo cáo</NavLink><NavLink to="/accounts">Hệ thống TK</NavLink></nav>
      <div className="wrap"><Outlet /></div>
    </>
  )
}

function Dashboard() {
  const [d, setD] = useState(null); const [cache, setCache] = useState('')
  useEffect(() => { api.dashboard().then(r => { setD(r.data); setCache(r.cache) }) }, [])
  if (!d) return <p className="muted">Đang tải…</p>
  return (
    <>
      <h1>Tổng quan kế toán {cache && <span className="pill">cache: {cache}</span>}</h1>
      <div className="grid kpis">
        <div className="kpi"><div className="v" style={{ fontSize: 18, color: 'var(--success)' }}>{fmtMoney(d.revenue)}</div><div className="l">Doanh thu</div></div>
        <div className="kpi"><div className="v" style={{ fontSize: 18, color: 'var(--danger)' }}>{fmtMoney(d.expense)}</div><div className="l">Chi phí</div></div>
        <div className="kpi"><div className="v" style={{ fontSize: 18, color: d.profit >= 0 ? 'var(--success)' : 'var(--danger)' }}>{fmtMoney(d.profit)}</div><div className="l">Lợi nhuận</div></div>
        <div className="kpi"><div className="v" style={{ fontSize: 18 }}>{fmtMoney(d.cash)}</div><div className="l">Tiền mặt/NH</div></div>
        <div className="kpi"><div className="v" style={{ fontSize: 18, color: 'var(--warning)' }}>{fmtMoney(d.receivable)}</div><div className="l">Phải thu</div></div>
        <div className="kpi"><div className="v">{d.entries}</div><div className="l">Bút toán</div></div>
      </div>
    </>
  )
}

function Journal() {
  const [rows, setRows] = useState([]); const [open, setOpen] = useState(null); const [show, setShow] = useState(false); const [sale, setSale] = useState(false)
  const load = () => api.entries().then(r => setRows(r.data))
  useEffect(() => { load() }, [])
  return (
    <>
      <div className="toolbar"><h1 style={{ margin: 0, flex: 'none' }}>Sổ nhật ký</h1><div className="sp" />
        <button className="btn ghost sm" style={{ flex: 'none' }} onClick={() => setSale(true)}>+ Ghi doanh thu</button>
        <button className="btn sm" style={{ flex: 'none' }} onClick={() => setShow(true)}>+ Bút toán</button></div>
      <div className="card" style={{ padding: 0, overflow: 'auto' }}>
        <table><thead><tr><th>Số</th><th>Ngày</th><th>Diễn giải</th><th>Chứng từ</th><th className="right">Số tiền</th></tr></thead>
          <tbody>{rows.map(e => (<tr key={e.id} style={{ cursor: 'pointer' }} onClick={() => setOpen(e.id)}>
            <td>{e.entryNo}</td><td>{fmtDate(e.date)}</td><td>{e.description}</td><td>{e.refNo || '—'}</td><td className="right">{fmtMoney(e.totalDebit)}</td></tr>))}
            {rows.length === 0 && <tr><td colSpan={5} className="muted" style={{ padding: 20 }}>Chưa có bút toán.</td></tr>}</tbody></table>
      </div>
      {open && <EntryDetail id={open} onClose={() => setOpen(null)} />}
      {show && <EntryForm onClose={() => setShow(false)} onSaved={() => { setShow(false); load() }} />}
      {sale && <SaleForm onClose={() => setSale(false)} onSaved={() => { setSale(false); load() }} />}
    </>
  )
}

function EntryDetail({ id, onClose }) {
  const [e, setE] = useState(null)
  useEffect(() => { api.entry(id).then(r => setE(r.data)) }, [id])
  if (!e) return <Modal title="…" onClose={onClose}><p className="muted">Đang tải…</p></Modal>
  return (
    <Modal title={`Bút toán ${e.entryNo}`} onClose={onClose} wide>
      <dl className="dl"><dt>Ngày</dt><dd>{fmtDate(e.date)}</dd><dt>Diễn giải</dt><dd>{e.description}</dd><dt>Chứng từ</dt><dd>{e.refNo || '—'}</dd></dl>
      <table><thead><tr><th>Tài khoản</th><th className="right">Nợ</th><th className="right">Có</th><th>Ghi chú</th></tr></thead>
        <tbody>{e.lines.map((l, i) => <tr key={i}><td>{l.accountCode}</td><td className="right">{l.debit ? fmtMoney(l.debit) : ''}</td><td className="right">{l.credit ? fmtMoney(l.credit) : ''}</td><td className="muted">{l.note}</td></tr>)}</tbody>
        <tfoot><tr><td className="right" style={{ fontWeight: 700 }}>Tổng</td><td className="right" style={{ fontWeight: 700 }}>{fmtMoney(e.totalDebit)}</td><td className="right" style={{ fontWeight: 700 }}>{fmtMoney(e.totalCredit)}</td><td></td></tr></tfoot>
      </table>
    </Modal>
  )
}

function EntryForm({ onClose, onSaved }) {
  const [accounts, setAccounts] = useState([]); const [desc, setDesc] = useState(''); const [refNo, setRefNo] = useState('')
  const [lines, setLines] = useState([{ accountCode: '', debit: 0, credit: 0 }, { accountCode: '', debit: 0, credit: 0 }]); const [err, setErr] = useState('')
  useEffect(() => { api.accounts().then(r => setAccounts(r.data)) }, [])
  const setLine = (i, k, v) => setLines(lines.map((l, j) => j === i ? { ...l, [k]: v } : l))
  const totalD = lines.reduce((s, l) => s + (Number(l.debit) || 0), 0); const totalC = lines.reduce((s, l) => s + (Number(l.credit) || 0), 0)
  const save = async () => {
    try {
      await api.post({ description: desc, refNo, lines: lines.filter(l => l.accountCode).map(l => ({ accountCode: l.accountCode, debit: Number(l.debit) || 0, credit: Number(l.credit) || 0 })) })
      onSaved()
    } catch (e) { setErr(e.message) }
  }
  return (
    <Modal title="Ghi bút toán (Nợ = Có)" onClose={onClose} wide>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="row"><Field label="Diễn giải"><input value={desc} onChange={e => setDesc(e.target.value)} /></Field>
        <Field label="Chứng từ"><input value={refNo} onChange={e => setRefNo(e.target.value)} /></Field></div>
      <table><thead><tr><th>Tài khoản</th><th style={{ width: 130 }}>Nợ</th><th style={{ width: 130 }}>Có</th><th></th></tr></thead>
        <tbody>{lines.map((l, i) => (<tr key={i}>
          <td><select value={l.accountCode} onChange={e => setLine(i, 'accountCode', e.target.value)}><option value="">—</option>{accounts.map(a => <option key={a.code} value={a.code}>{a.code} - {a.name}</option>)}</select></td>
          <td><input type="number" value={l.debit} onChange={e => setLine(i, 'debit', e.target.value)} /></td>
          <td><input type="number" value={l.credit} onChange={e => setLine(i, 'credit', e.target.value)} /></td>
          <td>{lines.length > 2 && <button className="btn gray sm" onClick={() => setLines(lines.filter((_, j) => j !== i))}>×</button>}</td></tr>))}</tbody>
      </table>
      <div className="row" style={{ marginTop: 8 }}><button className="btn ghost sm" style={{ flex: 'none' }} onClick={() => setLines([...lines, { accountCode: '', debit: 0, credit: 0 }])}>+ Dòng</button>
        <div className="sp" /><div style={{ flex: 'none', fontWeight: 700, color: totalD === totalC && totalD > 0 ? 'var(--success)' : 'var(--danger)' }}>Nợ {fmtMoney(totalD)} / Có {fmtMoney(totalC)}</div></div>
      <div style={{ marginTop: 16 }}><button className="btn" onClick={save} disabled={totalD !== totalC || totalD === 0}>Ghi sổ</button></div>
    </Modal>
  )
}

function SaleForm({ onClose, onSaved }) {
  const [f, setF] = useState({ customer: '', netAmount: 0, vatAmount: 0, refNo: '' }); const [err, setErr] = useState('')
  const up = (k, v) => setF({ ...f, [k]: v })
  const save = async () => { try { await api.postSale({ ...f, netAmount: Number(f.netAmount), vatAmount: Number(f.vatAmount) }); onSaved() } catch (e) { setErr(e.message) } }
  return (
    <Modal title="Ghi doanh thu bán hàng (Nợ131/Có511/Có3331)" onClose={onClose}>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <Field label="Khách hàng"><input value={f.customer} onChange={e => up('customer', e.target.value)} /></Field>
      <div className="row"><Field label="Tiền hàng (511)"><input type="number" value={f.netAmount} onChange={e => up('netAmount', e.target.value)} /></Field>
        <Field label="VAT (3331)"><input type="number" value={f.vatAmount} onChange={e => up('vatAmount', e.target.value)} /></Field></div>
      <Field label="Chứng từ"><input value={f.refNo} onChange={e => up('refNo', e.target.value)} /></Field>
      <div style={{ marginTop: 16 }}><button className="btn" onClick={save}>Ghi doanh thu</button></div>
    </Modal>
  )
}

function Trial() {
  const [rows, setRows] = useState([])
  useEffect(() => { api.trialBalance().then(r => setRows(r.data)) }, [])
  const td = rows.reduce((s, r) => s + r.debit, 0); const tc = rows.reduce((s, r) => s + r.credit, 0)
  return (
    <>
      <h1>Bảng cân đối phát sinh</h1>
      <div className="card" style={{ padding: 0, overflow: 'auto' }}>
        <table><thead><tr><th>Mã TK</th><th>Tên</th><th className="right">PS Nợ</th><th className="right">PS Có</th><th className="right">Số dư</th></tr></thead>
          <tbody>{rows.map(r => <tr key={r.code}><td>{r.code}</td><td>{r.name}</td><td className="right">{fmtMoney(r.debit)}</td><td className="right">{fmtMoney(r.credit)}</td><td className="right">{fmtMoney(r.balance)}</td></tr>)}</tbody>
          <tfoot><tr><td colSpan={2} className="right" style={{ fontWeight: 700 }}>TỔNG</td><td className="right" style={{ fontWeight: 700, color: td === tc ? 'var(--success)' : 'var(--danger)' }}>{fmtMoney(td)}</td><td className="right" style={{ fontWeight: 700, color: td === tc ? 'var(--success)' : 'var(--danger)' }}>{fmtMoney(tc)}</td><td></td></tr></tfoot>
        </table>
      </div>
    </>
  )
}

function Reports() {
  const [inc, setInc] = useState(null); const [bs, setBs] = useState(null); const [msg, setMsg] = useState(null)
  const load = () => { api.income().then(r => setInc(r.data)); api.balanceSheet().then(r => setBs(r.data)) }
  useEffect(() => { load() }, [])
  const close = async () => { try { await api.closing(); setMsg({ ok: true, text: 'Đã kết chuyển 911→421.' }); load() } catch (e) { setMsg({ ok: false, text: e.message }) } }
  return (
    <>
      <div className="toolbar"><h1 style={{ margin: 0, flex: 1 }}>Báo cáo tài chính</h1><button className="btn sm" style={{ flex: 'none' }} onClick={close}>Kết chuyển cuối kỳ</button></div>
      <Flash msg={msg} />
      <div className="grid" style={{ gridTemplateColumns: '1fr 1fr' }}>
        {inc && <div className="card"><h2>Kết quả kinh doanh (B02)</h2>
          <table><tbody>
            <tr><td>Doanh thu (511)</td><td className="right">{fmtMoney(inc.revenue)}</td></tr>
            <tr><td>Giá vốn (632)</td><td className="right">({fmtMoney(inc.cogs)})</td></tr>
            <tr><td style={{ fontWeight: 600 }}>Lợi nhuận gộp</td><td className="right" style={{ fontWeight: 600 }}>{fmtMoney(inc.grossProfit)}</td></tr>
            <tr><td>DT tài chính</td><td className="right">{fmtMoney(inc.finRevenue)}</td></tr>
            <tr><td>CP tài chính</td><td className="right">({fmtMoney(inc.finExpense)})</td></tr>
            <tr><td>CP quản lý (642)</td><td className="right">({fmtMoney(inc.adminExpense)})</td></tr>
            <tr><td style={{ fontWeight: 700 }}>LỢI NHUẬN</td><td className="right" style={{ fontWeight: 700, color: inc.netProfit >= 0 ? 'var(--success)' : 'var(--danger)' }}>{fmtMoney(inc.netProfit)}</td></tr>
          </tbody></table></div>}
        {bs && <div className="card"><h2>Cân đối kế toán (B01)</h2>
          <div className="section-t">Tài sản</div><table><tbody>{bs.assets.map((a, i) => <tr key={i}><td>{a.code} {a.name}</td><td className="right">{fmtMoney(a.amount)}</td></tr>)}
            <tr><td style={{ fontWeight: 700 }}>Tổng TS</td><td className="right" style={{ fontWeight: 700 }}>{fmtMoney(bs.totalAssets)}</td></tr></tbody></table>
          <div className="section-t">Nợ phải trả + Vốn CSH</div><table><tbody>{[...bs.liabilities, ...bs.equity].map((a, i) => <tr key={i}><td>{a.code} {a.name}</td><td className="right">{fmtMoney(a.amount)}</td></tr>)}
            <tr><td style={{ fontWeight: 700 }}>Tổng NV</td><td className="right" style={{ fontWeight: 700, color: bs.totalLiab + bs.totalEquity === bs.totalAssets ? 'var(--success)' : 'var(--danger)' }}>{fmtMoney(bs.totalLiab + bs.totalEquity)}</td></tr></tbody></table></div>}
      </div>
    </>
  )
}

function Accounts() {
  const [rows, setRows] = useState([]); const [ledger, setLedger] = useState(null)
  useEffect(() => { api.accounts().then(r => setRows(r.data)) }, [])
  const openLedger = async (code) => { const r = await api.ledger(code); setLedger(r.data) }
  return (
    <>
      <h1>Hệ thống tài khoản</h1>
      <div className="card" style={{ padding: 0, overflow: 'auto' }}>
        <table><thead><tr><th>Mã</th><th>Tên tài khoản</th><th>Loại</th><th></th></tr></thead>
          <tbody>{rows.map(a => <tr key={a.code}><td>{a.code}</td><td>{a.name}</td><td className="muted">{a.type}</td>
            <td className="right"><button className="btn ghost sm" style={{ flex: 'none' }} onClick={() => openLedger(a.code)}>Sổ cái</button></td></tr>)}</tbody></table>
      </div>
      {ledger && <Modal title={`Sổ cái ${ledger.account.code} - ${ledger.account.name}`} onClose={() => setLedger(null)} wide>
        <table><thead><tr><th>Ngày</th><th>Số</th><th>Diễn giải</th><th className="right">Nợ</th><th className="right">Có</th><th className="right">Lũy kế</th></tr></thead>
          <tbody>{ledger.rows.map((r, i) => <tr key={i}><td>{fmtDate(r.date)}</td><td>{r.entryNo}</td><td>{r.description}</td><td className="right">{r.debit ? fmtMoney(r.debit) : ''}</td><td className="right">{r.credit ? fmtMoney(r.credit) : ''}</td><td className="right">{fmtMoney(r.running)}</td></tr>)}</tbody></table>
      </Modal>}
    </>
  )
}

export default function App() {
  return (
    <Routes>
      <Route path="/" element={<Layout />}>
        <Route index element={<Dashboard />} />
        <Route path="journal" element={<Journal />} />
        <Route path="trial" element={<Trial />} />
        <Route path="reports" element={<Reports />} />
        <Route path="accounts" element={<Accounts />} />
      </Route>
    </Routes>
  )
}
