import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney, todayIso } from '../api'
import { ENTRY_STATUS_VI, Flash, Icon } from '../components/UiKit'
import { openVinaPdfPreview } from '../vinacore-ui/components/VinaTopbarHub'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

const EMPTY_LINE = () => ({
  accountCode: '',
  debit: 0,
  credit: 0,
  partnerId: '',
  costCenterId: '',
  bankAccountId: '',
  taxCode: '',
  currencyCode: 'VND',
  exchangeRate: 1,
  dueDate: '',
  note: ''
})

const ENTRY_TYPES = [
  { value: 'Standard', label: 'Bút toán tổng hợp (Standard)' },
  { value: 'Sale', label: 'Doanh thu bán hàng (Sale)' },
  { value: 'Purchase', label: 'Mua hàng / Chi phí (Purchase)' },
  { value: 'Payment', label: 'Thu / Chi công nợ (Payment)' },
  { value: 'Adjustment', label: 'Điều chỉnh cuối kỳ (Adjustment)' },
  { value: 'VatDeduction', label: 'Khấu trừ thuế GTGT (VatDeduction)' },
  { value: 'Depreciation', label: 'Khấu hao TSCĐ (Depreciation)' },
  { value: 'FxRevaluation', label: 'Đánh giá tỷ giá TK 413 (FxRevaluation)' },
  { value: 'Closing', label: 'Kết chuyển 911 (Closing)' }
]

