import React, { useEffect, useMemo, useState } from 'react'
import { Routes, Route, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { api } from './api'
import { Flash, Icon, Modal, XmlTt78Modal } from './components/UiKit'
import { DashboardPage } from './pages/DashboardPage'
import { EntryDrawer, EntryForm, JournalPage, LedgerDrawer, SaleForm } from './pages/JournalPage'
import { FinancialReportsPage, TrialBalancePage } from './pages/ReportsPages'
import { ArApAgingPage } from './pages/ArApAgingPage'
import { VatWorksheetPage } from './pages/VatWorksheetPage'
import { AccountsPage, CostCentersPage, FiscalPeriodsPage, PartnersPage } from './pages/MasterDataPages'
import { FixedAssetsPage, FxRevaluationPage, TreasuryBankPage } from './pages/AssetsTreasuryPages'
import { CashFlowPage, ControlTowerPage, CostCenterBudgetPage } from './pages/BiCashFlowControlPages'

const MODULES = [
  {
    key: 'overview', label: 'Tổng quan', to: '/', icon: Icon.Home,
    items: [
      { label: 'Bảng điều khiển', to: '/' },
      { label: 'Control Tower & Inbox', to: '/control-tower' }
    ]
  },
  {
    key: 'journal', label: 'Kế toán & BCTC', to: '/journal', icon: Icon.Journal,
    items: [
      { label: 'Sổ Nhật ký & Phê duyệt', to: '/journal' },
      { label: 'Cân đối phát sinh 6 cột', to: '/trial' },
      { label: 'B02-DN & B01-DN', to: '/reports' },
      { label: 'Lưu chuyển Tiền tệ B03-DN', to: '/reports/cash-flow' },
      { label: 'Ghi bút toán mới', action: 'newEntry' },
      { label: 'Ghi doanh thu bán hàng', action: 'newSale' }
    ]
  },
  {
    key: 'treasury', label: 'Quỹ & TSCĐ', to: '/treasury/cash-bank', icon: Icon.Ledger,
    items: [
      { label: 'Sổ Quỹ S07 & TGNH S08', to: '/treasury/cash-bank' },
      { label: 'TSCĐ 211 & Khấu hao TT45', to: '/assets/fixed-assets' },
      { label: 'Ngoại tệ & Đánh giá TK 413', to: '/fx/revaluation' }
    ]
  },
  {
    key: 'arap', label: 'Công nợ & Thuế', to: '/ar-ap', icon: Icon.List,
    items: [
      { label: 'Công nợ AR/AP & Tuổi nợ', to: '/ar-ap' },
      { label: 'VAT (1331/3331) & 01/GTGT', to: '/vat' },
      { label: 'Hóa đơn XML TT78 / Hilo', action: 'openXml' }
    ]
  },
  {
    key: 'masters', label: 'Danh mục & BI', to: '/bi/cost-centers', icon: Icon.Chart,
    items: [
      { label: 'Budget vs Actuals & Kênh', to: '/bi/cost-centers' },
      { label: 'Hệ thống Tài khoản (CoA)', to: '/masters/accounts' },
      { label: 'Đối tác Công nợ (131/331)', to: '/masters/partners' },
      { label: 'Trung tâm Chi phí & Kênh', to: '/masters/cost-centers' },
      { label: 'Kỳ kế toán & Khóa sổ (9B)', to: '/masters/periods' }
    ]
  }
]

function CommandPalette({ open, onClose, onPickAccount, onNav, onAction }) {
  const [q, setQ] = useState('')
  const [accs, setAccs] = useState([])
  useEffect(() => {
    if (open && accs.length === 0) api.accounts().then(r => setAccs(r.data || [])).catch(() => {})
  }, [open])
  if (!open) return null
  const ql = q.trim().toLowerCase()
  const navItems = [
    { label: 'Tổng quan tài chính', to: '/' },
    { label: 'Control Tower & Master Mở rộng', to: '/control-tower' },
    { label: 'Sổ Nhật ký & Phê duyệt Draft → Posted', to: '/journal' },
    { label: 'Sổ Quỹ S07, TGNH S08 & Bank Feed', to: '/treasury/cash-bank' },
    { label: 'TSCĐ 211 / CCDC 242 & Khấu hao TT45', to: '/assets/fixed-assets' },
    { label: 'Đa tiền tệ & Đánh giá lại TK 413', to: '/fx/revaluation' },
    { label: 'Công nợ AR/AP & Tuổi nợ 5 nhóm', to: '/ar-ap' },
    { label: 'Bảng kê VAT & Tờ khai 01/GTGT', to: '/vat' },
    { label: 'Cân đối số phát sinh 6 cột', to: '/trial' },
    { label: 'Báo cáo tài chính B01 & B02', to: '/reports' },
    { label: 'Báo cáo Lưu chuyển Tiền tệ B03-DN', to: '/reports/cash-flow' },
    { label: 'Ngân sách vs Thực chi & Lãi lỗ Kênh', to: '/bi/cost-centers' },
    { label: 'Master: Hệ thống Tài khoản TT133/TT200', to: '/masters/accounts' },
    { label: 'Master: Đối tác Khách hàng & NCC', to: '/masters/partners' },
    { label: 'Master: Trung tâm Chi phí & Kênh', to: '/masters/cost-centers' },
    { label: 'Master: Kỳ kế toán & Khóa sổ', to: '/masters/periods' }
  ].filter(n => !ql || n.label.toLowerCase().includes(ql))

  const matchedAcc = accs.filter(a => !ql || `${a.code} ${a.name}`.toLowerCase().includes(ql)).slice(0, 8)

  return (
    <Modal title="Tìm kiếm nhanh nghiệp vụ & tài khoản (Ctrl+K)" onClose={onClose}>
      <input autoFocus className="cmd-input" placeholder="Gõ tên màn hình hoặc mã tài khoản (111, 131, 214, 413, 641, 8211)..." value={q} onChange={e => setQ(e.target.value)} />
      <div className="cmd-list">
        <div className="section-h" style={{ marginTop: 6 }}><span>Màn hình nghiệp vụ &amp; Thao tác</span></div>
        <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6, marginBottom: 14 }}>
          {navItems.map(n => (
            <button type="button" key={n.to} className="btn ghost sm" onClick={() => { onNav(n.to); onClose() }}>{n.label}</button>
          ))}
          <button type="button" className="btn sm" onClick={() => { onAction('newEntry'); onClose() }}>+ Ghi bút toán mới</button>
          <button type="button" className="btn ghost sm" onClick={() => { onAction('openXml'); onClose() }}>XML TT78 / Hilo</button>
        </div>
        <div className="section-h"><span>Tài khoản kế toán ({matchedAcc.length})</span></div>
        {matchedAcc.map(a => (
          <button type="button" key={a.code} className="cmd-item" onClick={() => { onPickAccount(a.code); onClose() }}>
            <span><b className="mono" style={{ color: 'var(--brand)', marginRight: 8 }}>{a.code}</b>{a.name}</span>
            <span className="muted">Xem sổ cái →</span>
          </button>
        ))}
      </div>
    </Modal>
  )
}

