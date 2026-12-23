import React, { useMemo } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { ENTRY_STATUS_VI, Icon } from '../components/UiKit'
import { Part, useSources } from '../components/DashPart'
import { VinaWorkflowMap } from '../vinacore-ui/components/VinaWorkflowMap'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'
import { VinaScene } from '../scene/VinaScene'

const iso = (d) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
const YEAR = new Date().getFullYear()
const lastMonths = () => Array.from({ length: 6 }, (_, i) => { const n = new Date(); return new Date(n.getFullYear(), n.getMonth() - 5 + i, 1) })
const data = (p) => p.then(r => r.data)
const SOURCES = {
  income: () => data(api.income({ from: `${YEAR}-01-01`, to: iso(new Date()) })),
  sums: () => data(api.dashboard()),
  org: () => data(api.org()),
  wf: () => data(api.workflowSummary()),
  entries: () => data(api.entries()).then(r => (r || []).slice(0, 7)),
  ar: () => data(api.aging({ kind: 'AR' })),
  ap: () => data(api.aging({ kind: 'AP' })),
  vat: () => data(api.vatWorksheet()),
  months: () => Promise.all(lastMonths().map(d => data(api.income({ from: iso(d), to: iso(new Date(d.getFullYear(), d.getMonth() + 1, 0)) })).then(r => ({ label: `T${d.getMonth() + 1}`, revenue: r.netRevenue, cost: r.netRevenue - r.netProfit, profit: r.netProfit }))))
}
const short = (v) => {
  const a = Math.abs(v); const [n, u] = a >= 1e9 ? [v / 1e9, 'tỷ'] : a >= 1e6 ? [v / 1e6, 'triệu'] : [v, 'đ']
  return `${n.toLocaleString('vi-VN', { maximumFractionDigits: a >= 1e9 ? 2 : a >= 1e6 ? 1 : 0 })} ${u}`
}
const BUCKETS = [['current', 'Trong hạn', '#0b6b55'], ['days1To30', 'Quá 1–30 ngày', '#c79a3b'], ['days31To60', 'Quá 31–60 ngày', '#b9702b'], ['days61To90', 'Quá 61–90 ngày', '#9c4526'], ['over90Days', 'Quá trên 90 ngày', '#6f2424']]

function MonthChart({ months }) {
  const top = Math.max(1, ...months.flatMap(m => [m.revenue, m.cost])); const low = Math.min(0, ...months.map(m => m.profit)); const y = (v) => 20 + (1 - (v - low) / (top - low)) * 200
  return (
    <svg className="so-chart" viewBox="0 0 640 262" role="img" aria-label={months.map(m => `${m.label}: doanh thu ${short(m.revenue)}, chi phí ${short(m.cost)}, lãi ${short(m.profit)}`).join('; ')}>
      <line x1="0" x2="640" y1={y(0)} y2={y(0)} className="so-axis" />
      {months.map((m, i) => (
        <g key={m.label} transform={`translate(${i * 106 + 18} 0)`}>
          <title>{`${m.label}: doanh thu ${fmtMoney(m.revenue)}, chi phí ${fmtMoney(m.cost)}, lãi ${fmtMoney(m.profit)}`}</title>
          <rect x="6" width="30" y={y(m.revenue)} height={Math.max(0, y(0) - y(m.revenue))} fill="#0b6b55" />
          <rect x="40" width="30" y={y(m.cost)} height={Math.max(0, y(0) - y(m.cost))} fill="#d6b98c" />
          <text x="38" y="250" textAnchor="middle">{m.label}</text>
        </g>
      ))}
      <polyline points={months.map((m, i) => `${i * 106 + 56},${y(m.profit)}`).join(' ')} fill="none" stroke="#22314f" strokeWidth="2.5" strokeLinejoin="round" />
      {months.map((m, i) => <circle key={m.label} cx={i * 106 + 56} cy={y(m.profit)} r="5" fill="#fbf7ec" stroke="#22314f" strokeWidth="2.5" />)}
    </svg>
  )
}

