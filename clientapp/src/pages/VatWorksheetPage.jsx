import React, { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Flash, Icon, PaginationBar, paginateClient } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

export function VatWorksheetPage({ onOpenXml, onDownload }) {
  const [searchParams, setSearchParams] = useSearchParams()
  const [ws, setWs] = useState(null)
  const [decls, setDecls] = useState([])
  const [tab, setTab] = useState(searchParams.get('tab') || 'out') // out | in | decl
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [periodCode, setPeriodCode] = useState(new Date().toISOString().slice(0, 7))
  const [carry22, setCarry22] = useState(0)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [msg, setMsg] = useState(null)
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    const t = searchParams.get('tab')
    if (t && ['out', 'in', 'decl'].includes(t)) setTab(t)
  }, [searchParams])

  const switchTab = (next) => {
    setTab(next)
    setPage(1)
    setSearchParams(next === 'out' ? {} : { tab: next })
  }

  const load = () => {
    api.vatWorksheet({ from, to }).then(r => setWs(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
    api.taxDeclarations().then(r => setDecls(r.data || []))
  }
  useEffect(() => { load() }, [from, to])

  const postDeduction = async () => {
    setBusy(true); setMsg(null)
    try {
      const r = await api.postVatDeduction({ from: from || null, to: to || null, actor: 'tax_acc' })
      setMsg({ ok: true, text: `Đã lập bút toán khấu trừ VAT ${r.data.entryNo}: ${fmtMoney(r.data.amount)} (Nợ 33311 / Có 1331).` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) } finally { setBusy(false) }
  }

  const generateDecl = async () => {
    setBusy(true); setMsg(null)
    try {
      const r = await api.generateTaxDecl({ formCode: '01/GTGT', periodCode, carryForwardPrev22: Number(carry22) || 0, actor: 'tax_acc' })
      setMsg({ ok: true, text: `Đã lập Tờ khai ${r.data.declarationNo}: Phải nộp [40]=${fmtMoney(r.data.taxPayable40)}, Chuyển kỳ sau [43]=${fmtMoney(r.data.carryForwardNext43)}.` })
      setTab('decl')
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) } finally { setBusy(false) }
  }

  const submitDecl = async (d) => {
    try {
      await api.submitTaxDecl(d.id, 'tax_acc')
      setMsg({ ok: true, text: `Đã nộp tờ khai ${d.declarationNo} lên Cổng Thuế.` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const lines = tab === 'out' ? (ws?.outputLines || []) : (ws?.inputLines || [])
  const { slice, total, safePage } = paginateClient(lines, page, pageSize)

  const exportVatTab = (kind) => {
    const title = tab === 'out' ? 'Bảng kê Hóa đơn Bán ra GTGT (TK 33311)' : 'Bảng kê Hóa đơn Mua vào GTGT (TK 1331)'
    const fileBase = tab === 'out' ? 'bang-ke-vat-ban-ra-3331' : 'bang-ke-vat-mua-vao-1331'
    return api.exportCurrentTable(
      kind,
      title,
      ['Số HĐ', 'Ngày HĐ', 'Đối tác', 'MST', 'Tiền hàng', 'Thuế suất %', 'Tiền thuế VAT', 'PTTT', 'Điều kiện khấu trừ'],
      lines.map(x => [
        x.invoiceNo,
        fmtDate(x.invoiceDate),
        x.partnerName,
        x.partnerTaxCode || '—',
        Number(x.subtotal || 0),
        x.vatRate,
        Number(x.vatAmount || 0),
        x.paymentMethod,
        x.vatEligible ? 'Đủ ĐK' : 'Loại khấu trừ'
      ]),
      fileBase
    )
  }

  useVinaPageExport({
    title: tab === 'decl' ? 'Tờ khai Thuế 01/GTGT & Hóa đơn TT78' : (tab === 'out' ? 'Bảng kê Hóa đơn Bán ra (3331)' : 'Bảng kê Hóa đơn Mua vào (1331)'),
    onExportExcel: () => (tab === 'decl' ? api.exportTax01GtgtXlsx({ from, to }) : exportVatTab('xlsx')),
    onExportPdf: () => (tab === 'decl' ? api.exportTax01GtgtPdf({ from, to }) : exportVatTab('pdf'))
  }, [tab, from, to, lines])

  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Bảng kê VAT (1331/33311), Tờ khai Thuế 01/GTGT &amp; Hóa đơn ĐT TT78</h2>
          <div className="muted">Tự động kiểm tra ngưỡng không tiền mặt 5 triệu (Luật 48/2024), kết chuyển khấu trừ &amp; kết xuất Tờ khai 01/GTGT</div>
        </div>
        <div className="row">
          <button type="button" className="btn ghost sm" onClick={() => onOpenXml(0)}><Icon.Xml /> XML TT78 / Hilo</button>
          <button type="button" className="btn sm" disabled={busy || !ws || ws.netDeductibleVat <= 0} onClick={postDeduction}>
            {busy ? 'Đang kết chuyển...' : 'Kết chuyển VAT (33311/1331)'}
          </button>
        </div>
      </div>

      <div className="filter-bar">
        <div className="f-item"><label>Từ ngày</label><input type="date" value={from} onChange={e => { setFrom(e.target.value); setPage(1) }} /></div>
        <div className="f-item"><label>Đến ngày</label><input type="date" value={to} onChange={e => { setTo(e.target.value); setPage(1) }} /></div>
        <div className="f-item" style={{ maxWidth: 150 }}><label>Kỳ tờ khai 01/GTGT</label><input value={periodCode} onChange={e => setPeriodCode(e.target.value)} /></div>
        <div className="f-item" style={{ maxWidth: 160 }}><label>Khấu trừ kỳ trước [22]</label><input type="number" value={carry22} onChange={e => setCarry22(e.target.value)} /></div>
        <button type="button" className="btn success sm" disabled={busy} onClick={generateDecl}>+ Lập Tờ khai 01/GTGT</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {ws && (
        <div className="kpi-grid" style={{ marginBottom: 16 }}>
          <div className="kpi"><div className="kpi-label">VAT Đầu ra [35] (33311)</div><div className="kpi-val" style={{ color: 'var(--brand)' }}>{fmtMoney(ws.outputVatGl)}</div><div className="kpi-sub"><span>Theo HĐ AR: {fmtMoney(ws.outputVatInvoices)}</span></div></div>
          <div className="kpi"><div className="kpi-label">VAT Đầu vào được khấu trừ [25]</div><div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtMoney(ws.inputVatGl)}</div><div className="kpi-sub"><span>Đủ ĐK theo HĐ: {fmtMoney(ws.eligibleInputVatInvoices)}</span></div></div>
          <div className="kpi"><div className="kpi-label">Đầu vào KHÔNG đủ ĐK khấu trừ</div><div className="kpi-val" style={{ color: ws.ineligibleInputVatInvoices > 0 ? 'var(--err)' : 'var(--muted)' }}>{fmtMoney(ws.ineligibleInputVatInvoices)}</div><div className="kpi-sub"><span>TM ≥ 5 triệu / MST rủi ro</span></div></div>
          <div className="kpi"><div className="kpi-label">Số thuế được khấu trừ kỳ này</div><div className="kpi-val">{fmtMoney(ws.netDeductibleVat)}</div><div className="kpi-sub"><span>Min([35], [25])</span></div></div>
          <div className="kpi"><div className="kpi-label">Phải nộp [40] / Chuyển kỳ sau [43]</div><div className="kpi-val" style={{ color: ws.vatPayable > 0 ? 'var(--warn)' : 'var(--ok)' }}>{ws.vatPayable > 0 ? fmtMoney(ws.vatPayable) : fmtMoney(ws.vatCarriedForward)}</div><div className="kpi-sub"><span>{ws.vatPayable > 0 ? 'Thuế GTGT phải nộp [40]' : 'Khấu trừ kỳ sau [43]'}</span></div></div>
        </div>
      )}

      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'out' ? 'active' : ''}`} onClick={() => switchTab('out')}>Bảng kê Bán ra 3331 ({ws?.outputLines?.length || 0})</button>
        <button type="button" className={`tab-btn ${tab === 'in' ? 'active' : ''}`} onClick={() => switchTab('in')}>Bảng kê Mua vào 1331 ({ws?.inputLines?.length || 0})</button>
        <button type="button" className={`tab-btn ${tab === 'decl' ? 'active' : ''}`} onClick={() => switchTab('decl')}>Tờ khai 01/GTGT &amp; TT78 ({decls.length})</button>
      </div>

      <div className="flash ok" style={{ marginBottom: 14, background: '#f8fafc', borderColor: '#dbe4f0', color: '#334155' }}>
        <span>
          <strong>Công thức Khấu trừ 01/GTGT:</strong> Đầu ra <strong>[35]</strong> ({fmtMoney(ws?.outputVatGl || 0)}) − Đầu vào đủ ĐK <strong>[25]</strong> ({fmtMoney(ws?.inputVatGl || 0)}) ⇒{' '}
          {ws?.vatPayable > 0 ? <>Thuế phải nộp <strong>[40] = {fmtMoney(ws.vatPayable)}</strong></> : <>Khấu trừ chuyển kỳ sau <strong>[43] = {fmtMoney(ws?.vatCarriedForward || 0)}</strong></>}. Hóa đơn mua ≥ 5.000.000đ thanh toán tiền mặt tự động loại khỏi [25].
        </span>
      </div>

      {tab === 'decl' ? (
        <div className="table-wrap">
          <table>
            <thead><tr><th>Số tờ khai</th><th>Mẫu / Kỳ</th><th className="right">Đầu vào [24]</th><th className="right">Đủ ĐK [25]</th><th className="right">Đầu ra [35]</th><th className="right">Phải nộp [40]</th><th className="right">Chuyển kỳ sau [43]</th><th>TT78 CQT</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {decls.map(d => (
                <tr key={d.id}>
                  <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{d.declarationNo}</td>
                  <td><span className="badge info">{d.formCode}</span> <span className="mono">{d.periodCode}</span></td>
                  <td className="right tnum">{fmtMoney(d.inputVat24)}</td>
                  <td className="right tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(d.eligibleInputVat25)}</td>
                  <td className="right tnum">{fmtMoney(d.outputVat35)}</td>
                  <td className="right tnum" style={{ fontWeight: 700, color: d.taxPayable40 > 0 ? 'var(--warn)' : undefined }}>{fmtMoney(d.taxPayable40)}</td>
                  <td className="right tnum">{fmtMoney(d.carryForwardNext43)}</td>
                  <td><span className="badge primary">{d.tt78AcceptedCount} HĐ CQT</span></td>
                  <td><span className={`badge ${d.status === 'Submitted' ? 'success' : 'warning'}`}>{d.status}</span></td>
                  <td className="right">
                    {d.status === 'Draft' && <button type="button" className="btn success xs" onClick={() => submitDecl(d)}>Nộp Cổng Thuế</button>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : (
        <>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Số HĐ</th><th>Ngày</th><th>Đối tác</th><th>MST</th><th className="right">Tiền hàng</th><th className="right">VAT %</th><th className="right">Tiền thuế VAT</th><th>PTTT / Khấu trừ</th><th>CQT / Hilo</th></tr></thead>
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
                        <button type="button" className="btn ghost xs" onClick={() => onOpenXml(x.id)}>{x.cqtCode || x.hiloSyncStatus}</button>
                      ) : <span className="muted">{x.note}</span>}
                    </td>
                  </tr>
                ))}
                {slice.length === 0 && <tr><td colSpan={9} className="muted center" style={{ padding: 24 }}>Chưa có hóa đơn trong kỳ kê khai.</td></tr>}
              </tbody>
            </table>
          </div>
          <PaginationBar page={safePage} pageSize={pageSize} total={total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
        </>
      )}
    </div>
  )
}
