import React, { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Flash, Icon, Modal, PaginationBar, paginateClient } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

export function CashFlowPage({ onDownload }) {
  const [cf, setCf] = useState(null)
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [tab, setTab] = useState('b03') // b03 | forecast13
  const [msg, setMsg] = useState(null)

  const load = () => api.cashFlow({ from, to }).then(r => setCf(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
  useEffect(() => { load() }, [from, to])

  useVinaPageExport({
    title: 'Báo cáo Lãi lỗ (P&L) Đa kênh & Ngân sách vs Thực chi',
    onExportExcel: () => api.exportChannelPnlXlsx({ from, to }),
    onExportPdf: () => api.exportChannelPnlPdf({ from, to })
  }, [from, to])

  const maxBar = Math.max(1, ...(cf?.forecast13Weeks || []).flatMap(w => [w.expectedInflow, w.expectedOutflow, Math.max(0, w.closingCash)]))

  const exportForecast = (kind) => api.exportCurrentTable(
    kind,
    'Dự báo Dòng tiền 13 Tuần',
    ['Tuần', 'Từ ngày', 'Đến ngày', 'Tồn đầu tuần', 'Thu AR dự kiến', 'Chi AP & Lương', 'Tồn quỹ cuối tuần'],
    (cf?.forecast13Weeks || []).map(w => [
      w.weekLabel, fmtDate(w.startDate), fmtDate(w.endDate), Number(w.openingCash || 0), Number(w.expectedInflow || 0), Number(w.expectedOutflow || 0), Number(w.closingCash || 0)
    ]),
    'du-bao-dong-tien-13-tuan'
  )

  useVinaPageExport({
    title: tab === 'forecast13' ? 'Dự báo Dòng tiền 13 Tuần' : 'Báo cáo Lưu chuyển Tiền tệ (B03-DN)',
    onExportExcel: () => (tab === 'forecast13' ? exportForecast('xlsx') : api.exportCashFlowXlsx({ from, to })),
    onExportPdf: () => (tab === 'forecast13' ? exportForecast('pdf') : api.exportCashFlowPdf({ from, to }))
  }, [tab, from, to, cf])

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      {cf && (
        <div className="kpi-grid" style={{ marginBottom: 0 }}>
          <div className="kpi"><div className="kpi-label">Lưu chuyển HĐKD (CFO)</div><div className="kpi-val" style={{ color: cf.cfo >= 0 ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(cf.cfo)}</div><div className="kpi-sub"><span>Dòng tiền vận hành thực</span></div></div>
          <div className="kpi"><div className="kpi-label">Đầu tư (CFI) / Tài chính (CFF)</div><div className="kpi-val">{fmtMoney(cf.cfi + cf.cff)}</div><div className="kpi-sub"><span>CFI: {fmtMoney(cf.cfi)} · CFF: {fmtMoney(cf.cff)}</span></div></div>
          <div className="kpi"><div className="kpi-label">Tiền cuối kỳ B03-DN</div><div className="kpi-val" style={{ color: 'var(--brand)' }}>{fmtMoney(cf.closingCash)}</div><div className="kpi-sub"><span className={`badge ${cf.isReconciled ? 'success' : 'danger'}`}>{cf.isReconciled ? 'Khớp B01 100%' : 'Lệch B01'}</span></div></div>
          <div className="kpi"><div className="kpi-label">Working Capital · CCC</div><div className="kpi-val">{cf.cashConversionCycle} ngày</div><div className="kpi-sub"><span>CR: {cf.currentRatio}x · QR: {cf.quickRatio}x</span></div></div>
        </div>
      )}

      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Báo cáo Lưu chuyển Tiền tệ (B03-DN) &amp; Dự báo Dòng tiền 13 Tuần</h2>
            <div className="muted">Phương pháp Trực tiếp (CFO / CFI / CFF) tự đối chiếu khớp B01-DN + Chu kỳ chuyển đổi tiền mặt CCC = DIO + DSO − DPO</div>
          </div>
        </div>

        <div className="filter-bar">
          <div className="f-item"><label>Từ ngày</label><input type="date" value={from} onChange={e => setFrom(e.target.value)} /></div>
          <div className="f-item"><label>Đến ngày</label><input type="date" value={to} onChange={e => setTo(e.target.value)} /></div>
          <div className="tabs" style={{ marginBottom: 0 }}>
            <button type="button" className={`tab-btn ${tab === 'b03' ? 'active' : ''}`} onClick={() => setTab('b03')}>Báo cáo B03-DN (Trực tiếp)</button>
            <button type="button" className={`tab-btn ${tab === 'forecast13' ? 'active' : ''}`} onClick={() => setTab('forecast13')}>Dự báo 13 Tuần &amp; Chỉ số Vốn</button>
          </div>
        </div>

        <Flash msg={msg} onClose={() => setMsg(null)} />

        {cf && tab === 'b03' && (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã</th><th>Chỉ tiêu Lưu chuyển Tiền tệ (B03-DN)</th><th>Nhóm</th><th>TK Đối ứng</th><th className="right">Số tiền (VND)</th></tr></thead>
              <tbody>
                {cf.lines.map(l => (
                  <tr key={l.code} style={l.isSubtotal ? { background: 'var(--brand-soft)', fontWeight: 700 } : undefined}>
                    <td className="mono">{l.code}</td>
                    <td>{l.label}</td>
                    <td><span className="badge secondary">{l.section}</span></td>
                    <td className="mono muted">{l.contraAccounts}</td>
                    <td className="right tnum" style={{ color: l.amount < 0 ? 'var(--err)' : l.isSubtotal ? 'var(--brand)' : undefined }}>{fmtMoney(l.amount)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}

        {cf && tab === 'forecast13' && (
          <>
            <div className="dl">
              <div className="dl-item"><span className="k">Current Ratio</span><span className="v">{cf.currentRatio}x</span></div>
              <div className="dl-item"><span className="k">Quick Ratio</span><span className="v">{cf.quickRatio}x</span></div>
              <div className="dl-item"><span className="k">DSO (Thu tiền)</span><span className="v">{cf.dso} ngày</span></div>
              <div className="dl-item"><span className="k">DPO (Trả NCC) / DIO (Kho)</span><span className="v">{cf.dpo}N / {cf.dio}N</span></div>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Tuần</th><th>Khoảng ngày</th><th className="right">Tồn đầu tuần</th><th className="right">Thu AR dự kiến</th><th className="right">Chi AP &amp; Lương</th><th className="right">Tồn quỹ cuối tuần</th><th>Biểu đồ dòng tiền</th></tr></thead>
                <tbody>
                  {cf.forecast13Weeks.map(w => (
                    <tr key={w.weekNo}>
                      <td className="mono" style={{ fontWeight: 700 }}>{w.weekLabel}</td>
                      <td className="muted">{fmtDate(w.startDate)} – {fmtDate(w.endDate)}</td>
                      <td className="right tnum">{fmtMoney(w.openingCash)}</td>
                      <td className="right tnum" style={{ color: 'var(--ok)' }}>+{fmtMoney(w.expectedInflow)}</td>
                      <td className="right tnum" style={{ color: 'var(--err)' }}>-{fmtMoney(w.expectedOutflow)}</td>
                      <td className="right tnum" style={{ fontWeight: 700, color: w.closingCash >= 0 ? 'var(--brand)' : 'var(--err)' }}>{fmtMoney(w.closingCash)}</td>
                      <td style={{ width: 140 }}>
                        <div className="bar-track" style={{ height: 12 }}>
                          <div className="bar-fill" style={{ width: `${Math.min(100, Math.max(4, (Math.max(0, w.closingCash) / maxBar) * 100))}%`, background: w.closingCash >= 0 ? 'var(--brand)' : 'var(--err)' }} />
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        )}
      </div>
    </div>
  )
}

export function CostCenterBudgetPage({ onDownload }) {
  const [bi, setBi] = useState(null)
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [msg, setMsg] = useState(null)

  const load = () => api.costCenterBudgetBi({ from, to }).then(r => setBi(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
  useEffect(() => { load() }, [from, to])

  useVinaPageExport({
    title: 'Báo cáo Lãi lỗ (P&L) Đa kênh & Ngân sách vs Thực chi',
    onExportExcel: () => api.exportChannelPnlXlsx({ from, to }),
    onExportPdf: () => api.exportChannelPnlPdf({ from, to })
  }, [from, to])

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      {bi && (
        <div className="kpi-grid" style={{ marginBottom: 0 }}>
          <div className="kpi"><div className="kpi-label">Tổng Doanh thu Đa kênh</div><div className="kpi-val" style={{ color: 'var(--brand)' }}>{fmtMoney(bi.totalRevenue)}</div></div>
          <div className="kpi"><div className="kpi-label">Tổng Ngân sách Tháng</div><div className="kpi-val">{fmtMoney(bi.totalBudget)}</div></div>
          <div className="kpi"><div className="kpi-label">Thực chi Vận hành (641+642)</div><div className="kpi-val" style={{ color: bi.totalActualSpend > bi.totalBudget ? 'var(--err)' : 'var(--ok)' }}>{fmtMoney(bi.totalActualSpend)}</div></div>
          <div className="kpi"><div className="kpi-label">Lợi nhuận ròng Đa kênh</div><div className="kpi-val" style={{ color: bi.totalNetProfit >= 0 ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(bi.totalNetProfit)}</div></div>
        </div>
      )}

      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Báo cáo Lãi lỗ (P&amp;L) Đa chiều &amp; Ngân sách vs Thực chi (Budget vs Actuals)</h2>
            <div className="muted">Đối chiếu hiệu quả từng kênh TikTok Shop, Shopee Mall, Showroom Ô tô, Xưởng RO &amp; Trụ sở HQ</div>
          </div>
        </div>

        <div className="filter-bar">
          <div className="f-item"><label>Từ ngày</label><input type="date" value={from} onChange={e => setFrom(e.target.value)} /></div>
          <div className="f-item"><label>Đến ngày</label><input type="date" value={to} onChange={e => setTo(e.target.value)} /></div>
        </div>

        <Flash msg={msg} onClose={() => setMsg(null)} />

        {bi && (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã CC</th><th>Kênh bán / Bộ phận</th><th className="right">Doanh thu</th><th className="right">Giá vốn (632)</th><th className="right">Thực chi (641+642)</th><th className="right">Ngân sách</th><th>Tiến độ NS</th><th className="right">Lợi nhuận ròng</th><th>Biên %</th></tr></thead>
              <tbody>
                {bi.channels.map(c => (
                  <tr key={c.costCenterId}>
                    <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{c.code}</td>
                    <td><div style={{ fontWeight: 600 }}>{c.name}</div><div className="muted" style={{ fontSize: 11 }}>{c.category} · {c.managerName || '—'}</div></td>
                    <td className="right tnum" style={{ fontWeight: 600 }}>{fmtMoney(c.revenue)}</td>
                    <td className="right tnum">{fmtMoney(c.cogs)}</td>
                    <td className="right tnum" style={{ color: c.overBudget ? 'var(--err)' : undefined, fontWeight: 600 }}>{fmtMoney(c.actualSpend)}</td>
                    <td className="right tnum">{fmtMoney(c.monthlyBudget)}</td>
                    <td style={{ minWidth: 130 }}>
                      <div className="row" style={{ gap: 6, flexWrap: 'nowrap' }}>
                        <div className="bar-track" style={{ height: 10, flex: 1 }}>
                          <div className="bar-fill" style={{ width: `${Math.min(100, Math.max(4, c.budgetUsedPct))}%`, background: c.overBudget ? 'var(--err)' : 'var(--ok)' }} />
                        </div>
                        <span className={`badge ${c.overBudget ? 'danger' : 'success'}`}>{c.budgetUsedPct}%</span>
                      </div>
                    </td>
                    <td className="right tnum" style={{ fontWeight: 700, color: c.netProfit >= 0 ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(c.netProfit)}</td>
                    <td className="tnum"><span className={`badge ${c.netMarginPct >= 0 ? 'primary' : 'danger'}`}>{c.netMarginPct}%</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  )
}

export function ControlTowerPage({ onDownload }) {
  const [searchParams, setSearchParams] = useSearchParams()
  const [tab, setTab] = useState(searchParams.get('tab') || 'tower') // tower | taxes | items | opening | templates
  const [tower, setTower] = useState(null)

  useEffect(() => {
    const t = searchParams.get('tab')
    if (t && ['tower', 'taxes', 'items', 'opening', 'templates'].includes(t)) setTab(t)
  }, [searchParams])
  const [taxCodes, setTaxCodes] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [items, setItems] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [openings, setOpenings] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [templates, setTemplates] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [modal, setModal] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => {
    api.controlTower().then(r => setTower(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
    api.taxCodes({ page, pageSize }).then(r => setTaxCodes(r.data))
    api.items({ page, pageSize }).then(r => setItems(r.data))
    api.openingBalances({ page, pageSize }).then(r => setOpenings(r.data))
    api.postingTemplates({ page, pageSize }).then(r => setTemplates(r.data))
  }
  useEffect(() => { load() }, [page, pageSize])

  const exportControlTowerTab = (kind) => {
    if (tab === 'taxes') {
      return api.exportCurrentTable(
        kind,
        'Danh mục Mã Thuế suất GTGT & TNDN',
        ['Mã thuế', 'Tên chính sách thuế', 'Loại', 'Thuế suất %', 'TK Đầu vào / Đầu ra', 'Ngưỡng không TM'],
        (taxCodes.items || []).map(t => [t.taxCode, t.taxName, t.taxType, t.ratePercent, `${t.inputAccountCode}/${t.outputAccountCode}`, Number(t.requireNonCashOverAmount || 0)]),
        'danh-muc-ma-thue'
      )
    }
    if (tab === 'items') {
      return api.exportCurrentTable(
        kind,
        'Danh mục Hàng hóa Vật tư SKU',
        ['SKU', 'Tên hàng hóa', 'Loại', 'PP Tính giá', 'TK Kho/DT/GV', 'Tồn kho', 'Giá vốn chuẩn'],
        (items.items || []).map(it => [it.sku, it.itemName, it.itemType, it.costingMethod, `${it.inventoryAccount}/${it.revenueAccount}/${it.cogsAccount}`, `${it.stockQty} ${it.unit}`, Number(it.standardCost || 0)]),
        'danh-muc-hang-hoa-sku'
      )
    }
    if (tab === 'opening') {
      return api.exportCurrentTable(
        kind,
        'Bảng Số dư Đầu kỳ Tài khoản',
        ['Năm', 'Mã TK', 'Tên tài khoản', 'Dư Nợ đầu kỳ', 'Dư Có đầu kỳ', 'Trạng thái'],
        (openings.items || []).map(o => [o.fiscalYear, o.accountCode, o.accountName, Number(o.debitVnd || 0), Number(o.creditVnd || 0), o.isLocked ? 'Đã chốt' : 'Nháp']),
        'so-du-dau-ky'
      )
    }
    if (tab === 'templates') {
      return api.exportCurrentTable(
        kind,
        'Mẫu Định khoản Tự động',
        ['Mã mẫu', 'Tên nghiệp vụ', 'App nguồn', 'TK Nợ', 'TK Có', 'TK Thuế', 'Chế độ'],
        (templates.items || []).map(t => [t.templateCode, t.templateName, t.sourceApp, t.debitAccount, t.creditAccount, t.taxAccount || '—', t.autoPostMode]),
        'mau-dinh-khoan-tu-dong'
      )
    }
    return api.exportCurrentTable(
      kind,
      'Control Tower Đối soát Sổ cái GL & Sub-ledger',
      ['Mã kiểm soát', 'Phạm vi đối soát', 'Số dư Sổ cái (GL)', 'Phân hệ / TT78', 'Chênh lệch', 'Trạng thái', 'Diễn giải'],
      (tower?.checks || []).map(c => [c.code, c.title, Number(c.glBalance || 0), Number(c.subLedgerBalance || 0), Number(c.variance || 0), c.status, c.detail]),
      'control-tower-doi-soat-gl'
    )
  }

  useVinaPageExport({
    title: tab === 'taxes' ? 'Danh mục Mã Thuế suất' : tab === 'items' ? 'Danh mục Hàng hóa SKU' : tab === 'opening' ? 'Số dư Đầu kỳ' : tab === 'templates' ? 'Mẫu Định khoản Tự động' : 'Control Tower Đối soát GL',
    onExportExcel: () => exportControlTowerTab('xlsx'),
    onExportPdf: () => exportControlTowerTab('pdf')
  }, [tab, tower, taxCodes.items, items.items, openings.items, templates.items])

  const testWebhook = async () => {
    try {
      const evtId = `EVT-SIM-${Date.now()}`
      await api.ingestEvent({ eventId: evtId, sourceApp: 'DropshipOpsVN', eventType: 'ORDER_DELIVERED', refNo: `DS-${String(Date.now()).slice(-4)}`, description: 'Webhook đơn giao thành công từ DropshipOpsVN', amount: 11_000_000 })
      setMsg({ ok: true, text: `Đã tiếp nhận Webhook ${evtId} & tự động hạch toán 131/511/3331.` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveModal = async () => {
    try {
      if (modal.kind === 'tax') await api.saveTaxCode(modal.data)
      if (modal.kind === 'item') await api.saveItem({ ...modal.data, standardCost: Number(modal.data.standardCost) || 0, stockQty: Number(modal.data.stockQty) || 0 })
      if (modal.kind === 'opening') await api.saveOpeningBalance({ ...modal.data, debitVnd: Number(modal.data.debitVnd) || 0, creditVnd: Number(modal.data.creditVnd) || 0 })
      if (modal.kind === 'template') await api.savePostingTemplate(modal.data)
      setModal(null); setMsg({ ok: true, text: 'Đã lưu cấu hình Master Data.' }); load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Control Tower Đối soát Sổ cái &amp; Danh mục Mở rộng (Master Data)</h2>
            <div className="muted">Giám sát GL ↔ Sub-ledger (131/331/112/TT78), Hàng chờ Webhook Liên app, Thuế suất, Vật tư &amp; Số dư Đầu kỳ</div>
          </div>
          <div className="row">
            <button type="button" className="btn sm" onClick={testWebhook}>+ Nhận Webhook Liên app</button>
          </div>
        </div>

        <div className="tabs">
          <button type="button" className={`tab-btn ${tab === 'tower' ? 'active' : ''}`} onClick={() => { setTab('tower'); setSearchParams({}) }}>Control Tower &amp; Webhook</button>
          <button type="button" className={`tab-btn ${tab === 'taxes' ? 'active' : ''}`} onClick={() => { setTab('taxes'); setPage(1); setSearchParams({ tab: 'taxes' }) }}>Thuế suất ({taxCodes.total})</button>
          <button type="button" className={`tab-btn ${tab === 'items' ? 'active' : ''}`} onClick={() => { setTab('items'); setPage(1); setSearchParams({ tab: 'items' }) }}>Hàng hóa SKU ({items.total})</button>
          <button type="button" className={`tab-btn ${tab === 'opening' ? 'active' : ''}`} onClick={() => { setTab('opening'); setPage(1); setSearchParams({ tab: 'opening' }) }}>Số dư Đầu kỳ ({openings.total})</button>
          <button type="button" className={`tab-btn ${tab === 'templates' ? 'active' : ''}`} onClick={() => { setTab('templates'); setPage(1); setSearchParams({ tab: 'templates' }) }}>Mẫu Định khoản ({templates.total})</button>
        </div>

        <Flash msg={msg} onClose={() => setMsg(null)} />

        {tab === 'tower' && tower && (
          <>
            <div className="table-wrap" style={{ marginBottom: 16 }}>
              <table>
                <thead><tr><th>Mã Kiểm soát</th><th>Phạm vi đối soát</th><th className="right">Số dư Sổ cái (GL)</th><th className="right">Phân hệ / TT78</th><th className="right">Chênh lệch</th><th>Trạng thái</th><th>Diễn giải</th></tr></thead>
                <tbody>
                  {tower.checks.map(c => (
                    <tr key={c.code}>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{c.code}</td>
                      <td style={{ fontWeight: 600 }}>{c.title}</td>
                      <td className="right tnum">{fmtMoney(c.glBalance)}</td>
                      <td className="right tnum">{fmtMoney(c.subLedgerBalance)}</td>
                      <td className="right tnum" style={{ fontWeight: 700, color: c.variance === 0 ? 'var(--ok)' : 'var(--warn)' }}>{fmtMoney(c.variance)}</td>
                      <td><span className={`badge ${c.variance === 0 ? 'success' : 'info'}`}>{c.status}</span></td>
                      <td className="muted">{c.detail}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="section-h"><span>Integration Inbox — Sự kiện Webhook Liên Ứng dụng ({tower.recentEvents.length})</span></div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Event ID</th><th>App nguồn</th><th>Loại sự kiện</th><th>Tham chiếu</th><th className="right">Giá trị</th><th>Trạng thái</th><th>Thời gian</th></tr></thead>
                <tbody>
                  {tower.recentEvents.map(ev => (
                    <tr key={ev.id}>
                      <td className="mono" style={{ fontWeight: 600 }}>{ev.eventId}</td>
                      <td><span className="badge primary">{ev.sourceApp}</span></td>
                      <td className="mono">{ev.eventType}</td>
                      <td className="mono">{ev.refNo}</td>
                      <td className="right tnum">{fmtMoney(ev.amount)}</td>
                      <td><span className={`badge ${ev.status === 'Processed' ? 'success' : 'danger'}`}>{ev.status}</span></td>
                      <td className="muted">{fmtDate(ev.receivedAt)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </>
        )}

        {tab === 'taxes' && (
          <>
            <div className="row" style={{ justifyContent: 'flex-end', marginBottom: 10 }}>
              <button type="button" className="btn sm" onClick={() => setModal({ kind: 'tax', data: { taxCode: '', taxName: '', taxType: 'VAT', ratePercent: 10, fctCitPercent: 0, inputAccountCode: '1331', outputAccountCode: '33311', requireNonCashOverAmount: 5000000, isActive: true } })}>+ Thêm Mã thuế</button>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã thuế</th><th>Tên chính sách thuế</th><th>Loại</th><th className="right">Thuế suất</th><th>TK Đầu vào / Đầu ra</th><th className="right">Ngưỡng không TM</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {taxCodes.items.map(t => (
                    <tr key={t.id}>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{t.taxCode}</td>
                      <td>{t.taxName}</td>
                      <td><span className="badge info">{t.taxType}</span></td>
                      <td className="right tnum">{t.ratePercent}%</td>
                      <td className="mono">{t.inputAccountCode} / {t.outputAccountCode}</td>
                      <td className="right tnum">{fmtMoney(t.requireNonCashOverAmount)}</td>
                      <td className="right"><button type="button" className="btn ghost xs" onClick={() => setModal({ kind: 'tax', data: { ...t } })}>Sửa</button></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <PaginationBar page={taxCodes.page} pageSize={pageSize} total={taxCodes.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
          </>
        )}

        {tab === 'items' && (
          <>
            <div className="row" style={{ justifyContent: 'flex-end', marginBottom: 10 }}>
              <button type="button" className="btn sm" onClick={() => setModal({ kind: 'item', data: { sku: '', itemName: '', itemType: 'Goods', unit: 'Cái', costingMethod: 'WeightedAvg', inventoryAccount: '156', revenueAccount: '511', cogsAccount: '632', standardCost: 100000, stockQty: 0, isActive: true } })}>+ Thêm Vật tư / SKU</button>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>SKU</th><th>Tên Hàng hóa / Vật tư</th><th>Loại</th><th>PP Tính giá</th><th>TK Kho/DT/GV</th><th className="right">Tồn kho</th><th className="right">Giá vốn chuẩn</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {items.items.map(it => (
                    <tr key={it.id}>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{it.sku}</td>
                      <td>{it.itemName}</td>
                      <td><span className="badge secondary">{it.itemType}</span></td>
                      <td>{it.costingMethod}</td>
                      <td className="mono">{it.inventoryAccount}/{it.revenueAccount}/{it.cogsAccount}</td>
                      <td className="right tnum">{it.stockQty} {it.unit}</td>
                      <td className="right tnum">{fmtMoney(it.standardCost)}</td>
                      <td className="right"><button type="button" className="btn ghost xs" onClick={() => setModal({ kind: 'item', data: { ...it } })}>Sửa</button></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <PaginationBar page={items.page} pageSize={pageSize} total={items.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
          </>
        )}

        {tab === 'opening' && (
          <>
            <div className="row" style={{ justifyContent: 'flex-end', marginBottom: 10 }}>
              <button type="button" className="btn sm" onClick={() => setModal({ kind: 'opening', data: { fiscalYear: new Date().getFullYear(), accountCode: '', accountName: '', currencyCode: 'VND', debitVnd: 0, creditVnd: 0 } })}>+ Thêm Số dư Đầu kỳ</button>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Năm</th><th>Mã TK</th><th>Tên tài khoản</th><th className="right">Dư Nợ đầu kỳ</th><th className="right">Dư Có đầu kỳ</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {openings.items.map(o => (
                    <tr key={o.id}>
                      <td>{o.fiscalYear}</td>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{o.accountCode}</td>
                      <td>{o.accountName}</td>
                      <td className="right tnum">{fmtMoney(o.debitVnd)}</td>
                      <td className="right tnum">{fmtMoney(o.creditVnd)}</td>
                      <td><span className={`badge ${o.isLocked ? 'success' : 'warning'}`}>{o.isLocked ? 'Đã chốt' : 'Nháp'}</span></td>
                      <td className="right"><button type="button" className="btn ghost xs" onClick={() => setModal({ kind: 'opening', data: { ...o } })}>Sửa</button></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <PaginationBar page={openings.page} pageSize={pageSize} total={openings.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
          </>
        )}

        {tab === 'templates' && (
          <>
            <div className="row" style={{ justifyContent: 'flex-end', marginBottom: 10 }}>
              <button type="button" className="btn sm" onClick={() => setModal({ kind: 'template', data: { templateCode: '', templateName: '', sourceApp: 'MiniSales', debitAccount: '131', creditAccount: '511', taxAccount: '33311', autoPostMode: 'AutoPost' } })}>+ Thêm Mẫu Định khoản</button>
            </div>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã mẫu</th><th>Tên nghiệp vụ</th><th>App nguồn</th><th>TK Nợ</th><th>TK Có</th><th>TK Thuế</th><th>Chế độ</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {templates.items.map(t => (
                    <tr key={t.id}>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{t.templateCode}</td>
                      <td>{t.templateName}</td>
                      <td><span className="badge primary">{t.sourceApp}</span></td>
                      <td className="mono">{t.debitAccount}</td>
                      <td className="mono">{t.creditAccount}</td>
                      <td className="mono">{t.taxAccount || '—'}</td>
                      <td><span className="badge info">{t.autoPostMode}</span></td>
                      <td className="right"><button type="button" className="btn ghost xs" onClick={() => setModal({ kind: 'template', data: { ...t } })}>Sửa</button></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <PaginationBar page={templates.page} pageSize={pageSize} total={templates.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
          </>
        )}
      </div>

      {modal && (
        <Modal title="Cập nhật Danh mục Hệ thống" onClose={() => setModal(null)}>
          {modal.kind === 'tax' && (
            <div className="row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 10 }}>
              <div><label>Mã thuế *</label><input value={modal.data.taxCode} onChange={e => setModal({ ...modal, data: { ...modal.data, taxCode: e.target.value } })} /></div>
              <div><label>Tên thuế suất *</label><input value={modal.data.taxName} onChange={e => setModal({ ...modal, data: { ...modal.data, taxName: e.target.value } })} /></div>
              <div className="row"><div style={{ flex: 1 }}><label>Thuế suất (%)</label><input type="number" value={modal.data.ratePercent} onChange={e => setModal({ ...modal, data: { ...modal.data, ratePercent: Number(e.target.value) } })} /></div><div style={{ flex: 1 }}><label>Ngưỡng không TM</label><input type="number" value={modal.data.requireNonCashOverAmount} onChange={e => setModal({ ...modal, data: { ...modal.data, requireNonCashOverAmount: Number(e.target.value) } })} /></div></div>
            </div>
          )}
          {modal.kind === 'item' && (
            <div className="row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 10 }}>
              <div><label>Mã SKU *</label><input value={modal.data.sku} onChange={e => setModal({ ...modal, data: { ...modal.data, sku: e.target.value } })} /></div>
              <div><label>Tên hàng hóa *</label><input value={modal.data.itemName} onChange={e => setModal({ ...modal, data: { ...modal.data, itemName: e.target.value } })} /></div>
              <div className="row"><div style={{ flex: 1 }}><label>Đơn giá chuẩn</label><input type="number" value={modal.data.standardCost} onChange={e => setModal({ ...modal, data: { ...modal.data, standardCost: e.target.value } })} /></div><div style={{ flex: 1 }}><label>Số lượng tồn</label><input type="number" value={modal.data.stockQty} onChange={e => setModal({ ...modal, data: { ...modal.data, stockQty: e.target.value } })} /></div></div>
            </div>
          )}
          {modal.kind === 'opening' && (
            <div className="row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 10 }}>
              <div><label>Mã TK *</label><input value={modal.data.accountCode} onChange={e => setModal({ ...modal, data: { ...modal.data, accountCode: e.target.value } })} /></div>
              <div><label>Tên tài khoản</label><input value={modal.data.accountName} onChange={e => setModal({ ...modal, data: { ...modal.data, accountName: e.target.value } })} /></div>
              <div className="row"><div style={{ flex: 1 }}><label>Dư Nợ đầu kỳ</label><input type="number" value={modal.data.debitVnd} onChange={e => setModal({ ...modal, data: { ...modal.data, debitVnd: e.target.value } })} /></div><div style={{ flex: 1 }}><label>Dư Có đầu kỳ</label><input type="number" value={modal.data.creditVnd} onChange={e => setModal({ ...modal, data: { ...modal.data, creditVnd: e.target.value } })} /></div></div>
            </div>
          )}
          {modal.kind === 'template' && (
            <div className="row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 10 }}>
              <div><label>Mã mẫu *</label><input value={modal.data.templateCode} onChange={e => setModal({ ...modal, data: { ...modal.data, templateCode: e.target.value } })} /></div>
              <div><label>Tên mẫu *</label><input value={modal.data.templateName} onChange={e => setModal({ ...modal, data: { ...modal.data, templateName: e.target.value } })} /></div>
              <div className="row"><div style={{ flex: 1 }}><label>TK Nợ</label><input value={modal.data.debitAccount} onChange={e => setModal({ ...modal, data: { ...modal.data, debitAccount: e.target.value } })} /></div><div style={{ flex: 1 }}><label>TK Có</label><input value={modal.data.creditAccount} onChange={e => setModal({ ...modal, data: { ...modal.data, creditAccount: e.target.value } })} /></div></div>
            </div>
          )}
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 14 }}>
            <button type="button" className="btn gray sm" onClick={() => setModal(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={saveModal}>Lưu thay đổi</button>
          </div>
        </Modal>
      )}
    </div>
  )
}
