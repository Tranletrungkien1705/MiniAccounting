import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Routes, Route, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { api } from './api'
import { Flash, Icon, Modal, XmlTt78Modal } from './components/UiKit'
import { VinaNotifBell, VinaRowDetailHost, VinaLanguageSwitcher } from './vinacore-ui/index.js'
import { VinaSkyTopbar } from './vinacore-ui/components/VinaSkyTopbar.jsx'
import { VinaCopilotDrawer } from './vinacore-ui/components/VinaCopilotDrawer'
import { VinaConsentCheckbox, submitVinaConsent, validateVinaConsentState } from './vinacore-ui/components/VinaConsentCheckbox'
import { VinaPageExportProvider, useVinaPageExportContext } from './vinacore-ui/components/VinaPageExportContext'
import { DashboardPage } from './pages/DashboardPage'
import { JournalPage, SaleForm } from './pages/JournalPage'
import { JournalDetailPage } from './pages/JournalDetailPage'
import { AccountLedgerPage } from './pages/AccountLedgerPage'
import { ArApDetailPage } from './pages/ArApDetailPage'
import { FinancialReportsPage, TrialBalancePage } from './pages/ReportsPages'
import { ArApAgingPage } from './pages/ArApAgingPage'
import { DunningChasePage } from './pages/DunningChasePage'
import { DunningSchedulesPage } from './pages/DunningSchedulesPage'
import { RecurringInvoicesPage } from './pages/RecurringInvoicesPage'
import { VatWorksheetPage } from './pages/VatWorksheetPage'
import { Vat01CrossCheckPage } from './pages/Vat01CrossCheckPage'
import { AccountsPage, CostCentersPage, FiscalPeriodsPage, PartnersPage } from './pages/MasterDataPages'
import { FixedAssetsPage, FxRevaluationPage, TreasuryBankPage } from './pages/AssetsTreasuryPages'
import { CashFlowPage, ControlTowerPage, CostCenterBudgetPage } from './pages/BiCashFlowControlPages'

const MODULES = [
  {
    key: 'setup', label: 'Thiết lập & Danh mục', to: '/', icon: Icon.Home,
    items: [
      { label: 'Trang chủ & Quy trình làm việc', to: '/' },
      { label: 'Hệ thống Tài khoản (CoA)', to: '/masters/accounts' },
      { label: 'Đối tác Công nợ (131/331)', to: '/masters/partners' },
      { label: 'Trung tâm Chi phí & Kênh', to: '/masters/cost-centers' },
      { label: 'SKU, Thuế & Mẫu Định khoản', to: '/control-tower?tab=items' }
    ]
  },
  {
    key: 'posting', label: 'Ghi sổ & Tài sản', to: '/journal', icon: Icon.Journal,
    items: [
      { label: 'Sổ Nhật ký Chung', to: '/journal' },
      { label: 'Sổ Quỹ S07 & TGNH S08', to: '/treasury/cash-bank' },
      { label: 'TSCĐ 211 & Khấu hao TT45', to: '/assets/fixed-assets' },
      { label: 'Công nợ phải thu / phải trả & Hóa đơn', to: '/ar-ap' },
      { label: 'Hóa đơn Định kỳ & Thuê bao (MRR)', to: '/recurring-billing' },
      { label: 'Lịch Nhắc nợ Tự động (T-3 → T+30)', to: '/dunning' },
      { label: 'Nhắc nợ tự động & VietQR', to: '/dunning-chase' },
      { label: 'Ngoại tệ & Đánh giá TK 413', to: '/fx/revaluation' },
      { label: 'Ghi bút toán mới', action: 'newEntry' },
      { label: 'Ghi doanh thu bán hàng', action: 'newSale' }
    ]
  },
  {
    key: 'control', label: 'Duyệt, Thuế & Khóa sổ', to: '/vat', icon: Icon.List,
    items: [
      { label: 'Duyệt chứng từ (người lập ≠ người duyệt)', to: '/journal?status=PendingApproval' },
      { label: 'VAT (1331/3331) & 01/GTGT', to: '/vat' },
      { label: 'Đối soát 01/GTGT & MST Rủi ro', to: '/vat-crosscheck' },
      { label: 'Hóa đơn XML TT78 / Hilo', action: 'openXml' },
      { label: 'Khóa sổ Kỳ & Checklist 9B', to: '/masters/periods' },
      { label: 'Trung tâm đối soát sổ cái', to: '/control-tower' }
    ]
  },
  {
    key: 'reports', label: 'Báo cáo & Phân tích', to: '/reports', icon: Icon.Chart,
    items: [
      { label: 'Cân đối phát sinh 6 cột', to: '/trial' },
      { label: 'BCTC B02-DN & B01-DN', to: '/reports' },
      { label: 'Lưu chuyển Tiền tệ B03-DN', to: '/reports/cash-flow' },
      { label: 'Ngân sách vs Thực chi & Lãi lỗ theo kênh', to: '/bi/cost-centers' }
    ]
  }
]

