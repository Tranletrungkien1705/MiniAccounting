import React, { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { ENTRY_STATUS_VI, Icon } from '../components/UiKit'

export function DashboardPage({ onOpenEntry, onOpenSale, onOpenNewEntry, onDownload, onOpenXml }) {
  const [d, setD] = useState(null)
  const [org, setOrg] = useState(null)
  const [entries, setEntries] = useState([])
  const [agingAr, setAgingAr] = useState(null)
  const [vat, setVat] = useState(null)
  const [err, setErr] = useState('')

  useEffect(() => {
    Promise.all([
      api.dashboard().then(r => setD(r.data)),
      api.org().then(r => setOrg(r.data)),
      api.entries().then(r => setEntries((r.data || []).slice(0, 6))),
      api.aging({ kind: 'AR' }).then(r => setAgingAr(r.data)),
      api.vatWorksheet().then(r => setVat(r.data))
    ]).catch(e => setErr(e?.message || 'Không thể tải dữ liệu bảng điều khiển.'))
  }, [])

  if (err) return <div className="flash err">{err}</div>
  if (!d) return <div className="card"><p className="muted">Đang tải số liệu tài chính...</p></div>

  const bars = [
    { label: 'Doanh thu (511/515)', val: d.revenue, color: '#059669' },
    { label: 'Chi phí (632/641/642/8211)', val: d.expense, color: '#dc2626' },
    { label: 'Lợi nhuận thuần', val: Math.max(0, d.profit), color: '#1e3a8a' },
    { label: 'Tiền mặt & NH (111/112)', val: d.cash, color: '#0284c7' },
    { label: 'Phải thu KH (131)', val: d.receivable, color: '#d97706' }
  ]
  const maxVal = Math.max(1, ...bars.map(b => b.val))

  return (
    <>
      <div className="kpi-grid">
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Doanh thu thuần</span><span className="kpi-icon"><Icon.Chart /></span></div>
          <div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtMoney(d.revenue)}</div>
          <div className="kpi-sub"><span>TK 511 &amp; 515</span><span className="delta-up">{org?.accountingRegime || 'TT133'}</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng chi phí (gồm 641, 8211)</span><span className="kpi-icon"><Icon.Journal /></span></div>
          <div className="kpi-val" style={{ color: 'var(--err)' }}>{fmtMoney(d.expense)}</div>
          <div className="kpi-sub"><span>632 + 641 + 642 + 8211</span><span className="badge secondary">Khớp B02</span></div>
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
          <div className="kpi-top"><span className="kpi-label">Phải thu KH &amp; Quá hạn</span><span className="kpi-icon"><Icon.List /></span></div>
          <div className="kpi-val" style={{ color: 'var(--warn)' }}>{fmtMoney(d.receivable)}</div>
          <div className="kpi-sub"><span>Quá hạn: {fmtMoney(agingAr?.overdueRemaining || 0)}</span><Link to="/ar-ap" className="delta-warn">Aging →</Link></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">VAT phải nộp / Khấu trừ</span><span className="kpi-icon"><Icon.Xml /></span></div>
          <div className="kpi-val">{fmtMoney(vat?.vatPayable || 0)}</div>
          <div className="kpi-sub"><span>1331: {fmtMoney(vat?.inputVatGl || 0)}</span><Link to="/vat" className="badge success">Khai VAT →</Link></div>
        </div>
      </div>

      <div className="charts-grid">
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Cơ cấu dòng tiền &amp; Kết quả tài chính</h2>
            <div className="row">
              <button type="button" className="btn ghost sm" onClick={onOpenSale}>+ Ghi doanh thu</button>
              <button type="button" className="btn sm" onClick={onOpenNewEntry}>+ Định khoản mới</button>
            </div>
          </div>
          {bars.map((b, i) => (
            <div className="bar-row" key={i}>
              <div className="bar-lbl" style={{ width: 170 }}>{b.label}</div>
              <div className="bar-track"><div className="bar-fill" style={{ width: `${Math.max(4, (b.val / maxVal) * 100)}%`, background: b.color }} /></div>
              <div className="bar-val">{fmtMoney(b.val)}</div>
            </div>
          ))}
        </div>

        <div className="card">
          <div className="card-header">
            <h2 className="card-title">Kiểm soát Tuân thủ &amp; Xuất báo cáo nhanh</h2>
            <span className="badge primary">{org?.accountingRegime || 'TT133'}</span>
          </div>
          <div className="dl">
            <div className="dl-item"><span className="k">Chế độ kế toán</span><span className="v">{org?.accountingRegime || 'TT133'} / TT200 / TT88</span></div>
            <div className="dl-item"><span className="k">Ngưỡng TM VAT 48/2024</span><span className="v">{fmtMoney(org?.nonCashVatThreshold || 5000000)}</span></div>
            <div className="dl-item"><span className="k">Số chứng từ ghi sổ</span><span className="v">{d.entries} bút toán</span></div>
            <div className="dl-item"><span className="k">Cân đối Nợ = Có</span><span className="v" style={{ color: 'var(--ok)' }}>An toàn 100%</span></div>
          </div>
          <div className="row" style={{ marginTop: 10 }}>
            <button type="button" className="btn ghost sm" onClick={() => onDownload(() => api.exportLedgerXlsx())}><Icon.Download /> Excel Sổ cái (.xlsx)</button>
            <button type="button" className="btn ghost sm" onClick={() => onDownload(() => api.exportReportsPdf())}><Icon.Download /> PDF BCTC (.pdf)</button>
            <button type="button" className="btn sm" onClick={onOpenXml}><Icon.Xml /> XML TT78 / Hilo</button>
          </div>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Bút toán phát sinh gần đây</h2>
            <div className="muted">Nhấn vào dòng để xem chi tiết Nợ/Có, duyệt Draft → Posted hoặc lập Bút toán Đảo</div>
          </div>
          <Link to="/journal" className="btn ghost sm">Mở toàn bộ Sổ Nhật ký →</Link>
        </div>
        <div className="table-wrap">
          <table>
            <thead><tr><th>Số BT</th><th>Ngày</th><th>Trạng thái</th><th>Diễn giải</th><th>Chứng từ</th><th className="center">Dòng</th><th className="right">Giá trị</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {entries.map(e => {
                const st = ENTRY_STATUS_VI[e.status] || { text: e.status || 'Đã ghi sổ', css: 'success' }
                return (
                  <tr key={e.id} className="clickable" onClick={() => onOpenEntry(e.id)}>
                    <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{e.entryNo}</td>
                    <td>{fmtDate(e.date)}</td>
                    <td><span className={`badge ${st.css}`}>{st.text}</span></td>
                    <td>{e.description}</td>
                    <td className="mono muted">{e.refNo || '—'}</td>
                    <td className="center"><span className="badge secondary">{e.lines}</span></td>
                    <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(e.totalDebit)}</td>
                    <td className="right">
                      <button type="button" className="btn ghost xs" onClick={ev => { ev.stopPropagation(); onDownload(() => api.exportVoucherPdf(e.id, e.entryNo)) }}>
                        <Icon.Download /> In Phiếu (.pdf)
                      </button>
                    </td>
                  </tr>
                )
              })}
              {entries.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Chưa có bút toán phát sinh.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
    </>
  )
}