export function JournalDetailPage({ onChanged }) {
  const { id } = useParams()
  const nav = useNavigate()
  const isNew = !id || id === 'new'

  const [tab, setTab] = useState('lines') // lines | links | approval | audit
  const [entry, setEntry] = useState(null)
  const [loading, setLoading] = useState(!isNew)
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState(null)

  // Master data lookups for 15-field dimensions
  const [accounts, setAccounts] = useState([])
  const [partners, setPartners] = useState([])
  const [costCenters, setCostCenters] = useState([])
  const [bankAccounts, setBankAccounts] = useState([])
  const [taxCodes, setTaxCodes] = useState([])
  const [currencies, setCurrencies] = useState([])
  const [periods, setPeriods] = useState([])
  const [fallbackAudits, setFallbackAudits] = useState([])

  // Approval / Reversal controls
  const [actor, setActor] = useState('chief_acc')
  const [actionReason, setActionReason] = useState('')

  // Creation form state (/journal/new)
  const [form, setForm] = useState({
    date: todayIso(),
    entryType: 'Standard',
    refNo: '',
    createdBy: 'general_acc',
    description: ''
  })
  const [draftLines, setDraftLines] = useState([
    { ...EMPTY_LINE(), accountCode: '642', debit: '', note: '' },
    { ...EMPTY_LINE(), accountCode: '112', credit: '', note: '' }
  ])

  const lookupFailed = (e) => setMsg({ ok: false, text: `Chưa tải đủ danh mục: ${e.message}` })
  useEffect(() => {
    Promise.all([
      api.accounts().then(r => setAccounts(r.data || [])).catch(lookupFailed),
      api.partners({ page: 1, pageSize: 500 }).then(r => setPartners(r.data?.items || [])).catch(lookupFailed),
      api.costCenters({ page: 1, pageSize: 500 }).then(r => setCostCenters(r.data?.items || [])).catch(lookupFailed),
      api.bankAccounts({ page: 1, pageSize: 500 }).then(r => setBankAccounts(r.data?.items || [])).catch(lookupFailed),
      api.taxCodes({ page: 1, pageSize: 500 }).then(r => setTaxCodes(r.data?.items || [])).catch(lookupFailed),
      api.currencies({ page: 1, pageSize: 500 }).then(r => setCurrencies(r.data?.items || [])).catch(lookupFailed),
      api.fiscalPeriods({ page: 1, pageSize: 500 }).then(r => setPeriods(r.data?.items || [])).catch(lookupFailed)
    ])
  }, [])

  const loadEntry = useCallback(async () => {
    if (isNew) {
      setEntry(null)
      setLoading(false)
      return
    }
    setLoading(true)
    try {
      const r = await api.entry(Number(id))
      setEntry(r.data)
      setMsg(prev => (prev && !prev.ok ? null : prev))
      if (!r.data?.audits || r.data.audits.length === 0) {
        api.auditLogs(100)
          .then(ar => {
            const list = ar.data || []
            const no = r.data?.entryNo || ''
            const sid = String(r.data?.id || '')
            setFallbackAudits(list.filter(a => a.entityId === no || a.entityId === sid || (no && (a.details || '').includes(no))))
          })
          .catch(() => {})
      } else {
        setFallbackAudits([])
      }
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không tải được chi tiết chứng từ.' })
      setEntry(null)
    } finally {
      setLoading(false)
    }
  }, [id, isNew])

  useEffect(() => {
    loadEntry()
  }, [loadEntry])

  const accMap = useMemo(() => Object.fromEntries(accounts.map(a => [a.code, a])), [accounts])
  const partnerMap = useMemo(() => Object.fromEntries(partners.map(p => [p.id, p])), [partners])
  const ccMap = useMemo(() => Object.fromEntries(costCenters.map(c => [c.id, c])), [costCenters])
  const bankMap = useMemo(() => Object.fromEntries(bankAccounts.map(b => [b.id, b])), [bankAccounts])

  const matchedPeriodForNew = useMemo(() => {
    if (!form.date) return null
    const d = new Date(form.date)
    return periods.find(p => new Date(p.startDate) <= d && new Date(p.endDate) >= d) || null
  }, [form.date, periods])

  const activeLines = isNew ? draftLines : (entry?.lines || [])
  const totalDebit = useMemo(() => activeLines.reduce((s, l) => s + (Number(l.debit) || 0), 0), [activeLines])
  const totalCredit = useMemo(() => activeLines.reduce((s, l) => s + (Number(l.credit) || 0), 0), [activeLines])
  const balanceDelta = totalDebit - totalCredit
  const isBalanced = balanceDelta === 0 && totalDebit > 0

  const exportLinesExcel = useCallback(() => {
    if (!entry) return Promise.resolve()
    const rows = (entry.lines || []).map((l, idx) => [
      idx + 1,
      l.accountCode,
      accMap[l.accountCode]?.name || '',
      Number(l.debit || 0),
      Number(l.credit || 0),
      l.partnerId ? (partnerMap[l.partnerId]?.partnerCode || `#${l.partnerId}`) : '—',
      l.costCenterId ? (ccMap[l.costCenterId]?.code || `#${l.costCenterId}`) : '—',
      l.bankAccountId ? (bankMap[l.bankAccountId]?.code || `#${l.bankAccountId}`) : '—',
      l.taxCode || '—',
      l.currencyCode || 'VND',
      Number(l.exchangeRate || 1),
      l.dueDate ? fmtDate(l.dueDate) : '—',
      l.note || ''
    ])
    return api.exportCurrentTable(
      'xlsx',
      `Chứng từ ghi sổ ${entry.entryNo}`,
      ['STT', 'Mã TK', 'Tên TK', 'Phát sinh Nợ', 'Phát sinh Có', 'Đối tác', 'TT Chi phí', 'TK Ngân hàng', 'Mã thuế', 'Tiền tệ', 'Tỷ giá', 'Hạn TT', 'Ghi chú'],
      rows,
      `chung-tu-${entry.entryNo}`
    )
  }, [entry, accMap, partnerMap, ccMap, bankMap])

  const openVoucherPrintPreview = useCallback(async () => {
    if (!entry) return
    setBusy(true)
    try {
      const { blob, filename } = await api.fetchVoucherPdfBlob(entry.id)
      openVinaPdfPreview(
        blob,
        `Phiếu Kế toán / Chứng từ ghi sổ ${entry.entryNo}`,
        filename || `${entry.entryNo}.pdf`,
        { onDownload: () => api.exportVoucherPdf(entry.id, entry.entryNo) }
      )
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không thể tạo bản xem trước PDF A4.' })
    } finally {
      setBusy(false)
    }
  }, [entry])

  useVinaPageExport(
    entry
      ? {
          title: `Chứng từ ghi sổ ${entry.entryNo}`,
          onExportExcel: exportLinesExcel,
          onExportPdf: openVoucherPrintPreview
        }
      : null,
    [entry, exportLinesExcel, openVoucherPrintPreview]
  )

  const updateLine = (idx, key, val) => {
    setDraftLines(prev =>
      prev.map((l, i) => {
        if (i !== idx) return l
        const next = { ...l, [key]: val }
        if (key === 'currencyCode') {
          const found = currencies.find(c => c.currencyCode === val)
          if (found) next.exchangeRate = found.closingRate || found.bookRate || 1
          else if (val === 'VND') next.exchangeRate = 1
        }
        return next
      })
    )
  }

  const autoBalanceLastRow = () => {
    if (draftLines.length < 2 || balanceDelta === 0) return
    const lastIdx = draftLines.length - 1
    setDraftLines(prev =>
      prev.map((l, i) => {
        if (i !== lastIdx) return l
        if (balanceDelta > 0) return { ...l, credit: (Number(l.credit) || 0) + balanceDelta }
        return { ...l, debit: (Number(l.debit) || 0) + Math.abs(balanceDelta) }
      })
    )
  }

  const handleSaveNew = async (mode) => {
    if (draftLines.some(l => l.currencyCode && l.currencyCode !== 'VND' && !(Number(l.exchangeRate) > 0))) {
      setMsg({ ok: false, text: 'Dòng ngoại tệ cần tỷ giá lớn hơn 0.' })
      return
    }
    setBusy(true)
    setMsg(null)
    try {
      const payload = {
        date: form.date,
        entryType: form.entryType,
        description: form.description.trim() || 'Bút toán tổng hợp đa chiều',
        refNo: form.refNo.trim() || null,
        createdBy: form.createdBy.trim() || 'general_acc',
        saveAsDraft: mode !== 'post',
        submitForApproval: mode === 'submit',
        lines: draftLines
          .filter(l => l.accountCode && ((Number(l.debit) || 0) > 0 || (Number(l.credit) || 0) > 0))
          .map(l => ({
            accountCode: l.accountCode,
            debit: Number(l.debit) || 0,
            credit: Number(l.credit) || 0,
            partnerId: l.partnerId ? Number(l.partnerId) : null,
            costCenterId: l.costCenterId ? Number(l.costCenterId) : null,
            bankAccountId: l.bankAccountId ? Number(l.bankAccountId) : null,
            taxCode: l.taxCode || null,
            currencyCode: l.currencyCode || 'VND',
            exchangeRate: Number(l.exchangeRate) || 1, // VND để trống tỷ giá là 1; ngoại tệ đã chặn ở trên
            dueDate: l.dueDate || null,
            note: l.note || null
          }))
      }
      const res = await api.post(payload)
      onChanged?.()
      const newId = res.data?.id
      if (newId) {
        nav(`/journal/${newId}`, { replace: true })
        setMsg({
          ok: true,
          text:
            mode === 'post'
              ? 'Đã ghi sổ bút toán cân đối (Posted) thành công.'
              : mode === 'submit'
                ? 'Đã lập chứng từ nháp & trình duyệt (PendingApproval).'
                : 'Đã lưu chứng từ nháp (Draft).'
        })
      } else {
        nav('/journal')
      }
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không thể lưu bút toán.' })
    } finally {
      setBusy(false)
    }
  }

  const runWorkflowAction = async (fn, successMsg, redirectToNewId = false) => {
    setBusy(true)
    setMsg(null)
    try {
      const res = await fn()
      onChanged?.()
      if (redirectToNewId && res?.data?.reversalId) {
        setMsg({ ok: true, text: `${successMsg} (Mã bút toán đảo: ${res.data.reversalEntryNo})` })
      } else {
        setMsg({ ok: true, text: successMsg })
      }
      setActionReason('')
      await loadEntry()
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Thao tác chứng từ thất bại.' })
    } finally {
      setBusy(false)
    }
  }

  if (!isNew && loading) {
    return (
      <div className="card">
        <div className="muted">Đang tải không gian làm việc chứng từ kế toán #{id}...</div>
      </div>
    )
  }

  if (!isNew && !entry) {
    return (
      <div className="card">
        <Flash msg={msg || { ok: false, text: `Không tìm thấy chứng từ #${id}.` }} />
        <button type="button" className="btn ghost sm" onClick={() => nav('/journal')}>← Quay lại Sổ Nhật ký Chung</button>
      </div>
    )
  }

  const st = isNew
    ? { text: 'Soạn thảo mới', css: 'info' }
    : ENTRY_STATUS_VI[entry.status] || { text: entry.status || 'Posted', css: 'success' }

  const activePeriod = isNew ? matchedPeriodForNew : entry?.fiscalPeriod
  const auditRows = entry?.audits?.length ? entry.audits : fallbackAudits

  const referencedPartnerIds = Array.from(new Set(activeLines.map(l => l.partnerId).filter(Boolean)))
  const referencedBankIds = Array.from(new Set(activeLines.map(l => l.bankAccountId).filter(Boolean)))

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      {/* Breadcrumb + Action Bar */}
      <div className="card" style={{ marginBottom: 0 }}>
        <div className="row" style={{ justifyContent: 'space-between', marginBottom: 12 }}>
          <div className="row" style={{ gap: 10 }}>
            <button type="button" className="btn ghost sm" onClick={() => nav('/journal')}>
              ← Quay lại danh sách
            </button>
            <span className="muted">
              <Link to="/journal" style={{ color: 'var(--brand)', textDecoration: 'none', fontWeight: 600 }}>Sổ Nhật ký Chung</Link>
              {' / '}
              <strong style={{ color: 'var(--text)' }}>{isNew ? 'Lập Định khoản Đa chiều mới' : entry.entryNo}</strong>
            </span>
          </div>
          <div className="row">
            {isNew ? (
              <>
                <button type="button" className="btn ghost sm" disabled={busy || !isBalanced} onClick={() => handleSaveNew('draft')}>
                  Lưu Nháp (Draft)
                </button>
                <button type="button" className="btn warning sm" disabled={busy || !isBalanced} onClick={() => handleSaveNew('submit')}>
                  Lưu &amp; Trình duyệt
                </button>
                <button type="button" className="btn success sm" disabled={busy || !isBalanced} onClick={() => handleSaveNew('post')}>
                  Ghi sổ ngay (Posted)
                </button>
              </>
            ) : (
              <>
                {entry.status === 'Draft' && (
                  <button
                    type="button"
                    className="btn ghost sm"
                    disabled={busy}
                    onClick={() => runWorkflowAction(() => api.submitEntry(entry.id, actor), 'Đã trình duyệt chứng từ lên Kế toán trưởng.')}
                  >
                    Trình duyệt
                  </button>
                )}
                {(entry.status === 'Draft' || entry.status === 'PendingApproval') && (
                  <button
                    type="button"
                    className="btn success sm"
                    disabled={busy}
                    onClick={() => runWorkflowAction(() => api.approveEntry(entry.id, actor), 'Đã phê duyệt & ghi Sổ cái (Posted).')}
                  >
                    Ghi sổ / Phê duyệt
                  </button>
                )}
                {entry.status === 'Posted' && (
                  <button
                    type="button"
                    className="btn danger sm"
                    disabled={busy}
                    onClick={() => runWorkflowAction(() => api.reverseEntry(entry.id, actor, actionReason || 'Đảo sổ điều chỉnh nghiệp vụ'), 'Đã lập bút toán đảo cân ngược thành công.', true)}
                  >
                    Đảo sổ (Reverse)
                  </button>
                )}
                <button type="button" className="btn sm" disabled={busy} onClick={openVoucherPrintPreview}>
                  <Icon.Download /> In Chứng từ A4
                </button>
                <button type="button" className="btn ghost sm" disabled={busy} onClick={exportLinesExcel}>
                  <Icon.Download /> Xuất Excel
                </button>
              </>
            )}
          </div>
        </div>

        <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', alignItems: 'flex-start', gap: 12 }}>
          <div>
            <h1 style={{ margin: 0, fontSize: 20, fontWeight: 800, display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
              <span className="mono" style={{ color: 'var(--brand)' }}>{isNew ? 'CHỨNG TỪ GHI SỔ MỚI' : entry.entryNo}</span>
              <span className={`badge ${st.css}`}>{st.text}</span>
              <span className="badge secondary">{isNew ? form.entryType : entry.entryType}</span>
            </h1>
            <div className="muted" style={{ marginTop: 4 }}>
              {isNew
                ? 'Hạch toán định khoản kép đa chiều (15 trường: TK, Nợ/Có, Đối tác, TT Chi phí, Ngân hàng, Thuế, Ngoại tệ, Tỷ giá, Hạn thanh toán)'
                : `${entry.description || '—'} · Ngày HT: ${fmtDate(entry.date)} · Số CT gốc: ${entry.refNo || 'Nội bộ'} · Người lập: ${entry.createdBy}`}
            </div>
          </div>
          {!isNew && (
            <button type="button" className="btn ghost sm" onClick={() => nav('/journal/new')}>
              <Icon.Plus /> Lập chứng từ khác
            </button>
          )}
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {/* 4 KPI Cards */}
      <div className="kpi-grid" style={{ marginBottom: 0 }}>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng phát sinh Nợ</span><span className="kpi-icon"><Icon.Journal /></span></div>
          <div className="kpi-val tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(totalDebit)}</div>
          <div className="kpi-sub"><span>{activeLines.filter(l => Number(l.debit) > 0).length} dòng ghi Nợ</span><span className="badge primary">Debit</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng phát sinh Có</span><span className="kpi-icon"><Icon.Ledger /></span></div>
          <div className="kpi-val tnum">{fmtMoney(totalCredit)}</div>
          <div className="kpi-sub"><span>{activeLines.filter(l => Number(l.credit) > 0).length} dòng ghi Có</span><span className="badge secondary">Credit</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Cân đối Nợ – Có</span><span className="kpi-icon"><Icon.Chart /></span></div>
          <div className="kpi-val tnum" style={{ color: isBalanced ? 'var(--ok)' : 'var(--err)' }}>
            {isBalanced ? '0đ (Cân)' : fmtMoney(Math.abs(balanceDelta))}
          </div>
          <div className="kpi-sub">
            <span>{isBalanced ? 'Khớp nguyên tắc kế toán kép' : balanceDelta > 0 ? 'Thiếu bên Có' : 'Thiếu bên Nợ'}</span>
            <span className={`badge ${isBalanced ? 'success' : 'danger'}`}>{isBalanced ? 'Đạt 100%' : 'Chưa cân'}</span>
          </div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Kỳ kế toán &amp; Trạng thái</span><span className="kpi-icon"><Icon.List /></span></div>
          <div className="kpi-val" style={{ fontSize: 18 }}>
            {activePeriod ? activePeriod.periodCode : (isNew ? form.date.slice(0, 7) : fmtDate(entry.date))}
          </div>
          <div className="kpi-sub">
            <span>{activePeriod ? `${activePeriod.periodName} (${activePeriod.status})` : 'Chưa gắn kỳ khóa sổ'}</span>
            <span className={`badge ${st.css}`}>{st.text}</span>
          </div>
        </div>
      </div>

      {/* Main 4-Tab Workspace */}
      <div className="card" style={{ marginBottom: 0 }}>
        <div className="tabs">
          <button type="button" className={`tab-btn ${tab === 'lines' ? 'active' : ''}`} onClick={() => setTab('lines')}>
            1. Định khoản Đa chiều (15 trường)
          </button>
          <button type="button" className={`tab-btn ${tab === 'links' ? 'active' : ''}`} onClick={() => setTab('links')}>
            2. Chứng từ gốc &amp; Liên kết (AR/AP/Bank/KH)
          </button>
          <button type="button" className={`tab-btn ${tab === 'approval' ? 'active' : ''}`} onClick={() => setTab('approval')}>
            3. Phê duyệt 2 lớp &amp; Đảo sổ
          </button>
          <button type="button" className={`tab-btn ${tab === 'audit' ? 'active' : ''}`} onClick={() => setTab('audit')}>
            4. Nhật ký Kiểm toán (Audit Log{!isNew ? ` · ${auditRows.length}` : ''})
          </button>
        </div>

        {/* TAB 1: Multi-Dimensional 15-field Journal Lines */}
        {tab === 'lines' && (
          <div>
            {isNew ? (
              <>
                <div className="filter-bar">
                  <div className="f-item" style={{ flex: 2, minWidth: 240 }}>
                    <label>Diễn giải nghiệp vụ *</label>
                    <input
                      value={form.description}
                      onChange={e => setForm({ ...form, description: e.target.value })}
                      placeholder="VD: Thanh toán phí quảng cáo TikTok Ads tháng 12..."
                    />
                  </div>
                  <div className="f-item">
                    <label>Ngày hạch toán *</label>
                    <input type="date" value={form.date} onChange={e => setForm({ ...form, date: e.target.value })} />
                  </div>
                  <div className="f-item">
                    <label>Số chứng từ gốc (RefNo)</label>
                    <input value={form.refNo} onChange={e => setForm({ ...form, refNo: e.target.value })} placeholder="VD: PC-2026-018" />
                  </div>
                  <div className="f-item">
                    <label>Loại bút toán</label>
                    <select value={form.entryType} onChange={e => setForm({ ...form, entryType: e.target.value })}>
                      {ENTRY_TYPES.map(t => <option key={t.value} value={t.value}>{t.label}</option>)}
                    </select>
                  </div>
                  <div className="f-item">
                    <label>Người lập (Maker)</label>
                    <select value={form.createdBy} onChange={e => setForm({ ...form, createdBy: e.target.value })}>
                      <option value="general_acc">Kế toán viên (general_acc)</option>
                      <option value="arap_acc">Kế toán công nợ (arap_acc)</option>
                      <option value="cashier">Thủ quỹ (cashier)</option>
                      <option value="tax_acc">Kế toán thuế (tax_acc)</option>
                    </select>
                  </div>
                </div>

                <div className="section-h">
                  <span>Lưới định khoản đa chiều ({draftLines.length} dòng · đầy đủ 15 thuộc tính JournalLine)</span>
                  <div className="row">
                    {!isBalanced && balanceDelta !== 0 && (
                      <button type="button" className="btn ghost xs" onClick={autoBalanceLastRow}>
                        Tự động cân dòng cuối ({fmtMoney(Math.abs(balanceDelta))})
                      </button>
                    )}
                    <button type="button" className="btn ghost xs" onClick={() => setDraftLines(prev => [...prev, EMPTY_LINE()])}>
                      <Icon.Plus /> Thêm dòng định khoản
                    </button>
                  </div>
                </div>

                <div className="table-wrap" data-no-row-detail="true">
                  <table>
                    <thead>
                      <tr>
                        <th style={{ width: '14%' }}>Tài khoản *</th>
                        <th style={{ width: '9%' }} className="right">Phát sinh Nợ</th>
                        <th style={{ width: '9%' }} className="right">Phát sinh Có</th>
                        <th style={{ width: '11%' }}>Đối tác</th>
                        <th style={{ width: '10%' }}>TT Chi phí</th>
                        <th style={{ width: '10%' }}>TK NH</th>
                        <th style={{ width: '7%' }}>Thuế</th>
                        <th style={{ width: '6%' }}>NT</th>
                        <th style={{ width: '6%' }} className="right">Tỷ giá</th>
                        <th style={{ width: '8%' }}>Hạn TT</th>
                        <th style={{ width: '7%' }}>Ghi chú</th>
                        <th style={{ width: 34 }}></th>
                      </tr>
                    </thead>
                    <tbody>
                      {draftLines.map((l, i) => (
                        <tr key={i}>
                          <td>
                            <select value={l.accountCode} onChange={e => updateLine(i, 'accountCode', e.target.value)}>
                              <option value="">— Chọn TK —</option>
                              {accounts.filter(a => a.isActive && a.allowDirectPosting).map(a => (
                                <option key={a.code} value={a.code}>{a.code} — {a.name}</option>
                              ))}
                            </select>
                          </td>
                          <td>
                            <input type="number" min="0" value={l.debit} onChange={e => updateLine(i, 'debit', e.target.value)} style={{ textAlign: 'right' }} />
                          </td>
                          <td>
                            <input type="number" min="0" value={l.credit} onChange={e => updateLine(i, 'credit', e.target.value)} style={{ textAlign: 'right' }} />
                          </td>
                          <td>
                            <select value={l.partnerId} onChange={e => updateLine(i, 'partnerId', e.target.value)}>
                              <option value="">— Không —</option>
                              {partners.map(p => <option key={p.id} value={p.id}>{p.partnerCode} · {p.partnerName}</option>)}
                            </select>
                          </td>
                          <td>
                            <select value={l.costCenterId} onChange={e => updateLine(i, 'costCenterId', e.target.value)}>
                              <option value="">— Không —</option>
                              {costCenters.map(c => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}
                            </select>
                          </td>
                          <td>
                            <select value={l.bankAccountId} onChange={e => updateLine(i, 'bankAccountId', e.target.value)}>
                              <option value="">— Không —</option>
                              {bankAccounts.map(b => <option key={b.id} value={b.id}>{b.code} ({b.bankCode})</option>)}
                            </select>
                          </td>
                          <td>
                            <select value={l.taxCode} onChange={e => updateLine(i, 'taxCode', e.target.value)}>
                              <option value="">—</option>
                              {taxCodes.map(tc => <option key={tc.id} value={tc.taxCode}>{tc.taxCode} ({tc.ratePercent}%)</option>)}
                            </select>
                          </td>
                          <td>
                            <select value={l.currencyCode} onChange={e => updateLine(i, 'currencyCode', e.target.value)}>
                              <option value="VND">VND</option>
                              {currencies.filter(c => c.currencyCode !== 'VND').map(c => (
                                <option key={c.id} value={c.currencyCode}>{c.currencyCode}</option>
                              ))}
                            </select>
                          </td>
                          <td>
                            <input type="number" min="0" step="0.01" value={l.exchangeRate} onChange={e => updateLine(i, 'exchangeRate', e.target.value)} style={{ textAlign: 'right' }} />
                          </td>
                          <td>
                            <input type="date" value={l.dueDate} onChange={e => updateLine(i, 'dueDate', e.target.value)} />
                          </td>
                          <td>
                            <input value={l.note} onChange={e => updateLine(i, 'note', e.target.value)} placeholder="Diễn giải..." />
                          </td>
                          <td className="center">
                            {draftLines.length > 2 && (
                              <button type="button" className="btn gray xs" onClick={() => setDraftLines(prev => prev.filter((_, j) => j !== i))} aria-label="Xóa dòng">×</button>
                            )}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                    <tfoot>
                      <tr>
                        <td className="right">TỔNG CỘNG ĐỊNH KHOẢN</td>
                        <td className="right tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(totalDebit)}</td>
                        <td className="right tnum" style={{ color: isBalanced ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(totalCredit)}</td>
                        <td colSpan={9}>
                          <span className={`badge ${isBalanced ? 'success' : 'danger'}`}>
                            {isBalanced
                              ? 'Cân đối Nợ = Có (Sẵn sàng lưu / ghi sổ)'
                              : `Lệch ${fmtMoney(Math.abs(balanceDelta))} (${balanceDelta > 0 ? 'Tổng Nợ > Tổng Có' : 'Tổng Có > Tổng Nợ'})`}
                          </span>
                        </td>
                      </tr>
                    </tfoot>
                  </table>
                </div>
              </>
            ) : (
              <>
                <div className="section-h" style={{ marginTop: 0 }}>
                  <span>Chi tiết định khoản ({entry.lines.length} dòng · 15 trường JournalLine)</span>
                  <span className="muted">Nhấn vào mã Tài khoản để mở toàn trang Sổ cái Tài khoản</span>
                </div>
                <div className="table-wrap" data-no-row-detail="true">
                  <table style={{ fontSize: 12.5 }}>
                    <thead>
                      <tr>
                        <th style={{ padding: '9px 8px' }}>#</th>
                        <th style={{ padding: '9px 8px' }}>Tài khoản</th>
                        <th style={{ padding: '9px 8px' }} className="right">Phát sinh Nợ</th>
                        <th style={{ padding: '9px 8px' }} className="right">Phát sinh Có</th>
                        <th style={{ padding: '9px 8px' }}>Đối tác</th>
                        <th style={{ padding: '9px 8px' }}>TT Chi phí</th>
                        <th style={{ padding: '9px 8px' }}>TK Ngân hàng</th>
                        <th style={{ padding: '9px 8px' }}>Mã thuế</th>
                        <th style={{ padding: '9px 8px' }}>NT / Tỷ giá</th>
                        <th style={{ padding: '9px 8px' }}>Hạn TT</th>
                        <th style={{ padding: '9px 8px' }}>Ghi chú</th>
                      </tr>
                    </thead>
                    <tbody>
                      {entry.lines.map((l, idx) => {
                        const accInfo = accMap[l.accountCode]
                        const partner = l.partnerId ? partnerMap[l.partnerId] : null
                        const cc = l.costCenterId ? ccMap[l.costCenterId] : null
                        const bank = l.bankAccountId ? bankMap[l.bankAccountId] : null
                        return (
                          <tr key={l.id || idx}>
                            <td className="muted mono" style={{ padding: '9px 8px' }}>{idx + 1}</td>
                            <td style={{ padding: '9px 8px', maxWidth: 210 }}>
                              <button
                                type="button"
                                className="btn ghost xs mono"
                                style={{ color: 'var(--brand)', fontWeight: 700 }}
                                onClick={() => nav(`/ledger/${encodeURIComponent(l.accountCode)}`)}
                                title={`Mở Sổ cái TK ${l.accountCode}`}
                              >
                                {l.accountCode}
                              </button>
                              {accInfo && <div className="muted" style={{ fontSize: 11, marginTop: 2 }}>{accInfo.name}</div>}
                            </td>
                            <td className="right tnum" style={{ padding: '9px 8px', whiteSpace: 'nowrap', fontWeight: l.debit > 0 ? 700 : 400 }}>{l.debit ? fmtMoney(l.debit) : '—'}</td>
                            <td className="right tnum" style={{ padding: '9px 8px', whiteSpace: 'nowrap', fontWeight: l.credit > 0 ? 700 : 400 }}>{l.credit ? fmtMoney(l.credit) : '—'}</td>
                            <td style={{ padding: '9px 8px' }}>
                              {partner ? (
                                <div>
                                  <span className="badge primary">{partner.partnerCode}</span>
                                  <div className="muted" style={{ fontSize: 11 }}>{partner.partnerName}</div>
                                </div>
                              ) : (l.partnerId ? <span className="mono muted">#{l.partnerId}</span> : <span className="muted">—</span>)}
                            </td>
                            <td style={{ padding: '9px 8px' }}>
                              {cc ? (
                                <div>
                                  <span className="badge info">{cc.code}</span>
                                  <div className="muted" style={{ fontSize: 11 }}>{cc.name}</div>
                                </div>
                              ) : (l.costCenterId ? <span className="mono muted">#{l.costCenterId}</span> : <span className="muted">—</span>)}
                            </td>
                            <td style={{ padding: '9px 8px' }}>
                              {bank ? (
                                <div>
                                  <span className="badge secondary mono">{bank.code}</span>
                                  <div className="muted" style={{ fontSize: 11 }}>{bank.bankName}</div>
                                </div>
                              ) : (l.bankAccountId ? <span className="mono muted">#{l.bankAccountId}</span> : <span className="muted">—</span>)}
                            </td>
                            <td style={{ padding: '9px 8px' }}>{l.taxCode ? <span className="badge warning mono">{l.taxCode}</span> : <span className="muted">—</span>}</td>
                            <td className="mono" style={{ padding: '9px 8px', whiteSpace: 'nowrap' }}>
                              <span>{l.currencyCode || 'VND'}</span>
                              {l.exchangeRate && Number(l.exchangeRate) !== 1 && (
                                <div className="muted" style={{ fontSize: 11 }}>× {Number(l.exchangeRate).toLocaleString('vi-VN')}</div>
                              )}
                            </td>
                            <td style={{ padding: '9px 8px', whiteSpace: 'nowrap' }}>{l.dueDate ? fmtDate(l.dueDate) : <span className="muted">—</span>}</td>
                            <td className="muted" style={{ padding: '9px 8px', maxWidth: 180 }}>{l.note || '—'}</td>
                          </tr>
                        )
                      })}
                    </tbody>
                    <tfoot>
                      <tr>
                        <td colSpan={2} className="right">TỔNG CỘNG PHÁT SINH</td>
                        <td className="right tnum" style={{ color: 'var(--brand)', whiteSpace: 'nowrap' }}>{fmtMoney(entry.totalDebit)}</td>
                        <td className="right tnum" style={{ color: 'var(--ok)', whiteSpace: 'nowrap' }}>{fmtMoney(entry.totalCredit)}</td>
                        <td colSpan={7} className="muted">ID chứng từ #{entry.id} · Kỳ KT: {entry.fiscalPeriod?.periodCode || '—'}</td>
                      </tr>
                    </tfoot>
                  </table>
                </div>
              </>
            )}
          </div>
        )}

        {/* TAB 2: Source Documents & Links */}
        {tab === 'links' && (
          <div>
            {isNew ? (
              <div className="flash ok" style={{ background: '#f8fafc', borderColor: 'var(--border)', color: 'var(--text)' }}>
                <span>Sau khi lưu chứng từ, hệ thống tự động liên kết với Hóa đơn AR/AP, Phiếu phân bổ thanh toán, Sao kê Ngân hàng (S08) và Hồ sơ Đối tác.</span>
              </div>
            ) : (
              <>
                <div className="dl">
                  <div className="dl-item"><span className="k">Số chứng từ ghi sổ</span><span className="v mono">{entry.entryNo}</span></div>
                  <div className="dl-item"><span className="k">Chứng từ gốc (RefNo)</span><span className="v mono">{entry.refNo || 'Ghi sổ nội bộ'}</span></div>
                  <div className="dl-item"><span className="k">Loại nghiệp vụ</span><span className="v">{entry.entryType}</span></div>
                  <div className="dl-item"><span className="k">Ngày hạch toán</span><span className="v">{fmtDate(entry.date)}</span></div>
                  <div className="dl-item"><span className="k">Người lập / Thời điểm tạo</span><span className="v">{entry.createdBy} · {entry.createdAt ? new Date(entry.createdAt).toLocaleString('vi-VN') : '—'}</span></div>
                  <div className="dl-item"><span className="k">Kỳ kế toán</span><span className="v">{entry.fiscalPeriod ? `${entry.fiscalPeriod.periodCode} (${entry.fiscalPeriod.status})` : '—'}</span></div>
                </div>

                <div className="dl-item" style={{ marginBottom: 16 }}>
                  <span className="k">Diễn giải chi tiết</span>
                  <span className="v">{entry.description || '—'}</span>
                </div>

                <div className="section-h"><span>Hóa đơn Công nợ AR/AP liên kết ({entry.linkedInvoices?.length || 0})</span></div>
                <div className="table-wrap" data-no-row-detail="true" style={{ marginBottom: 16 }}>
                  <table>
                    <thead>
                      <tr><th>Số HĐ</th><th>Loại</th><th>Đối tác</th><th>Ngày HĐ / Hạn TT</th><th className="right">Tổng tiền</th><th className="right">Còn lại</th><th>Trạng thái</th><th className="right">Mở</th></tr>
                    </thead>
                    <tbody>
                      {(entry.linkedInvoices || []).map(inv => (
                        <tr key={inv.id} className="clickable" onClick={() => nav(`/ar-ap/${inv.id}`)}>
                          <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{inv.invoiceNo}</td>
                          <td><span className={`badge ${inv.invoiceKind === 'AR' ? 'primary' : 'warning'}`}>{inv.invoiceKind}</span></td>
                          <td>{inv.partnerName}</td>
                          <td>{fmtDate(inv.invoiceDate)} · Hạn {fmtDate(inv.dueDate)}</td>
                          <td className="right tnum">{fmtMoney(inv.totalAmount)}</td>
                          <td className="right tnum">{fmtMoney(inv.remainingAmount)}</td>
                          <td><span className="badge secondary">{inv.status}</span></td>
                          <td className="right"><button type="button" className="btn ghost xs" onClick={ev => { ev.stopPropagation(); nav(`/ar-ap/${inv.id}`) }}>Xem HĐ →</button></td>
                        </tr>
                      ))}
                      {(!entry.linkedInvoices || entry.linkedInvoices.length === 0) && (
                        <tr><td colSpan={8} className="muted center" style={{ padding: 18 }}>Chứng từ không gắn trực tiếp với hóa đơn AR/AP.</td></tr>
                      )}
                    </tbody>
                  </table>
                </div>

                <div className="two-col">
                  <div>
                    <div className="section-h"><span>Phân bổ Thanh toán ({entry.linkedAllocations?.length || 0})</span></div>
                    <div className="table-wrap" data-no-row-detail="true">
                      <table>
                        <thead><tr><th>Số PT/PC</th><th>Hóa đơn</th><th>Ngày TT</th><th className="right">Số tiền</th></tr></thead>
                        <tbody>
                          {(entry.linkedAllocations || []).map(a => (
                            <tr key={a.id} className="clickable" onClick={() => nav(`/ar-ap/${a.invoiceId}`)}>
                              <td className="mono" style={{ fontWeight: 700 }}>{a.allocationNo}</td>
                              <td className="mono" style={{ color: 'var(--brand)' }}>{a.invoiceNo}</td>
                              <td>{fmtDate(a.paymentDate)}</td>
                              <td className="right tnum">{fmtMoney(a.amount)}</td>
                            </tr>
                          ))}
                          {(!entry.linkedAllocations || entry.linkedAllocations.length === 0) && (
                            <tr><td colSpan={4} className="muted center" style={{ padding: 16 }}>Chưa có phiếu phân bổ thanh toán liên kết.</td></tr>
                          )}
                        </tbody>
                      </table>
                    </div>
                  </div>
                  <div>
                    <div className="section-h"><span>Sao kê Ngân hàng S08 ({entry.linkedBankLines?.length || 0})</span></div>
                    <div className="table-wrap" data-no-row-detail="true">
                      <table>
                        <thead><tr><th>TK NH</th><th>Ngày GD</th><th>Tham chiếu</th><th className="right">Số tiền</th></tr></thead>
                        <tbody>
                          {(entry.linkedBankLines || []).map(b => (
                            <tr key={b.id}>
                              <td className="mono">{b.bankAccountCode}</td>
                              <td>{fmtDate(b.txnDate)}</td>
                              <td className="mono">{b.refNo}</td>
                              <td className="right tnum">{fmtMoney(b.inflow || b.outflow)}</td>
                            </tr>
                          ))}
                          {(!entry.linkedBankLines || entry.linkedBankLines.length === 0) && (
                            <tr><td colSpan={4} className="muted center" style={{ padding: 16 }}>Chưa đối chiếu dòng sao kê Bank Feed.</td></tr>
                          )}
                        </tbody>
                      </table>
                    </div>
                  </div>
                </div>

                {(referencedPartnerIds.length > 0 || referencedBankIds.length > 0) && (
                  <div style={{ marginTop: 16 }}>
                    <div className="section-h"><span>Đối tác &amp; Tài khoản Ngân hàng tham chiếu trên các dòng định khoản</span></div>
                    <div className="row">
                      {referencedPartnerIds.map(pid => {
                        const p = partnerMap[pid]
                        return (
                          <span key={`p-${pid}`} className="badge primary">
                            KH/NCC: {p ? `${p.partnerCode} — ${p.partnerName}` : `#${pid}`}
                          </span>
                        )
                      })}
                      {referencedBankIds.map(bid => {
                        const b = bankMap[bid]
                        return (
                          <span key={`b-${bid}`} className="badge info">
                            TK NH: {b ? `${b.code} — ${b.bankName} (${b.accountNumber})` : `#${bid}`}
                          </span>
                        )
                      })}
                    </div>
                  </div>
                )}
              </>
            )}
          </div>
        )}

        {/* TAB 3: Two-tier Approval & Reversal */}
        {tab === 'approval' && (
          <div>
            {isNew ? (
              <div className="flash ok" style={{ background: '#f8fafc', borderColor: 'var(--border)', color: 'var(--text)' }}>
                <span>Quy trình kiểm soát 2 lớp (Maker ≠ Checker) sẽ kích hoạt sau khi lưu nháp chứng từ. Người lập không được tự phê duyệt chứng từ của chính mình.</span>
              </div>
            ) : (
              <>
                <div className="dl">
                  <div className="dl-item"><span className="k">Trạng thái hiện tại</span><span className="v"><span className={`badge ${st.css}`}>{st.text}</span></span></div>
                  <div className="dl-item"><span className="k">Người lập (Maker)</span><span className="v mono">{entry.createdBy || '—'}</span></div>
                  <div className="dl-item"><span className="k">Người duyệt (Checker)</span><span className="v mono">{entry.approvedBy || 'Chưa phê duyệt'}</span></div>
                  <div className="dl-item"><span className="k">Thời điểm phê duyệt</span><span className="v">{entry.approvedAt ? new Date(entry.approvedAt).toLocaleString('vi-VN') : '—'}</span></div>
                  <div className="dl-item"><span className="k">Thời điểm ghi Sổ cái</span><span className="v">{entry.postedAt ? new Date(entry.postedAt).toLocaleString('vi-VN') : '—'}</span></div>
                  <div className="dl-item">
                    <span className="k">Lý do trả lại (RejectReason)</span>
                    <span className="v" style={{ color: entry.rejectReason ? 'var(--err)' : 'var(--text-muted)' }}>
                      {entry.rejectReason || 'Không có'}
                    </span>
                  </div>
                </div>

                {/* Reversal Relationship Cards */}
                <div className="two-col" style={{ marginBottom: 16 }}>
                  <div className="dl-item">
                    <span className="k">Đảo cho Chứng từ gốc (ReversalOfEntryId)</span>
                    <div className="v" style={{ marginTop: 6 }}>
                      {entry.reversalOfEntryId ? (
                        <button type="button" className="btn ghost xs" onClick={() => nav(`/journal/${entry.reversalOfEntryId}`)}>
                          Mở Chứng từ gốc #{entry.reversalOfEntryId} →
                        </button>
                      ) : (
                        <span className="muted">Không phải bút toán đảo</span>
                      )}
                    </div>
                  </div>
                  <div className="dl-item">
                    <span className="k">Đã bị đảo bởi Chứng từ (ReversedByEntryId)</span>
                    <div className="v" style={{ marginTop: 6 }}>
                      {entry.reversedByEntryId ? (
                        <button type="button" className="btn danger xs" onClick={() => nav(`/journal/${entry.reversedByEntryId}`)}>
                          Xem Chứng từ đảo #{entry.reversedByEntryId} →
                        </button>
                      ) : (
                        <span className="muted">Chưa có bút toán đảo</span>
                      )}
                    </div>
                  </div>
                </div>

                <div className="filter-bar">
                  <div className="f-item" style={{ maxWidth: 260 }}>
                    <label>Vai trò thao tác (Maker ≠ Checker)</label>
                    <select value={actor} onChange={e => setActor(e.target.value)}>
                      <option value="chief_acc">Kế toán trưởng (chief_acc)</option>
                      <option value="director">Giám đốc tài chính (director)</option>
                      <option value="general_acc">Kế toán tổng hợp (general_acc)</option>
                    </select>
                  </div>
                  <div className="f-item" style={{ flex: 2 }}>
                    <label>Lý do trả lại / Lý do đảo sổ</label>
                    <input
                      value={actionReason}
                      onChange={e => setActionReason(e.target.value)}
                      placeholder="Nhập lý do khi trả lại nháp hoặc lập bút toán đảo..."
                    />
                  </div>
                  <div className="row">
                    {entry.status === 'Draft' && (
                      <button
                        type="button"
                        className="btn ghost sm"
                        disabled={busy}
                        onClick={() => runWorkflowAction(() => api.submitEntry(entry.id, actor), 'Đã trình duyệt chứng từ.')}
                      >
                        Trình duyệt
                      </button>
                    )}
                    {(entry.status === 'Draft' || entry.status === 'PendingApproval') && (
                      <button
                        type="button"
                        className="btn success sm"
                        disabled={busy}
                        onClick={() => runWorkflowAction(() => api.approveEntry(entry.id, actor), 'Đã phê duyệt & ghi sổ (Posted).')}
                      >
                        Phê duyệt &amp; Ghi sổ
                      </button>
                    )}
                    {entry.status === 'PendingApproval' && (
                      <button
                        type="button"
                        className="btn warning sm"
                        disabled={busy}
                        onClick={() => runWorkflowAction(() => api.rejectEntry(entry.id, actor, actionReason || 'Cần bổ sung chứng từ gốc'), 'Đã trả lại nháp (Draft).')}
                      >
                        Trả lại nháp
                      </button>
                    )}
                    {entry.status === 'Posted' && (
                      <button
                        type="button"
                        className="btn danger sm"
                        disabled={busy}
                        onClick={() => runWorkflowAction(() => api.reverseEntry(entry.id, actor, actionReason || 'Điều chỉnh sai sót kế toán'), 'Đã lập bút toán đảo cân ngược thành công.', true)}
                      >
                        Lập Bút toán Đảo (Reverse)
                      </button>
                    )}
                  </div>
                </div>
              </>
            )}
          </div>
        )}

        {/* TAB 4: Audit Log */}
        {tab === 'audit' && (
          <div>
            <div className="section-h" style={{ marginTop: 0 }}>
              <span>Nhật ký theo dõi thay đổi chứng từ</span>
              <span className="muted">{auditRows.length} bản ghi lịch sử</span>
            </div>
            <div className="table-wrap" data-no-row-detail="true">
              <table>
                <thead>
                  <tr><th>Thời gian</th><th>Hành động</th><th>Đối tượng</th><th>Người thực hiện</th><th>Chi tiết kiểm toán</th></tr>
                </thead>
                <tbody>
                  {auditRows.map(a => (
                    <tr key={a.id}>
                      <td className="mono" style={{ fontSize: 12 }}>{new Date(a.createdAt).toLocaleString('vi-VN')}</td>
                      <td><span className="badge primary">{a.action}</span></td>
                      <td className="mono">{a.entityType} #{a.entityId}</td>
                      <td className="mono">{a.actor}</td>
                      <td>{a.details}</td>
                    </tr>
                  ))}
                  {auditRows.length === 0 && (
                    <tr><td colSpan={5} className="muted center" style={{ padding: 24 }}>Chưa ghi nhận nhật ký thay đổi cho chứng từ này.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        )}
      </div>
    </div>
  )
}