export function DashboardPage({ onOpenEntry, onDownload, onOpenXml }) {
  const nav = useNavigate()
  useVinaPageExport({
    title: 'Tổng quan Tài chính & Sổ cái Doanh nghiệp',
    onExportExcel: () => api.exportLedgerXlsx(),
    onExportPdf: () => api.exportReportsPdf()
  }, [])
  const [of, part] = useSources(SOURCES)
  const d = of('sums'); const org = of('org'); const wf = of('wf'); const income = of('income'); const ar = of('ar'); const ap = of('ap'); const vat = of('vat')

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

  const tubes = useMemo(() => [
    income && { label: 'Doanh thu', value: income.netRevenue, color: '#0b6b55', to: '/reports' },
    income && { label: 'Chi phí', value: income.netRevenue - income.netProfit, color: '#8a4b1f', to: '/reports' },
    d && { label: 'Tiền đang có', value: d.cash, color: '#c08a1e', to: '/treasury/cash-bank' },
    ar && { label: 'Khách còn nợ', value: ar.totalRemaining, color: '#22406f', to: '/ar-ap' },
    ap && { label: 'Phải trả', value: ap.totalRemaining, color: '#5b2f5e', to: '/ar-ap?kind=AP' }
  ].filter(Boolean).map(t => ({ ...t, short: short(t.value) })), [income, d, ar, ap])
  const scene = useMemo(() => ({ tubes, digits: income?.netProfit || 0 }), [tubes, income])

  const todos = wf ? [
    [wf.pendingApprovalCount, 'chứng từ chờ duyệt', '/journal?status=PendingApproval'],
    [wf.bankFeedUnmatchedCount, 'dòng sao kê chưa khớp', '/treasury/cash-bank'],
    [wf.draftEntriesCount, 'chứng từ còn nháp', '/journal?status=Draft'],
    [wf.pendingHiloCount, 'hóa đơn chưa có mã thuế', '/vat?tab=decl']
  ].filter(x => x[0] > 0) : []
  const aging = ar ? BUCKETS.map(([key, name, color]) => ({ name, color, value: (ar.partners || []).reduce((s, p) => s + (p[key] || 0), 0) })) : []
  const agingMax = Math.max(1, ...aging.map(a => a.value))
  const loss = income?.netProfit < 0
  const profit = Math.abs(income?.netProfit || 0).toLocaleString('vi-VN')

  return (
    <div className="so" data-dash="tap-chi">
      <header className="so-mast">
        <span>{org?.name || 'Sổ cái'}</span>
        <span>{`Sổ cái năm ${YEAR}`}</span>
        <span>{new Date().toLocaleDateString('vi-VN', { day: 'numeric', month: 'long' })}</span>
      </header>

      <section className="so-top">
        <div className="so-lead">
          <h2>{loss ? 'Đang lỗ' : 'Lãi sau thuế'}</h2>
          <Part {...part('income')} height={132}>
            <p className={`so-number${loss ? ' is-loss' : ''}`} style={{ '--len': profit.length + 1 }}>{profit}<sup>đ</sup></p>
          </Part>
        </div>
        <VinaScene className="so-scene" label="Các nhóm tài khoản trên sổ cái" load={() => import('../scene/ledger.js')} data={scene}
          items={tubes.map(t => ({ label: t.label, note: fmtMoney(t.value) }))} onPick={i => tubes[i] && nav(tubes[i].to)} />
        <aside className="so-side">
          {income && income.netRevenue > 0 && <p className="so-story">{`Cứ 100 đồng doanh thu thì ${loss ? 'lỗ' : 'giữ lại'} ${Math.abs(income.netProfit / income.netRevenue * 100).toLocaleString('vi-VN', { maximumFractionDigits: 1 })} đồng.`}</p>}
          <h3>Cần làm ngay</h3>
          <Part {...part('wf')} height={150}>
            {todos.length === 0 ? <p className="so-story">Không còn việc nào đang chờ.</p> : (
              <ul className="so-todo">{todos.map(([n, label, to]) => <li key={label}><Link to={to}><strong>{n}</strong><span>{label}</span></Link></li>)}</ul>
            )}
          </Part>
        </aside>
      </section>

      <section className="so-spread">
        <div>
          <header className="so-head"><h3>Sáu tháng gần nhất</h3><p className="so-legend"><i style={{ background: '#0b6b55' }} />Doanh thu<i style={{ background: '#d6b98c' }} />Chi phí<i className="line" />Lãi</p></header>
          <Part {...part('months')} height={262}>{of('months') && <MonthChart months={of('months')} />}</Part>
        </div>
        <div>
          <header className="so-head"><h3>Khách nợ theo tuổi</h3><Link className="dash-link" to="/ar-ap">Mở công nợ</Link></header>
          <Part {...part('ar')} height={262}>
            <p className="so-figure">{fmtMoney(ar?.totalRemaining)}</p>
            <ul className="so-aging">{aging.map(a => <li key={a.name}><span>{a.name}</span><b>{short(a.value)}</b><i><em style={{ width: `${a.value / agingMax * 100}%`, background: a.color }} /></i></li>)}</ul>
          </Part>
        </div>
      </section>

      <section className="so-tax">
        <Part {...part('vat')} height={96}>
          <div><h3>Thuế GTGT đầu ra</h3><p className="so-figure">{fmtMoney(vat?.outputVatGl)}</p></div>
          <div><h3>Được khấu trừ</h3><p className="so-figure">{fmtMoney(vat?.inputVatGl)}</p></div>
          <div><h3>Phải nộp</h3><p className="so-figure">{fmtMoney(vat?.vatPayable)}</p></div>
          <p className="so-acts"><Link className="btn sm" to="/vat">Mở bảng thuế</Link><button type="button" className="btn ghost sm" onClick={onOpenXml}><Icon.Xml /> XML hóa đơn</button></p>
        </Part>
      </section>

      <section>
        <header className="so-head"><h3>Vừa ghi sổ</h3><Link className="dash-link" to="/journal">Mở sổ nhật ký</Link></header>
        <Part {...part('entries')} height={380}>
          <div className="so-scroll" data-no-row-detail="true">
            <table className="so-table">
              <thead><tr><th>Diễn giải</th><th>Ngày</th><th>Trạng thái</th><th className="n">Số tiền</th><th /></tr></thead>
              <tbody>
                {(of('entries') || []).map(e => {
                  const st = ENTRY_STATUS_VI[e.status] || { text: e.status || 'Đã ghi sổ', css: 'success' }
                  return (
                    <tr key={e.id} onClick={() => onOpenEntry(e.id)}>
                      <td><button type="button" className="so-open" onClick={ev => { ev.stopPropagation(); onOpenEntry(e.id) }}>{e.description}</button><small>{e.entryNo}{e.refNo ? ` · ${e.refNo}` : ''}</small></td>
                      <td>{fmtDate(e.date)}</td>
                      <td><span className={`badge ${st.css}`}>{st.text}</span></td>
                      <td className="n"><b>{fmtMoney(e.totalDebit)}</b></td>
                      <td className="n"><button type="button" className="btn ghost xs" aria-label={`In phiếu ${e.entryNo}`} onClick={ev => { ev.stopPropagation(); onDownload(() => api.exportVoucherPdf(e.id, e.entryNo)) }}><Icon.Download /> In phiếu</button></td>
                    </tr>
                  )
                })}
                {of('entries')?.length === 0 && <tr><td colSpan={5}>Chưa có bút toán nào.</td></tr>}
              </tbody>
            </table>
          </div>
        </Part>
      </section>

      <VinaWorkflowMap
        title="Quy trình khóa sổ kế toán"
        subtitle={org?.accountingRegime ? `Chế độ ${org.accountingRegime}` : ''}
        steps={workflowSteps}
        activeStepId={wf?.pendingApprovalCount > 0 ? 'b4' : 'b7'}
        onSelectStep={(step) => {
          const target = step?.route || step?.to
          if (target) nav(target)
        }}
      />
    </div>
  )
}
