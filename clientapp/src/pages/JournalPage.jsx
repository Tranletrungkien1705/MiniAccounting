import React, { useEffect, useState } from 'react'
import { useNavigate, useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Drawer, ENTRY_STATUS_VI, Flash, Icon, Modal, PaginationBar, downloadCsv } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

export function EntryDrawer({ id, onClose, onSelectAccount, onDownload, onChanged }) {
  const [e, setE] = useState(null)
  const [msg, setMsg] = useState(null)
  const [busy, setBusy] = useState(false)
  const [actor, setActor] = useState('chief_acc')

  const load = () => api.entry(id).then(r => setE(r.data)).catch(err => setMsg({ ok: false, text: err.message }))
  useEffect(() => { load() }, [id])

  const act = async (fn, successMsg) => {
    setBusy(true); setMsg(null)
    try {
      await fn()
      setMsg({ ok: true, text: successMsg })
      await load()
      onChanged?.()
    } catch (err) {
      setMsg({ ok: false, text: err.message })
    } finally {
      setBusy(false)
    }
  }

  if (!e) return <Drawer title="Đang tải chứng từ..." onClose={onClose}><p className="muted">Đang truy xuất chi tiết bút toán...</p></Drawer>
  const st = ENTRY_STATUS_VI[e.status] || { text: e.status || 'Posted', css: 'success' }

  return (
    <Drawer
      title={`Chứng từ ${e.entryNo}`}
      subtitle={`Ngày hạch toán ${fmtDate(e.date)} · ${e.refNo ? `Số CT: ${e.refNo}` : 'Ghi sổ nội bộ'} · Người lập: ${e.createdBy}`}
      onClose={onClose}
      footer={
        <>
          <span className={`badge ${st.css}`}>{st.text}</span>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => downloadCsv(`${e.entryNo}.csv`, ['TaiKhoan', 'No', 'Co', 'GhiChu'], e.lines.map(l => [l.accountCode, l.debit, l.credit, l.note || '']))}><Icon.Download /> Xuất CSV</button>
            <button type="button" className="btn sm" onClick={() => onDownload(() => api.exportVoucherPdf(e.id, e.entryNo))}><Icon.Download /> In Phiếu (.pdf)</button>
          </div>
        </>
      }
    >
      <Flash msg={msg} onClose={() => setMsg(null)} />
      <div className="dl">
        <div className="dl-item"><span className="k">Số bút toán</span><span className="v mono">{e.entryNo}</span></div>
        <div className="dl-item"><span className="k">Trạng thái</span><span className="v"><span className={`badge ${st.css}`}>{st.text}</span></span></div>
        <div className="dl-item"><span className="k">Người lập / Duyệt</span><span className="v">{e.createdBy} / {e.approvedBy || '—'}</span></div>
        <div className="dl-item"><span className="k">Tổng phát sinh</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(e.totalDebit)}</span></div>
      </div>

      <div className="dl-item" style={{ marginBottom: 14 }}>
        <span className="k">Diễn giải nghiệp vụ</span>
        <span className="v">{e.description || '—'}</span>
      </div>

      {/* Quy trình Phê duyệt & Đảo chứng từ */}
      <div className="filter-bar" style={{ marginBottom: 14 }}>
        <div className="f-item" style={{ maxWidth: 200 }}>
          <label>Vai trò thao tác (Duyệt chứng từ 2 người)</label>
          <select value={actor} onChange={ev => setActor(ev.target.value)}>
            <option value="chief_acc">Kế toán trưởng (chief_acc)</option>
            <option value="director">Giám đốc (director)</option>
            <option value="general_acc">Kế toán viên (general_acc)</option>
          </select>
        </div>
        <div className="row">
          {e.status === 'Draft' && (
            <button type="button" className="btn ghost sm" disabled={busy} onClick={() => act(() => api.submitEntry(e.id, actor), 'Đã trình duyệt chứng từ.')}>Trình duyệt</button>
          )}
          {(e.status === 'Draft' || e.status === 'PendingApproval') && (
            <>
              <button type="button" className="btn success sm" disabled={busy} onClick={() => act(() => api.approveEntry(e.id, actor), 'Đã phê duyệt & ghi sổ (Posted).')}>Phê duyệt &amp; Ghi sổ</button>
              {e.status === 'PendingApproval' && (
                <button type="button" className="btn warning sm" disabled={busy} onClick={() => act(() => api.rejectEntry(e.id, actor, 'Cần bổ sung chứng từ gốc'), 'Đã trả lại nháp.')}>Trả lại</button>
              )}
            </>
          )}
          {e.status === 'Posted' && (
            <button type="button" className="btn danger sm" disabled={busy} onClick={() => act(() => api.reverseEntry(e.id, actor, 'Lập bút toán đảo điều chỉnh sai sót'), 'Đã lập bút toán đảo cân ngược thành công.')}>Lập Bút toán Đảo (Reverse)</button>
          )}
        </div>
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

