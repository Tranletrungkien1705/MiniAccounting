import React, { useEffect, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Flash, Icon, Modal, PaginationBar, paginateClient } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

const INV_STATUS_VI = {
  Draft: { text: 'Nháp (Draft)', css: 'secondary' },
  Issued: { text: 'Đã phát hành', css: 'primary' },
  PartiallyPaid: { text: 'Thanh toán 1 phần', css: 'warning' },
  Paid: { text: 'Đã tất toán', css: 'success' },
  Cancelled: { text: 'Đã hủy', css: 'danger' }
}

export function ArApAgingPage({ onOpenXml, onDownload }) {
  const nav = useNavigate()
  const [tab, setTab] = useState('invoices') // invoices | aging | dunning
  const [kind, setKind] = useState('')
  const [agingKind, setAgingKind] = useState('AR')
  const [status, setStatus] = useState('')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [invPaged, setInvPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [aging, setAging] = useState(null)
  const [agingPage, setAgingPage] = useState(1)
  const [agingPageSize, setAgingPageSize] = useState(15)
  const [dunning, setDunning] = useState(null)
  const [dunningBucket, setDunningBucket] = useState('all')
  const [selectedScheduleIds, setSelectedScheduleIds] = useState([])
  const [dunningChannel, setDunningChannel] = useState('Email Brevo + Zalo ZNS')
  const [dunningBusy, setDunningBusy] = useState(false)
  const [qrPreview, setQrPreview] = useState(null)

  const [partners, setPartners] = useState([])
  const [costCenters, setCostCenters] = useState([])
  const [showCreate, setShowCreate] = useState(false)
  const [matchInv, setMatchInv] = useState(null)
  const [msg, setMsg] = useState(null)

  const [form, setForm] = useState({
    invoiceKind: 'AR', partnerId: '', invoiceNo: '', invoiceDate: new Date().toISOString().slice(0, 10),
    dueDate: '', subtotal: 10000000, vatRate: 10, paymentMethod: 'BankTransfer', costCenterId: '', notes: ''
  })
  const [payForm, setPayForm] = useState({
    amount: 0, paymentMethod: 'BankTransfer', bankRef: '', paymentDate: new Date().toISOString().slice(0, 10), actor: 'cashier', notes: ''
  })

  const loadInvoices = () => {
    api.invoices({ kind, status, search: q, page, pageSize })
      .then(r => setInvPaged(r.data))
      .catch(e => setMsg({ ok: false, text: e.message }))
  }

  const loadAging = () => {
    api.aging({ kind: agingKind })
      .then(r => setAging(r.data))
      .catch(e => setMsg({ ok: false, text: e.message }))
  }

  const loadDunning = () => {
    api.arDunningSchedules({ bucket: dunningBucket === 'all' ? '' : dunningBucket, search: q })
      .then(r => setDunning(r.data))
      .catch(e => setMsg({ ok: false, text: e.message }))
  }

  useEffect(() => {
    api.partners({ page: 1, pageSize: 50 }).then(r => setPartners(r.data?.items || []))
    api.costCenters({ page: 1, pageSize: 50 }).then(r => setCostCenters(r.data?.items || []))
    loadDunning()
  }, [])

  useEffect(() => { loadInvoices() }, [kind, status, page, pageSize])
  useEffect(() => { if (tab === 'aging') loadAging() }, [tab, agingKind])
  useEffect(() => { if (tab === 'dunning') loadDunning() }, [tab, dunningBucket])

  const createInvoice = async () => {
    try {
      const cc = costCenters.find(c => String(c.id) === String(form.costCenterId))
      const res = await api.createInvoice({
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
      setShowCreate(false)
      setMsg({ ok: true, text: `Đã tạo hóa đơn ${res.data.invoiceNo} (Draft).` })
      loadInvoices()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const issueInvoice = async (inv) => {
    try {
      await api.issueInvoice(inv.id, 'arap_acc')
      setMsg({ ok: true, text: `Đã phát hành hóa đơn ${inv.invoiceNo} & hạch toán tự động vào Sổ cái.` })
      loadInvoices()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const submitMatch = async () => {
    if (!matchInv) return
    try {
      const r = await api.matchPayment(matchInv.id, { ...payForm, amount: Number(payForm.amount), paymentDate: payForm.paymentDate || null })
      setMatchInv(null)
      setMsg({ ok: true, text: `Đã khớp thanh toán ${r.data.allocation.allocationNo} · Đã ghi sổ kế toán.` })
      loadInvoices()
      if (tab === 'aging') loadAging()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    }
  }

  const openMatch = (inv) => {
    setMatchInv(inv)
    setPayForm({
      amount: inv.remainingAmount ?? Math.max(0, inv.totalAmount - inv.paidAmount),
      paymentMethod: 'BankTransfer',
      bankRef: '',
      paymentDate: new Date().toISOString().slice(0, 10),
      actor: 'cashier',
      notes: `Thanh toán ${inv.invoiceNo}`
    })
  }

  const sendDunningBatch = async (overrideIds = null) => {
    setDunningBusy(true)
    try {
      const ids = Array.isArray(overrideIds) ? overrideIds : selectedScheduleIds
      const res = await api.sendArDunningBatch({
        scheduleIds: ids.length > 0 ? ids : undefined,
        agingBucket: ids.length === 0 && dunningBucket !== 'all' ? dunningBucket : undefined,
        channel: dunningChannel,
        actor: 'arap_acc'
      })
      setSelectedScheduleIds([])
      setMsg({ ok: true, text: res.data?.message || `Đã gửi lô nhắc nợ AR (${res.data?.sentCount || 0} hóa đơn) kèm mã VietQR.` })
      loadDunning()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setDunningBusy(false)
    }
  }

  const totalPreview = Math.round((Number(form.subtotal) || 0) * (1 + (Number(form.vatRate) || 0) / 100))
  const cashVatWarning = form.invoiceKind === 'AP' && form.paymentMethod === 'Cash' && totalPreview >= 5000000

  const agingPaged = paginateClient(aging?.invoices || [], agingPage, agingPageSize)

  const exportInvoices = async (exportFmt) => {
    const res = await api.invoices({ kind, status, search: q, page: 1, pageSize: 500 })
    const rows = (res.data?.items || []).map(i => {
      const remain = i.remainingAmount ?? Math.max(0, i.totalAmount - i.paidAmount)
      return [
        i.invoiceNo,
        i.invoiceKind,
        i.partnerName,
        i.partnerTaxCode || '—',
        fmtDate(i.invoiceDate),
        fmtDate(i.dueDate),
        Number(i.totalAmount || 0),
        Number(i.paidAmount || 0),
        Number(remain || 0),
        INV_STATUS_VI[i.status]?.text || i.status
      ]
    })
    return api.exportCurrentTable(
      exportFmt,
      'Bảng kê Hóa đơn Công nợ Phải thu / Phải trả',
      ['Số HĐ', 'Loại', 'Đối tác', 'MST', 'Ngày HĐ', 'Hạn TT', 'Tổng tiền', 'Đã TT', 'Còn lại', 'Trạng thái'],
      rows,
      'bang-ke-hoa-don-cong-no'
    )
  }

  const exportDunning = (exportFmt) => api.exportCurrentTable(
    exportFmt,
    'Lịch Nhắc nợ Tự động Công nợ Phải thu AR 131 & VietQR',
    ['Mã lịch', 'Số HĐ', 'Đối tác', 'Ngân hàng nhận', 'Nhóm tuổi nợ', 'Quá hạn (ngày)', 'Còn phải thu', 'Cấp nhắc', 'Liên kết VietQR', 'Trạng thái'],
    (dunning?.items || []).map(s => [
      s.scheduleCode, s.invoiceNo, s.partnerName, `${s.bankBin} · ${s.bankAccountNo}`, s.agingBucket, s.daysOverdue,
      Number(s.remainingAmount || 0), `Bậc ${s.stageLevel}: ${s.escalationStage}`, s.vietQrUrl || '—', s.status
    ]),
    'lich-nhac-no-ar-131-vietqr'
  )

  useVinaPageExport({
    title: tab === 'aging' ? `Phân tích Tuổi nợ (${agingKind})` : tab === 'dunning' ? 'Lịch Nhắc nợ AR 131 & VietQR' : 'Bảng kê Hóa đơn Công nợ Phải thu / Phải trả',
    onExportExcel: () => (tab === 'aging' ? api.exportAgingXlsx({ kind: agingKind }) : tab === 'dunning' ? exportDunning('xlsx') : exportInvoices('xlsx')),
    onExportPdf: () => (tab === 'aging' ? api.exportAgingPdf({ kind: agingKind }) : tab === 'dunning' ? exportDunning('pdf') : exportInvoices('pdf'))
  }, [tab, agingKind, kind, status, q, dunning])

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <div className="card" style={{ paddingBottom: 14 }}>
        <div className="card-header">
          <div>
            <h2 className="card-title">Quản lý Công nợ Phải thu (131) / Phải trả (331) &amp; Tuổi nợ (Aging)</h2>
            <div className="muted">Lập hóa đơn, phát hành vào sổ cái, khớp phiếu thu/chi và kiểm tra tuổi nợ 5 nhóm quá hạn</div>
          </div>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => nav('/recurring-billing')}>Hóa đơn định kỳ</button>
            <button type="button" className="btn ghost sm" onClick={() => nav('/dunning')}>Cấu hình Cadence nhắc nợ</button>
            <button type="button" className="btn ghost sm" onClick={() => onOpenXml(0)}><Icon.Xml /> XML TT78 / Hilo</button>
            <button type="button" className="btn sm" onClick={() => nav('/ar-ap/new')}><Icon.Plus /> Lập Hóa đơn Công nợ</button>
          </div>
        </div>

        <div className="tabs">
          <button type="button" className={`tab-btn ${tab === 'invoices' ? 'active' : ''}`} onClick={() => setTab('invoices')}>Hóa đơn &amp; Khớp thanh toán</button>
          <button type="button" className={`tab-btn ${tab === 'aging' ? 'active' : ''}`} onClick={() => setTab('aging')}>Phân tích Tuổi nợ 5 nhóm (Aging)</button>
          <button type="button" className={`tab-btn ${tab === 'dunning' ? 'active' : ''}`} onClick={() => setTab('dunning')}>Lịch Nhắc nợ AR 131 &amp; VietQR ({dunning?.totalCount ?? 0})</button>
        </div>

        <Flash msg={msg} onClose={() => setMsg(null)} />

        {tab === 'invoices' ? (
          <>
            <div className="filter-bar">
              <div className="f-item" style={{ flex: 2 }}>
                <label>Tìm số hóa đơn / Tên đối tác / MST</label>
                <input value={q} onChange={e => { setQ(e.target.value); setPage(1) }} placeholder="HD-AR, TikTok, MST..." />
              </div>
              <div className="f-item">
                <label>Phân hệ công nợ</label>
                <select value={kind} onChange={e => { setKind(e.target.value); setPage(1) }}>
                  <option value="">Tất cả (Phải thu &amp; Phải trả)</option>
                  <option value="AR">Phải thu (TK 131)</option>
                  <option value="AP">Phải trả (TK 331)</option>
                </select>
              </div>
              <div className="f-item">
                <label>Trạng thái</label>
                <select value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}>
                  <option value="">— Tất cả —</option>
                  <option value="Draft">Nháp (Draft)</option>
                  <option value="Issued">Đã phát hành</option>
                  <option value="PartiallyPaid">Thanh toán 1 phần</option>
                  <option value="Paid">Đã tất toán</option>
                </select>
              </div>
              <button type="button" className="btn sm" onClick={() => { setPage(1); loadInvoices() }}>Tìm kiếm</button>
            </div>

            <div className="table-wrap" data-no-row-detail="true">
              <table>
                <thead>
                  <tr>
                    <th>Số HĐ</th><th>Loại</th><th>Đối tác (131/331)</th><th>Ngày HĐ / Hạn TT</th>
                    <th className="right">Tổng tiền</th><th className="right">Đã TT</th><th className="right">Còn lại</th>
                    <th>HT TT / VAT</th><th>Trạng thái</th><th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {invPaged.items.map(i => {
                    const st = INV_STATUS_VI[i.status] || { text: i.status, css: 'secondary' }
                    const remain = i.remainingAmount ?? Math.max(0, i.totalAmount - i.paidAmount)
                    const goDetail = () => {
                      window.getSelection?.()?.removeAllRanges()
                      nav(`/ar-ap/${i.id}`)
                    }
                    return (
                      <tr key={i.id} className="clickable" onClick={goDetail} onDoubleClick={goDetail}>
                        <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{i.invoiceNo}</td>
                        <td><span className={`badge ${i.invoiceKind === 'AR' ? 'primary' : 'warning'}`}>{i.invoiceKind}</span></td>
                        <td>
                          <div style={{ fontWeight: 600 }}>{i.partnerName}</div>
                          <div className="muted" style={{ fontSize: 11 }}>{i.partnerCode}{i.partnerTaxCode ? ` · MST ${i.partnerTaxCode}` : ''}</div>
                        </td>
                        <td>
                          <div>{fmtDate(i.invoiceDate)}</div>
                          <div className="muted" style={{ fontSize: 11 }}>Hạn: {fmtDate(i.dueDate)}</div>
                        </td>
                        <td className="right tnum">{fmtMoney(i.totalAmount)}</td>
                        <td className="right tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(i.paidAmount)}</td>
                        <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(remain)}</td>
                        <td>
                          <span className="badge secondary">{i.paymentMethod}</span>
                          {!i.vatEligible && <span className="badge danger" style={{ marginLeft: 4 }}>Loại VAT</span>}
                        </td>
                        <td><span className={`badge ${st.css}`}>{st.text}</span></td>
                        <td className="right" onClick={ev => ev.stopPropagation()}>
                          <div className="row" style={{ justifyContent: 'flex-end' }}>
                            <button type="button" className="btn ghost xs" onClick={goDetail}>Chi tiết →</button>
                            {i.status === 'Draft' && (
                              <button type="button" className="btn success xs" onClick={() => issueInvoice(i)}>Phát hành</button>
                            )}
                            {(i.status === 'Issued' || i.status === 'PartiallyPaid') && remain > 0 && (
                              <button type="button" className="btn xs" onClick={() => openMatch(i)}>Khớp TT</button>
                            )}
                            {i.invoiceKind === 'AR' && (
                              <button type="button" className="btn ghost xs" onClick={() => onOpenXml(i.id)}>TT78/Hilo</button>
                            )}
                            {i.invoiceKind === 'AR' && i.status !== 'Draft' && i.status !== 'Cancelled' && remain > 0 && (
                              <button
                                type="button"
                                className={`btn xs ${i.isDunningPaused ? 'warning' : 'ghost'}`}
                                onClick={async () => {
                                  try {
                                    const r = await api.pauseInvoiceDunning(i.id, { paused: !i.isDunningPaused })
                                    setMsg({ ok: true, text: r.data?.message || 'Đã cập nhật trạng thái nhắc nợ.' })
                                    loadInvoices()
                                  } catch (e) {
                                    setMsg({ ok: false, text: e.message })
                                  }
                                }}
                              >
                                {i.isDunningPaused ? 'Mở nhắc nợ' : 'Dừng nhắc'}
                              </button>
                            )}
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                  {invPaged.items.length === 0 && <tr><td colSpan={10} className="muted center" style={{ padding: 24 }}>Không có hóa đơn phù hợp.</td></tr>}
                </tbody>
              </table>
            </div>
            <PaginationBar page={invPaged.page} pageSize={pageSize} total={invPaged.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
          </>
        ) : tab === 'aging' ? (
          <>
            <div className="filter-bar">
              <div className="f-item" style={{ maxWidth: 260 }}>
                <label>Báo cáo tuổi nợ phân hệ</label>
                <select value={agingKind} onChange={e => { setAgingKind(e.target.value); setAgingPage(1) }}>
                  <option value="AR">Phải thu Khách hàng (AR - TK 131)</option>
                  <option value="AP">Phải trả Nhà cung cấp (AP - TK 331)</option>
                </select>
              </div>
              {aging && (
                <div className="row" style={{ flex: 1, justifyContent: 'flex-end' }}>
                  <span className="badge primary">Tổng dư {aging.kind}: {fmtMoney(aging.totalRemaining)}</span>
                  <span className="badge danger">Quá hạn: {fmtMoney(aging.overdueRemaining)}</span>
                  <span className="badge warning">{aging.kind === 'AR' ? 'DSO' : 'DPO'}: {aging.daysMetric} ngày</span>
                  {aging.kind === 'AR' && (
                    <button type="button" className="btn sm" disabled={dunningBusy} onClick={() => sendDunningBatch([])}>
                      {dunningBusy ? 'Đang gửi...' : 'Gửi Lô Nhắc nợ AR + VietQR'}
                    </button>
                  )}
                </div>
              )}
            </div>

            {aging && (
              <>
                <div className="section-h"><span>Tổng hợp Tuổi nợ theo Đối tác</span><span className="muted">Tính đến {fmtDate(aging.asOf)}</span></div>
                <div className="table-wrap" style={{ marginBottom: 18 }}>
                  <table>
                    <thead>
                      <tr>
                        <th>Mã ĐT</th><th>Tên đối tác</th><th className="right">Trong hạn</th>
                        <th className="right">1–30 ngày</th><th className="right">31–60 ngày</th>
                        <th className="right">61–90 ngày</th><th className="right">&gt; 90 ngày</th><th className="right">Tổng còn nợ</th>
                      </tr>
                    </thead>
                    <tbody>
                      {aging.partners.map(p => (
                        <tr key={p.partnerId}>
                          <td className="mono">{p.partnerCode}</td>
                          <td style={{ fontWeight: 600 }}>{p.partnerName}</td>
                          <td className="right tnum">{fmtMoney(p.current)}</td>
                          <td className="right tnum">{fmtMoney(p.days1To30)}</td>
                          <td className="right tnum">{fmtMoney(p.days31To60)}</td>
                          <td className="right tnum" style={{ color: 'var(--warn)' }}>{fmtMoney(p.days61To90)}</td>
                          <td className="right tnum" style={{ color: 'var(--err)', fontWeight: 700 }}>{fmtMoney(p.over90Days)}</td>
                          <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(p.totalRemaining)}</td>
                        </tr>
                      ))}
                      {aging.partners.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Không có công nợ chưa tất toán.</td></tr>}
                    </tbody>
                  </table>
                </div>

                <div className="section-h"><span>Chi tiết Hóa đơn quá hạn / chưa tất toán ({aging.invoices.length})</span></div>
                <div className="table-wrap" data-no-row-detail="true">
                  <table>
                    <thead>
                      <tr><th>Số HĐ</th><th>Đối tác</th><th>Ngày đến hạn</th><th className="right">Quá hạn</th><th>Nhóm tuổi nợ</th><th className="right">Còn lại</th></tr>
                    </thead>
                    <tbody>
                      {agingPaged.slice.map(r => (
                        <tr key={r.id} className="clickable" onClick={() => { window.getSelection?.()?.removeAllRanges(); nav(`/ar-ap/${r.id}`) }} onDoubleClick={() => { window.getSelection?.()?.removeAllRanges(); nav(`/ar-ap/${r.id}`) }}>
                          <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{r.invoiceNo}</td>
                          <td>{r.partnerName}</td>
                          <td>{fmtDate(r.dueDate)}</td>
                          <td className="right tnum">{r.daysPastDue} ngày</td>
                          <td><span className={`badge ${r.daysPastDue > 60 ? 'danger' : r.daysPastDue > 0 ? 'warning' : 'success'}`}>{r.bucket}</span></td>
                          <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(r.remainingAmount)}</td>
                        </tr>
                      ))}
                      {agingPaged.slice.length === 0 && <tr><td colSpan={6} className="muted center" style={{ padding: 20 }}>Không còn hóa đơn nợ.</td></tr>}
                    </tbody>
                  </table>
                </div>
                <PaginationBar page={agingPaged.safePage} pageSize={agingPageSize} total={agingPaged.total} onPage={setAgingPage} onPageSize={s => { setAgingPageSize(s); setAgingPage(1) }} />
              </>
            )}
          </>
        ) : (
          <>
            <div className="filter-bar">
              <div className="f-item" style={{ maxWidth: 220 }}>
                <label>Lọc nhóm tuổi nợ</label>
                <select value={dunningBucket} onChange={e => setDunningBucket(e.target.value)}>
                  <option value="all">Tất cả nhóm tuổi nợ</option>
                  <option value="Trong hạn">Trong hạn</option>
                  <option value="1-30 ngày">1–30 ngày</option>
                  <option value="31-60 ngày">31–60 ngày</option>
                  <option value="61-90 ngày">61–90 ngày</option>
                  <option value=">90 ngày">&gt;90 ngày</option>
                </select>
              </div>
              <div className="f-item" style={{ maxWidth: 240 }}>
                <label>Kênh gửi nhắc nợ hàng loạt</label>
                <select value={dunningChannel} onChange={e => setDunningChannel(e.target.value)}>
                  <option value="Email Brevo + Zalo ZNS">Email Brevo + Zalo ZNS</option>
                  <option value="Email Brevo">Email Brevo</option>
                  <option value="Zalo ZNS">Zalo ZNS</option>
                </select>
              </div>
              <div className="row" style={{ flex: 1, justifyContent: 'flex-end' }}>
                <button type="button" className="btn ghost sm" onClick={() => nav('/dunning')}>Cấu hình Cadence T-3/T+30</button>
                <button type="button" className="btn ghost sm" onClick={loadDunning}>Làm mới</button>
                <button type="button" className="btn sm" disabled={dunningBusy} onClick={() => sendDunningBatch()}>
                  {dunningBusy ? 'Đang phát hành...' : selectedScheduleIds.length > 0 ? `Gửi Nhắc nợ (${selectedScheduleIds.length} HĐ)` : 'Gửi Lô Nhắc nợ AR + VietQR'}
                </button>
              </div>
            </div>

            <div className="table-wrap" data-no-row-detail="true">
              <table>
                <thead>
                  <tr>
                    <th style={{ width: 34, textAlign: 'center' }}>
                      <input
                        type="checkbox"
                        aria-label="Chọn tất cả lịch nhắc nợ"
                        style={{ width: 15, height: 15 }}
                        checked={(dunning?.items || []).length > 0 && selectedScheduleIds.length === (dunning?.items || []).length}
                        onChange={() => {
                          const all = (dunning?.items || []).map(x => x.id)
                          setSelectedScheduleIds(selectedScheduleIds.length === all.length ? [] : all)
                        }}
                      />
                    </th>
                    <th>Mã lịch / Số HĐ</th>
                    <th>Đối tác &amp; Ngân hàng nhận</th>
                    <th>Nhóm tuổi nợ</th>
                    <th className="right">Còn phải thu (131)</th>
                    <th>Cấp nhắc &amp; Kênh</th>
                    <th>Liên kết VietQR</th>
                    <th>Trạng thái</th>
                    <th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {(dunning?.items || []).map(s => {
                    const checked = selectedScheduleIds.includes(s.id)
                    return (
                      <tr key={s.id}>
                        <td className="center">
                          <input
                            type="checkbox"
                            aria-label={`Chọn ${s.invoiceNo}`}
                            style={{ width: 15, height: 15 }}
                            checked={checked}
                            onChange={() => setSelectedScheduleIds(prev => prev.includes(s.id) ? prev.filter(x => x !== s.id) : [...prev, s.id])}
                          />
                        </td>
                        <td>
                          <div className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{s.invoiceNo}</div>
                          <div className="muted mono" style={{ fontSize: 11 }}>{s.scheduleCode} · Hạn {fmtDate(s.dueDate)}</div>
                        </td>
                        <td>
                          <div style={{ fontWeight: 600 }}>{s.partnerName}</div>
                          <div className="muted mono" style={{ fontSize: 11 }}>{s.partnerCode} · BIN {s.bankBin} ({s.bankAccountNo})</div>
                        </td>
                        <td>
                          <span className={`badge ${s.daysOverdue > 60 ? 'danger' : s.daysOverdue > 0 ? 'warning' : 'success'}`}>{s.agingBucket}</span>
                          <div className="muted" style={{ fontSize: 11, marginTop: 2 }}>Quá hạn <b>{s.daysOverdue}</b> ngày</div>
                        </td>
                        <td className="right tnum" style={{ fontWeight: 700, color: s.remainingAmount > 0 ? 'var(--err)' : 'var(--ok)' }}>{fmtMoney(s.remainingAmount)}</td>
                        <td>
                          <div style={{ fontWeight: 600, fontSize: 12 }}>Bậc {s.stageLevel}: {s.escalationStage}</div>
                          <div className="muted" style={{ fontSize: 11 }}>{s.channel} · Đã gửi {s.sentCount} lần</div>
                        </td>
                        <td>
                          {s.vietQrUrl ? (
                            <button type="button" className="btn ghost xs" onClick={() => setQrPreview(s)}>Xem mã VietQR</button>
                          ) : '—'}
                        </td>
                        <td>
                          <span className={`badge ${s.status === 'Paid' ? 'success' : s.status === 'Escalated' ? 'danger' : s.status === 'Sent' ? 'primary' : 'secondary'}`}>
                            {s.status === 'Paid' ? 'Đã tất toán' : s.status === 'Escalated' ? 'Thu hồi cấp 4' : s.status === 'Sent' ? 'Đã gửi QR' : 'Chờ gửi'}
                          </span>
                        </td>
                        <td className="right">
                          <button type="button" className="btn xs" disabled={dunningBusy || s.remainingAmount <= 0} onClick={() => sendDunningBatch([s.id])}>Gửi QR</button>
                        </td>
                      </tr>
                    )
                  })}
                  {(!dunning?.items || dunning.items.length === 0) && (
                    <tr><td colSpan={9} className="muted center" style={{ padding: 20 }}>Chưa có lịch nhắc nợ công nợ AR 131.</td></tr>
                  )}
                </tbody>
              </table>
            </div>
          </>
        )}
      </div>

      {qrPreview && (
        <Modal title={`Mã VietQR Động Công nợ — ${qrPreview.invoiceNo}`} onClose={() => setQrPreview(null)} wide>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 16 }}>
            <div style={{ textAlign: 'center', padding: 12, background: '#f0fdf4', borderRadius: 10, border: '1px solid var(--brand-border)' }}>
              <img src={qrPreview.vietQrUrl} alt={`VietQR ${qrPreview.invoiceNo}`} style={{ width: '100%', maxWidth: 220, borderRadius: 8, background: '#fff', padding: 6 }} />
              <div className="mono" style={{ fontSize: 11, wordBreak: 'break-all', marginTop: 8 }}>{qrPreview.vietQrUrl}</div>
            </div>
            <div style={{ display: 'grid', gap: 8, alignContent: 'start' }}>
              <div className="dl">
                <div className="dl-item"><span className="k">Đối tác</span><span className="v">{qrPreview.partnerName}</span></div>
                <div className="dl-item"><span className="k">Số tiền phải thu</span><span className="v tnum" style={{ color: 'var(--err)' }}>{fmtMoney(qrPreview.remainingAmount)}</span></div>
                <div className="dl-item"><span className="k">Ngân hàng nhận</span><span className="v mono">BIN {qrPreview.bankBin} · {qrPreview.bankAccountNo}</span></div>
                <div className="dl-item"><span className="k">Nhóm tuổi nợ</span><span className="v">{qrPreview.agingBucket} ({qrPreview.daysOverdue} ngày)</span></div>
              </div>
              <div>
                <label>Chuỗi EMVCo VietQR (NAPAS 247)</label>
                <textarea readOnly rows={3} className="mono" style={{ fontSize: 11 }} value={qrPreview.vietQrPayload || ''} />
              </div>
            </div>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 14 }}>
            <button type="button" className="btn gray sm" onClick={() => setQrPreview(null)}>Đóng</button>
            <button type="button" className="btn sm" disabled={dunningBusy || qrPreview.remainingAmount <= 0} onClick={() => { sendDunningBatch([qrPreview.id]); setQrPreview(null) }}>Gửi nhắc nợ + VietQR ngay</button>
          </div>
        </Modal>
      )}

      {showCreate && (
        <Modal title="Lập Hóa đơn Công nợ AR (131) / AP (331)" onClose={() => setShowCreate(false)} wide>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}>
              <label>Loại hóa đơn</label>
              <select value={form.invoiceKind} onChange={e => setForm({ ...form, invoiceKind: e.target.value })}>
                <option value="AR">AR — Bán ra (Phải thu TK 131)</option>
                <option value="AP">AP — Mua vào (Phải trả TK 331)</option>
              </select>
            </div>
            <div style={{ flex: 2 }}>
              <label>Đối tác *</label>
              <select value={form.partnerId} onChange={e => setForm({ ...form, partnerId: e.target.value })}>
                <option value="">— Chọn Khách hàng / NCC —</option>
                {partners.map(p => <option key={p.id} value={p.id}>{p.partnerCode} — {p.partnerName} ({p.partnerGroup})</option>)}
              </select>
            </div>
            <div style={{ flex: 1 }}>
              <label>Số HĐ (tự sinh nếu trống)</label>
              <input value={form.invoiceNo} onChange={e => setForm({ ...form, invoiceNo: e.target.value })} placeholder="HD-AR-..." />
            </div>
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Ngày hóa đơn</label><input type="date" value={form.invoiceDate} onChange={e => setForm({ ...form, invoiceDate: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Hạn thanh toán</label><input type="date" value={form.dueDate} onChange={e => setForm({ ...form, dueDate: e.target.value })} /></div>
            <div style={{ flex: 1 }}>
              <label>Hình thức thanh toán</label>
              <select value={form.paymentMethod} onChange={e => setForm({ ...form, paymentMethod: e.target.value })}>
                <option value="BankTransfer">Chuyển khoản (UNC - 112)</option>
                <option value="Cash">Tiền mặt (111)</option>
                <option value="EWallet">Ví / Sàn TMĐT</option>
              </select>
            </div>
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Tiền hàng trước thuế</label><input type="number" value={form.subtotal} onChange={e => setForm({ ...form, subtotal: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Thuế suất GTGT (%)</label><input type="number" value={form.vatRate} onChange={e => setForm({ ...form, vatRate: e.target.value })} /></div>
            <div style={{ flex: 1 }}>
              <label>Trung tâm chi phí / Kênh</label>
              <select value={form.costCenterId} onChange={e => setForm({ ...form, costCenterId: e.target.value })}>
                <option value="">— Không gắn —</option>
                {costCenters.map(c => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
              </select>
            </div>
          </div>
          <div style={{ marginBottom: 12 }}><label>Ghi chú hóa đơn</label><input value={form.notes} onChange={e => setForm({ ...form, notes: e.target.value })} placeholder="Diễn giải hàng hóa / dịch vụ..." /></div>

          {cashVatWarning && (
            <Flash msg={{ ok: false, text: `Cảnh báo Luật VAT 48/2024: Hóa đơn mua vào >= 5.000.000đ (${fmtMoney(totalPreview)}) thanh toán Tiền mặt sẽ KHÔNG đủ điều kiện khấu trừ thuế GTGT đầu vào 1331!` }} />
          )}

          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
            <div className="tnum" style={{ fontWeight: 700 }}>Tổng thanh toán dự kiến: <span style={{ color: 'var(--brand)' }}>{fmtMoney(totalPreview)}</span></div>
            <div className="row">
              <button type="button" className="btn gray sm" onClick={() => setShowCreate(false)}>Hủy</button>
              <button type="button" className="btn sm" onClick={createInvoice} disabled={!form.partnerId}>Lưu Hóa đơn (Draft)</button>
            </div>
          </div>
        </Modal>
      )}

      {matchInv && (
        <Modal title={`Khớp Thanh toán Hóa đơn ${matchInv.invoiceNo}`} onClose={() => setMatchInv(null)}>
          <div className="dl">
            <div className="dl-item"><span className="k">Đối tác</span><span className="v">{matchInv.partnerName}</span></div>
            <div className="dl-item"><span className="k">Công nợ còn lại</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(matchInv.remainingAmount ?? (matchInv.totalAmount - matchInv.paidAmount))}</span></div>
          </div>
          <div style={{ marginBottom: 10 }}><label>Số tiền thanh toán *</label><input type="number" value={payForm.amount} onChange={e => setPayForm({ ...payForm, amount: e.target.value })} /></div>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}>
              <label>Kênh tiền (111 / 112)</label>
              <select value={payForm.paymentMethod} onChange={e => setPayForm({ ...payForm, paymentMethod: e.target.value })}>
                <option value="BankTransfer">Ngân hàng (TK 112)</option>
                <option value="Cash">Tiền mặt (TK 111)</option>
              </select>
            </div>
            <div style={{ flex: 1 }}><label>Ngày chứng từ</label><input type="date" value={payForm.paymentDate} onChange={e => setPayForm({ ...payForm, paymentDate: e.target.value })} /></div>
          </div>
          <div style={{ marginBottom: 10 }}><label>Số UNC / Tham chiếu ngân hàng</label><input value={payForm.bankRef} onChange={e => setPayForm({ ...payForm, bankRef: e.target.value })} placeholder="VCB-2026-..." /></div>
          <div style={{ marginBottom: 14 }}><label>Ghi chú</label><input value={payForm.notes} onChange={e => setPayForm({ ...payForm, notes: e.target.value })} /></div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setMatchInv(null)}>Hủy</button>
            <button type="button" className="btn success sm" onClick={submitMatch}>Xác nhận Khớp &amp; Ghi Sổ</button>
          </div>
        </Modal>
      )}
    </div>
  )
}
