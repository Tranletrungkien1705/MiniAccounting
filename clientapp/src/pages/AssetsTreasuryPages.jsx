import React, { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { api, fmtDate, fmtMoney, todayIso } from '../api'
import { Flash, Icon, Modal, PaginationBar, paginateClient } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

export function FixedAssetsPage({ onDownload }) {
  const [tab, setTab] = useState('assets') // assets | runs
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [runs, setRuns] = useState([])
  const [costCenters, setCostCenters] = useState([])
  const [q, setQ] = useState('')
  const [group, setGroup] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [runPage, setRunPage] = useState(1)
  const [runPageSize, setRunPageSize] = useState(15)
  const [periodCode, setPeriodCode] = useState(new Date().toISOString().slice(0, 7))
  const [editItem, setEditItem] = useState(null)
  const [disposeModal, setDisposeModal] = useState(null)
  const [proceeds, setProceeds] = useState(0)
  const [msg, setMsg] = useState(null)
  const [busy, setBusy] = useState(false)

  const load = () => {
    api.fixedAssets({ group, search: q, page, pageSize }).then(r => setPaged(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
    api.depreciationRuns().then(r => setRuns(r.data || []))
  }
  useEffect(() => { api.costCenters({ page: 1, pageSize: 500 }).then(r => setCostCenters(r.data?.items || [])) }, [])
  useEffect(() => { load() }, [group, page, pageSize])

  const saveAsset = async () => {
    try {
      const cc = costCenters.find(c => String(c.id) === String(editItem.costCenterId))
      const payload = {
        ...editItem,
        originalCost: Number(editItem.originalCost) || 0,
        residualValue: Number(editItem.residualValue) || 0,
        usefulLifeMonths: Number(editItem.usefulLifeMonths) || 36,
        costCenterId: cc ? cc.id : null,
        costCenterCode: cc ? cc.code : (editItem.costCenterCode || 'HQ')
      }
      if (editItem.id) await api.updateFixedAsset(editItem.id, payload)
      else await api.createFixedAsset(payload)
      setEditItem(null)
      setMsg({ ok: true, text: 'Đã lưu thẻ Tài sản cố định / CCDC.' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const runDepreciation = async () => {
    setBusy(true)
    try {
      const r = await api.runDepreciation({ periodCode, actor: 'chief_acc' })
      setMsg({ ok: true, text: `Đã chạy khấu hao TT45 kỳ ${r.data.periodCode}: ${fmtMoney(r.data.totalDepreciation)} (${r.data.entryNo}).` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) } finally { setBusy(false) }
  }

  const doDispose = async () => {
    try {
      await api.disposeFixedAsset(disposeModal.id, { proceeds: Number(proceeds) || 0, actor: 'chief_acc' })
      setDisposeModal(null); setProceeds(0)
      setMsg({ ok: true, text: `Đã thanh lý TSCĐ ${disposeModal.assetCode} & ghi sổ 211/214/711/811.` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const runPaged = paginateClient(runs, runPage, runPageSize)
  const totalCost = paged.items.reduce((s, a) => s + (a.originalCost || 0), 0)
  const totalDep = paged.items.reduce((s, a) => s + (a.accumulatedDep || 0), 0)
  const totalNbv = paged.items.reduce((s, a) => s + (a.netBookValue || 0), 0)
  const monthlyDep = paged.items.filter(a => a.status === 'InUse').reduce((s, a) => s + (a.monthlyDepreciation || 0), 0)

  const exportRuns = (kind) => api.exportCurrentTable(
    kind,
    'Lịch sử Chạy Khấu hao TSCĐ (TT45)',
    ['Kỳ KH', 'Ngày chạy', 'Số chứng từ', 'Số TS', 'Tổng Khấu hao', 'Ghi chú', 'Trạng thái'],
    runs.map(r => [r.periodCode, fmtDate(r.runDate), r.entryNo || '—', r.assetCount, Number(r.totalDepreciation || 0), r.notes || '', r.status]),
    'lich-su-khau-hao-tt45'
  )

  useVinaPageExport({
    title: tab === 'runs' ? 'Lịch sử Chạy Khấu hao TSCĐ (TT45)' : 'Tài sản Cố định (211/213) & CCDC (242)',
    onExportExcel: () => (tab === 'runs' ? exportRuns('xlsx') : api.exportFixedAssetsXlsx()),
    onExportPdf: () => (tab === 'runs' ? exportRuns('pdf') : api.exportFixedAssetsPdf())
  }, [tab, runs])

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      <div className="kpi-grid" style={{ marginBottom: 0 }}>
        <div className="kpi"><div className="kpi-label">Tổng Nguyên giá (211/213/242)</div><div className="kpi-val" style={{ color: 'var(--brand)' }}>{fmtMoney(totalCost)}</div></div>
        <div className="kpi"><div className="kpi-label">Hao mòn lũy kế (TK 214)</div><div className="kpi-val" style={{ color: 'var(--warn)' }}>{fmtMoney(totalDep)}</div></div>
        <div className="kpi"><div className="kpi-label">Giá trị còn lại (NBV)</div><div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtMoney(totalNbv)}</div></div>
        <div className="kpi"><div className="kpi-label">Mức trích KH/PB hàng tháng</div><div className="kpi-val">{fmtMoney(monthlyDep)}</div></div>
      </div>

      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Quản lý Tài sản Cố định (211/213), CCDC (242) &amp; Khấu hao TT45</h2>
            <div className="muted">Theo dõi nguyên giá, khấu hao lũy kế, chạy batch khấu hao tháng tự động định khoản Nợ 641/642 Có 214</div>
          </div>
          <div className="row">
            <button type="button" className="btn sm" onClick={() => setEditItem({ assetCode: '', assetName: '', assetGroup: 'Tangible_211', acquireDate: todayIso(), startDepDate: todayIso(), originalCost: '', residualValue: 0, usefulLifeMonths: 36, expenseAccount: '642', costCenterId: '', status: 'InUse' })}><Icon.Plus /> Ghi tăng TSCĐ</button>
          </div>
        </div>

        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 180 }}>
            <label>Kỳ chạy khấu hao (YYYY-MM)</label>
            <input value={periodCode} onChange={e => setPeriodCode(e.target.value)} placeholder="2026-12" />
          </div>
          <button type="button" className="btn success sm" disabled={busy} onClick={runDepreciation}>
            {busy ? 'Đang tính khấu hao...' : `Chạy Khấu hao Tháng ${periodCode}`}
          </button>
          <div className="f-item" style={{ flex: 1 }}>
            <label>Tìm mã / tên tài sản</label>
            <input value={q} onChange={e => { setQ(e.target.value); setPage(1) }} placeholder="TSCD-, CCDC-, Xe nâng..." />
          </div>
          <div className="f-item" style={{ maxWidth: 180 }}>
            <label>Nhóm tài sản</label>
            <select value={group} onChange={e => { setGroup(e.target.value); setPage(1) }}>
              <option value="">— Tất cả —</option>
              <option value="Tangible_211">TSCĐ Hữu hình (211)</option>
              <option value="Intangible_213">TSCĐ Vô hình (213)</option>
              <option value="Prepaid_242">CCDC Trả trước (242)</option>
            </select>
          </div>
          <button type="button" className="btn ghost sm" onClick={() => { setPage(1); load() }}>Lọc</button>
        </div>

        <div className="tabs">
          <button type="button" className={`tab-btn ${tab === 'assets' ? 'active' : ''}`} onClick={() => setTab('assets')}>Danh sách Thẻ TSCĐ / CCDC ({paged.total})</button>
          <button type="button" className={`tab-btn ${tab === 'runs' ? 'active' : ''}`} onClick={() => setTab('runs')}>Lịch sử Chạy Khấu hao TT45 ({runs.length})</button>
        </div>

        <Flash msg={msg} onClose={() => setMsg(null)} />

        {tab === 'assets' ? (
          <>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr><th>Mã TS</th><th>Tên TSCĐ / CCDC</th><th>Nhóm / BP</th><th>TK Nợ/Có</th><th className="right">Nguyên giá</th><th className="right">KH / Tháng</th><th className="right">HM Lũy kế</th><th className="right">Giá trị còn lại</th><th>Trạng thái</th><th className="right">Thao tác</th></tr>
                </thead>
                <tbody>
                  {paged.items.map(a => (
                    <tr key={a.id}>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{a.AssetCode || a.assetCode}</td>
                      <td>
                        <div style={{ fontWeight: 600 }}>{a.assetName}</div>
                        <div className="muted" style={{ fontSize: 11 }}>SD: {fmtDate(a.startDepDate)} · {a.usefulLifeMonths} tháng</div>
                      </td>
                      <td><span className="badge secondary">{a.assetGroup}</span> <span className="badge info">{a.costCenterCode || 'HQ'}</span></td>
                      <td className="mono">{a.expenseAccount} / {a.depAccount}</td>
                      <td className="right tnum">{fmtMoney(a.originalCost)}</td>
                      <td className="right tnum">{fmtMoney(a.monthlyDepreciation)}</td>
                      <td className="right tnum" style={{ color: 'var(--warn)' }}>{fmtMoney(a.accumulatedDep)}</td>
                      <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(a.netBookValue)}</td>
                      <td><span className={`badge ${a.status === 'InUse' ? 'success' : a.status === 'Disposed' ? 'danger' : 'secondary'}`}>{a.status}</span></td>
                      <td className="right">
                        <div className="row" style={{ justifyContent: 'flex-end' }}>
                          <button type="button" className="btn ghost xs" onClick={() => setEditItem({ ...a, acquireDate: String(a.acquireDate).slice(0, 10), startDepDate: String(a.startDepDate).slice(0, 10) })}>Sửa</button>
                          {a.status === 'InUse' && <button type="button" className="btn warning xs" onClick={() => { setDisposeModal(a); setProceeds(Math.round(a.netBookValue * 0.9)) }}>Thanh lý</button>}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <PaginationBar page={paged.page} pageSize={pageSize} total={paged.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
          </>
        ) : (
          <>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Kỳ KH</th><th>Ngày chạy</th><th>Số chứng từ</th><th className="center">Số TS</th><th className="right">Tổng Khấu hao</th><th>Ghi chú</th><th>Trạng thái</th></tr></thead>
                <tbody>
                  {runPaged.slice.map(r => (
                    <tr key={r.id}>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{r.periodCode}</td>
                      <td>{fmtDate(r.runDate)}</td>
                      <td className="mono">{r.entryNo || '—'}</td>
                      <td className="center">{r.assetCount}</td>
                      <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(r.totalDepreciation)}</td>
                      <td className="muted">{r.notes}</td>
                      <td><span className="badge success">{r.status}</span></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <PaginationBar page={runPaged.safePage} pageSize={runPageSize} total={runPaged.total} onPage={setRunPage} onPageSize={s => { setRunPageSize(s); setRunPage(1) }} />
          </>
        )}
      </div>

      {editItem && (
        <Modal title={editItem.id ? `Sửa thẻ TSCĐ ${editItem.assetCode}` : 'Ghi tăng Tài sản Cố định / CCDC 242'} onClose={() => setEditItem(null)} wide>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Mã tài sản *</label><input value={editItem.assetCode} onChange={e => setEditItem({ ...editItem, assetCode: e.target.value })} placeholder="TSCD-211-03" /></div>
            <div style={{ flex: 2 }}><label>Tên tài sản *</label><input value={editItem.assetName} onChange={e => setEditItem({ ...editItem, assetName: e.target.value })} /></div>
            <div style={{ flex: 1 }}>
              <label>Nhóm tài sản</label>
              <select value={editItem.assetGroup} onChange={e => setEditItem({ ...editItem, assetGroup: e.target.value })}>
                <option value="Tangible_211">TSCĐ Hữu hình (211)</option>
                <option value="Intangible_213">TSCĐ Vô hình (213)</option>
                <option value="Prepaid_242">CCDC Trả trước (242)</option>
              </select>
            </div>
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Nguyên giá (VND)</label><input type="number" value={editItem.originalCost} onChange={e => setEditItem({ ...editItem, originalCost: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Số tháng khấu hao</label><input type="number" value={editItem.usefulLifeMonths} onChange={e => setEditItem({ ...editItem, usefulLifeMonths: e.target.value })} /></div>
            <div style={{ flex: 1 }}>
              <label>TK Chi phí</label>
              <select value={editItem.expenseAccount} onChange={e => setEditItem({ ...editItem, expenseAccount: e.target.value })}>
                <option value="641">TK 641 (Bán hàng)</option>
                <option value="642">TK 642 (Quản lý DN)</option>
              </select>
            </div>
            <div style={{ flex: 1 }}>
              <label>Bộ phận sử dụng</label>
              <select value={editItem.costCenterId || ''} onChange={e => setEditItem({ ...editItem, costCenterId: e.target.value })}>
                <option value="">— HQ —</option>
                {costCenters.map(c => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
              </select>
            </div>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setEditItem(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={saveAsset}>Lưu Thẻ TSCĐ</button>
          </div>
        </Modal>
      )}

      {disposeModal && (
        <Modal title={`Thanh lý TSCĐ ${disposeModal.assetCode}`} onClose={() => setDisposeModal(null)}>
          <div className="dl">
            <div className="dl-item"><span className="k">Nguyên giá</span><span className="v tnum">{fmtMoney(disposeModal.originalCost)}</span></div>
            <div className="dl-item"><span className="k">Giá trị còn lại</span><span className="v tnum">{fmtMoney(disposeModal.netBookValue)}</span></div>
          </div>
          <div style={{ marginBottom: 14 }}>
            <label>Số tiền thu hồi thanh lý qua Ngân hàng (TK 112 → 711)</label>
            <input type="number" value={proceeds} onChange={e => setProceeds(e.target.value)} />
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setDisposeModal(null)}>Hủy</button>
            <button type="button" className="btn danger sm" onClick={doDispose}>Xác nhận Thanh lý &amp; Ghi sổ</button>
          </div>
        </Modal>
      )}
    </div>
  )
}

export function TreasuryBankPage({ onDownload }) {
  const [tab, setTab] = useState('book') // book | feed | rules | accounts
  const [banks, setBanks] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [selectedBankId, setSelectedBankId] = useState('')
  const [book, setBook] = useState(null)
  const [rules, setRules] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [rulePage, setRulePage] = useState(1)
  const [rulePageSize, setRulePageSize] = useState(15)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [runPage, setRunPage] = useState(1)
  const [runPageSize, setRunPageSize] = useState(15)
  const [feedPage, setFeedPage] = useState(1)
  const [feedPageSize, setFeedPageSize] = useState(15)
  const [showImport, setShowImport] = useState(false)
  const [csvText, setCsvText] = useState('VCB-NEW-01;KH-SHOPEE;Thanh toan HD-SP-2026-002;17600000;0\nVCB-FEE-01;VCB;Phi quan ly tai khoan thang 12;0;55000')
  const [bankModal, setBankModal] = useState(null)
  const [ruleModal, setRuleModal] = useState(null)
  const [webhookModal, setWebhookModal] = useState(null)
  const [webhookResult, setWebhookResult] = useState(null)
  const [webhookBusy, setWebhookBusy] = useState(false)
  const [msg, setMsg] = useState(null)

  const loadBanks = () => api.bankAccounts({ page: 1, pageSize: 500 }).then(r => {
    setBanks(r.data)
    if (!selectedBankId && r.data?.items?.length > 0) setSelectedBankId(String(r.data.items[1]?.id || r.data.items[0].id))
  })
  const loadBook = () => api.cashBankBook({ bankAccountId: selectedBankId || undefined }).then(r => setBook(r.data))
  const loadRules = () => api.bankClearingRules({ page: rulePage, pageSize: rulePageSize }).then(r => setRules(r.data)).catch(e => setMsg({ ok: false, text: e.message }))

  useEffect(() => { loadBanks(); loadRules() }, [])
  useEffect(() => { if (selectedBankId) loadBook() }, [selectedBankId])
  useEffect(() => { loadRules() }, [rulePage, rulePageSize])

  const importFeed = async () => {
    try {
      const rows = csvText.split('\n').map(l => l.trim()).filter(Boolean).map(line => {
        const [refNo, counterpartyName, description, inflow, outflow] = line.split(/[;,]/).map(s => s?.trim())
        return { refNo, counterpartyName, description, inflow: Number(inflow) || 0, outflow: Number(outflow) || 0 }
      })
      const r = await api.importBankFeed({ bankAccountId: Number(selectedBankId || book?.account?.id || 1), rows, actor: 'cashier' })
      setShowImport(false)
      setMsg({ ok: true, text: `Đã nạp ${r.data.added} dòng sao kê (Khớp tự động: ${r.data.autoMatched}, Trùng bỏ qua: ${r.data.skippedDuplicates}).` })
      loadBook()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const matchLine = async (line) => {
    try {
      await api.matchBankFeedLine(line.id, { actor: 'cashier' })
      setMsg({ ok: true, text: `Đã đối chiếu & ghi sổ dòng sao kê ${line.refNo}.` })
      loadBook()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveBank = async () => {
    try {
      const payload = { ...bankModal, openingBalance: Number(bankModal.openingBalance) || 0 }
      if (bankModal.id) await api.updateBankAccount(bankModal.id, payload)
      else await api.createBankAccount(payload)
      setBankModal(null); setMsg({ ok: true, text: 'Đã lưu tài khoản Quỹ / Ngân hàng.' }); loadBanks()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveRule = async () => {
    try {
      const payload = {
        ...ruleModal,
        bankAccountId: ruleModal.bankAccountId ? Number(ruleModal.bankAccountId) : null,
        amountToleranceVnd: Number(ruleModal.amountToleranceVnd) || 0,
        priority: Number(ruleModal.priority) || 1
      }
      await api.saveBankClearingRule(payload)
      setRuleModal(null)
      setMsg({ ok: true, text: 'Đã lưu quy tắc gạch nợ tự động VietQR.' })
      loadRules()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const deleteRule = async (r) => {
    try {
      await api.deleteBankClearingRule(r.id)
      setMsg({ ok: true, text: `Đã xóa quy tắc ${r.ruleCode}.` })
      loadRules()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const triggerBankWebhook = async () => {
    if (!webhookModal) return
    setWebhookBusy(true)
    try {
      const r = await api.bankCreditAutoClear({
        eventId: webhookModal.eventId || undefined,
        bankAccountId: webhookModal.bankAccountId ? Number(webhookModal.bankAccountId) : undefined,
        bankCode: webhookModal.bankCode || undefined,
        refNo: webhookModal.refNo || undefined,
        amount: Number(webhookModal.amount) || 0,
        description: webhookModal.description || '',
        counterpartyName: webhookModal.counterpartyName || undefined,
        sourceApp: 'VietQR-Webhook'
      })
      setWebhookResult(r.data)
      setMsg({ ok: !!r.data?.matched, text: r.data?.message || 'Đã xử lý webhook báo Có ngân hàng.' })
      loadBook()
      loadRules()
    } catch (e) {
      setMsg({ ok: false, text: e.message })
    } finally {
      setWebhookBusy(false)
    }
  }

  const bookPaged = paginateClient(book?.bookLines || [], page, pageSize)
  const feedPaged = paginateClient(book?.bankFeedLines || [], feedPage, feedPageSize)

  const exportTreasuryTab = (kind) => {
    if (tab === 'feed') {
      return api.exportCurrentTable(
        kind,
        'Sao kê Ngân hàng Bank Feed (TK 112)',
        ['Ngày GD', 'Mã GD', 'Tài khoản', 'Đối tác', 'Nội dung sao kê', 'Ghi Có (Thu)', 'Ghi Nợ (Chi)', 'Trạng thái'],
        (book?.bankFeedLines || []).map(f => [
          fmtDate(f.txnDate), f.refNo, f.bankAccountCode, f.counterpartyName || '—', f.description, Number(f.inflow || 0), Number(f.outflow || 0), f.matchStatus
        ]),
        'sao-ke-bank-feed-112'
      )
    }
    if (tab === 'rules') {
      return api.exportCurrentTable(
        kind,
        'Quy tắc Gạch nợ Tự động VietQR (112/131)',
        ['Mã quy tắc', 'Tên quy tắc', 'Ngân hàng', 'Biểu thức Regex', 'TK Nợ / Có', 'Dung sai (đ)', 'Đã khớp', 'Trạng thái'],
        (rules.items || []).map(r => [
          r.ruleCode, r.ruleName, r.bankCode, r.regexPattern, `${r.debitAccountCode}/${r.creditAccountCode}`, Number(r.amountToleranceVnd || 0), r.matchCount, r.isActive ? 'Đang bật' : 'Tạm tắt'
        ]),
        'quy-tac-gach-no-vietqr'
      )
    }
    return api.exportCurrentTable(
      kind,
      'Danh mục Quỹ Tiền mặt & Tài khoản Ngân hàng',
      ['Mã', 'Loại', 'Ngân hàng / Quỹ', 'Số tài khoản', 'TK Sổ cái', 'Tiền tệ', 'Số dư đầu kỳ'],
      (banks.items || []).map(b => [b.code, b.accountKind, b.bankName, b.accountNumber, b.glAccountCode, b.currencyCode, Number(b.openingBalance || 0)]),
      'danh-muc-quy-ngan-hang'
    )
  }

  useVinaPageExport({
    title: tab === 'feed' ? 'Sao kê Ngân hàng Bank Feed (112)' : tab === 'rules' ? 'Quy tắc Gạch nợ Tự động VietQR' : tab === 'accounts' ? 'Danh mục Quỹ & Tài khoản Ngân hàng' : 'Sổ Quỹ S07 & Sổ Tiền gửi NH S08',
    onExportExcel: () => (tab === 'book' ? api.exportCashBankXlsx({ bankAccountId: selectedBankId }) : exportTreasuryTab('xlsx')),
    onExportPdf: () => (tab === 'book' ? api.exportCashBankPdf({ bankAccountId: selectedBankId }) : exportTreasuryTab('pdf'))
  }, [tab, selectedBankId, book, banks.items, rules.items])

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      {book && (
        <div className="kpi-grid" style={{ marginBottom: 0 }}>
          <div className="kpi"><div className="kpi-label">Tồn đầu kỳ ({book.account.code})</div><div className="kpi-val">{fmtMoney(book.openingBalance)}</div></div>
          <div className="kpi"><div className="kpi-label">Tổng Thu trong kỳ</div><div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtMoney(book.totalReceipts)}</div></div>
          <div className="kpi"><div className="kpi-label">Tổng Chi trong kỳ</div><div className="kpi-val" style={{ color: 'var(--err)' }}>{fmtMoney(book.totalPayments)}</div></div>
          <div className="kpi"><div className="kpi-label">Tồn cuối kỳ S07/S08</div><div className="kpi-val" style={{ color: 'var(--brand)' }}>{fmtMoney(book.closingBalance)}</div></div>
        </div>
      )}

      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Sổ Quỹ Tiền mặt (S07), Sổ Tiền gửi NH (S08) &amp; Gạch nợ Tự động VietQR</h2>
            <div className="muted">Quản lý từng quỹ/tài khoản ngân hàng, cấu hình quy tắc Regex tự động trích mã hóa đơn từ webhook báo Có VietQR và hạch toán Phiếu thu 112/131</div>
          </div>
          <div className="row">
            <button
              type="button"
              className="btn success sm"
              onClick={() => {
                setWebhookResult(null)
                setWebhookModal({
                  eventId: `VQR-${Date.now()}`,
                  bankAccountId: selectedBankId || '',
                  bankCode: 'VCB',
                  refNo: `VCB-VQR-${String(Date.now()).slice(-6)}`,
                  amount: '',
                  counterpartyName: '',
                  description: ''
                })
              }}
            >
              + Nhập báo Có
            </button>
            <button type="button" className="btn ghost sm" onClick={() => setShowImport(true)}>+ Nạp Sao kê CSV</button>
            <button type="button" className="btn sm" onClick={() => setBankModal({ code: '', accountKind: 'Bank', bankCode: 'MB', bankName: '', accountNumber: '', accountHolder: '', currencyCode: 'VND', glAccountCode: '112', openingBalance: 0, isActive: true })}><Icon.Plus /> Thêm Quỹ/TK NH</button>
          </div>
        </div>

        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 360 }}>
            <label>Chọn Quỹ Tiền mặt / Tài khoản Ngân hàng</label>
            <select value={selectedBankId} onChange={e => { setSelectedBankId(e.target.value); setPage(1); setFeedPage(1) }}>
              {(banks.items || []).length === 0 && <option value="">-- Đang tải Quỹ / NH --</option>}
              {(banks.items || []).map(b => (
                <option key={b.id} value={b.id}>{b.code} — {b.bankName} (TK {b.glAccountCode} · {b.accountNumber})</option>
              ))}
            </select>
          </div>
          <div className="tabs" style={{ marginBottom: 0 }}>
            <button type="button" className={`tab-btn ${tab === 'book' ? 'active' : ''}`} onClick={() => setTab('book')}>Sổ Quỹ / TGNH S07-S08 ({book?.bookLines?.length || 0})</button>
            <button type="button" className={`tab-btn ${tab === 'feed' ? 'active' : ''}`} onClick={() => setTab('feed')}>Sao kê Ngân hàng ({book?.bankFeedLines?.length || 0})</button>
            <button type="button" className={`tab-btn ${tab === 'rules' ? 'active' : ''}`} onClick={() => setTab('rules')}>Quy tắc Gạch nợ Regex ({rules.total})</button>
            <button type="button" className={`tab-btn ${tab === 'accounts' ? 'active' : ''}`} onClick={() => setTab('accounts')}>Danh mục Quỹ &amp; NH ({banks.total})</button>
          </div>
        </div>

        <Flash msg={msg} onClose={() => setMsg(null)} />

        {tab === 'book' && (
          <>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Ngày</th><th>Số BT</th><th>Tham chiếu</th><th>TK</th><th>Diễn giải nghiệp vụ</th><th className="right">Thu (Nợ)</th><th className="right">Chi (Có)</th><th className="right">Tồn lũy kế</th></tr></thead>
                <tbody>
                  {bookPaged.slice.map((l, i) => (
                    <tr key={i}>
                      <td>{fmtDate(l.date)}</td>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{l.entryNo}</td>
                      <td className="mono muted">{l.refNo || '—'}</td>
                      <td className="mono">{l.accountCode}</td>
                      <td>{l.description}</td>
                      <td className="right tnum" style={{ color: 'var(--ok)' }}>{l.receipt > 0 ? fmtMoney(l.receipt) : '—'}</td>
                      <td className="right tnum" style={{ color: 'var(--err)' }}>{l.payment > 0 ? fmtMoney(l.payment) : '—'}</td>
                      <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(l.runningBalance)}</td>
                    </tr>
                  ))}
                  {bookPaged.slice.length === 0 && <tr><td colSpan={8} className="muted center" style={{ padding: 20 }}>Chưa có giao dịch trong kỳ.</td></tr>}
                </tbody>
              </table>
            </div>
            <PaginationBar page={bookPaged.safePage} pageSize={pageSize} total={bookPaged.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
          </>
        )}

        {tab === 'feed' && (
          <>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Ngày GD</th><th>Mã giao dịch</th><th>Ngân hàng / Đối tác</th><th>Nội dung sao kê</th><th className="right">Ghi Có (Thu)</th><th className="right">Ghi Nợ (Chi)</th><th>Trạng thái</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {feedPaged.slice.map(f => (
                    <tr key={f.id}>
                      <td>{fmtDate(f.txnDate)}</td>
                      <td className="mono" style={{ fontWeight: 700 }}>{f.refNo}</td>
                      <td>
                        <div className="mono" style={{ fontWeight: 600 }}>{f.bankAccountCode}</div>
                        {f.counterpartyName && <div className="muted" style={{ fontSize: 11 }}>{f.counterpartyName}</div>}
                      </td>
                      <td><div style={{ fontWeight: 500 }}>{f.description}</div></td>
                      <td className="right tnum" style={{ color: 'var(--ok)' }}>{f.inflow > 0 ? fmtMoney(f.inflow) : '—'}</td>
                      <td className="right tnum" style={{ color: 'var(--err)' }}>{f.outflow > 0 ? fmtMoney(f.outflow) : '—'}</td>
                      <td>
                        <span className={`badge ${f.matchStatus === 'Unmatched' ? 'warning' : 'success'}`}>
                          {f.matchStatus === 'AutoMatched' ? 'Đã khớp tự động' : f.matchStatus === 'ManualMatched' ? 'Đã khớp thủ công' : 'Chưa khớp'}
                        </span>
                        {f.matchStatus === 'Unmatched' && f.matchedInvoiceId && <div className="muted">Gợi ý: <Link to={`/ar-ap/${f.matchedInvoiceId}`}>hóa đơn #{f.matchedInvoiceId}</Link></div>}
                      </td>
                      <td className="right">
                        {f.matchStatus === 'Unmatched' && <button type="button" className="btn xs" onClick={() => matchLine(f)}>Khớp &amp; Ghi sổ</button>}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <PaginationBar page={feedPaged.safePage} pageSize={feedPageSize} total={feedPaged.total} onPage={setFeedPage} onPageSize={s => { setFeedPageSize(s); setFeedPage(1) }} />
          </>
        )}

        {tab === 'rules' && (
          <>
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 12 }}>
              <div className="muted">Độ ưu tiên tăng dần (1 chạy trước). Khi webhook VietQR gửi vào <code>/api/v1/webhooks/bank-credit-auto-clear</code>, hệ thống trích mã hóa đơn bằng Regex, gạch nợ AR 131 và tự động sinh Phiếu thu 112/131.</div>
              <button
                type="button"
                className="btn sm"
                onClick={() => setRuleModal({
                  ruleCode: '', ruleName: '', bankAccountId: '', bankCode: 'ALL',
                  regexPattern: '(HD-[A-Z0-9]+-\\d{4}-\\d{2,5}|HD-\\d{4}-\\d{2,5})',
                  matchField: 'Description', debitAccountCode: '112', creditAccountCode: '131',
                  amountToleranceVnd: 2000, priority: (rules.total || 0) + 1, autoPost: true, isActive: true, notes: ''
                })}
              >
                <Icon.Plus /> Thêm Quy tắc Regex
              </button>
            </div>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Ưu tiên</th><th>Mã quy tắc</th><th>Tên quy tắc gạch nợ</th><th>Ngân hàng</th>
                    <th>Biểu thức Regex trích mã HĐ</th><th>TK Nợ / Có</th><th className="right">Dung sai</th>
                    <th className="center">Đã khớp</th><th>Trạng thái</th><th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {(rules.items || []).map(r => (
                    <tr key={r.id}>
                      <td className="center"><span className="badge secondary">#{r.priority}</span></td>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{r.ruleCode}</td>
                      <td>
                        <div style={{ fontWeight: 600 }}>{r.ruleName}</div>
                        <div className="muted" style={{ fontSize: 11 }}>Trường quét: {r.matchField === 'Both' ? 'Nội dung & Mã GD' : r.matchField === 'RefNo' ? 'Mã giao dịch' : 'Nội dung CK'}</div>
                      </td>
                      <td><span className="badge info">{r.bankCode}</span></td>
                      <td className="mono" style={{ fontSize: 11.5, maxWidth: 240, wordBreak: 'break-all' }}>{r.regexPattern}</td>
                      <td className="mono" style={{ fontWeight: 600 }}>{r.debitAccountCode} / {r.creditAccountCode}</td>
                      <td className="right tnum">{fmtMoney(r.amountToleranceVnd)}</td>
                      <td className="center tnum"><b>{r.matchCount}</b></td>
                      <td>
                        <span className={`badge ${r.isActive ? 'success' : 'secondary'}`}>{r.isActive ? (r.autoPost ? 'Tự ghi sổ' : 'Lập nháp') : 'Tạm tắt'}</span>
                      </td>
                      <td className="right">
                        <div className="row" style={{ justifyContent: 'flex-end', flexWrap: 'nowrap' }}>
                          <button type="button" className="btn ghost xs" onClick={() => setRuleModal({ ...r, bankAccountId: r.bankAccountId || '' })}>Sửa</button>
                          <button type="button" className="btn danger xs" onClick={() => deleteRule(r)}>Xóa</button>
                        </div>
                      </td>
                    </tr>
                  ))}
                  {(rules.items || []).length === 0 && <tr><td colSpan={10} className="muted center" style={{ padding: 20 }}>Chưa có quy tắc gạch nợ tự động.</td></tr>}
                </tbody>
              </table>
            </div>
            <PaginationBar page={rules.page} pageSize={rulePageSize} total={rules.total} onPage={setRulePage} onPageSize={s => { setRulePageSize(s); setRulePage(1) }} />
          </>
        )}

        {tab === 'accounts' && (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã</th><th>Loại</th><th>Ngân hàng / Quỹ</th><th>Số tài khoản</th><th>TK Sổ cái</th><th>Tiền tệ</th><th className="right">Số dư đầu kỳ</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {(banks.items || []).map(b => (
                  <tr key={b.id}>
                    <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{b.code}</td>
                    <td><span className="badge info">{b.accountKind}</span></td>
                    <td style={{ fontWeight: 600 }}>{b.bankName}</td>
                    <td className="mono">{b.accountNumber}</td>
                    <td className="mono">{b.glAccountCode}</td>
                    <td>{b.currencyCode}</td>
                    <td className="right tnum">{fmtMoney(b.openingBalance)}</td>
                    <td className="right"><button type="button" className="btn ghost xs" onClick={() => setBankModal({ ...b })}>Sửa</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {showImport && (
        <Modal title="Nạp Sao kê Ngân hàng (CSV)" onClose={() => setShowImport(false)} wide>
          <div style={{ marginBottom: 10 }}>
            <label>Định dạng mỗi dòng: <code>MaGD;DoiTac;NoiDung;ThuCo;ChiNo</code></label>
            <textarea rows={5} value={csvText} onChange={e => setCsvText(e.target.value)} className="mono" style={{ fontSize: 12 }} />
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setShowImport(false)}>Hủy</button>
            <button type="button" className="btn sm" onClick={importFeed}>Nạp &amp; Khớp tự động</button>
          </div>
        </Modal>
      )}

      {ruleModal && (
        <Modal title={ruleModal.id ? `Sửa Quy tắc Gạch nợ ${ruleModal.ruleCode}` : 'Thêm Quy tắc Gạch nợ Tự động VietQR'} onClose={() => setRuleModal(null)} wide>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Mã quy tắc *</label><input value={ruleModal.ruleCode} onChange={e => setRuleModal({ ...ruleModal, ruleCode: e.target.value })} placeholder="ACR-VIETQR-01" /></div>
            <div style={{ flex: 2 }}><label>Tên quy tắc *</label><input value={ruleModal.ruleName} onChange={e => setRuleModal({ ...ruleModal, ruleName: e.target.value })} placeholder="Gạch nợ tự động theo mã hóa đơn AR" /></div>
            <div style={{ flex: 1 }}><label>Mã ngân hàng</label><input value={ruleModal.bankCode} onChange={e => setRuleModal({ ...ruleModal, bankCode: e.target.value })} placeholder="ALL hoặc VCB" /></div>
          </div>
          <div style={{ marginBottom: 10 }}>
            <label>Biểu thức Regex trích mã hóa đơn (nhóm 1) *</label>
            <input className="mono" value={ruleModal.regexPattern} onChange={e => setRuleModal({ ...ruleModal, regexPattern: e.target.value })} />
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}>
              <label>Trường quét Regex</label>
              <select value={ruleModal.matchField} onChange={e => setRuleModal({ ...ruleModal, matchField: e.target.value })}>
                <option value="Description">Nội dung chuyển khoản</option>
                <option value="RefNo">Mã giao dịch (RefNo)</option>
                <option value="Both">Cả nội dung &amp; Mã GD</option>
              </select>
            </div>
            <div style={{ flex: 1 }}><label>TK Nợ (Tiền)</label><input value={ruleModal.debitAccountCode} onChange={e => setRuleModal({ ...ruleModal, debitAccountCode: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>TK Có (Công nợ)</label><input value={ruleModal.creditAccountCode} onChange={e => setRuleModal({ ...ruleModal, creditAccountCode: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Dung sai (VNĐ)</label><input type="number" value={ruleModal.amountToleranceVnd} onChange={e => setRuleModal({ ...ruleModal, amountToleranceVnd: e.target.value })} /></div>
            <div style={{ flex: 0.7 }}><label>Ưu tiên</label><input type="number" value={ruleModal.priority} onChange={e => setRuleModal({ ...ruleModal, priority: e.target.value })} /></div>
          </div>
          <div className="row" style={{ marginBottom: 12 }}>
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, marginBottom: 0 }}>
              <input type="checkbox" style={{ width: 15, height: 15 }} checked={!!ruleModal.autoPost} onChange={e => setRuleModal({ ...ruleModal, autoPost: e.target.checked })} /> Tự động ghi sổ Phiếu thu (Posted)
            </label>
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, marginBottom: 0 }}>
              <input type="checkbox" style={{ width: 15, height: 15 }} checked={!!ruleModal.isActive} onChange={e => setRuleModal({ ...ruleModal, isActive: e.target.checked })} /> Kích hoạt quy tắc
            </label>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setRuleModal(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={saveRule}>Lưu Quy tắc</button>
          </div>
        </Modal>
      )}

      {webhookModal && (
        <Modal title="Tiếp nhận Webhook Báo Có VietQR / Ngân hàng (Auto-Clear 112/131)" onClose={() => setWebhookModal(null)} wide>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Mã sự kiện (EventId)</label><input className="mono" value={webhookModal.eventId} onChange={e => setWebhookModal({ ...webhookModal, eventId: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Mã giao dịch NH (RefNo)</label><input className="mono" value={webhookModal.refNo} onChange={e => setWebhookModal({ ...webhookModal, refNo: e.target.value })} /></div>
            <div style={{ flex: 1 }}>
              <label>Tài khoản NH nhận</label>
              <select value={webhookModal.bankAccountId} onChange={e => setWebhookModal({ ...webhookModal, bankAccountId: e.target.value })}>
                <option value="">— Tự chọn TK mặc định —</option>
                {(banks.items || []).filter(b => b.accountKind === 'Bank').map(b => (
                  <option key={b.id} value={b.id}>{b.code} ({b.accountNumber})</option>
                ))}
              </select>
            </div>
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Số tiền báo Có (VNĐ) *</label><input type="number" value={webhookModal.amount} onChange={e => setWebhookModal({ ...webhookModal, amount: e.target.value })} /></div>
            <div style={{ flex: 1.5 }}><label>Đối tác chuyển khoản</label><input value={webhookModal.counterpartyName} onChange={e => setWebhookModal({ ...webhookModal, counterpartyName: e.target.value })} /></div>
          </div>
          <div style={{ marginBottom: 12 }}>
            <label>Nội dung chuyển khoản (chứa mã hóa đơn để Regex trích xuất)</label>
            <input value={webhookModal.description} onChange={e => setWebhookModal({ ...webhookModal, description: e.target.value })} placeholder="VD: TT CONG NO HD-SP-2026-002" />
          </div>
          {webhookResult && (
            <div className="dl" style={{ marginBottom: 12 }}>
              <div className="dl-item"><span className="k">Trạng thái khớp</span><span className="v">{webhookResult.matched ? 'Đã gạch nợ AR 131' : 'Chưa khớp (Unmatched)'}</span></div>
              <div className="dl-item"><span className="k">Mã HĐ trích xuất</span><span className="v mono">{webhookResult.extractedInvoiceCode || '—'}</span></div>
              <div className="dl-item"><span className="k">Quy tắc áp dụng</span><span className="v mono">{webhookResult.matchedRuleCode || '—'}</span></div>
              <div className="dl-item"><span className="k">Phiếu thu sinh tự động</span><span className="v mono">{webhookResult.entryNo || '—'} ({webhookResult.allocationNo || '—'})</span></div>
              <div className="dl-item"><span className="k">Số tiền đã gạch nợ</span><span className="v tnum">{fmtMoney(webhookResult.clearedAmount)}</span></div>
            </div>
          )}
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setWebhookModal(null)}>Đóng</button>
            <button type="button" className="btn success sm" disabled={webhookBusy} onClick={triggerBankWebhook}>
              {webhookBusy ? 'Đang xử lý...' : 'Chạy Webhook Gạch nợ 112/131'}
            </button>
          </div>
        </Modal>
      )}

      {bankModal && (
        <Modal title={bankModal.id ? `Sửa ${bankModal.code}` : 'Thêm Quỹ / Tài khoản Ngân hàng'} onClose={() => setBankModal(null)}>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Mã *</label><input value={bankModal.code} onChange={e => setBankModal({ ...bankModal, code: e.target.value })} /></div>
            <div style={{ flex: 1 }}>
              <label>Loại</label>
              <select value={bankModal.accountKind} onChange={e => setBankModal({ ...bankModal, accountKind: e.target.value, glAccountCode: e.target.value === 'Cash' ? '111' : '112' })}>
                <option value="Bank">Ngân hàng (112)</option>
                <option value="Cash">Quỹ Tiền mặt (111)</option>
                <option value="EWallet">Ví điện tử</option>
              </select>
            </div>
          </div>
          <div style={{ marginBottom: 10 }}><label>Tên ngân hàng / quỹ *</label><input value={bankModal.bankName} onChange={e => setBankModal({ ...bankModal, bankName: e.target.value })} /></div>
          <div className="row" style={{ marginBottom: 14 }}>
            <div style={{ flex: 1 }}><label>Số tài khoản</label><input value={bankModal.accountNumber} onChange={e => setBankModal({ ...bankModal, accountNumber: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>TK Sổ cái</label><input value={bankModal.glAccountCode} onChange={e => setBankModal({ ...bankModal, glAccountCode: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Số dư đầu kỳ</label><input type="number" value={bankModal.openingBalance} onChange={e => setBankModal({ ...bankModal, openingBalance: e.target.value })} /></div>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setBankModal(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={saveBank}>Lưu Quỹ / NH</button>
          </div>
        </Modal>
      )}
    </div>
  )
}

export function FxRevaluationPage({ onDownload }) {
  const [tab, setTab] = useState('reval')
  const [periodCode, setPeriodCode] = useState(new Date().toISOString().slice(0, 7))
  const [preview, setPreview] = useState(null)
  const [rates, setRates] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [runPage, setRunPage] = useState(1)
  const [runPageSize, setRunPageSize] = useState(15)
  const [editRate, setEditRate] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => {
    api.fxRevalPreview(periodCode).then(r => setPreview(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
    api.currencies({ page, pageSize }).then(r => setRates(r.data))
  }
  useEffect(() => { load() }, [periodCode, page, pageSize])

  const exportRates = (kind) => api.exportCurrentTable(
    kind,
    'Danh mục Tiền tệ & Tỷ giá Ngoại tệ',
    ['Mã NT', 'Tên tiền tệ', 'TG Mua', 'TG Bán', 'TG Ghi sổ', 'TG Cuối kỳ', 'Nguồn'],
    (rates.items || []).map(c => [c.currencyCode, c.currencyName, Number(c.buyRate || 0), Number(c.sellRate || 0), Number(c.bookRate || 0), Number(c.closingRate || 0), c.source]),
    'danh-muc-ty-gia-ngoai-te'
  )

  useVinaPageExport({
    title: tab === 'rates' ? 'Danh mục Tiền tệ & Tỷ giá Ngoại tệ' : `Đánh giá lại Tỷ giá Cuối kỳ ${periodCode} (TK 413)`,
    onExportExcel: () => (tab === 'rates' ? exportRates('xlsx') : api.exportFxXlsx({ periodCode })),
    onExportPdf: () => (tab === 'rates' ? exportRates('pdf') : api.exportFxPdf({ periodCode }))
  }, [tab, periodCode, rates.items])

  const executeReval = async () => {
    try {
      const r = await api.executeFxReval({ periodCode, actor: 'chief_acc' })
      setMsg({ ok: true, text: `Đã hạch toán đánh giá tỷ giá TK 413 → 515/635 (${r.data.entryNo}): ${fmtMoney(r.data.amount)}.` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveRate = async () => {
    try {
      const payload = { ...editRate, buyRate: Number(editRate.buyRate) || 0, sellRate: Number(editRate.sellRate) || 0, bookRate: Number(editRate.bookRate) || 0, closingRate: Number(editRate.closingRate) || 0 }
      if (editRate.id) await api.updateCurrency(editRate.id, payload)
      else await api.createCurrency(payload)
      setEditRate(null); setMsg({ ok: true, text: 'Đã cập nhật tỷ giá ngoại tệ.' }); load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      {preview && (
        <div className="kpi-grid" style={{ marginBottom: 0 }}>
          <div className="kpi"><div className="kpi-label">Kỳ đánh giá TK 413</div><div className="kpi-val">{preview.periodCode}</div></div>
          <div className="kpi"><div className="kpi-label">Lãi tỷ giá đánh giá lại (Có 413)</div><div className="kpi-val" style={{ color: 'var(--ok)' }}>{fmtMoney(preview.totalGain)}</div></div>
          <div className="kpi"><div className="kpi-label">Lỗ tỷ giá đánh giá lại (Nợ 413)</div><div className="kpi-val" style={{ color: 'var(--err)' }}>{fmtMoney(preview.totalLoss)}</div></div>
          <div className="kpi"><div className="kpi-label">Kết chuyển ròng sang 515 / 635</div><div className="kpi-val" style={{ color: 'var(--brand)' }}>{fmtMoney(preview.netGainOrLoss)}</div></div>
        </div>
      )}

      <div className="card">
        <div className="card-header">
          <div>
            <h2 className="card-title">Đa tiền tệ &amp; Đánh giá lại Tỷ giá Cuối kỳ (TK 413 → 515 / 635)</h2>
            <div className="muted">Đánh giá lại số dư tiền ngoại tệ (1122) &amp; công nợ nhập khẩu/quảng cáo ngoại tệ (331) theo tỷ giá NHTM cuối kỳ</div>
          </div>
          <div className="row">
            <button type="button" className="btn sm" onClick={executeReval}>Hạch toán Đánh giá TK 413</button>
          </div>
        </div>

        <div className="filter-bar">
          <div className="f-item" style={{ maxWidth: 200 }}><label>Kỳ đánh giá tỷ giá</label><input value={periodCode} onChange={e => setPeriodCode(e.target.value)} /></div>
          <div className="tabs" style={{ marginBottom: 0 }}>
            <button type="button" className={`tab-btn ${tab === 'reval' ? 'active' : ''}`} onClick={() => setTab('reval')}>Bảng tính Chênh lệch Tỷ giá 413</button>
            <button type="button" className={`tab-btn ${tab === 'rates' ? 'active' : ''}`} onClick={() => setTab('rates')}>Danh mục Tiền tệ &amp; Tỷ giá ({rates.total})</button>
          </div>
          {tab === 'rates' && <button type="button" className="btn ghost sm" onClick={() => setEditRate({ currencyCode: '', currencyName: '', buyRate: 25000, sellRate: 25300, bookRate: 25100, closingRate: 25250, source: 'VCB' })}>+ Thêm Tiền tệ</button>}
        </div>

        <Flash msg={msg} onClose={() => setMsg(null)} />

        {tab === 'reval' ? (
          <div className="table-wrap">
            <table>
              <thead><tr><th>TK</th><th>Khoản mục / Đối tác</th><th>NT</th><th className="right">Số dư Ngoại tệ</th><th className="right">TG Ghi sổ</th><th className="right">TG Cuối kỳ</th><th className="right">Giá trị Sổ (VND)</th><th className="right">Đánh giá lại (VND)</th><th className="right">Lãi/Lỗ 413</th></tr></thead>
              <tbody>
                {(preview?.items || []).map((x, i) => (
                  <tr key={i}>
                    <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{x.accountCode}</td>
                    <td><div style={{ fontWeight: 600 }}>{x.partnerName}</div><div className="muted" style={{ fontSize: 11 }}>{x.accountName}</div></td>
                    <td><span className="badge info">{x.currencyCode}</span></td>
                    <td className="right tnum">{Number(x.foreignAmount).toLocaleString('en-US')}</td>
                    <td className="right tnum">{fmtMoney(x.bookRate)}</td>
                    <td className="right tnum">{fmtMoney(x.closingRate)}</td>
                    <td className="right tnum">{fmtMoney(x.bookVnd)}</td>
                    <td className="right tnum">{fmtMoney(x.revaluedVnd)}</td>
                    <td className="right tnum" style={{ fontWeight: 700, color: x.gainOrLossVnd >= 0 ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(x.gainOrLossVnd)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        ) : (
          <>
            <div className="table-wrap">
              <table>
                <thead><tr><th>Mã NT</th><th>Tên tiền tệ</th><th className="right">Tỷ giá Mua</th><th className="right">Tỷ giá Bán</th><th className="right">Tỷ giá Ghi sổ</th><th className="right">Tỷ giá Cuối kỳ</th><th>Nguồn</th><th className="right">Thao tác</th></tr></thead>
                <tbody>
                  {rates.items.map(c => (
                    <tr key={c.id}>
                      <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{c.currencyCode}</td>
                      <td>{c.currencyName} {c.isBaseCurrency && <span className="badge success">Cơ sở</span>}</td>
                      <td className="right tnum">{fmtMoney(c.buyRate)}</td>
                      <td className="right tnum">{fmtMoney(c.sellRate)}</td>
                      <td className="right tnum">{fmtMoney(c.bookRate)}</td>
                      <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(c.closingRate)}</td>
                      <td><span className="badge secondary">{c.source}</span></td>
                      <td className="right"><button type="button" className="btn ghost xs" onClick={() => setEditRate({ ...c })}>Sửa tỷ giá</button></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <PaginationBar page={rates.page} pageSize={pageSize} total={rates.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
          </>
        )}
      </div>

      {editRate && (
        <Modal title={`Cập nhật Tỷ giá ${editRate.currencyCode || 'Mới'}`} onClose={() => setEditRate(null)}>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Mã NT *</label><input value={editRate.currencyCode} onChange={e => setEditRate({ ...editRate, currencyCode: e.target.value })} /></div>
            <div style={{ flex: 2 }}><label>Tên tiền tệ</label><input value={editRate.currencyName} onChange={e => setEditRate({ ...editRate, currencyName: e.target.value })} /></div>
          </div>
          <div className="row" style={{ marginBottom: 14 }}>
            <div style={{ flex: 1 }}><label>Tỷ giá Mua</label><input type="number" value={editRate.buyRate} onChange={e => setEditRate({ ...editRate, buyRate: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Tỷ giá Bán</label><input type="number" value={editRate.sellRate} onChange={e => setEditRate({ ...editRate, sellRate: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>TG Cuối kỳ (413)</label><input type="number" value={editRate.closingRate} onChange={e => setEditRate({ ...editRate, closingRate: e.target.value })} /></div>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setEditRate(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={saveRate}>Lưu Tỷ giá</button>
          </div>
        </Modal>
      )}
    </div>
  )
}