export function LedgerDrawer({ code, onClose }) {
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
          <span className="muted">Chuẩn phân hệ kế toán TT133/TT200</span>
          <button type="button" className="btn ghost sm" onClick={() => downloadCsv(`socai-${ledger.account.code}.csv`, ['Ngay', 'SoBT', 'DienGiai', 'No', 'Co', 'LuyKe'], ledger.rows.map(r => [fmtDate(r.date), r.entryNo, r.description, r.debit, r.credit, r.running]))}><Icon.Download /> Xuất Sổ cái CSV</button>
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

export function EntryForm({ onClose, onSaved }) {
  const [accounts, setAccounts] = useState([])
  const [date, setDate] = useState(new Date().toISOString().slice(0, 10))
  const [desc, setDesc] = useState('')
  const [refNo, setRefNo] = useState('')
  const [saveAsDraft, setSaveAsDraft] = useState(true)
  const [submitForApproval, setSubmitForApproval] = useState(true)
  const [lines, setLines] = useState([{ accountCode: '111', debit: 0, credit: 0, note: '' }, { accountCode: '511', debit: 0, credit: 0, note: '' }])
  const [err, setErr] = useState('')
  const [saving, setSaving] = useState(false)

  useEffect(() => { api.accounts().then(r => setAccounts(r.data || [])) }, [])
  const setLine = (i, k, v) => setLines(lines.map((l, j) => j === i ? { ...l, [k]: v } : l))
  const totalD = lines.reduce((s, l) => s + (Number(l.debit) || 0), 0)
  const totalC = lines.reduce((s, l) => s + (Number(l.credit) || 0), 0)

  const save = async () => {
    setErr(''); setSaving(true)
    try {
      const payload = {
        date,
        description: desc || 'Bút toán tổng hợp',
        refNo,
        createdBy: 'general_acc',
        saveAsDraft,
        submitForApproval: saveAsDraft && submitForApproval,
        lines: lines.filter(l => l.accountCode).map(l => ({ accountCode: l.accountCode, debit: Number(l.debit) || 0, credit: Number(l.credit) || 0, note: l.note }))
      }
      await api.post(payload)
      onSaved(saveAsDraft
        ? (submitForApproval ? 'Đã lập chứng từ nháp & trình duyệt (PendingApproval).' : 'Đã lưu chứng từ nháp (Draft).')
        : 'Đã ghi sổ bút toán cân đối (Posted) thành công.')
    } catch (e) { setErr(e.message) } finally { setSaving(false) }
  }

  return (
    <Modal title="Ghi bút toán tổng hợp (Kiểm soát Nợ = Có & Khóa kỳ)" onClose={onClose} wide>
      {err && <Flash msg={{ ok: false, text: err }} />}
      <div className="row" style={{ marginBottom: 12 }}>
        <div style={{ flex: 2 }}><label>Diễn giải nghiệp vụ *</label><input placeholder="VD: Chi tiền văn phòng phẩm tháng 12" value={desc} onChange={e => setDesc(e.target.value)} /></div>
        <div style={{ flex: 1 }}><label>Ngày hạch toán</label><input type="date" value={date} onChange={e => setDate(e.target.value)} /></div>
        <div style={{ flex: 1 }}><label>Số chứng từ gốc</label><input placeholder="VD: PC-2026-01" value={refNo} onChange={e => setRefNo(e.target.value)} /></div>
      </div>
      <div className="table-wrap">
        <table>
          <thead><tr><th>Tài khoản</th><th style={{ width: 135 }}>Phát sinh Nợ</th><th style={{ width: 135 }}>Phát sinh Có</th><th>Ghi chú</th><th style={{ width: 44 }}></th></tr></thead>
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
                <td><input value={l.note || ''} onChange={e => setLine(i, 'note', e.target.value)} placeholder="Diễn giải dòng" /></td>
                <td className="center">{lines.length > 2 && <button type="button" className="btn gray xs" onClick={() => setLines(lines.filter((_, j) => j !== i))}>×</button>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="row" style={{ marginTop: 12, justifyContent: 'space-between' }}>
        <button type="button" className="btn ghost sm" onClick={() => setLines([...lines, { accountCode: '', debit: 0, credit: 0, note: '' }])}>+ Thêm dòng định khoản</button>
        <div className="tnum" style={{ fontWeight: 700, color: totalD === totalC && totalD > 0 ? 'var(--ok)' : 'var(--err)' }}>
          Nợ: {fmtMoney(totalD)} / Có: {fmtMoney(totalC)}
        </div>
      </div>
      <div className="filter-bar" style={{ marginTop: 12, marginBottom: 0 }}>
        <label style={{ display: 'flex', alignItems: 'center', gap: 6, margin: 0 }}>
          <input type="checkbox" style={{ width: 'auto' }} checked={saveAsDraft} onChange={e => setSaveAsDraft(e.target.checked)} />
          Lưu nháp để duyệt chứng từ 2 người
        </label>
        {saveAsDraft && (
          <label style={{ display: 'flex', alignItems: 'center', gap: 6, margin: 0 }}>
            <input type="checkbox" style={{ width: 'auto' }} checked={submitForApproval} onChange={e => setSubmitForApproval(e.target.checked)} />
            Trình Kế toán trưởng duyệt ngay
          </label>
        )}
      </div>
      <div style={{ marginTop: 16, display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
        <button type="button" className="btn gray sm" onClick={onClose}>Hủy</button>
        <button type="button" className="btn sm" onClick={save} disabled={saving || totalD !== totalC || totalD === 0}>
          {saving ? 'Đang xử lý...' : saveAsDraft ? 'Lưu chứng từ nháp' : 'Ghi sổ ngay (Posted)'}
        </button>
      </div>
    </Modal>
  )
}

export function SaleForm({ onClose, onSaved }) {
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
        <button type="button" className="btn gray sm" onClick={onClose}>Hủy</button>
        <button type="button" className="btn sm" onClick={save} disabled={saving}>{saving ? 'Đang hạch toán...' : 'Ghi doanh thu'}</button>
      </div>
    </Modal>
  )
}

export function JournalPage({ refreshKey, onOpenEntry, onOpenSale, onOpenNewEntry, onDownload }) {
  const nav = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [q, setQ] = useState('')
  const [status, setStatus] = useState(searchParams.get('status') || '')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [err, setErr] = useState('')

  useEffect(() => {
    const s = searchParams.get('status') || ''
    setStatus(s)
    setPage(1)
  }, [searchParams])

  const pickStatus = (nextStatus) => {
    setStatus(nextStatus)
    setPage(1)
    if (nextStatus) setSearchParams({ status: nextStatus })
    else setSearchParams({})
  }

  const load = () => {
    api.entriesPaged({ from, to, status, search: q, page, pageSize })
      .then(r => { setPaged(r.data); setErr('') })
      .catch(e => setErr(e.message))
  }
  useEffect(() => { load() }, [refreshKey, page, pageSize, status, from, to])

  const exportJournal = async (kind) => {
    const r = await api.entriesPaged({ from, to, status, search: q, page: 1, pageSize: 500 })
    const rows = (r.data?.items || []).map(e => [
      e.entryNo,
      fmtDate(e.date),
      ENTRY_STATUS_VI[e.status]?.text || e.status || 'Đã ghi sổ',
      e.description,
      e.refNo || '—',
      e.lines,
      Number(e.totalDebit || 0)
    ])
    return api.exportCurrentTable(
      kind,
      'Sổ Nhật ký chung & Chứng từ Kế toán',
      ['Số BT', 'Ngày HT', 'Trạng thái', 'Diễn giải nghiệp vụ', 'Chứng từ gốc', 'Số dòng', 'Phát sinh Nợ/Có'],
      rows,
      'so-nhat-ky-chung'
    )
  }

  useVinaPageExport({
    title: 'Sổ Nhật ký chung & Chứng từ Kế toán',
    onExportExcel: () => exportJournal('xlsx'),
    onExportPdf: () => exportJournal('pdf')
  }, [from, to, status, q])

  return (
    <div className="card" style={{ padding: 0 }}>
      <div className="card-header" style={{ padding: '16px 20px 12px', marginBottom: 0 }}>
        <div>
          <h2 className="card-title">Sổ Nhật ký chung &amp; Phê duyệt Chứng từ (Draft → Posted → Reversed)</h2>
          <div className="muted">Tổng cộng {paged.total} chứng từ · Nhấn vào dòng để xem chi tiết, duyệt hoặc lập bút toán đảo</div>
        </div>
        <div className="row">
          <button type="button" className="btn ghost sm" onClick={onOpenSale}>+ Ghi doanh thu</button>
          <button type="button" className="btn sm" onClick={() => (onOpenNewEntry ? onOpenNewEntry() : nav('/journal/new'))}><Icon.Plus /> Lập chứng từ</button>
        </div>
      </div>

      {err && <div style={{ padding: '12px 20px 0' }}><Flash msg={{ ok: false, text: err }} /></div>}

      <div style={{ padding: '12px 20px' }}>
        <div className="tabs" style={{ marginBottom: 10 }}>
          {[
            { k: '', label: 'Tất cả chứng từ' },
            { k: 'Draft', label: '1. Nháp (Draft)' },
            { k: 'PendingApproval', label: '2. Chờ Kế toán trưởng duyệt' },
            { k: 'Posted', label: '3. Đã ghi Sổ cái (Posted)' },
            { k: 'Reversed', label: '4. Đã đảo điều chỉnh' }
          ].map(t => (
            <button key={t.k || 'all'} type="button" className={`tab-btn ${status === t.k ? 'active' : ''}`} onClick={() => pickStatus(t.k)}>
              {t.label}
            </button>
          ))}
        </div>
        <div className="filter-bar" style={{ marginBottom: 0 }}>
          <div className="f-item" style={{ flex: 2 }}>
            <label>Tìm số BT / Diễn giải / Chứng từ</label>
            <input placeholder="Nhập từ khóa..." value={q} onChange={e => { setQ(e.target.value); setPage(1) }} />
          </div>
          <div className="f-item">
            <label>Trạng thái chứng từ</label>
            <select value={status} onChange={e => pickStatus(e.target.value)}>
              <option value="">— Tất cả —</option>
              <option value="Draft">Nháp (Draft)</option>
              <option value="PendingApproval">Chờ duyệt (PendingApproval)</option>
              <option value="Posted">Đã ghi sổ (Posted)</option>
              <option value="Reversed">Đã đảo (Reversed)</option>
            </select>
          </div>
          <div className="f-item">
            <label>Từ ngày</label>
            <input type="date" value={from} onChange={e => { setFrom(e.target.value); setPage(1) }} />
          </div>
          <div className="f-item">
            <label>Đến ngày</label>
            <input type="date" value={to} onChange={e => { setTo(e.target.value); setPage(1) }} />
          </div>
          <button type="button" className="btn sm" onClick={() => { setPage(1); load() }}>Tìm kiếm</button>
        </div>
      </div>

      <div className="table-wrap" data-no-row-detail="true" style={{ borderLeft: 'none', borderRight: 'none', borderRadius: 0 }}>
        <table>
          <thead>
            <tr><th>Số BT</th><th>Ngày</th><th>Trạng thái</th><th>Diễn giải nghiệp vụ</th><th>Chứng từ gốc</th><th className="center">Dòng</th><th className="right">Phát sinh Nợ/Có</th><th className="right">Thao tác</th></tr>
          </thead>
          <tbody>
            {paged.items.map(e => {
              const st = ENTRY_STATUS_VI[e.status] || { text: e.status || 'Posted', css: 'success' }
              const goDetail = () => {
                window.getSelection?.()?.removeAllRanges()
                if (onOpenEntry) onOpenEntry(e.id)
                else nav(`/journal/${e.id}`)
              }
              return (
                <tr key={e.id} className="clickable" onClick={goDetail} onDoubleClick={goDetail}>
                  <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{e.entryNo}</td>
                  <td>{fmtDate(e.date)}</td>
                  <td><span className={`badge ${st.css}`}>{st.text}</span></td>
                  <td>{e.description}</td>
                  <td className="mono muted">{e.refNo || '—'}</td>
                  <td className="center"><span className="badge secondary">{e.lines}</span></td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(e.totalDebit)}</td>
                  <td className="right" onClick={ev => ev.stopPropagation()}>
                    <div className="row" style={{ justifyContent: 'flex-end' }}>
                      <button type="button" className="btn ghost xs" onClick={goDetail}>Chi tiết →</button>
                      <button type="button" className="btn ghost xs" onClick={() => onDownload(() => api.exportVoucherPdf(e.id, e.entryNo))}><Icon.Download /> In Phiếu (.pdf)</button>
                    </div>
                  </td>
                </tr>
              )
            })}
            {paged.items.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Không tìm thấy bút toán phù hợp.</td></tr>}
          </tbody>
        </table>
      </div>
      <PaginationBar page={paged.page} pageSize={pageSize} total={paged.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
    </div>
  )
}
