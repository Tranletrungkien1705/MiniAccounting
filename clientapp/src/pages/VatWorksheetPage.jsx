import React, { useEffect, useState } from 'react'
import { api, fmtDate, fmtMoney } from '../api'
import { Flash, Icon, PaginationBar, paginateClient } from '../components/UiKit'

export function VatWorksheetPage({ onOpenXml, onDownload }) {
  const [ws, setWs] = useState(null)
  const [tab, setTab] = useState('out') // out | in
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [msg, setMsg] = useState(null)
  const [busy, setBusy] = useState(false)

  const load = () => {
    api.vatWorksheet({ from, to })
      .then(r => setWs(r.data))
      .catch(e => setMsg({ ok: false, text: e.message }))
  }
  useEffect(() => { load() }, [from, to])

  const postDeduction = async () => {
    setBusy(true); setMsg(null)
    try {
      const r = await api.postVatDeduction({ from: from || null, to: to || null, actor: 'tax_acc' })
      setMsg({ ok: true, text: `Đã lập bút toán khấu trừ VAT ${r.data.entryNo}: ${fmtMoney(r.data.amount)} (Nợ 33311 / Có 1331).` })
      load()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setBusy(false)
    }
  }

  const lines = tab === 'out' ? (ws?.outputLines || []) : (ws?.inputLines || [])
  const { slice, total, safePage } = paginateClient(lines, page, pageSize)

  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Bảng kê &amp; Tờ khai Khấu trừ Thuế GTGT (TK 1331 vs TK 33311)</h2>
          <div className="muted">Tự động đối chiếu sổ cái &amp; hóa đơn, chặn khấu trừ hóa đơn TM ≥ 5 triệu theo Luật Thuế GTGT 48/2024/QH15</div>
        </div>
        <div className="row">
          <button type="button" className="btn ghost sm" onClick={() => onDownload(() => api.exportVatXlsx({ from, to }))}><Icon.Download /> Xuất Excel (.xlsx)</button>
          <button type="button" className="btn ghost sm" onClick={() => onDownload(() => api.exportVatPdf({ from, to }))}><Icon.Download /> In / Tải PDF</button>
          <button type="button" className="btn ghost sm" onClick={() => onOpenXml(0)}><Icon.Xml /> XML TT78 / Hilo</button>
          <button type="button" className="btn sm" disabled={busy || !ws || ws.netDeductibleVat <= 0} onClick={postDeduction}>
            {busy ? 'Đang kết chuyển...' : 'Kết chuyển Khấu trừ VAT (33311/1331)'}
          </button>
        </div>
      </div>

      <div className="filter-bar">
        <div className="f-item"><label>Từ ngày</label><input type="date" value={from} onChange={e => { setFrom(e.target.value); setPage(1) }} /></div>
        <div className="f-item"><label>Đến ngày</label><input type="date" value={to} onChange={e => { setTo(e.target.value); setPage(1) }} /></div>
        {ws && <div className="muted" style={{ alignSelf: 'center' }}>Kỳ tính thuế: <b>{ws.periodLabel}</b></div>}
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {ws && (
        <div className="kpi-grid" style={{ marginBottom: 16 }}>
          <div className="kpi">
            <div className="kpi-label">VAT Đầu ra Sổ cái (33311)</div>
            <div className="kpi-val" style={{ color: 'var(--brand)' }}>{fmtMoney(ws.outputVatGl)}</div>
            <div className="kpi-sub"><span>Theo HĐ AR: {fmtMoney(ws.outputVatInvoices)}</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">VAT Đầu vào được khấu trừ (1331)</div>
            <div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtMoney(ws.inputVatGl)}</div>
            <div className="kpi-sub"><span>Đủ ĐK theo HĐ: {fmtMoney(ws.eligibleInputVatInvoices)}</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">Đầu vào KHÔNG đủ ĐK khấu trừ</div>
            <div className="kpi-val" style={{ color: ws.ineligibleInputVatInvoices > 0 ? 'var(--err)' : 'var(--muted)' }}>{fmtMoney(ws.ineligibleInputVatInvoices)}</div>
            <div className="kpi-sub"><span>TM ≥ 5 triệu / MST rủi ro</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">Số thuế được khấu trừ bù trừ</div>
            <div className="kpi-val">{fmtMoney(ws.netDeductibleVat)}</div>
            <div className="kpi-sub"><span>Min(Đầu ra, Đầu vào)</span></div>
          </div>
          <div className="kpi">
            <div className="kpi-label">VAT Phải nộp / Chuyển kỳ sau</div>
            <div className="kpi-val" style={{ color: ws.vatPayable > 0 ? 'var(--warn)' : 'var(--ok)' }}>
              {ws.vatPayable > 0 ? fmtMoney(ws.vatPayable) : fmtMoney(ws.vatCarriedForward)}
            </div>
            <div className="kpi-sub"><span>{ws.vatPayable > 0 ? 'Còn phải nộp NSNN' : 'Còn được khấu trừ kỳ sau'}</span></div>
          </div>
        </div>
      )}

      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'out' ? 'active' : ''}`} onClick={() => { setTab('out'); setPage(1) }}>
          Bảng kê Bán ra — Đầu ra 3331 ({ws?.outputLines?.length || 0})
        </button>
        <button type="button" className={`tab-btn ${tab === 'in' ? 'active' : ''}`} onClick={() => { setTab('in'); setPage(1) }}>
          Bảng kê Mua vào — Đầu vào 1331 ({ws?.inputLines?.length || 0})
        </button>
      </div>

      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Số HĐ</th><th>Ngày</th><th>Đối tác</th><th>MST</th>
              <th className="right">Tiền hàng</th><th className="right">VAT %</th><th className="right">Tiền thuế VAT</th>
              <th>PTTT / Khấu trừ</th><th>CQT / Hilo</th>
            </tr>
          </thead>
          <tbody>
            {slice.map(x => (
              <tr key={x.id}>
                <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{x.invoiceNo}</td>
                <td>{fmtDate(x.invoiceDate)}</td>
                <td>{x.partnerName}</td>
                <td className="mono">{x.partnerTaxCode || '—'}</td>
                <td className="right tnum">{fmtMoney(x.subtotal)}</td>
                <td className="right tnum">{x.vatRate}%</td>
                <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(x.vatAmount)}</td>
                <td>
                  <span className="badge secondary">{x.paymentMethod}</span>
                  <span className={`badge ${x.vatEligible ? 'success' : 'danger'}`} style={{ marginLeft: 4 }}>
                    {x.vatEligible ? 'Đủ ĐK' : 'Loại khấu trừ'}
                  </span>
                </td>
                <td>
                  {x.invoiceKind === 'AR' ? (
                    <button type="button" className="btn ghost xs" onClick={() => onOpenXml(x.id)}>
                      {x.cqtCode || x.hiloSyncStatus}
                    </button>
                  ) : <span className="muted">{x.note}</span>}
                </td>
              </tr>
            ))}
            {slice.length === 0 && <tr><td colSpan={9} className="muted center" style={{ padding: 24 }}>Chưa có hóa đơn trong kỳ kê khai.</td></tr>}
          </tbody>
        </table>
      </div>
      <PaginationBar page={safePage} pageSize={pageSize} total={total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
    </div>
  )
}
