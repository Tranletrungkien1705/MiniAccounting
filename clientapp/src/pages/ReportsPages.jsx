import React, { useEffect, useState } from 'react'
import { api, fmtMoney } from '../api'
import { ACC_TYPE_VI, Flash, Icon, PaginationBar, downloadCsv, paginateClient } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

export function TrialBalancePage({ onSelectAccount, onDownload }) {
  const [rows, setRows] = useState([])
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  const load = () => api.trialBalance({ from, to }).then(r => setRows(r.data || []))
  useEffect(() => { load() }, [from, to])

  useVinaPageExport({
    title: 'Báo cáo Tài chính B02-DN & B01-DN',
    onExportExcel: () => api.exportLedgerXlsx({ from, to }),
    onExportPdf: () => api.exportReportsPdf({ from, to })
  }, [from, to])

  const filtered = rows.filter(r => !q.trim() || `${r.code} ${r.name}`.toLowerCase().includes(q.trim().toLowerCase()))
  const { slice, total, safePage } = paginateClient(filtered, page, pageSize)

  const sumOpDr = filtered.reduce((s, r) => s + (r.openingDebit || 0), 0)
  const sumOpCr = filtered.reduce((s, r) => s + (r.openingCredit || 0), 0)
  const sumDr = filtered.reduce((s, r) => s + (r.debit || 0), 0)
  const sumCr = filtered.reduce((s, r) => s + (r.credit || 0), 0)
  const sumClDr = filtered.reduce((s, r) => s + (r.closingDebit || 0), 0)
  const sumClCr = filtered.reduce((s, r) => s + (r.closingCredit || 0), 0)

  const exportTrial = (kind) => api.exportCurrentTable(
    kind,
    'Bảng Cân đối Số phát sinh 6 cột',
    ['Mã TK', 'Tên tài khoản', 'Loại TK', 'Đầu kỳ Nợ', 'Đầu kỳ Có', 'PS Nợ', 'PS Có', 'Cuối kỳ Nợ', 'Cuối kỳ Có'],
    filtered.map(r => [
      r.code,
      r.name,
      (ACC_TYPE_VI[r.type] || { text: r.type }).text,
      Number(r.openingDebit || 0),
      Number(r.openingCredit || 0),
      Number(r.debit || 0),
      Number(r.credit || 0),
      Number(r.closingDebit || 0),
      Number(r.closingCredit || 0)
    ]),
    'can-doi-phat-sinh-6-cot'
  )

  useVinaPageExport({
    title: 'Bảng Cân đối Số phát sinh 6 cột',
    onExportExcel: () => exportTrial('xlsx'),
    onExportPdf: () => exportTrial('pdf')
  }, [filtered])

  return (
    <div className="card" style={{ padding: 0 }}>
      <div className="card-header" style={{ padding: '16px 20px 12px', marginBottom: 0 }}>
        <div>
          <h2 className="card-title">Bảng Cân đối Số phát sinh 6 cột (S06-DN / TT133-TT200)</h2>
          <div className="muted">Nhấn vào bất kỳ tài khoản để mở chi tiết Sổ cái</div>
        </div>
        <div className="row">
          <span className={`badge ${sumDr === sumCr && sumClDr === sumClCr ? 'success' : 'danger'}`}>
            {sumDr === sumCr && sumClDr === sumClCr ? 'Cân đối 100% Nợ = Có' : 'Lệch cân đối'}
          </span>
          <button type="button" className="btn ghost sm" onClick={() => downloadCsv('can-doi-phat-sinh-6cot.csv', ['MaTK', 'TenTK', 'DauNo', 'DauCo', 'PSNo', 'PSCo', 'CuoiNo', 'CuoiCo'], filtered.map(r => [r.code, r.name, r.openingDebit, r.openingCredit, r.debit, r.credit, r.closingDebit, r.closingCredit]))}>CSV</button>
        </div>
      </div>

      <div style={{ padding: '12px 20px' }}>
        <div className="filter-bar" style={{ marginBottom: 0 }}>
          <div className="f-item" style={{ flex: 2 }}><label>Lọc mã / tên TK</label><input value={q} onChange={e => { setQ(e.target.value); setPage(1) }} placeholder="111, 131, 641..." /></div>
          <div className="f-item"><label>Từ ngày</label><input type="date" value={from} onChange={e => { setFrom(e.target.value); setPage(1) }} /></div>
          <div className="f-item"><label>Đến ngày</label><input type="date" value={to} onChange={e => { setTo(e.target.value); setPage(1) }} /></div>
        </div>
      </div>

      <div className="table-wrap" data-no-row-detail="true" style={{ borderLeft: 'none', borderRight: 'none', borderRadius: 0 }}>
        <table>
          <thead>
            <tr>
              <th>Mã TK</th><th>Tên tài khoản</th><th>Loại</th>
              <th className="right">Đầu kỳ Nợ</th><th className="right">Đầu kỳ Có</th>
              <th className="right">PS Nợ</th><th className="right">PS Có</th>
              <th className="right">Cuối kỳ Nợ</th><th className="right">Cuối kỳ Có</th>
            </tr>
          </thead>
          <tbody>
            {slice.map(r => {
              const t = ACC_TYPE_VI[r.type] || { text: r.type, css: 'secondary' }
              return (
                <tr key={r.code} className="clickable" onClick={() => onSelectAccount(r.code)} onDoubleClick={() => onSelectAccount(r.code)}>
                  <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{r.code}</td>
                  <td>{r.name}</td>
                  <td><span className={`badge ${t.css}`}>{t.text}</span></td>
                  <td className="right tnum">{fmtMoney(r.openingDebit)}</td>
                  <td className="right tnum">{fmtMoney(r.openingCredit)}</td>
                  <td className="right tnum">{fmtMoney(r.debit)}</td>
                  <td className="right tnum">{fmtMoney(r.credit)}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(r.closingDebit)}</td>
                  <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(r.closingCredit)}</td>
                </tr>
              )
            })}
          </tbody>
          <tfoot>
            <tr>
              <td colSpan={3} className="right">TỔNG CỘNG CÂN ĐỐI</td>
              <td className="right tnum">{fmtMoney(sumOpDr)}</td>
              <td className="right tnum">{fmtMoney(sumOpCr)}</td>
              <td className="right tnum" style={{ color: sumDr === sumCr ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(sumDr)}</td>
              <td className="right tnum" style={{ color: sumDr === sumCr ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(sumCr)}</td>
              <td className="right tnum" style={{ color: sumClDr === sumClCr ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(sumClDr)}</td>
              <td className="right tnum" style={{ color: sumClDr === sumClCr ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(sumClCr)}</td>
            </tr>
          </tfoot>
        </table>
      </div>
      <PaginationBar page={safePage} pageSize={pageSize} total={total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
    </div>
  )
}

export function FinancialReportsPage({ onSelectAccount, onDownload }) {
  const [inc, setInc] = useState(null)
  const [bs, setBs] = useState(null)
  const [periods, setPeriods] = useState([])
  const [periodId, setPeriodId] = useState('')
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [msg, setMsg] = useState(null)

  const load = () => {
    api.income({ from, to }).then(r => setInc(r.data))
    api.balanceSheet({ asOf: to }).then(r => setBs(r.data))
    api.fiscalPeriods({ page: 1, pageSize: 25 }).then(r => setPeriods(r.data?.items || []))
  }
  useEffect(() => { load() }, [from, to])

  useVinaPageExport({
    title: 'Báo cáo Tài chính B02-DN & B01-DN',
    onExportExcel: () => api.exportLedgerXlsx({ from, to }),
    onExportPdf: () => api.exportReportsPdf({ from, to })
  }, [from, to])

  const close = async () => {
    try {
      await api.closing(periodId ? Number(periodId) : undefined)
      setMsg({ ok: true, text: 'Đã kết chuyển toàn diện doanh thu/chi phí (gồm 641, 8211) qua TK 911 → 421.' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Báo cáo Tài chính Chuẩn TT133 / TT200 (B02-DN &amp; B01-DN)</h2>
          <div className="muted">Đã bao gồm đầy đủ TK 641 (Chi phí bán hàng) &amp; TK 8211 (Thuế TNDN) khớp 100% giữa KQKD và CĐKT</div>
        </div>
        <div className="row">
          <button type="button" className="btn sm" onClick={close}>Kết chuyển cuối kỳ (911 → 421)</button>
        </div>
      </div>

      <div className="filter-bar">
        <div className="f-item"><label>Từ ngày</label><input type="date" value={from} onChange={e => setFrom(e.target.value)} /></div>
        <div className="f-item"><label>Đến ngày / Tính đến</label><input type="date" value={to} onChange={e => setTo(e.target.value)} /></div>
        <div className="f-item">
          <label>Kỳ kết chuyển 911</label>
          <select value={periodId} onChange={e => setPeriodId(e.target.value)}>
            <option value="">Toàn bộ phát sinh chưa kết chuyển</option>
            {periods.map(p => <option key={p.id} value={p.id}>{p.periodCode} — {p.periodName} ({p.status})</option>)}
          </select>
        </div>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {inc && bs && (
        <div className="flash ok" style={{ marginBottom: 14, background: '#f0f9ff', borderColor: '#bae6fd', color: '#0f172a' }}>
          <span>
            <strong>Phương trình Kiểm toán:</strong>{' '}
            Tài sản <strong>{fmtMoney(bs.totalAssets)}</strong> {bs.totalAssets === bs.totalLiab + bs.totalEquity ? '=' : '≠'} Nguồn vốn <strong>{fmtMoney(bs.totalLiab + bs.totalEquity)}</strong>{' '}
            · Kết chuyển B02-DN (511/515/711 − 521/632/641/642/635/811/8211 → TK 911 → TK 421): LN sau thuế <strong>{fmtMoney(inc.netProfit)}</strong>. Bấm vào từng dòng tài khoản để soi Sổ cái.
          </span>
        </div>
      )}

      <div className="two-col">
        {inc && (
          <div className="table-wrap" data-no-row-detail="true">
            <table>
              <thead><tr><th colSpan={2}>Báo cáo Kết quả Kinh doanh (B02-DN)</th></tr></thead>
              <tbody>
                <tr className="clickable" onClick={() => onSelectAccount('511')}><td>1. Doanh thu bán hàng &amp; CCDV (TK 511)</td><td className="right tnum">{fmtMoney(inc.revenue)}</td></tr>
                <tr className="clickable" onClick={() => onSelectAccount('521')}><td>2. Các khoản giảm trừ doanh thu (TK 521)</td><td className="right tnum">({fmtMoney(inc.deductions)})</td></tr>
                <tr><td style={{ fontWeight: 700 }}>3. Doanh thu thuần (1 - 2)</td><td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(inc.netRevenue)}</td></tr>
                <tr className="clickable" onClick={() => onSelectAccount('632')}><td>4. Giá vốn hàng bán (TK 632)</td><td className="right tnum">({fmtMoney(inc.cogs)})</td></tr>
                <tr><td style={{ fontWeight: 700 }}>5. Lợi nhuận gộp (3 - 4)</td><td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(inc.grossProfit)}</td></tr>
                <tr className="clickable" onClick={() => onSelectAccount('515')}><td>6. Doanh thu hoạt động tài chính (TK 515)</td><td className="right tnum">{fmtMoney(inc.finRevenue)}</td></tr>
                <tr className="clickable" onClick={() => onSelectAccount('635')}><td>7. Chi phí tài chính (TK 635)</td><td className="right tnum">({fmtMoney(inc.finExpense)})</td></tr>
                <tr className="clickable" onClick={() => onSelectAccount('641')}><td>8. Chi phí bán hàng — Sàn/Ads/KOC (TK 641)</td><td className="right tnum">({fmtMoney(inc.sellingExpense)})</td></tr>
                <tr className="clickable" onClick={() => onSelectAccount('642')}><td>9. Chi phí quản lý doanh nghiệp (TK 642)</td><td className="right tnum">({fmtMoney(inc.adminExpense)})</td></tr>
                <tr><td style={{ fontWeight: 700 }}>10. Lợi nhuận thuần từ HĐKD</td><td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(inc.operatingProfit)}</td></tr>
                <tr className="clickable" onClick={() => onSelectAccount('8211')}><td>11. Chi phí thuế TNDN hiện hành (TK 8211)</td><td className="right tnum">({fmtMoney(inc.citExpense)})</td></tr>
              </tbody>
              <tfoot>
                <tr>
                  <td>12. LỢI NHUẬN SAU THUẾ TNDN</td>
                  <td className="right tnum" style={{ color: inc.netProfit >= 0 ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(inc.netProfit)}</td>
                </tr>
              </tfoot>
            </table>
          </div>
        )}
        {bs && (
          <div className="table-wrap" data-no-row-detail="true">
            <table>
              <thead><tr><th colSpan={2}>Bảng Cân đối Kế toán (B01-DN)</th></tr></thead>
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
  )
}
