import React, { useEffect, useMemo, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { ENTRY_STATUS_VI, Icon } from '../components/UiKit'
import { VinaWorkflowMap } from '../vinacore-ui/components/VinaWorkflowMap'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

export function DashboardPage({ onOpenEntry, onOpenSale, onOpenNewEntry, onDownload, onOpenXml }) {
  const nav = useNavigate()
  useVinaPageExport({
    title: 'Tổng quan Tài chính & Sổ cái Doanh nghiệp',
    onExportExcel: () => api.exportLedgerXlsx(),
    onExportPdf: () => api.exportReportsPdf()
  }, [])
  const [d, setD] = useState(null)
  const [org, setOrg] = useState(null)
  const [wf, setWf] = useState(null)
  const [entries, setEntries] = useState([])
  const [agingAr, setAgingAr] = useState(null)
  const [vat, setVat] = useState(null)
  const [err, setErr] = useState('')

  useEffect(() => {
    Promise.all([
      api.dashboard().then(r => setD(r.data)),
      api.org().then(r => setOrg(r.data)),
      api.workflowSummary().then(r => setWf(r.data)).catch(() => null),
      api.entries().then(r => setEntries((r.data || []).slice(0, 6))),
      api.aging({ kind: 'AR' }).then(r => setAgingAr(r.data)),
      api.vatWorksheet().then(r => setVat(r.data))
    ]).catch(e => setErr(e?.message || 'Không thể tải dữ liệu bảng điều khiển.'))
  }, [])

  const workflowSteps = useMemo(() => {
    const pendingApprove = (wf?.pendingApprovalCount || 0) + (wf?.draftEntriesCount || 0)
    const pendingHilo = wf?.pendingHiloCount || 0
    return [
      {
        id: 'b1', stepNo: 1, phase: 'input',
        title: 'Hệ thống Tài khoản, Kỳ KT & Đối tác',
        subtitle: `Thiết lập Hệ thống TK ${org?.accountingRegime || 'TT133'}, danh mục 131/331 & kỳ mở sổ.`,
        role: 'Kế toán',
        count: wf ? wf.accountsCount : '—',
        countLabel: 'TK hoạt động',
        to: '/masters/accounts'
      },
      {
        id: 'b2', stepNo: 2, phase: 'input',
        title: 'Hạch toán Doanh thu, Chi phí & Quỹ',
        subtitle: 'Ghi nhận bút toán Nợ/Có, Sổ Quỹ S07/TGNH S08 & Bank Feed 112.',
        role: 'Kế toán',
        count: wf ? wf.totalEntriesCount : (d?.entries ?? '—'),
        countLabel: 'bút toán',
        pendingCount: wf?.bankFeedUnmatchedCount > 0 ? wf.bankFeedUnmatchedCount : undefined,
        status: wf?.bankFeedUnmatchedCount > 0 ? 'warn' : undefined,
        to: '/journal'
      },
      {
        id: 'b3', stepNo: 3, phase: 'process',
        title: 'Khấu hao TSCĐ TT45 & Phân bổ',
        subtitle: 'Trích khấu hao TSCĐ 211/213, CCDC 242 tự động Nợ 641/642 Có 214.',
        role: 'Kế toán',
        count: wf ? wf.activeAssetsCount : '—',
        countLabel: 'tài sản',
        to: '/assets/fixed-assets'
      },
      {
        id: 'b4', stepNo: 4, phase: 'approve',
        title: 'Duyệt chứng từ 2 người',
        subtitle: 'Kế toán trưởng soát xét Draft/PendingApproval trước khi ghi Sổ cái.',
        role: 'Kế toán trưởng',
        count: pendingApprove,
        countLabel: pendingApprove > 0 ? 'chờ duyệt' : 'đã duyệt',
        pendingCount: pendingApprove,
        status: pendingApprove > 0 ? 'warn' : 'ok',
        to: '/journal?status=PendingApproval',
        passLabel: 'Ghi Sổ cái & Khai VAT',
        passRoute: '/vat?tab=decl',
        failLabel: 'Trả về chứng từ Nháp',
        failRoute: '/journal?status=Draft'
      },
      {
        id: 'b5', stepNo: 5, phase: 'finance',
        title: 'Hóa đơn TT78/Hilo & Tờ khai 01/GTGT',
        subtitle: 'Phát hành XML TT78, kiểm tra TM ≥5tr & khấu trừ 1331/33311.',
        role: 'Thuế',
        count: wf ? wf.issuedArCount : '—',
        countLabel: pendingHilo > 0 ? `(${pendingHilo} chờ CQT)` : 'HĐ CQT',
        pendingCount: pendingHilo,
        status: pendingHilo > 0 ? 'warn' : 'ok',
        to: '/vat?tab=decl',
        passLabel: 'Đủ điều kiện Khóa sổ',
        passRoute: '/masters/periods?tab=periods',
        failLabel: 'Đối soát MST Rủi ro',
        failRoute: '/vat-crosscheck'
      },
      {
        id: 'b6', stepNo: 6, phase: 'approve',
        title: 'Khóa sổ Kỳ & Kết chuyển Tự động',
        subtitle: 'Rà soát Checklist 9 bước, Soft/Hard-Lock & kết chuyển 911 → 421.',
        role: 'Kế toán trưởng',
        count: wf ? wf.openPeriodsCount : '—',
        countLabel: 'kỳ mở',
        pendingCount: wf?.openPeriodsCount > 0 ? wf.openPeriodsCount : undefined,
        status: wf?.openPeriodsCount > 0 ? 'warn' : 'ok',
        to: '/masters/periods?tab=periods',
        passLabel: 'Xuất BCTC B01/B02-DN',
        passRoute: '/reports',
        failLabel: 'Kiểm tra Cân đối PS',
        failRoute: '/trial'
      },
      {
        id: 'b7', stepNo: 7, phase: 'done',
        title: 'BCTC B01/B02/B03-DN & Sổ cái',
        subtitle: 'Xuất Cân đối phát sinh 6 cột, B01/B02/B03-DN & kiểm tra Nợ = Có.',
        role: 'Giám đốc TC',
        count: wf?.isTrialBalanced === false ? 'Lệch' : '100%',
        countLabel: wf?.isTrialBalanced === false ? 'kiểm tra' : 'cân đối',
        status: wf?.isTrialBalanced === false ? 'danger' : 'ok',
        to: '/reports',
        passLabel: 'Lưu chuyển Tiền tệ B03',
        passRoute: '/reports/cash-flow',
        failLabel: 'Rà soát Chứng từ Chờ duyệt',
        failRoute: '/journal?status=PendingApproval'
      }
    ]
  }, [wf, org, d])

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
      <VinaWorkflowMap
        title={`Chu trình Khóa sổ Kế toán 7 Bước (${org?.accountingRegime || 'TT133'} / TT200)`}
        subtitle="Theo dõi tiến độ từ Thiết lập Hệ thống TK → Hạch toán → Khấu hao TT45 → Duyệt chứng từ 2 người → Thuế TT78 → Khóa kỳ → BCTC CFO."
        steps={workflowSteps}
        activeStepId={wf?.pendingApprovalCount > 0 ? 'b4' : 'b7'}
        onSelectStep={(step) => {
          const target = step?.route || step?.to
          if (target) nav(target)
        }}
      />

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
            <button type="button" className="btn sm" onClick={onOpenXml}><Icon.Xml /> XML TT78 / Hilo</button>
          </div>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Bảng Theo dõi Sẵn sàng Khóa sổ Kỳ</h2>
            <div className="muted">Bấm vào từng hạng mục để xử lý ngay trước khi thực hiện Khóa cứng kỳ kế toán &amp; lập BCTC</div>
          </div>
          <Link to="/masters/periods?tab=periods" className="btn ghost sm">Mở Checklist 9 bước →</Link>
        </div>
        <div className="kpi-grid" style={{ marginBottom: 0 }}>
          <Link to="/journal?status=PendingApproval" className="kpi" style={{ textDecoration: 'none', color: 'inherit' }}>
            <div className="kpi-top"><span className="kpi-label">Chứng từ chờ duyệt</span><span className={`badge ${(wf?.pendingApprovalCount || 0) + (wf?.draftEntriesCount || 0) > 0 ? 'warning' : 'success'}`}>Bước 4</span></div>
            <div className="kpi-val">{(wf?.pendingApprovalCount || 0) + (wf?.draftEntriesCount || 0)}</div>
            <div className="kpi-sub"><span>{wf?.draftEntriesCount || 0} Nháp · {wf?.pendingApprovalCount || 0} Chờ KTT</span><span className="delta-warn">Duyệt →</span></div>
          </Link>
          <Link to="/treasury/cash-bank" className="kpi" style={{ textDecoration: 'none', color: 'inherit' }}>
            <div className="kpi-top"><span className="kpi-label">Sao kê 112 chưa khớp</span><span className={`badge ${(wf?.bankFeedUnmatchedCount || 0) > 0 ? 'warning' : 'success'}`}>Bước 2</span></div>
            <div className="kpi-val">{wf?.bankFeedUnmatchedCount ?? 0}</div>
            <div className="kpi-sub"><span>Đối chiếu S08 Bank Feed</span><span className="badge info">Khớp NH →</span></div>
          </Link>
          <Link to="/assets/fixed-assets" className="kpi" style={{ textDecoration: 'none', color: 'inherit' }}>
            <div className="kpi-top"><span className="kpi-label">TSCĐ 211 / Kỳ KH TT45</span><span className="badge primary">Bước 3</span></div>
            <div className="kpi-val">{wf?.activeAssetsCount ?? 0} / {wf?.depreciationRunsCount ?? 0}</div>
            <div className="kpi-sub"><span>Tài sản / Kỳ đã trích KH</span><span className="badge primary">TT45 →</span></div>
          </Link>
          <Link to="/vat?tab=decl" className="kpi" style={{ textDecoration: 'none', color: 'inherit' }}>
            <div className="kpi-top"><span className="kpi-label">HĐ TT78 chờ CQT / 01-GTGT</span><span className={`badge ${(wf?.pendingHiloCount || 0) > 0 ? 'warning' : 'success'}`}>Bước 5</span></div>
            <div className="kpi-val">{wf?.pendingHiloCount ?? 0} / {wf?.taxDeclCount ?? 0}</div>
            <div className="kpi-sub"><span>Chờ CQT / Tờ khai đã lập</span><span className="badge success">Thuế →</span></div>
          </Link>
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
        <div className="table-wrap" data-no-row-detail="true">
          <table>
            <thead><tr><th>Số BT</th><th>Ngày</th><th>Trạng thái</th><th>Diễn giải</th><th>Chứng từ</th><th className="center">Dòng</th><th className="right">Giá trị</th><th className="right">Thao tác</th></tr></thead>
            <tbody>
              {entries.map(e => {
                const st = ENTRY_STATUS_VI[e.status] || { text: e.status || 'Đã ghi sổ', css: 'success' }
                return (
                  <tr key={e.id} className="clickable" onClick={() => onOpenEntry(e.id)} onDoubleClick={() => onOpenEntry(e.id)}>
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