function isSubLinkActive(to, loc) {
  const [targetPath, targetQs] = to.split('?')
  if (targetQs) {
    return loc.pathname === targetPath && loc.search === `?${targetQs}`
  }
  if (targetPath === '/') return loc.pathname === '/'
  if (targetPath === '/journal') return loc.pathname.toLowerCase().startsWith('/journal') && !loc.search.includes('status=PendingApproval')
  if (targetPath === '/ar-ap') return loc.pathname.toLowerCase().startsWith('/ar-ap')
  if (targetPath === '/control-tower') return loc.pathname === '/control-tower' && !loc.search.includes('tab=items')
  return loc.pathname === targetPath
}

function CommandPalette({ open, onClose, onPickAccount, onNav, onAction }) {
  const [q, setQ] = useState('')
  const [accs, setAccs] = useState([])
  const [accsErr, setAccsErr] = useState('')
  useEffect(() => {
    if (open && accs.length === 0) {
      setAccsErr('')
      api.accounts()
        .then(r => setAccs(r.data || []))
        .catch(err => {
          console.warn('[MiniAccounting] CommandPalette accounts load failed:', err?.message || err)
          setAccsErr(err?.message || 'Không tải được danh mục tài khoản.')
        })
    }
  }, [open])
  if (!open) return null
  const ql = q.trim().toLowerCase()
  const navItems = [
    { label: 'Tổng quan tài chính', to: '/' },
    { label: 'Trung tâm đối soát & Danh mục mở rộng', to: '/control-tower' },
    { label: 'Sổ Nhật ký & Duyệt chứng từ', to: '/journal' },
    { label: 'Sổ Quỹ, Sổ Ngân hàng & Sao kê', to: '/treasury/cash-bank' },
    { label: 'TSCĐ 211 / CCDC 242 & Khấu hao TT45', to: '/assets/fixed-assets' },
    { label: 'Đa tiền tệ & Đánh giá lại TK 413', to: '/fx/revaluation' },
    { label: 'Công nợ phải thu / phải trả & Tuổi nợ', to: '/ar-ap' },
    { label: 'Hóa đơn Định kỳ & Thuê bao (MRR/ARR)', to: '/recurring-billing' },
    { label: 'Lịch Nhắc nợ Tự động (T-3 / T+3 / T+10 / T+30)', to: '/dunning' },
    { label: 'Nhắc nợ tự động & VietQR (Đa cấp)', to: '/dunning-chase' },
    { label: 'Bảng kê VAT & Tờ khai 01/GTGT', to: '/vat' },
    { label: 'Đối soát 01/GTGT & MST Rủi ro (HTKK XML)', to: '/vat-crosscheck' },
    { label: 'Cân đối số phát sinh 6 cột', to: '/trial' },
    { label: 'Báo cáo tài chính B01 & B02', to: '/reports' },
    { label: 'Báo cáo Lưu chuyển Tiền tệ B03-DN', to: '/reports/cash-flow' },
    { label: 'Ngân sách vs Thực chi & Lãi lỗ Kênh', to: '/bi/cost-centers' },
    { label: 'Danh mục: Hệ thống Tài khoản TT133/TT200', to: '/masters/accounts' },
    { label: 'Danh mục: Đối tác Khách hàng & NCC', to: '/masters/partners' },
    { label: 'Danh mục: Trung tâm Chi phí & Kênh', to: '/masters/cost-centers' },
    { label: 'Danh mục: Kỳ kế toán & Khóa sổ', to: '/masters/periods' }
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
        {accsErr && <div className="muted" style={{ color: 'var(--err)', marginBottom: 8 }}>{accsErr}</div>}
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
  org, globalMsg, clearMsg, setFlashMsg,
  session, onStartSsoLogin, onLogout,
  onOpenNewEntry, onOpenSale, onOpenXml,
  onOpenCmd, onOpenConsent
}) {
  const loc = useLocation()
  const nav = useNavigate()
  const { exportConfig, setExportConfig } = useVinaPageExportContext()
  const [sessionModalOpen, setSessionModalOpen] = useState(false)
  const [exportBusy, setExportBusy] = useState('')

  useEffect(() => {
    setExportConfig(null)
    try { window.getSelection?.()?.removeAllRanges() } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    const t = window.setTimeout(() => { try { window.getSelection?.()?.removeAllRanges() } catch (err) { console.warn('[VinaCore]', err?.message || err); } }, 60)
    return () => window.clearTimeout(t)
  }, [loc.pathname, setExportConfig])

  const pageMeta = useMemo(() => {
    const p = loc.pathname.toLowerCase()
    if (p.startsWith('/control-tower')) return { title: 'Trung tâm đối soát & Danh mục mở rộng', crumbs: ['Tổng quan', 'Trung tâm đối soát'] }
    if (p.startsWith('/treasury')) return { title: 'Sổ Quỹ S07, Sổ TGNH S08 & Bank Feed', crumbs: ['Ghi sổ & Tài sản', 'Quỹ & Ngân hàng'] }
    if (p.startsWith('/assets')) return { title: 'Tài sản Cố định (211) & Khấu hao TT45', crumbs: ['Ghi sổ & Tài sản', 'TSCĐ & Khấu hao'] }
    if (p.startsWith('/fx')) return { title: 'Đa tiền tệ & Đánh giá Tỷ giá TK 413', crumbs: ['Ghi sổ & Tài sản', 'Ngoại tệ TK 413'] }
    if (p.startsWith('/reports/cash-flow')) return { title: 'Lưu chuyển Tiền tệ B03-DN & Dự báo 13 Tuần', crumbs: ['Báo cáo & Phân tích', 'Lưu chuyển Tiền tệ B03'] }
    if (p.startsWith('/bi/cost-centers')) return { title: 'Ngân sách vs Thực chi & Lãi lỗ Đa kênh', crumbs: ['Báo cáo & Phân tích', 'Ngân sách & Thực chi'] }
    if (p === '/journal/new') return { title: 'Lập Chứng từ Ghi sổ Đa chiều', crumbs: ['Ghi sổ & Tài sản', 'Sổ Nhật ký', 'Lập chứng từ mới'] }
    if (p.startsWith('/journal/')) return { title: 'Chi tiết Chứng từ Ghi sổ', crumbs: ['Ghi sổ & Tài sản', 'Sổ Nhật ký', 'Chi tiết chứng từ'] }
    if (p.startsWith('/journal')) return { title: 'Sổ Nhật ký chung & Duyệt Chứng từ', crumbs: ['Ghi sổ & Tài sản', 'Sổ Nhật ký'] }
    if (p.startsWith('/ledger/')) return { title: 'Sổ cái Tài khoản (S03b-DN)', crumbs: ['Báo cáo & Phân tích', 'Sổ cái Tài khoản'] }
    if (p === '/ar-ap/new') return { title: 'Lập Hóa đơn Công nợ AR / AP', crumbs: ['Ghi sổ & Tài sản', 'Công nợ & Hóa đơn', 'Lập hóa đơn mới'] }
    if (p.startsWith('/ar-ap/')) return { title: 'Chi tiết Hóa đơn Công nợ AR / AP', crumbs: ['Ghi sổ & Tài sản', 'Công nợ & Hóa đơn', 'Chi tiết hóa đơn'] }
    if (p.startsWith('/ar-ap')) return { title: 'Công nợ Phải thu (131) / Phải trả (331) & Tuổi nợ', crumbs: ['Ghi sổ & Tài sản', 'Công nợ & Tuổi nợ'] }
    if (p.startsWith('/recurring-billing')) return { title: 'Hóa đơn Định kỳ, Thuê bao & Dự báo MRR/ARR', crumbs: ['Ghi sổ & Tài sản', 'Hóa đơn Định kỳ'] }
    if (p.startsWith('/dunning-chase')) return { title: 'Nhắc nợ Tự động Đa cấp & VietQR Overdue Chase', crumbs: ['Ghi sổ & Tài sản', 'Nhắc nợ tự động & VietQR'] }
    if (p.startsWith('/dunning')) return { title: 'Lịch Nhắc nợ Tự động (T-3 → T+30) & Phí chậm trả', crumbs: ['Ghi sổ & Tài sản', 'Lịch Nhắc nợ Tự động'] }
    if (p.startsWith('/vat-crosscheck')) return { title: 'Đối soát 01/GTGT (Sổ 133/3331 ↔ CQT) & MST Rủi ro', crumbs: ['Duyệt, Thuế & Khóa sổ', 'Đối soát 01/GTGT & MST Rủi ro'] }
    if (p.startsWith('/vat')) return { title: 'Bảng kê VAT & Tờ khai 01/GTGT (TT78)', crumbs: ['Duyệt, Thuế & Khóa sổ', 'Thuế GTGT'] }
    if (p.startsWith('/trial')) return { title: 'Bảng Cân đối Số phát sinh 6 cột', crumbs: ['Báo cáo & Phân tích', 'Cân đối phát sinh'] }
    if (p.startsWith('/reports')) return { title: 'Báo cáo Tài chính B02-DN & B01-DN', crumbs: ['Báo cáo & Phân tích', 'BCTC B02/B01'] }
    if (p.startsWith('/masters/partners')) return { title: 'Danh mục Đối tác Công nợ (131 / 331)', crumbs: ['Thiết lập & Danh mục', 'Đối tác'] }
    if (p.startsWith('/masters/cost-centers')) return { title: 'Danh mục Trung tâm Chi phí & Kênh', crumbs: ['Thiết lập & Danh mục', 'Trung tâm Chi phí'] }
    if (p.startsWith('/masters/periods')) return { title: 'Kỳ Kế toán, Checklist 9 Bước & Nhật ký xử lý', crumbs: ['Duyệt, Thuế & Khóa sổ', 'Kỳ kế toán'] }
    if (p.startsWith('/masters/accounts') || p.startsWith('/accounts')) return { title: `Hệ thống Tài khoản ${org?.accountingRegime || 'TT133'}`, crumbs: ['Thiết lập & Danh mục', 'Hệ thống TK'] }
    return { title: 'Tổng quan Tài chính Doanh nghiệp', crumbs: ['Tổng quan', 'Bảng điều khiển'] }
  }, [loc.pathname, org])

  const skyGroups = useMemo(() => {
    return MODULES.map(m => {
      const items = m.items.map((it, idx) => {
        if (it.action) {
          return {
            id: `${m.key}-act-${idx}`,
            label: it.label,
            onClick: () => {
              if (it.action === 'newEntry') onOpenNewEntry()
              else if (it.action === 'newSale') onOpenSale()
              else if (it.action === 'openXml') onOpenXml(0)
            }
          }
        }
        return {
          id: `${m.key}-${it.to}`,
          label: it.label,
          to: it.to,
          active: isSubLinkActive(it.to, loc)
        }
      })
      if (m.key === 'control') {
        items.push({
          id: 'control-consent',
          label: 'Quyền riêng tư (NĐ 13)',
          onClick: onOpenConsent
        })
      }
      return { id: m.key, label: m.label, items }
    })
  }, [loc, onOpenNewEntry, onOpenSale, onOpenXml, onOpenConsent])

  const handleScreenExport = async (kind) => {
    if (exportBusy) return
    const handler = kind === 'xlsx' ? exportConfig?.onExportExcel : exportConfig?.onExportPdf
    if (!handler) {
      setFlashMsg({ ok: false, text: `Màn hình "${pageMeta.title}" đang chuẩn bị dữ liệu xuất ${kind.toUpperCase()}.` })
      return
    }
    setExportBusy(kind)
    try {
      await handler()
      setFlashMsg({ ok: true, text: `Đã xuất ${kind === 'xlsx' ? 'Excel (.xlsx)' : 'PDF (.pdf)'}: ${exportConfig?.title || pageMeta.title}.` })
    } catch (e) {
      setFlashMsg({ ok: false, text: e?.message || 'Xuất tệp báo cáo thất bại.' })
    } finally {
      setExportBusy('')
    }
  }

  const ssoAuthority = session?.ssoAuthority || 'https://minisso-pw2f.onrender.com'
  const ssoRegisterUrl = session?.ssoRegisterUrl || `${ssoAuthority}/register`

  return (
    <div className="vsky-shell">
      <VinaRowDetailHost />
      <VinaSkyTopbar
        brandName="MiniAccounting"
        brandSub={org?.accountingRegime || 'TT133'}
        brandMark="MA"
        brandIcon={<Icon.Ledger />}
        onBrandClick={() => nav('/')}
        groups={skyGroups}
        activePath={loc.pathname}
        onNavigate={(item) => { if (item?.to) nav(item.to) }}
        showAppSwitcher={true}
        rightSlot={
          <>
            <VinaNotifBell />
            <VinaLanguageSwitcher />
            <button type="button" className="vc-top-btn acc-cmd-btn" onClick={onOpenCmd} title="Tìm kiếm nhanh (Ctrl+K)">
              <Icon.Search /> <span className="vc-kbd">Ctrl+K</span>
            </button>
            <button
              type="button"
              className="vc-top-btn acc-user-btn"
              onClick={() => (session?.authenticated ? setSessionModalOpen(true) : onStartSsoLogin())}
            >
              {session?.authenticated
                ? `${session.tenant ? `[${session.tenant}] ` : ''}${session.name || session.email || 'Tài khoản'}`
                : 'Đăng nhập MiniSSO'}
            </button>
            {session?.authenticated ? (
              <button type="button" className="vc-top-btn" onClick={onLogout}>
                Đăng xuất
              </button>
            ) : (
              <a href={ssoRegisterUrl} className="vc-top-btn">
                Đăng ký
              </a>
            )}
          </>
        }
      />

      <main className="vsky-main is-flush">
        <div className="vc-subbar">
          <div className="breadcrumb">
            {pageMeta.crumbs.map((c, i) => <span key={i}>{i > 0 && ' / '}{i === pageMeta.crumbs.length - 1 ? <strong>{c}</strong> : c}</span>)}
          </div>
          <div className="row">
            <span className="badge primary">{org?.accountingRegime || 'TT133'}</span>
            {exportConfig?.onExportExcel ? (
              <button type="button" className="btn ghost sm" disabled={!!exportBusy} onClick={() => handleScreenExport('xlsx')}>
                <Icon.Download /> {exportBusy === 'xlsx' ? 'Đang xuất...' : 'Xuất Excel (.xlsx)'}
              </button>
            ) : null}
            {exportConfig?.onExportPdf ? (
              <button type="button" className="btn ghost sm" disabled={!!exportBusy} onClick={() => handleScreenExport('pdf')}>
                <Icon.Download /> {exportBusy === 'pdf' ? 'Đang tạo...' : 'In / Tải PDF'}
              </button>
            ) : null}
            <button type="button" className="btn ghost sm" onClick={onOpenSale}>+ Ghi doanh thu</button>
            <button type="button" className="btn sm" onClick={onOpenNewEntry}><Icon.Plus /> Định khoản mới</button>
          </div>
        </div>

        <div className="content-body">
          <Flash msg={globalMsg} onClose={clearMsg} />
          <Outlet />
        </div>
      </main>

      {sessionModalOpen && (
        <Modal
          title="Tài khoản & Tổ chức (MiniSSO Tập trung)"
          small
          onClose={() => setSessionModalOpen(false)}
          footer={
            <>
              <button
                type="button"
                className="btn danger sm"
                onClick={() => {
                  setSessionModalOpen(false)
                  onLogout()
                }}
              >
                Đăng xuất SSO
              </button>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => {
                  setSessionModalOpen(false)
                  onOpenConsent()
                }}
              >
                Quyền riêng tư NĐ 13
              </button>
              <a
                href={`${ssoAuthority}/privacy-consent`}
                target="_blank"
                rel="noreferrer"
                className="btn ghost sm"
                style={{ textDecoration: 'none' }}
              >
                Quản trị tài khoản SSO
              </a>
            </>
          }
        >
          <div className="dl">
            <div className="dl-item"><span className="k">Đơn vị</span><span className="v"><b>{session?.tenant || 'VinaCore'}</b></span></div>
            <div className="dl-item"><span className="k">Người dùng</span><span className="v">{session?.name || '—'}</span></div>
            <div className="dl-item"><span className="k">Email</span><span className="v">{session?.email || '—'}</span></div>
            <div className="dl-item"><span className="k">Vai trò</span><span className="v mono">{(session?.roles || []).join(', ') || 'User'}</span></div>
          </div>
        </Modal>
      )}
    </div>
  )
}

