import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney, todayIso } from '../api'
import { ENTRY_STATUS_VI, Flash, Icon } from '../components/UiKit'
import { openVinaPdfPreview } from '../vinacore-ui/components/VinaTopbarHub'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

const INV_STATUS_VI = {
  Draft: { text: 'Nháp (Draft)', css: 'secondary' },
  Issued: { text: 'Đã phát hành', css: 'primary' },
  PartiallyPaid: { text: 'Thanh toán 1 phần', css: 'warning' },
  Paid: { text: 'Đã tất toán', css: 'success' },
  Cancelled: { text: 'Đã hủy', css: 'danger' }
}

export function ArApDetailPage({ onChanged }) {
  const { id } = useParams()
  const nav = useNavigate()
  const isNew = !id || id === 'new'

  const [tab, setTab] = useState('info') // info | allocations | entries | tt78
  const [detail, setDetail] = useState(null)
  const [loading, setLoading] = useState(!isNew)
  const [busy, setBusy] = useState(false)
  const [msg, setMsg] = useState(null)

  // TT78 XML state
  const [tt78, setTt78] = useState(null)
  const [tt78Loading, setTt78Loading] = useState(false)

  // Master data for /ar-ap/new
  const [partners, setPartners] = useState([])
  const [costCenters, setCostCenters] = useState([])

  // Create form state
  const [form, setForm] = useState({
    invoiceKind: 'AR',
    partnerId: '',
    invoiceNo: '',
    invoiceDate: todayIso(),
    dueDate: '',
    subtotal: '',
    vatRate: 10,
    paymentMethod: 'BankTransfer',
    costCenterId: '',
    notes: ''
  })

  // Inline payment matching form state
  const [payForm, setPayForm] = useState({
    amount: 0,
    paymentMethod: 'BankTransfer',
    bankRef: '',
    paymentDate: todayIso(),
    actor: 'cashier',
    notes: ''
  })

  const lookupFailed = (e) => setMsg({ ok: false, text: `Chưa tải đủ danh mục: ${e.message}` })
  useEffect(() => {
    Promise.all([
      api.partners({ page: 1, pageSize: 500 }).then(r => setPartners(r.data?.items || [])).catch(lookupFailed),
      api.costCenters({ page: 1, pageSize: 500 }).then(r => setCostCenters(r.data?.items || [])).catch(lookupFailed)
    ])
  }, [])

  const loadDetail = useCallback(async () => {
    if (isNew) {
      setDetail(null)
      setLoading(false)
      return
    }
    setLoading(true)
    try {
      const r = await api.invoiceDetail(Number(id))
      setDetail(r.data)
      const inv = r.data?.invoice
      if (inv) {
        const remain = inv.remainingAmount ?? Math.max(0, inv.totalAmount - inv.paidAmount)
        setPayForm(prev => ({
          ...prev,
          amount: remain,
          notes: `Thanh toán ${inv.invoiceNo}`
        }))
      }
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không tải được chi tiết hóa đơn công nợ.' })
      setDetail(null)
    } finally {
      setLoading(false)
    }
  }, [id, isNew])

  useEffect(() => {
    setTt78(null)
    setTab('info')
  }, [id])

  useEffect(() => {
    loadDetail()
  }, [loadDetail])

  const loadTt78 = useCallback(async () => {
    if (isNew || !detail?.invoice?.id || detail.invoice.invoiceKind !== 'AR') return
    setTt78Loading(true)
    try {
      const r = await api.invoiceTt78(detail.invoice.id)
      setTt78(r.data)
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không kiểm định được XML TT78.' })
    } finally {
      setTt78Loading(false)
    }
  }, [isNew, detail?.invoice?.id, detail?.invoice?.invoiceKind])

  useEffect(() => {
    if (tab === 'tt78' && detail?.invoice?.id === Number(id) && detail?.invoice?.invoiceKind === 'AR' && !tt78) {
      loadTt78()
    }
  }, [tab, id, detail?.invoice?.id, detail?.invoice?.invoiceKind, tt78, loadTt78])

  const inv = detail?.invoice || null
  const partner = detail?.partner || null
  const allocations = detail?.allocations || []
  const linkedEntries = detail?.linkedEntries || []

  const totalPreview = Math.round((Number(form.subtotal) || 0) * (1 + (Number(form.vatRate) || 0) / 100))
  const vatPreview = Math.max(0, totalPreview - (Number(form.subtotal) || 0))
  const cashVatWarning = form.invoiceKind === 'AP' && form.paymentMethod === 'Cash' && totalPreview >= 5000000

  const exportInvoiceExcel = useCallback(() => {
    if (!inv) return Promise.resolve()
    return api.exportCurrentTable(
      'xlsx',
      `Chi tiết Hóa đơn Công nợ ${inv.invoiceNo}`,
      ['Số HĐ', 'Loại', 'Đối tác', 'MST', 'Ngày HĐ', 'Hạn TT', 'Tiền hàng', 'VAT %', 'Tiền VAT', 'Tổng tiền', 'Đã TT', 'Còn lại', 'Trạng thái', 'CQT / Hilo'],
      [[
        inv.invoiceNo,
        inv.invoiceKind,
        inv.partnerName,
        inv.partnerTaxCode || '—',
        fmtDate(inv.invoiceDate),
        fmtDate(inv.dueDate),
        Number(inv.subtotal || 0),
        Number(inv.vatRate || 0),
        Number(inv.vatAmount || 0),
        Number(inv.totalAmount || 0),
        Number(inv.paidAmount || 0),
        Number(inv.remainingAmount || 0),
        INV_STATUS_VI[inv.status]?.text || inv.status,
        inv.cqtCode || inv.hiloSyncStatus
      ]],
      `hoa-don-${inv.invoiceNo}`
    )
  }, [inv])

  const openInvoicePrintPreview = useCallback(async () => {
    if (!inv) return
    setBusy(true)
    try {
      const title = `Hóa đơn Công nợ ${inv.invoiceNo} (${inv.invoiceKind}) — ${inv.partnerName}`
      const rows = [
        ['Số hóa đơn', inv.invoiceNo],
        ['Phân hệ công nợ', inv.invoiceKind === 'AR' ? 'Phải thu Khách hàng (TK 131)' : 'Phải trả Nhà cung cấp (TK 331)'],
        ['Đối tác', `${inv.partnerCode} — ${inv.partnerName}`],
        ['Mã số thuế', inv.partnerTaxCode || '—'],
        ['Ngày HĐ / Hạn TT', `${fmtDate(inv.invoiceDate)} / ${fmtDate(inv.dueDate)}`],
        ['Tiền hàng trước thuế', fmtMoney(inv.subtotal)],
        [`Thuế GTGT (${inv.vatRate}%)`, fmtMoney(inv.vatAmount)],
        ['Tổng giá trị thanh toán', fmtMoney(inv.totalAmount)],
        ['Đã thanh toán', fmtMoney(inv.paidAmount)],
        ['Công nợ còn lại', fmtMoney(inv.remainingAmount)],
        ['Hình thức thanh toán', inv.paymentMethod],
        ['Điều kiện VAT 48/2024', inv.vatEligible ? 'Đủ điều kiện khấu trừ' : 'Không đủ ĐK khấu trừ (TM >= 5tr / Rủi ro MST)'],
        ['Trạng thái hóa đơn', INV_STATUS_VI[inv.status]?.text || inv.status],
        ['Trạng thái Hilo / CQT', `${inv.hiloSyncStatus}${inv.cqtCode ? ` · ${inv.cqtCode}` : ''}`],
        ['Ghi chú', inv.notes || '—']
      ]
      const { blob, filename } = await api.fetchTablePdfBlob(title, ['Chỉ tiêu', 'Nội dung chi tiết'], rows, `hoa-don-${inv.invoiceNo}`)
      openVinaPdfPreview(blob, title, filename || `hoa-don-${inv.invoiceNo}.pdf`)
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không thể mở xem trước PDF A4.' })
    } finally {
      setBusy(false)
    }
  }, [inv])

  useVinaPageExport(
    inv
      ? {
          title: `Hóa đơn Công nợ ${inv.invoiceNo}`,
          onExportExcel: exportInvoiceExcel,
          onExportPdf: openInvoicePrintPreview
        }
      : null,
    [inv, exportInvoiceExcel, openInvoicePrintPreview]
  )

  const handleCreateInvoice = async (issueImmediately = false) => {
    setBusy(true)
    setMsg(null)
    try {
      const cc = costCenters.find(c => String(c.id) === String(form.costCenterId))
      const created = await api.createInvoice({
        invoiceKind: form.invoiceKind,
        partnerId: Number(form.partnerId),
        invoiceNo: form.invoiceNo || undefined,
        invoiceDate: form.invoiceDate,
        dueDate: form.dueDate || undefined,
        subtotal: Number(form.subtotal),
        vatRate: Number(form.vatRate),
        paymentMethod: form.paymentMethod,
        costCenterId: cc ? cc.id : null,
        costCenterCode: cc ? cc.code : null,
        notes: form.notes
      })
      const newInv = created.data
      if (issueImmediately && newInv?.id) {
        await api.issueInvoice(newInv.id, 'arap_acc')
      }
      onChanged?.()
      nav(`/ar-ap/${newInv.id}`, { replace: true })
      setMsg({
        ok: true,
        text: issueImmediately
          ? `Đã tạo & phát hành hóa đơn ${newInv.invoiceNo} vào Sổ cái.`
          : `Đã tạo hóa đơn nháp ${newInv.invoiceNo} (Draft).`
      })
    } catch (e) {
      setMsg({ ok: false, text: e.message || 'Không thể tạo hóa đơn.' })
    } finally {
      setBusy(false)
    }
  }

  const handleIssue = async () => {
    if (!inv) return
    setBusy(true)
    setMsg(null)
    try {
      await api.issueInvoice(inv.id, 'arap_acc')
      setMsg({ ok: true, text: `Đã phát hành hóa đơn ${inv.invoiceNo} & sinh bút toán Sổ cái tự động.` })
      onChanged?.()
      await loadDetail()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const handleMatchPayment = async (ev) => {
    ev.preventDefault()
    if (!inv) return
    setBusy(true)
    setMsg(null)
    try {
      const r = await api.matchPayment(inv.id, {
        ...payForm,
        amount: Number(payForm.amount),
        paymentDate: payForm.paymentDate || null
      })
      setMsg({ ok: true, text: `Đã khớp thanh toán ${r.data.allocation.allocationNo} (${fmtMoney(r.data.allocation.amount)}) & ghi Sổ cái.` })
      onChanged?.()
      await loadDetail()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const handlePushHilo = async () => {
    if (!inv) return
    setBusy(true)
    setMsg(null)
    try {
      const r = await api.pushHilo(inv.id, 'tax_acc')
      setMsg({ ok: true, text: `Đã phát hành & đẩy Hilo CQT thành công! Mã CQT: ${r.data.cqtCode}` })
      onChanged?.()
      await loadDetail()
      await loadTt78()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const downloadXml = () => {
    if (!tt78?.xmlContent || !inv) return
    const blob = new Blob([tt78.xmlContent], { type: 'application/xml;charset=utf-8' })
    const a = document.createElement('a')
    a.href = URL.createObjectURL(blob)
    a.download = `TT78_${inv.invoiceNo}.xml`
    a.click()
  }

  const daysPastDue = useMemo(() => {
    if (!inv || inv.remainingAmount <= 0 || !inv.dueDate) return 0
    const diff = Math.floor((Date.now() - new Date(inv.dueDate).getTime()) / 86400000)
    return Math.max(0, diff)
  }, [inv])

  if (!isNew && loading) {
    return <div className="card"><div className="muted">Đang tải chi tiết hóa đơn công nợ #{id}...</div></div>
  }

  if (!isNew && !inv) {
    return (
      <div className="card">
        <Flash msg={msg || { ok: false, text: `Không tìm thấy hóa đơn công nợ #${id}.` }} />
        <button type="button" className="btn ghost sm" onClick={() => nav('/ar-ap')}>← Quay lại Công nợ &amp; Hóa đơn</button>
      </div>
    )
  }

  const st = isNew
    ? { text: 'Lập mới', css: 'info' }
    : INV_STATUS_VI[inv.status] || { text: inv.status, css: 'secondary' }

  const canMatch = !isNew && (inv.status === 'Issued' || inv.status === 'PartiallyPaid') && inv.remainingAmount > 0

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      {/* Breadcrumb + Action Bar */}
      <div className="card" style={{ marginBottom: 0 }}>
        <div className="row" style={{ justifyContent: 'space-between', marginBottom: 12 }}>
          <div className="row" style={{ gap: 10 }}>
            <button type="button" className="btn ghost sm" onClick={() => nav('/ar-ap')}>
              ← Quay lại danh sách
            </button>
            <span className="muted">
              <Link to="/ar-ap" style={{ color: 'var(--brand)', textDecoration: 'none', fontWeight: 600 }}>Công nợ &amp; Hóa đơn</Link>
              {' / '}
              <strong style={{ color: 'var(--text)' }}>{isNew ? 'Lập Hóa đơn Công nợ mới' : inv.invoiceNo}</strong>
            </span>
          </div>
          <div className="row">
            {isNew ? (
              <>
                <button type="button" className="btn ghost sm" disabled={busy || !form.partnerId} onClick={() => handleCreateInvoice(false)}>
                  Lưu Hóa đơn (Draft)
                </button>
                <button type="button" className="btn success sm" disabled={busy || !form.partnerId} onClick={() => handleCreateInvoice(true)}>
                  Lưu &amp; Phát hành Sổ cái
                </button>
              </>
            ) : (
              <>
                {inv.status === 'Draft' && (
                  <button type="button" className="btn success sm" disabled={busy} onClick={handleIssue}>
                    Phát hành &amp; Ghi Sổ cái
                  </button>
                )}
                {canMatch && (
                  <button type="button" className="btn sm" onClick={() => setTab('allocations')}>
                    + Khớp Thanh toán
                  </button>
                )}
                {inv.invoiceKind === 'AR' && (
                  <button type="button" className="btn ghost sm" disabled={busy} onClick={() => { setTab('tt78'); loadTt78() }}>
                    <Icon.Xml /> XML TT78 / Hilo
                  </button>
                )}
                <button type="button" className="btn ghost sm" disabled={busy} onClick={openInvoicePrintPreview}>
                  <Icon.Download /> In A4 (PDF)
                </button>
                <button type="button" className="btn ghost sm" disabled={busy} onClick={exportInvoiceExcel}>
                  <Icon.Download /> Xuất Excel
                </button>
              </>
            )}
          </div>
        </div>

        <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', alignItems: 'flex-start', gap: 12 }}>
          <div>
            <h1 style={{ margin: 0, fontSize: 20, fontWeight: 800, display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
              <span className="mono" style={{ color: 'var(--brand)' }}>{isNew ? 'HÓA ĐƠN CÔNG NỢ MỚI' : inv.invoiceNo}</span>
              <span className={`badge ${(isNew ? form.invoiceKind : inv.invoiceKind) === 'AR' ? 'primary' : 'warning'}`}>
                {(isNew ? form.invoiceKind : inv.invoiceKind) === 'AR' ? 'AR · Phải thu (131)' : 'AP · Phải trả (331)'}
              </span>
              <span className={`badge ${st.css}`}>{st.text}</span>
            </h1>
            <div className="muted" style={{ marginTop: 4 }}>
              {isNew
                ? 'Tạo hóa đơn Phải thu (TK 131) hoặc Phải trả (TK 331) với kiểm soát ngưỡng thanh toán không dùng tiền mặt Luật VAT 48/2024.'
                : `${inv.partnerCode} — ${inv.partnerName}${inv.partnerTaxCode ? ` · MST ${inv.partnerTaxCode}` : ''} · Ngày HĐ: ${fmtDate(inv.invoiceDate)} · Hạn TT: ${fmtDate(inv.dueDate)}`}
            </div>
          </div>
          {!isNew && (
            <button type="button" className="btn ghost sm" onClick={() => nav('/ar-ap/new')}>
              <Icon.Plus /> Lập Hóa đơn khác
            </button>
          )}
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {/* 4 KPI Cards */}
      <div className="kpi-grid" style={{ marginBottom: 0 }}>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng giá trị Hóa đơn</span><span className="kpi-icon"><Icon.Journal /></span></div>
          <div className="kpi-val tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(isNew ? totalPreview : inv.totalAmount)}</div>
          <div className="kpi-sub">
            <span>Trước thuế: {fmtMoney(isNew ? form.subtotal : inv.subtotal)}</span>
            <span className="badge secondary">VAT {isNew ? form.vatRate : inv.vatRate}%</span>
          </div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Đã thanh toán / Đối trừ</span><span className="kpi-icon"><Icon.Chart /></span></div>
          <div className="kpi-val tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(isNew ? 0 : inv.paidAmount)}</div>
          <div className="kpi-sub"><span>{allocations.length} lần phân bổ thanh toán</span><span className="badge success">{inv && inv.totalAmount > 0 ? `${Math.round((inv.paidAmount / inv.totalAmount) * 100)}%` : '0%'}</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Công nợ còn lại</span><span className="kpi-icon"><Icon.Ledger /></span></div>
          <div className="kpi-val tnum" style={{ color: (!isNew && inv.remainingAmount > 0) ? 'var(--warn)' : 'var(--ok)' }}>
            {fmtMoney(isNew ? totalPreview : inv.remainingAmount)}
          </div>
          <div className="kpi-sub">
            <span>{daysPastDue > 0 ? `Quá hạn ${daysPastDue} ngày` : 'Trong hạn thanh toán'}</span>
            <span className={`badge ${daysPastDue > 0 ? 'danger' : 'primary'}`}>{daysPastDue > 0 ? 'Quá hạn' : 'Đúng hạn'}</span>
          </div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tuân thủ VAT (TT48/2024) &amp; CQT</span><span className="kpi-icon"><Icon.Xml /></span></div>
          <div className="kpi-val" style={{ fontSize: 17, color: (isNew ? !cashVatWarning : inv.vatEligible) ? 'var(--ok)' : 'var(--err)' }}>
            {(isNew ? !cashVatWarning : inv.vatEligible) ? 'Đủ ĐK khấu trừ' : 'Không đủ ĐK VAT'}
          </div>
          <div className="kpi-sub">
            <span>HT TT: {isNew ? form.paymentMethod : inv.paymentMethod}</span>
            <span className={`badge ${inv?.hiloSyncStatus === 'CQT_ACCEPTED' ? 'success' : 'secondary'}`}>
              {isNew ? 'NOT_SENT' : inv.hiloSyncStatus}
            </span>
          </div>
        </div>
      </div>

      {/* Create Workspace (/ar-ap/new) */}
      {isNew ? (
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <div>
              <h2 className="card-title">1. Thông tin Hóa đơn &amp; Kiểm soát Thuế GTGT (Luật 48/2024)</h2>
              <div className="muted">Tự động tính thuế GTGT, xác định ngày đến hạn theo điều khoản đối tác và cảnh báo hóa đơn tiền mặt ≥ 5.000.000đ</div>
            </div>
          </div>

          <div className="row" style={{ marginBottom: 12 }}>
            <div style={{ flex: 1, minWidth: 200 }}>
              <label>Loại hóa đơn *</label>
              <select value={form.invoiceKind} onChange={e => setForm({ ...form, invoiceKind: e.target.value })}>
                <option value="AR">AR — Hóa đơn Bán ra (Phải thu TK 131)</option>
                <option value="AP">AP — Hóa đơn Mua vào (Phải trả TK 331)</option>
              </select>
            </div>
            <div style={{ flex: 2, minWidth: 260 }}>
              <label>Đối tác (Khách hàng 131 / NCC 331) *</label>
              <select value={form.partnerId} onChange={e => setForm({ ...form, partnerId: e.target.value })}>
                <option value="">— Chọn Đối tác công nợ —</option>
                {partners.map(p => (
                  <option key={p.id} value={p.id}>
                    {p.partnerCode} — {p.partnerName} ({p.partnerGroup}{p.taxCode ? ` · MST ${p.taxCode}` : ''})
                  </option>
                ))}
              </select>
            </div>
            <div style={{ flex: 1, minWidth: 180 }}>
              <label>Số hóa đơn (tự sinh nếu bỏ trống)</label>
              <input value={form.invoiceNo} onChange={e => setForm({ ...form, invoiceNo: e.target.value })} placeholder="HD-AR-2612-..." />
            </div>
          </div>

          <div className="row" style={{ marginBottom: 12 }}>
            <div style={{ flex: 1, minWidth: 170 }}>
              <label>Ngày hóa đơn *</label>
              <input type="date" value={form.invoiceDate} onChange={e => setForm({ ...form, invoiceDate: e.target.value })} />
            </div>
            <div style={{ flex: 1, minWidth: 170 }}>
              <label>Hạn thanh toán (DueDate)</label>
              <input type="date" value={form.dueDate} onChange={e => setForm({ ...form, dueDate: e.target.value })} />
            </div>
            <div style={{ flex: 1, minWidth: 200 }}>
              <label>Hình thức thanh toán *</label>
              <select value={form.paymentMethod} onChange={e => setForm({ ...form, paymentMethod: e.target.value })}>
                <option value="BankTransfer">Chuyển khoản ngân hàng (UNC - TK 112)</option>
                <option value="Cash">Tiền mặt (TK 111)</option>
                <option value="EWallet">Ví điện tử / Sàn TMĐT</option>
              </select>
            </div>
            <div style={{ flex: 1, minWidth: 200 }}>
              <label>Trung tâm Chi phí / Kênh bán</label>
              <select value={form.costCenterId} onChange={e => setForm({ ...form, costCenterId: e.target.value })}>
                <option value="">— Không gắn —</option>
                {costCenters.map(c => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
              </select>
            </div>
          </div>

          <div className="row" style={{ marginBottom: 12 }}>
            <div style={{ flex: 1, minWidth: 180 }}>
              <label>Tiền hàng trước thuế (Subtotal) *</label>
              <input type="number" min="0" value={form.subtotal} onChange={e => setForm({ ...form, subtotal: e.target.value })} />
            </div>
            <div style={{ flex: 1, minWidth: 150 }}>
              <label>Thuế suất GTGT (%)</label>
              <select value={form.vatRate} onChange={e => setForm({ ...form, vatRate: Number(e.target.value) })}>
                <option value={0}>0% (Không chịu thuế / 0%)</option>
                <option value={5}>5%</option>
                <option value={8}>8% (Giảm thuế GTGT)</option>
                <option value={10}>10% (Phổ thông)</option>
              </select>
            </div>
            <div style={{ flex: 1, minWidth: 180 }}>
              <label>Tiền thuế GTGT dự kiến</label>
              <input readOnly value={fmtMoney(vatPreview)} style={{ background: '#f8fafc', fontWeight: 700 }} />
            </div>
            <div style={{ flex: 1, minWidth: 180 }}>
              <label>Tổng thanh toán dự kiến</label>
              <input readOnly value={fmtMoney(totalPreview)} style={{ background: '#ecfdf5', color: 'var(--brand)', fontWeight: 800 }} />
            </div>
          </div>

          <div style={{ marginBottom: 14 }}>
            <label>Ghi chú / Diễn giải hàng hóa, dịch vụ</label>
            <textarea rows={2} value={form.notes} onChange={e => setForm({ ...form, notes: e.target.value })} placeholder="VD: Cung cấp dịch vụ phần mềm kế toán & triển khai hệ thống..." />
          </div>

          {cashVatWarning && (
            <Flash msg={{ ok: false, text: `Cảnh báo Luật VAT 48/2024: Hóa đơn mua vào ≥ 5.000.000đ (${fmtMoney(totalPreview)}) thanh toán Tiền mặt sẽ KHÔNG đủ điều kiện khấu trừ thuế GTGT đầu vào TK 1331 (hạch toán vào CP 642).` }} />
          )}

          <div className="row" style={{ justifyContent: 'flex-end' }}>
            <button type="button" className="btn gray sm" onClick={() => nav('/ar-ap')}>Hủy</button>
            <button type="button" className="btn ghost sm" disabled={busy || !form.partnerId} onClick={() => handleCreateInvoice(false)}>Lưu Hóa đơn (Draft)</button>
            <button type="button" className="btn sm" disabled={busy || !form.partnerId} onClick={() => handleCreateInvoice(true)}>Lưu &amp; Phát hành Sổ cái</button>
          </div>
        </div>
      ) : (
        /* Detail 4-Tab Workspace (/ar-ap/:id) */
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="tabs">
            <button type="button" className={`tab-btn ${tab === 'info' ? 'active' : ''}`} onClick={() => setTab('info')}>
              1. Thông tin HĐ &amp; Thuế GTGT (TT48/2024)
            </button>
            <button type="button" className={`tab-btn ${tab === 'allocations' ? 'active' : ''}`} onClick={() => setTab('allocations')}>
              2. Lịch sử Phân bổ Thanh toán ({allocations.length})
            </button>
            <button type="button" className={`tab-btn ${tab === 'entries' ? 'active' : ''}`} onClick={() => setTab('entries')}>
              3. Bút toán Kế toán liên kết ({linkedEntries.length})
            </button>
            <button type="button" className={`tab-btn ${tab === 'tt78' ? 'active' : ''}`} onClick={() => setTab('tt78')}>
              4. XML TT78 / Hilo CQT
            </button>
          </div>

          {/* TAB 1: All 26 ArApInvoice Fields & VAT TT48/2024 */}
          {tab === 'info' && (
            <div>
              {!inv.vatEligible && (
                <Flash msg={{ ok: false, text: 'Cảnh báo Luật VAT 48/2024: Hóa đơn này KHÔNG đủ điều kiện khấu trừ thuế GTGT đầu vào (AP thanh toán Tiền mặt ≥ 5.000.000đ hoặc Đối tác đang cảnh báo/tạm ngưng MST). Tiền thuế được hạch toán thẳng vào chi phí (TK 642).' }} />
              )}

              <div className="section-h" style={{ marginTop: 0 }}><span>Thông tin Định danh &amp; Đối tác Công nợ (26 trường ArApInvoice)</span></div>
              <div className="dl">
                <div className="dl-item"><span className="k">ID / Số Hóa đơn</span><span className="v mono">#{inv.id} · {inv.invoiceNo}</span></div>
                <div className="dl-item"><span className="k">Phân hệ công nợ</span><span className="v">{inv.invoiceKind === 'AR' ? 'AR — Phải thu (TK 131)' : 'AP — Phải trả (TK 331)'}</span></div>
                <div className="dl-item"><span className="k">Mã / Tên Đối tác</span><span className="v">{inv.partnerCode} — {inv.partnerName}</span></div>
                <div className="dl-item"><span className="k">Mã số thuế (PartnerTaxCode)</span><span className="v mono">{inv.partnerTaxCode || '—'}</span></div>
                <div className="dl-item"><span className="k">Ngày Hóa đơn</span><span className="v">{fmtDate(inv.invoiceDate)}</span></div>
                <div className="dl-item"><span className="k">Hạn thanh toán (DueDate)</span><span className="v">{fmtDate(inv.dueDate)}</span></div>
                <div className="dl-item"><span className="k">Trung tâm Chi phí</span><span className="v mono">{inv.costCenterCode || (inv.costCenterId ? `#${inv.costCenterId}` : '—')}</span></div>
                <div className="dl-item"><span className="k">Trạng thái</span><span className="v"><span className={`badge ${st.css}`}>{st.text}</span></span></div>
              </div>

              <div className="section-h"><span>Giá trị Thanh toán &amp; Chính sách Thuế GTGT (TT48/2024)</span></div>
              <div className="dl">
                <div className="dl-item"><span className="k">Tiền hàng trước thuế (Subtotal)</span><span className="v tnum">{fmtMoney(inv.subtotal)}</span></div>
                <div className="dl-item"><span className="k">Thuế suất GTGT (VatRate)</span><span className="v mono">{inv.vatRate}%</span></div>
                <div className="dl-item"><span className="k">Tiền thuế GTGT (VatAmount)</span><span className="v tnum">{fmtMoney(inv.vatAmount)}</span></div>
                <div className="dl-item"><span className="k">Tổng cộng thanh toán (TotalAmount)</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(inv.totalAmount)}</span></div>
                <div className="dl-item"><span className="k">Đã thanh toán (PaidAmount)</span><span className="v tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(inv.paidAmount)}</span></div>
                <div className="dl-item"><span className="k">Còn lại phải thu/trả</span><span className="v tnum" style={{ color: inv.remainingAmount > 0 ? 'var(--warn)' : 'var(--ok)' }}>{fmtMoney(inv.remainingAmount)}</span></div>
                <div className="dl-item"><span className="k">Hình thức thanh toán</span><span className="v">{inv.paymentMethod}</span></div>
                <div className="dl-item">
                  <span className="k">Đủ ĐK khấu trừ VAT 48/2024</span>
                  <span className="v">
                    <span className={`badge ${inv.vatEligible ? 'success' : 'danger'}`}>
                      {inv.vatEligible ? 'Đạt chuẩn khấu trừ' : 'Loại khỏi khấu trừ 1331'}
                    </span>
                  </span>
                </div>
              </div>

              <div className="section-h"><span>Liên kết Sổ cái, Hilo CQT &amp; Hồ sơ Đối tác</span></div>
              <div className="dl">
                <div className="dl-item">
                  <span className="k">Bút toán ghi nhận (JournalEntryId)</span>
                  <span className="v">
                    {inv.journalEntryId ? (
                      <button type="button" className="btn ghost xs mono" onClick={() => nav(`/journal/${inv.journalEntryId}`)}>
                        Mở Bút toán #{inv.journalEntryId} →
                      </button>
                    ) : 'Chưa phát hành'}
                  </span>
                </div>
                <div className="dl-item"><span className="k">Mã CQT (CqtCode)</span><span className="v mono">{inv.cqtCode || 'Chưa cấp mã'}</span></div>
                <div className="dl-item"><span className="k">Đồng bộ Hilo (HiloSyncStatus)</span><span className="v">{inv.hiloSyncStatus}</span></div>
                <div className="dl-item"><span className="k">Thời điểm đẩy Hilo</span><span className="v">{inv.hiloSyncedAt ? new Date(inv.hiloSyncedAt).toLocaleString('vi-VN') : '—'}</span></div>
                <div className="dl-item"><span className="k">Rủi ro MST / Hạn mức ĐT</span><span className="v">{partner ? `${partner.taxRiskStatus} · Hạn mức ${fmtMoney(partner.creditLimit)}` : '—'}</span></div>
                <div className="dl-item"><span className="k">Ngày tạo bản ghi</span><span className="v">{inv.createdAt ? new Date(inv.createdAt).toLocaleString('vi-VN') : '—'}</span></div>
              </div>

              <div className="dl-item">
                <span className="k">Ghi chú hóa đơn (Notes)</span>
                <span className="v">{inv.notes || '—'}</span>
              </div>
            </div>
          )}

          {/* TAB 2: Payment Allocations + Inline Match Payment Form */}
          {tab === 'allocations' && (
            <div>
              {canMatch && (
                <form onSubmit={handleMatchPayment} className="filter-bar" style={{ marginBottom: 16 }}>
                  <div style={{ width: '100%', fontWeight: 700, fontSize: 13.5, color: 'var(--brand)', marginBottom: 4 }}>
                    Khớp Thanh toán trực tiếp (Tự sinh Phiếu {inv.invoiceKind === 'AR' ? 'Thu PT' : 'Chi PC'} &amp; Hạch toán Sổ cái)
                  </div>
                  <div className="f-item">
                    <label>Số tiền khớp (Tối đa {fmtMoney(inv.remainingAmount)}) *</label>
                    <input
                      type="number"
                      min="1"
                      max={inv.remainingAmount}
                      required
                      value={payForm.amount}
                      onChange={e => setPayForm({ ...payForm, amount: e.target.value })}
                    />
                  </div>
                  <div className="f-item">
                    <label>Kênh thanh toán (111 / 112)</label>
                    <select value={payForm.paymentMethod} onChange={e => setPayForm({ ...payForm, paymentMethod: e.target.value })}>
                      <option value="BankTransfer">Ngân hàng (TK 112)</option>
                      <option value="Cash">Tiền mặt (TK 111)</option>
                      <option value="EWallet">Ví / Sàn TMĐT (TK 112)</option>
                    </select>
                  </div>
                  <div className="f-item">
                    <label>Ngày thanh toán</label>
                    <input type="date" value={payForm.paymentDate} onChange={e => setPayForm({ ...payForm, paymentDate: e.target.value })} />
                  </div>
                  <div className="f-item">
                    <label>Số UNC / Tham chiếu NH</label>
                    <input value={payForm.bankRef} onChange={e => setPayForm({ ...payForm, bankRef: e.target.value })} placeholder="VCB-2026-..." />
                  </div>
                  <div className="f-item">
                    <label>Ghi chú</label>
                    <input value={payForm.notes} onChange={e => setPayForm({ ...payForm, notes: e.target.value })} />
                  </div>
                  <div>
                    <button type="submit" className="btn success sm" disabled={busy || Number(payForm.amount) <= 0}>
                      {busy ? 'Đang ghi sổ...' : 'Xác nhận Khớp & Ghi Sổ'}
                    </button>
                  </div>
                </form>
              )}

              {inv.status === 'Draft' && (
                <div className="flash err" style={{ background: '#fffbeb', color: '#92400e', borderColor: '#fde68a' }}>
                  <span>Hóa đơn đang ở trạng thái Nháp (Draft). Vui lòng nhấn <b>Phát hành &amp; Ghi Sổ cái</b> trước khi thực hiện phân bổ thanh toán.</span>
                  <button type="button" className="btn success xs" disabled={busy} onClick={handleIssue}>Phát hành ngay</button>
                </div>
              )}

              <div className="section-h" style={{ marginTop: 0 }}>
                <span>Lịch sử Phân bổ Thanh toán ({allocations.length} chứng từ)</span>
                <span className="muted">Đã tất toán {fmtMoney(inv.paidAmount)} / {fmtMoney(inv.totalAmount)}</span>
              </div>
              <div className="table-wrap" data-no-row-detail="true">
                <table>
                  <thead>
                    <tr>
                      <th>Số Phiếu</th>
                      <th>Loại</th>
                      <th>Ngày TT</th>
                      <th>Kênh tiền</th>
                      <th>Tham chiếu NH</th>
                      <th className="right">Số tiền khớp</th>
                      <th>Bút toán Sổ cái</th>
                      <th>Ghi chú</th>
                    </tr>
                  </thead>
                  <tbody>
                    {allocations.map(a => (
                      <tr key={a.id}>
                        <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{a.allocationNo}</td>
                        <td><span className={`badge ${a.paymentKind === 'Receipt' ? 'success' : 'warning'}`}>{a.paymentKind === 'Receipt' ? 'Phiếu Thu' : 'Phiếu Chi'}</span></td>
                        <td>{fmtDate(a.paymentDate)}</td>
                        <td><span className="badge secondary">{a.paymentMethod}</span></td>
                        <td className="mono muted">{a.bankRef || '—'}</td>
                        <td className="right tnum" style={{ fontWeight: 700, color: 'var(--ok)' }}>{fmtMoney(a.amount)}</td>
                        <td>
                          {a.journalEntryId ? (
                            <button type="button" className="btn ghost xs mono" onClick={() => nav(`/journal/${a.journalEntryId}`)}>
                              BT #{a.journalEntryId} →
                            </button>
                          ) : '—'}
                        </td>
                        <td className="muted">{a.notes || '—'}</td>
                      </tr>
                    ))}
                    {allocations.length === 0 && (
                      <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có lịch sử phân bổ thanh toán cho hóa đơn này.</td></tr>
                    )}
                  </tbody>
                </table>
              </div>
            </div>
          )}

          {/* TAB 3: Linked Journal Entries */}
          {tab === 'entries' && (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
              {linkedEntries.length === 0 ? (
                <div className="muted center" style={{ padding: 28 }}>
                  Chưa có bút toán kế toán liên kết. Hãy phát hành hóa đơn để sinh định khoản tự động.
                </div>
              ) : (
                linkedEntries.map(je => {
                  const jst = ENTRY_STATUS_VI[je.status] || { text: je.status, css: 'success' }
                  return (
                    <div key={je.id} style={{ border: '1px solid var(--border)', borderRadius: 10, padding: 14, background: '#fafbfd' }}>
                      <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
                        <div className="row">
                          <button type="button" className="btn ghost xs mono" style={{ color: 'var(--brand)', fontWeight: 800 }} onClick={() => nav(`/journal/${je.id}`)}>
                            {je.entryNo}
                          </button>
                          <span className={`badge ${jst.css}`}>{jst.text}</span>
                          <span className="badge secondary">{je.entryType}</span>
                          <span className="muted">{fmtDate(je.date)} · {je.description}</span>
                        </div>
                        <button type="button" className="btn ghost xs" onClick={() => nav(`/journal/${je.id}`)}>
                          Mở chi tiết bút toán →
                        </button>
                      </div>
                      <div className="table-wrap" data-no-row-detail="true">
                        <table>
                          <thead><tr><th>Tài khoản</th><th className="right">Phát sinh Nợ</th><th className="right">Phát sinh Có</th><th>Hạn TT</th><th>Ghi chú</th></tr></thead>
                          <tbody>
                            {(je.lines || []).map((l, idx) => (
                              <tr key={l.id || idx}>
                                <td>
                                  <button type="button" className="btn ghost xs mono" onClick={() => nav(`/ledger/${encodeURIComponent(l.accountCode)}`)}>
                                    {l.accountCode}
                                  </button>
                                </td>
                                <td className="right tnum">{l.debit ? fmtMoney(l.debit) : '—'}</td>
                                <td className="right tnum">{l.credit ? fmtMoney(l.credit) : '—'}</td>
                                <td>{l.dueDate ? fmtDate(l.dueDate) : '—'}</td>
                                <td className="muted">{l.note || '—'}</td>
                              </tr>
                            ))}
                          </tbody>
                          <tfoot>
                            <tr>
                              <td className="right">Tổng cộng</td>
                              <td className="right tnum">{fmtMoney(je.totalDebit)}</td>
                              <td className="right tnum">{fmtMoney(je.totalCredit)}</td>
                              <td colSpan={2}></td>
                            </tr>
                          </tfoot>
                        </table>
                      </div>
                    </div>
                  )
                })
              )}
            </div>
          )}

          {/* TAB 4: XML TT78 / Hilo CQT */}
          {tab === 'tt78' && (
            <div>
              {inv.invoiceKind !== 'AR' ? (
                <div className="flash ok" style={{ background: '#f8fafc', borderColor: 'var(--border)', color: 'var(--text)' }}>
                  <span>Đây là Hóa đơn Mua vào (AP — TK 331). Quy trình phát hành &amp; ký số XML TT78 / đẩy Hilo CQT chỉ áp dụng cho Hóa đơn Bán ra (AR — TK 131).</span>
                </div>
              ) : (
                <>
                  <div className="row" style={{ justifyContent: 'space-between', marginBottom: 14 }}>
                    <div className="row">
                      <span className={`badge ${inv.hiloSyncStatus === 'CQT_ACCEPTED' ? 'success' : 'warning'}`}>
                        Hilo CQT: {inv.hiloSyncStatus}
                      </span>
                      {inv.cqtCode && <span className="badge primary mono">Mã CQT: {inv.cqtCode}</span>}
                      {inv.hiloSyncedAt && <span className="muted">Đồng bộ: {new Date(inv.hiloSyncedAt).toLocaleString('vi-VN')}</span>}
                    </div>
                    <div className="row">
                      <button type="button" className="btn ghost sm" onClick={loadTt78} disabled={tt78Loading}>Kiểm tra lại XML</button>
                      <button type="button" className="btn ghost sm" onClick={downloadXml} disabled={!tt78?.xmlContent}><Icon.Download /> Tải XML (.xml)</button>
                      <button type="button" className="btn sm" onClick={handlePushHilo} disabled={busy}>
                        {busy ? 'Đang gửi Hilo...' : 'Đẩy Hilo UAT / CQT'}
                      </button>
                    </div>
                  </div>

                  {tt78Loading ? (
                    <div className="muted" style={{ padding: 20 }}>Đang sinh và kiểm định 12 tiêu chí XML TT78 2.1.0...</div>
                  ) : tt78 ? (
                    <>
                      <div className="dl">
                        <div className="dl-item">
                          <span className="k">Kiểm định TT78 2.1.0</span>
                          <span className="v" style={{ color: tt78.valid ? 'var(--ok)' : 'var(--err)' }}>{tt78.passedCount} / {tt78.totalCount} Tiêu chí Đạt</span>
                        </div>
                        <div className="dl-item" style={{ gridColumn: 'span 2' }}>
                          <span className="k">Số tiền bằng chữ (&lt;TgTTTBChu&gt;)</span>
                          <span className="v">{tt78.amountInWords}</span>
                        </div>
                      </div>

                      <div className="table-wrap" data-no-row-detail="true" style={{ marginBottom: 14 }}>
                        <table>
                          <thead><tr><th>#</th><th>Tiêu chí TT78 2.1.0</th><th>Giá trị kiểm tra</th><th>Kết quả</th></tr></thead>
                          <tbody>
                            {tt78.checks.map(c => (
                              <tr key={c.index}>
                                <td className="mono">{c.index}</td>
                                <td>{c.label}</td>
                                <td className="mono" style={{ fontSize: 11.5 }}>{c.detail}</td>
                                <td><span className={`badge ${c.passed ? 'success' : 'danger'}`}>{c.passed ? 'Đạt' : 'Lỗi'}</span></td>
                              </tr>
                            ))}
                          </tbody>
                        </table>
                      </div>

                      <label>Nội dung XML TT78 2.1.0 &amp; Chữ ký số XAdES-BES</label>
                      <pre style={{ maxHeight: 280, overflow: 'auto', background: '#0f172a', color: '#e2e8f0', padding: 14, borderRadius: 10, fontSize: 11.5, margin: 0 }}>
                        {tt78.xmlContent}
                      </pre>
                    </>
                  ) : (
                    <div className="muted">Nhấn "Kiểm tra lại XML" để hiển thị chuẩn TT78 2.1.0.</div>
                  )}
                </>
              )}
            </div>
          )}
        </div>
      )}
    </div>
  )
}