function ShellLayout({
  org, cacheHdr, globalMsg, clearMsg,
  onOpenNewEntry, onOpenSale, onOpenXml, onDownload,
  onOpenCmd
}) {
  const loc = useLocation()
  const nav = useNavigate()
  const [sidebarFilter, setSidebarFilter] = useState('')
  const [collapsed, setCollapsed] = useState(false)

  const currentMod = useMemo(() => {
    const p = loc.pathname.toLowerCase()
    if (p.startsWith('/masters') || p.startsWith('/accounts') || p.startsWith('/bi')) return MODULES[4]
    if (p.startsWith('/ar-ap') || p.startsWith('/vat')) return MODULES[3]
    if (p.startsWith('/treasury') || p.startsWith('/assets') || p.startsWith('/fx')) return MODULES[2]
    if (p.startsWith('/journal') || p.startsWith('/trial') || p.startsWith('/reports')) return MODULES[1]
    return MODULES[0]
  }, [loc.pathname])

  const pageMeta = useMemo(() => {
    const p = loc.pathname.toLowerCase()
    if (p.startsWith('/control-tower')) return { title: 'Control Tower & Master Data Mở rộng', crumbs: ['Tổng quan', 'Control Tower'] }
    if (p.startsWith('/treasury')) return { title: 'Sổ Quỹ S07, Sổ TGNH S08 & Bank Feed', crumbs: ['Quỹ & TSCĐ', 'Quỹ & Ngân hàng'] }
    if (p.startsWith('/assets')) return { title: 'Tài sản Cố định (211) & Khấu hao TT45', crumbs: ['Quỹ & TSCĐ', 'TSCĐ & Khấu hao'] }
    if (p.startsWith('/fx')) return { title: 'Đa tiền tệ & Đánh giá Tỷ giá TK 413', crumbs: ['Quỹ & TSCĐ', 'Ngoại tệ TK 413'] }
    if (p.startsWith('/reports/cash-flow')) return { title: 'Lưu chuyển Tiền tệ B03-DN & Dự báo 13 Tuần', crumbs: ['Kế toán & BCTC', 'Lưu chuyển Tiền tệ B03'] }
    if (p.startsWith('/bi/cost-centers')) return { title: 'Ngân sách vs Thực chi & Lãi lỗ Đa kênh', crumbs: ['Danh mục & BI', 'Budget vs Actuals'] }
    if (p.startsWith('/journal')) return { title: 'Sổ Nhật ký chung & Phê duyệt Chứng từ', crumbs: ['Kế toán & BCTC', 'Sổ Nhật ký'] }
    if (p.startsWith('/ar-ap')) return { title: 'Công nợ Phải thu (131) / Phải trả (331) & Tuổi nợ', crumbs: ['Công nợ & Thuế', 'AR/AP & Aging'] }
    if (p.startsWith('/vat')) return { title: 'Bảng kê VAT & Tờ khai 01/GTGT (TT78)', crumbs: ['Công nợ & Thuế', 'Thuế GTGT'] }
    if (p.startsWith('/trial')) return { title: 'Bảng Cân đối Số phát sinh 6 cột', crumbs: ['Kế toán & BCTC', 'Cân đối phát sinh'] }
    if (p.startsWith('/reports')) return { title: 'Báo cáo Tài chính B02-DN & B01-DN', crumbs: ['Kế toán & BCTC', 'BCTC'] }
    if (p.startsWith('/masters/partners')) return { title: 'Danh mục Đối tác Công nợ (131 / 331)', crumbs: ['Danh mục & BI', 'Đối tác'] }
    if (p.startsWith('/masters/cost-centers')) return { title: 'Danh mục Trung tâm Chi phí & Kênh', crumbs: ['Danh mục & BI', 'Trung tâm Chi phí'] }
    if (p.startsWith('/masters/periods')) return { title: 'Kỳ Kế toán, Checklist 9 Bước & Audit Trail', crumbs: ['Danh mục & BI', 'Kỳ kế toán'] }
    if (p.startsWith('/masters/accounts') || p.startsWith('/accounts')) return { title: `Hệ thống Tài khoản ${org?.accountingRegime || 'TT133'}`, crumbs: ['Danh mục & BI', 'Hệ thống TK'] }
    return { title: 'Tổng quan Tài chính Doanh nghiệp', crumbs: ['Tổng quan', 'Bảng điều khiển'] }
  }, [loc.pathname, org])

  const filteredModules = useMemo(() => {
    const f = sidebarFilter.trim().toLowerCase()
    if (!f) return MODULES
    return MODULES.map(m => ({
      ...m,
      items: m.items.filter(it => it.label.toLowerCase().includes(f) || m.label.toLowerCase().includes(f))
    })).filter(m => m.items.length > 0)
  }, [sidebarFilter])

  return (
    <div className="vc-shell">
      <header className="vc-topbar">
        <div className="vc-brand" onClick={() => nav('/')}>
          <div className="vc-brand-mark"><Icon.Ledger /></div>
          <div>
            <div className="vc-brand-name">MiniAccounting</div>
            <div className="vc-brand-sub">{org?.accountingRegime || 'TT133'} · VinaCore ERP</div>
          </div>
        </div>

        <nav className="vc-top-tabs">
          {MODULES.map(m => (
            <button
              type="button"
              key={m.key}
              className={`vc-top-tab ${currentMod.key === m.key ? 'active' : ''}`}
              onClick={() => nav(m.to)}
            >
              <m.icon /> {m.label}
            </button>
          ))}
        </nav>

        <div className="vc-top-right">
          <button type="button" className="vc-top-btn" onClick={() => onDownload(() => api.exportLedgerXlsx())}>
            <Icon.Download /> Excel (.xlsx)
          </button>
          <button type="button" className="vc-top-btn" onClick={() => onDownload(() => api.exportReportsPdf())}>
            <Icon.Download /> In / Tải PDF
          </button>
          <button type="button" className="vc-top-btn" onClick={() => onOpenXml(0)}>
            <Icon.Xml /> XML TT78
          </button>
          <button type="button" className="vc-top-btn" onClick={onOpenCmd}>
            <Icon.Search /> <span className="vc-kbd">Ctrl+K</span>
          </button>
        </div>
      </header>

      <div className="vc-body">
        <aside className={`vc-sidebar ${collapsed ? 'collapsed' : ''}`}>
          <div className="vc-sidebar-head">
            <span className="vc-sidebar-title">Phân hệ &amp; Danh mục</span>
            <button type="button" className="vc-collapse-btn" onClick={() => setCollapsed(c => !c)} title="Thu gọn / Mở rộng">
              <Icon.Menu />
            </button>
          </div>
          <div className="vc-sidebar-search">
            <input placeholder="Lọc nhanh menu Master..." value={sidebarFilter} onChange={e => setSidebarFilter(e.target.value)} />
          </div>
          <nav className="vc-subnav">
            {filteredModules.map(m => (
              <div key={m.key} style={{ marginBottom: 10 }}>
                <div className="vc-sidebar-title" style={{ padding: '6px 10px 3px', fontSize: 10.5, color: 'var(--text-muted)' }}>{m.label}</div>
                {m.items.map((it, i) => (
                  it.action ? (
                    <button
                      type="button"
                      key={i}
                      className="vc-sublink"
                      onClick={() => {
                        if (it.action === 'newEntry') onOpenNewEntry()
                        else if (it.action === 'newSale') onOpenSale()
                        else if (it.action === 'openXml') onOpenXml(0)
                      }}
                    >
                      <Icon.Plus /> <span>{it.label}</span>
                    </button>
                  ) : (
                    <NavLink
                      key={it.to}
                      to={it.to}
                      end={it.to === '/' || it.to === '/reports'}
                      className={({ isActive }) => `vc-sublink ${isActive ? 'active' : ''}`}
                    >
                      <m.icon /> <span>{it.label}</span>
                    </NavLink>
                  )
                ))}
              </div>
            ))}
          </nav>
          <div className="vc-sidebar-foot">
            <span>{org?.name || 'VinaCore Accounting'}</span>
            <span className="badge primary">{org?.accountingRegime || 'TT133'}</span>
          </div>
        </aside>

        <main className="vc-main">
          <div className="vc-subbar">
            <div className="breadcrumb">
              {pageMeta.crumbs.map((c, i) => <span key={i}>{i > 0 && ' / '}{i === pageMeta.crumbs.length - 1 ? <strong>{c}</strong> : c}</span>)}
            </div>
            <div className="row">
              {cacheHdr && <span className={`badge ${cacheHdr === 'HIT' ? 'success' : 'secondary'}`}>Cache: {cacheHdr}</span>}
              <button type="button" className="btn ghost sm" onClick={() => onDownload(() => api.exportLedgerXlsx())}><Icon.Download /> Xuất Excel (.xlsx)</button>
              <button type="button" className="btn ghost sm" onClick={() => onDownload(() => api.exportReportsPdf())}><Icon.Download /> In / Tải PDF</button>
              <button type="button" className="btn ghost sm" onClick={() => onOpenXml(0)}><Icon.Xml /> XML TT78 / Hilo</button>
              <button type="button" className="btn ghost sm" onClick={onOpenSale}>+ Ghi doanh thu</button>
              <button type="button" className="btn sm" onClick={onOpenNewEntry}><Icon.Plus /> Định khoản mới</button>
            </div>
          </div>

          <div className="content-body">
            <Flash msg={globalMsg} onClose={clearMsg} />
            <Outlet />
          </div>
        </main>
      </div>
    </div>
  )
}