function AppInner() {
  const nav = useNavigate()
  const [org, setOrg] = useState(null)
  const [globalMsg, setGlobalMsg] = useState(null)
  const [refreshKey, setRefreshKey] = useState(0)
  const [ssoError, setSsoError] = useState(() => new URLSearchParams(window.location.search).get('sso_error') || '')
  const [session, setSession] = useState({
    authenticated: false,
    checked: false,
    name: null,
    email: null,
    tenant: null,
    roles: [],
    ssoAuthority: 'https://minisso-pw2f.onrender.com',
    ssoLoginUrl: '/api/auth/sso/login',
    ssoRegisterUrl: 'https://minisso-pw2f.onrender.com/register',
    ssoPortalUrl: 'https://minisso-pw2f.onrender.com/portal'
  })

  const [showNewSale, setShowNewSale] = useState(false)
  const [xmlInvoiceId, setXmlInvoiceId] = useState(null)
  const [showCmd, setShowCmd] = useState(false)

  const openEntryPage = useCallback((entryId) => nav(`/journal/${entryId}`), [nav])
  const openNewEntryPage = useCallback(() => nav('/journal/new'), [nav])
  const openLedgerPage = useCallback((code) => nav(`/ledger/${encodeURIComponent(code)}`), [nav])
  const [showConsent, setShowConsent] = useState(false)
  const [consentState, setConsentState] = useState({
    consentProfileAndLogin: false,
    consentPreferencesAndAiHistory: true
  })
  const [consentErr, setConsentErr] = useState('')
  const [consentDone, setConsentDone] = useState('')
  const [consentBusy, setConsentBusy] = useState(false)

  const startSsoLogin = useCallback(() => {
    const returnTo = `${window.location.pathname}${window.location.search}${window.location.hash}`
    const base = session?.ssoLoginUrl || '/api/auth/sso/login'
    window.location.assign(`${base}?returnTo=${encodeURIComponent(returnTo)}`)
  }, [session?.ssoLoginUrl])

  const fetchSession = useCallback(async () => {
    try {
      const r = await fetch('/api/auth/session', { credentials: 'same-origin' })
      if (r.ok) {
        const data = await r.json()
        setSession(prev => ({ ...prev, ...data, checked: true, failed: false }))
        return
      }
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    // Lỗi mạng khác với chưa đăng nhập: không đá người dùng sang trang đăng nhập.
    setSession(prev => ({ ...prev, checked: true, failed: true }))
  }, [])

  const handleLogout = async () => {
    let ssoLogoutUrl = null
    try {
      const res = await fetch('/api/auth/logout', { method: 'POST', credentials: 'same-origin' })
      const data = await res.json().catch(() => ({}))
      ssoLogoutUrl = data?.ssoLogoutUrl || null
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    setSession(prev => ({ ...prev, authenticated: false, checked: true, name: null, email: null, tenant: null, roles: [] }))
    if (ssoLogoutUrl) window.location.assign(ssoLogoutUrl)
  }

  useEffect(() => {
    const params = new URLSearchParams(window.location.search)
    const ssoErr = params.get('sso_error')
    if (ssoErr) {
      setSsoError(ssoErr)
      params.delete('sso_error')
      const clean = `${window.location.pathname}${params.toString() ? `?${params}` : ''}${window.location.hash}`
      window.history.replaceState({}, '', clean)
    }
    fetchSession()
  }, [fetchSession])

  const ssoRetrying = Boolean(
    ssoError &&
      (() => {
        try {
          return sessionStorage.getItem('vc_sso_retried') !== '1'
        } catch (err) {
          console.warn('[MiniAccounting] sessionStorage read failed:', err?.message || err)
          return false
        }
      })()
  )

  useEffect(() => {
    if (session.authenticated) {
      try { sessionStorage.removeItem('vc_sso_retried') } catch (err) { console.warn('[VinaCore]', err?.message || err); }
      return
    }
    if (!session.checked || session.failed) return
    if (!ssoError) {
      startSsoLogin()
      return
    }
    try {
      if (sessionStorage.getItem('vc_sso_retried') !== '1') {
        const t = setTimeout(() => {
          try { sessionStorage.setItem('vc_sso_retried', '1') } catch (err) { console.warn('[VinaCore]', err?.message || err); }
          startSsoLogin()
        }, 1200)
        return () => clearTimeout(t)
      }
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
  }, [session.checked, session.failed, session.authenticated, ssoError, startSsoLogin])

  const handleSaveConsent = async (e) => {
    e.preventDefault()
    const check = validateVinaConsentState(consentState.consentProfileAndLogin)
    if (!check.valid) {
      setConsentErr(check.message)
      return
    }
    setConsentBusy(true)
    setConsentErr('')
    try {
      await submitVinaConsent('', {
        userId: session.email,
        email: session.email,
        fullName: session.name || session.email,
        role: session.roles?.[0],
        systemCode: 'MiniAccounting',
        consentProfileAndLogin: consentState.consentProfileAndLogin,
        consentPreferencesAndAiHistory: consentState.consentPreferencesAndAiHistory
      })
      setConsentDone('Đã ghi nhận đồng thuận NĐ 13/2023/NĐ-CP vào sổ kiểm toán hệ thống.')
    } catch (ex) {
      setConsentErr(ex?.message || 'Không thể lưu đồng thuận.')
    } finally {
      setConsentBusy(false)
    }
  }

  useEffect(() => {
    if (!session.authenticated) return
    api.org()
      .then(o => {
        setOrg(o.data)
      })
      .catch(e => setGlobalMsg({ ok: false, text: e?.message || 'Lỗi kết nối API kế toán.' }))
  }, [refreshKey, session.authenticated])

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
    setShowNewSale(false)
    setGlobalMsg({ ok: true, text })
    setRefreshKey(k => k + 1)
  }

  const fullPage = { minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', color: '#e2e8f0', padding: 20 }
  if (session.failed && !session.authenticated) {
    return (
      <div style={fullPage}>
        <div role="alert" style={{ textAlign: 'center', display: 'grid', gap: 14, justifyItems: 'center' }}>
          <div>Chưa kết nối được máy chủ.</div>
          <button type="button" className="btn" onClick={fetchSession}>Thử lại</button>
        </div>
      </div>
    )
  }
  if (!session.checked || (!session.authenticated && (!ssoError || ssoRetrying))) {
    return (
      <div style={fullPage}>
        <div style={{ textAlign: 'center', fontSize: 15, fontWeight: 600 }}>Đang đồng bộ phiên đăng nhập tập trung MiniSSO...</div>
      </div>
    )
  }
  if (!session.authenticated) {
    return (
      <div style={fullPage}>
        <div style={{ background: '#fff', color: '#0f172a', borderRadius: 14, padding: '28px 32px', maxWidth: 420, width: '100%', textAlign: 'center', display: 'grid', gap: 14 }}>
          <h2 style={{ margin: 0, fontSize: 18 }}>MiniAccounting</h2>
          <div className="muted">Đăng nhập tập trung MiniSSO chưa hoàn tất ({ssoError}). Vui lòng thử lại.</div>
          <button type="button" className="btn" onClick={startSsoLogin}>Đăng nhập qua MiniSSO</button>
        </div>
      </div>
    )
  }

  return (
    <>
      <Routes>
        <Route
          element={
            <ShellLayout
              org={org}
              globalMsg={globalMsg}
              clearMsg={() => setGlobalMsg(null)}
              setFlashMsg={setGlobalMsg}
              session={session}
              onStartSsoLogin={startSsoLogin}
              onLogout={handleLogout}
              onOpenNewEntry={openNewEntryPage}
              onOpenSale={() => setShowNewSale(true)}
              onOpenXml={(id) => setXmlInvoiceId(id || 0)}
              onOpenCmd={() => setShowCmd(true)}
              onOpenConsent={() => { setConsentErr(''); setConsentDone(''); setShowConsent(true) }}
            />
          }
        >
          <Route
            path="/"
            element={
              <DashboardPage
                key={refreshKey}
                onOpenEntry={openEntryPage}
                onOpenSale={() => setShowNewSale(true)}
                onOpenNewEntry={openNewEntryPage}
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
                onOpenEntry={openEntryPage}
                onOpenSale={() => setShowNewSale(true)}
                onOpenNewEntry={openNewEntryPage}
                onDownload={onDownload}
              />
            }
          />
          <Route
            path="/Journal"
            element={
              <JournalPage
                refreshKey={refreshKey}
                onOpenEntry={openEntryPage}
                onOpenSale={() => setShowNewSale(true)}
                onOpenNewEntry={openNewEntryPage}
                onDownload={onDownload}
              />
            }
          />
          <Route path="/journal/new" element={<JournalDetailPage onChanged={() => setRefreshKey(k => k + 1)} />} />
          <Route path="/journal/:id" element={<JournalDetailPage onChanged={() => setRefreshKey(k => k + 1)} />} />
          <Route path="/Journal/new" element={<JournalDetailPage onChanged={() => setRefreshKey(k => k + 1)} />} />
          <Route path="/Journal/:id" element={<JournalDetailPage onChanged={() => setRefreshKey(k => k + 1)} />} />
          <Route path="/ledger/:accountCode" element={<AccountLedgerPage />} />
          <Route path="/treasury/cash-bank" element={<TreasuryBankPage onDownload={onDownload} />} />
          <Route path="/assets/fixed-assets" element={<FixedAssetsPage onDownload={onDownload} />} />
          <Route path="/fx/revaluation" element={<FxRevaluationPage onDownload={onDownload} />} />
          <Route path="/ar-ap" element={<ArApAgingPage onOpenXml={(id) => setXmlInvoiceId(id || 0)} onDownload={onDownload} />} />
          <Route path="/ar-ap/new" element={<ArApDetailPage onChanged={() => setRefreshKey(k => k + 1)} />} />
          <Route path="/ar-ap/:id" element={<ArApDetailPage onChanged={() => setRefreshKey(k => k + 1)} />} />
          <Route path="/dunning-chase" element={<DunningChasePage />} />
          <Route path="/dunning" element={<DunningSchedulesPage />} />
          <Route path="/recurring-billing" element={<RecurringInvoicesPage />} />
          <Route path="/vat" element={<VatWorksheetPage onOpenXml={(id) => setXmlInvoiceId(id || 0)} onDownload={onDownload} />} />
          <Route path="/vat-crosscheck" element={<Vat01CrossCheckPage />} />
          <Route path="/trial" element={<TrialBalancePage onSelectAccount={openLedgerPage} onDownload={onDownload} />} />
          <Route path="/reports" element={<FinancialReportsPage onSelectAccount={openLedgerPage} onDownload={onDownload} />} />
          <Route path="/reports/cash-flow" element={<CashFlowPage onDownload={onDownload} />} />
          <Route path="/bi/cost-centers" element={<CostCenterBudgetPage onDownload={onDownload} />} />
          <Route path="/accounts" element={<AccountsPage onSelectAccount={openLedgerPage} onDownload={onDownload} />} />
          <Route path="/masters/accounts" element={<AccountsPage onSelectAccount={openLedgerPage} onDownload={onDownload} />} />
          <Route path="/masters/partners" element={<PartnersPage onDownload={onDownload} />} />
          <Route path="/masters/cost-centers" element={<CostCentersPage onDownload={onDownload} />} />
          <Route path="/masters/periods" element={<FiscalPeriodsPage onDownload={onDownload} />} />
          <Route
            path="*"
            element={
              <DashboardPage
                key={refreshKey}
                onOpenEntry={openEntryPage}
                onOpenSale={() => setShowNewSale(true)}
                onOpenNewEntry={openNewEntryPage}
                onDownload={onDownload}
                onOpenXml={() => setXmlInvoiceId(0)}
              />
            }
          />
        </Route>
      </Routes>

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
        onPickAccount={openLedgerPage}
        onNav={(to) => nav(to)}
        onAction={(act) => {
          if (act === 'newEntry') openNewEntryPage()
          else if (act === 'openXml') setXmlInvoiceId(0)
        }}
      />

      {showConsent ? (
        <Modal
          title="Quyền riêng tư & Đồng thuận NĐ 13/2023/NĐ-CP (Tùy chọn)"
          onClose={() => setShowConsent(false)}
          footer={
            <>
              <button type="button" className="btn ghost" onClick={() => setShowConsent(false)}>Đóng</button>
              <button type="submit" form="acc-consent-form" className="btn" disabled={consentBusy || !consentState.consentProfileAndLogin}>
                {consentBusy ? 'Đang lưu...' : 'Xác nhận Đồng thuận'}
              </button>
            </>
          }
        >
          <p className="muted" style={{ marginTop: 0 }}>
            Thiết lập đồng thuận lưu trữ thông tin tài khoản Kế toán và lịch sử hội thoại AccountingCopilot.
          </p>
          <form id="acc-consent-form" onSubmit={handleSaveConsent}>
            <VinaConsentCheckbox
              consentProfileAndLogin={consentState.consentProfileAndLogin}
              consentPreferencesAndAiHistory={consentState.consentPreferencesAndAiHistory}
              onChange={setConsentState}
              showError={Boolean(consentErr)}
            />
            {consentErr ? <div className="flash err" style={{ marginTop: 10 }}>{consentErr}</div> : null}
            {consentDone ? <div className="flash ok" style={{ marginTop: 10 }}>{consentDone}</div> : null}
          </form>
        </Modal>
      ) : null}

      <VinaCopilotDrawer
        key={session?.email || 'guest'}
        botName="AccountingCopilot"
        ssoLoginUrl="/api/auth/sso/login"
        roleLabel={(session?.roles && session.roles.join(', ')) || 'Kế toán tổng hợp & Kế toán trưởng'}
        providerLabel="Gemini 3.5 Flash"
        suggestedPrompts={[
          'Kiểm tra số dư tài khoản 111 112 131 331 511',
          'Tổng hợp KPI tài chính B02-DN và thuế GTGT',
          'Kiểm tra checklist khóa sổ kỳ kế toán 9 bước',
          'Lập bút toán nháp Nợ TK 642 Có TK 111 số tiền 3 triệu'
        ]}
        welcomeMessage="Xin chào! Tôi là AccountingCopilot (Gemini 3.5 Flash AI) — trợ lý Kế toán Tổng hợp TT133/TT200 theo chu trình khóa sổ 7 bước. Tôi có thể kiểm tra số dư TK, tổng hợp B02-DN/VAT, kiểm tra checklist khóa sổ 9 bước hoặc lập bút toán nháp (qua Thẻ Xác Nhận)."
        onActionConfirmed={() => setRefreshKey(k => k + 1)}
      />
    </>
  )
}

export default function App() {
  return (
    <VinaPageExportProvider>
      <AppInner />
    </VinaPageExportProvider>
  )
}