export default function App() {
  const nav = useNavigate()
  const [org, setOrg] = useState(null)
  const [cacheHdr, setCacheHdr] = useState(null)
  const [globalMsg, setGlobalMsg] = useState(null)
  const [refreshKey, setRefreshKey] = useState(0)

  const [entryDrawerId, setEntryDrawerId] = useState(null)
  const [ledgerCode, setLedgerCode] = useState(null)
  const [showNewEntry, setShowNewEntry] = useState(false)
  const [showNewSale, setShowNewSale] = useState(false)
  const [xmlInvoiceId, setXmlInvoiceId] = useState(null)
  const [showCmd, setShowCmd] = useState(false)

  useEffect(() => {
    Promise.all([api.org(), api.dashboard()])
      .then(([o, d]) => {
        setOrg(o.data)
        setCacheHdr(d.cache)
      })
      .catch(e => setGlobalMsg({ ok: false, text: e?.message || 'Lỗi kết nối API kế toán.' }))
  }, [refreshKey])

  useEffect(() => {
    const h = e => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault()
        setShowCmd(v => !v)
      }
    }
    window.addEventListener('keydown', h)
    return () => window.removeEventListener('keydown', h)
  }, [])

  const onDownload = async (fn) => {
    try {
      await fn()
    } catch (e) {
      setGlobalMsg({ ok: false, text: e.message || 'Lỗi xuất tệp báo cáo.' })
    }
  }

  const afterSaved = (text) => {
    setShowNewEntry(false)
    setShowNewSale(false)
    setGlobalMsg({ ok: true, text })
    setRefreshKey(k => k + 1)
  }

  return (
    <>
      <Routes>
        <Route
          element={
            <ShellLayout
              org={org}
              cacheHdr={cacheHdr}
              globalMsg={globalMsg}
              clearMsg={() => setGlobalMsg(null)}
              onOpenNewEntry={() => setShowNewEntry(true)}
              onOpenSale={() => setShowNewSale(true)}
              onOpenXml={(id) => setXmlInvoiceId(id || 0)}
              onDownload={onDownload}
              onOpenCmd={() => setShowCmd(true)}
            />
          }
        >
          <Route
            path="/"
            element={
              <DashboardPage
                key={refreshKey}
                onOpenEntry={setEntryDrawerId}
                onOpenSale={() => setShowNewSale(true)}
                onOpenNewEntry={() => setShowNewEntry(true)}
                onDownload={onDownload}
                onOpenXml={() => setXmlInvoiceId(0)}
              />
            }
          />
          <Route path="/control-tower" element={<ControlTowerPage onDownload={onDownload} />} />
          <Route
            path="/journal"
            element={
              <JournalPage
                refreshKey={refreshKey}
                onOpenEntry={setEntryDrawerId}
                onOpenSale={() => setShowNewSale(true)}
                onOpenNewEntry={() => setShowNewEntry(true)}
                onDownload={onDownload}
              />
            }
          />
          <Route
            path="/Journal"
            element={
              <JournalPage
                refreshKey={refreshKey}
                onOpenEntry={setEntryDrawerId}
                onOpenSale={() => setShowNewSale(true)}
                onOpenNewEntry={() => setShowNewEntry(true)}
                onDownload={onDownload}
              />
            }
          />
          <Route path="/treasury/cash-bank" element={<TreasuryBankPage onDownload={onDownload} />} />
          <Route path="/assets/fixed-assets" element={<FixedAssetsPage onDownload={onDownload} />} />
          <Route path="/fx/revaluation" element={<FxRevaluationPage onDownload={onDownload} />} />
          <Route path="/ar-ap" element={<ArApAgingPage onOpenXml={(id) => setXmlInvoiceId(id || 0)} onDownload={onDownload} />} />
          <Route path="/vat" element={<VatWorksheetPage onOpenXml={(id) => setXmlInvoiceId(id || 0)} onDownload={onDownload} />} />
          <Route path="/trial" element={<TrialBalancePage onSelectAccount={setLedgerCode} onDownload={onDownload} />} />
          <Route path="/reports" element={<FinancialReportsPage onSelectAccount={setLedgerCode} onDownload={onDownload} />} />
          <Route path="/reports/cash-flow" element={<CashFlowPage onDownload={onDownload} />} />
          <Route path="/bi/cost-centers" element={<CostCenterBudgetPage onDownload={onDownload} />} />
          <Route path="/accounts" element={<AccountsPage onSelectAccount={setLedgerCode} onDownload={onDownload} />} />
          <Route path="/masters/accounts" element={<AccountsPage onSelectAccount={setLedgerCode} onDownload={onDownload} />} />
          <Route path="/masters/partners" element={<PartnersPage onDownload={onDownload} />} />
          <Route path="/masters/cost-centers" element={<CostCentersPage onDownload={onDownload} />} />
          <Route path="/masters/periods" element={<FiscalPeriodsPage onDownload={onDownload} />} />
          <Route
            path="*"
            element={
              <DashboardPage
                key={refreshKey}
                onOpenEntry={setEntryDrawerId}
                onOpenSale={() => setShowNewSale(true)}
                onOpenNewEntry={() => setShowNewEntry(true)}
                onDownload={onDownload}
                onOpenXml={() => setXmlInvoiceId(0)}
              />
            }
          />
        </Route>
      </Routes>

      {entryDrawerId && (
        <EntryDrawer
          id={entryDrawerId}
          onClose={() => setEntryDrawerId(null)}
          onSelectAccount={(code) => { setEntryDrawerId(null); setLedgerCode(code) }}
          onDownload={onDownload}
          onChanged={() => setRefreshKey(k => k + 1)}
        />
      )}
      {ledgerCode && <LedgerDrawer code={ledgerCode} onClose={() => setLedgerCode(null)} />}
      {showNewEntry && <EntryForm onClose={() => setShowNewEntry(false)} onSaved={afterSaved} />}
      {showNewSale && <SaleForm onClose={() => setShowNewSale(false)} onSaved={afterSaved} />}
      {xmlInvoiceId !== null && (
        <XmlTt78Modal
          invoiceId={xmlInvoiceId}
          onClose={() => setXmlInvoiceId(null)}
          onPushed={() => setRefreshKey(k => k + 1)}
        />
      )}
      <CommandPalette
        open={showCmd}
        onClose={() => setShowCmd(false)}
        onPickAccount={setLedgerCode}
        onNav={(to) => nav(to)}
        onAction={(act) => {
          if (act === 'newEntry') setShowNewEntry(true)
          else if (act === 'openXml') setXmlInvoiceId(0)
        }}
      />
    </>
  )
}
