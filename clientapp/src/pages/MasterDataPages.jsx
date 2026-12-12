import React, { useEffect, useState } from 'react'
import { useSearchParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { ACC_TYPE_VI, Flash, Icon, Modal, PaginationBar, paginateClient } from '../components/UiKit'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

export function AccountsPage({ onSelectAccount, onDownload }) {
  const [accs, setAccs] = useState([])
  const [org, setOrg] = useState(null)
  const [q, setQ] = useState('')
  const [typeFilter, setTypeFilter] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [editItem, setEditItem] = useState(null)
  const [isNew, setIsNew] = useState(false)
  const [msg, setMsg] = useState(null)

  const load = () => {
    api.accounts().then(r => setAccs(r.data || []))
    api.org().then(r => setOrg(r.data))
  }
  useEffect(() => { load() }, [])

  const filtered = accs.filter(a => {
    if (typeFilter && a.type !== typeFilter) return false
    if (q.trim() && !`${a.code} ${a.name} ${a.englishName || ''}`.toLowerCase().includes(q.trim().toLowerCase())) return false
    return true
  })
  const { slice, total, safePage } = paginateClient(filtered, page, pageSize)

  const exportAccounts = (kind) => api.exportCurrentTable(
    kind,
    `Hệ thống Tài khoản Kế toán (${org?.accountingRegime || 'TT133'})`,
    ['Mã TK', 'Tên tài khoản', 'Tên tiếng Anh', 'Phân loại', 'Tính chất', 'Trạng thái'],
    filtered.map(a => [
      a.code,
      a.name,
      a.englishName || '—',
      (ACC_TYPE_VI[a.type] || { text: a.type }).text,
      a.nature === 'Both' ? 'Lưỡng tính' : a.nature === 'Credit' ? 'Dư Có' : 'Dư Nợ',
      a.isActive ? 'Hoạt động' : 'Ngưng'
    ]),
    'he-thong-tai-khoan'
  )

  useVinaPageExport({
    title: `Hệ thống Tài khoản Kế toán (${org?.accountingRegime || 'TT133'})`,
    onExportExcel: () => exportAccounts('xlsx'),
    onExportPdf: () => exportAccounts('pdf')
  }, [filtered, org])

  const changeRegime = async (regime) => {
    try {
      await api.updateRegime({ accountingRegime: regime })
      setMsg({ ok: true, text: `Đã chuyển chuẩn chế độ kế toán sang ${regime}.` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const saveAccount = async () => {
    try {
      if (isNew) await api.createAccount(editItem)
      else await api.updateAccount(editItem.code, editItem)
      setEditItem(null)
      setMsg({ ok: true, text: `Đã ${isNew ? 'thêm mới' : 'cập nhật'} tài khoản ${editItem.code}.` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const deleteAccount = async (code) => {
    try {
      await api.deleteAccount(code)
      setMsg({ ok: true, text: `Đã xóa tài khoản ${code}.` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <div className="card" style={{ padding: 0 }}>
      <div className="card-header" style={{ padding: '16px 20px 12px', marginBottom: 0 }}>
        <div>
          <h2 className="card-title">Hệ thống Tài khoản Kế toán ({org?.accountingRegime || 'TT133'} / TT200 / TT88)</h2>
          <div className="muted">{accs.length} tài khoản · Thêm/Sửa/Xóa trực tiếp hoặc bấm mã TK xem Sổ cái</div>
        </div>
        <div className="row">
          <select value={org?.accountingRegime || 'TT133'} onChange={e => changeRegime(e.target.value)} style={{ width: 'auto' }}>
            <option value="TT133">Chế độ TT133 (DN Vừa &amp; Nhỏ)</option>
            <option value="TT200">Chế độ TT200 (Doanh nghiệp lớn)</option>
            <option value="TT88">Chế độ TT88 (Hộ kinh doanh)</option>
          </select>
          <button type="button" className="btn sm" onClick={() => { setIsNew(true); setEditItem({ code: '', name: '', englishName: '', type: 'Expense', nature: 'Debit', parentCode: '', level: 2, allowDirectPosting: true, requirePartner: false, requireCostCenter: false, regime: org?.accountingRegime || 'TT133', isActive: true }) }}><Icon.Plus /> Thêm Tài khoản</button>
        </div>
      </div>

      {msg && <div style={{ padding: '10px 20px 0' }}><Flash msg={msg} onClose={() => setMsg(null)} /></div>}

      <div style={{ padding: '12px 20px' }}>
        <div className="filter-bar" style={{ marginBottom: 0 }}>
          <div className="f-item" style={{ flex: 2 }}><label>Tìm mã / tên tài khoản</label><input value={q} onChange={e => { setQ(e.target.value); setPage(1) }} placeholder="131, 3331, 641, Doanh thu..." /></div>
          <div className="f-item">
            <label>Loại tài khoản</label>
            <select value={typeFilter} onChange={e => { setTypeFilter(e.target.value); setPage(1) }}>
              <option value="">— Tất cả —</option>
              <option value="Asset">Tài sản</option>
              <option value="Liability">Nợ phải trả</option>
              <option value="Equity">Vốn CSH</option>
              <option value="Revenue">Doanh thu</option>
              <option value="Expense">Chi phí</option>
            </select>
          </div>
        </div>
      </div>

      <div className="table-wrap" data-no-row-detail="true" style={{ borderLeft: 'none', borderRight: 'none', borderRadius: 0 }}>
        <table>
          <thead><tr><th>Mã TK</th><th>Tên tài khoản</th><th>Loại</th><th>Tính chất</th><th>Ghi chú chi tiết</th><th className="right">Thao tác</th></tr></thead>
          <tbody>
            {slice.map(a => {
              const t = ACC_TYPE_VI[a.type] || { text: a.type, css: 'secondary' }
              return (
                <tr key={a.code} className="clickable" onDoubleClick={() => onSelectAccount(a.code)}>
                  <td className="mono clickable" style={{ fontWeight: 700, color: 'var(--brand)' }} onClick={() => onSelectAccount(a.code)}>{a.code}</td>
                  <td>
                    <div className="clickable" onClick={() => onSelectAccount(a.code)} style={{ fontWeight: 500 }}>{a.name}</div>
                    {a.englishName && <div className="muted" style={{ fontSize: 11 }}>{a.englishName}</div>}
                  </td>
                  <td><span className={`badge ${t.css}`}>{t.text}</span></td>
                  <td className="muted">{a.nature === 'Both' ? 'Lưỡng tính' : a.nature === 'Credit' ? 'Dư Có' : 'Dư Nợ'}</td>
                  <td>
                    {a.requirePartner && <span className="badge warning" style={{ marginRight: 4 }}>Theo ĐT 131/331</span>}
                    {a.requireCostCenter && <span className="badge info">Theo TT Chi phí</span>}
                  </td>
                  <td className="right">
                    <div className="row" style={{ justifyContent: 'flex-end' }}>
                      <button type="button" className="btn ghost xs" onClick={() => { setIsNew(false); setEditItem({ ...a }) }}>Sửa</button>
                      <button type="button" className="btn danger xs" onClick={() => deleteAccount(a.code)}>Xóa</button>
                    </div>
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
      <PaginationBar page={safePage} pageSize={pageSize} total={total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />

      {editItem && (
        <Modal title={isNew ? 'Thêm Tài khoản Kế toán mới' : `Cập nhật TK ${editItem.code}`} onClose={() => setEditItem(null)}>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Mã TK *</label><input disabled={!isNew} value={editItem.code} onChange={e => setEditItem({ ...editItem, code: e.target.value })} placeholder="VD: 6418" /></div>
            <div style={{ flex: 1 }}>
              <label>Loại TK</label>
              <select value={editItem.type} onChange={e => setEditItem({ ...editItem, type: e.target.value })}>
                <option value="Asset">Tài sản (Asset)</option>
                <option value="Liability">Nợ phải trả (Liability)</option>
                <option value="Equity">Vốn CSH (Equity)</option>
                <option value="Revenue">Doanh thu (Revenue)</option>
                <option value="Expense">Chi phí (Expense)</option>
              </select>
            </div>
          </div>
          <div style={{ marginBottom: 10 }}><label>Tên tài khoản *</label><input value={editItem.name} onChange={e => setEditItem({ ...editItem, name: e.target.value })} /></div>
          <div style={{ marginBottom: 10 }}><label>Tên tiếng Anh</label><input value={editItem.englishName || ''} onChange={e => setEditItem({ ...editItem, englishName: e.target.value })} /></div>
          <div className="row" style={{ marginBottom: 12 }}>
            <label style={{ display: 'flex', alignItems: 'center', gap: 6, margin: 0 }}><input type="checkbox" style={{ width: 'auto' }} checked={!!editItem.requirePartner} onChange={e => setEditItem({ ...editItem, requirePartner: e.target.checked })} /> Theo dõi Đối tượng (131/331)</label>
            <label style={{ display: 'flex', alignItems: 'center', gap: 6, margin: 0 }}><input type="checkbox" style={{ width: 'auto' }} checked={!!editItem.requireCostCenter} onChange={e => setEditItem({ ...editItem, requireCostCenter: e.target.checked })} /> Theo dõi Trung tâm Chi phí</label>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setEditItem(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={saveAccount}>Lưu Tài khoản</button>
          </div>
        </Modal>
      )}
    </div>
  )
}

export function PartnersPage({ onDownload }) {
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [q, setQ] = useState('')
  const [group, setGroup] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [editItem, setEditItem] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => {
    api.partners({ group, search: q, page, pageSize })
      .then(r => setPaged(r.data))
      .catch(e => setMsg({ ok: false, text: e.message }))
  }
  useEffect(() => { load() }, [group, page, pageSize])

  useVinaPageExport({
    title: 'Danh mục Đối tác Công nợ (131 / 331)',
    onExportExcel: () => api.exportPartnersXlsx(),
    onExportPdf: () => api.exportPartnersPdf()
  }, [])

  const save = async () => {
    try {
      const payload = { ...editItem, creditLimit: Number(editItem.creditLimit) || 0, paymentTermDays: Number(editItem.paymentTermDays) || 30 }
      if (editItem.id) await api.updatePartner(editItem.id, payload)
      else await api.createPartner(payload)
      setEditItem(null)
      setMsg({ ok: true, text: 'Đã lưu thông tin đối tác.' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const remove = async (p) => {
    try {
      await api.deletePartner(p.id)
      setMsg({ ok: true, text: `Đã xóa đối tác ${p.partnerCode}.` })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <div className="card" style={{ padding: 0 }}>
      <div className="card-header" style={{ padding: '16px 20px 12px', marginBottom: 0 }}>
        <div>
          <h2 className="card-title">Danh mục Đối tác Công nợ (Khách hàng 131 · NCC 331 · KOC · Nhân viên)</h2>
          <div className="muted">Quản lý Mã số thuế, kênh bán hàng, hạn mức tín dụng, tài khoản ngân hàng &amp; cảnh báo rủi ro MST</div>
        </div>
        <div className="row">
          <button type="button" className="btn sm" onClick={() => setEditItem({ partnerCode: '', partnerName: '', taxCode: '', partnerGroup: 'Customer', channelTag: 'Local', defaultAccountCode: '131', creditLimit: 200000000, paymentTermDays: 30, taxRiskStatus: 'Safe', isActive: true })}><Icon.Plus /> Thêm Đối tác</button>
        </div>
      </div>

      {msg && <div style={{ padding: '10px 20px 0' }}><Flash msg={msg} onClose={() => setMsg(null)} /></div>}

      <div style={{ padding: '12px 20px' }}>
        <div className="filter-bar" style={{ marginBottom: 0 }}>
          <div className="f-item" style={{ flex: 2 }}><label>Tìm mã / tên / MST</label><input value={q} onChange={e => { setQ(e.target.value); setPage(1) }} placeholder="KH-, NCC-, TikTok..." /></div>
          <div className="f-item">
            <label>Nhóm đối tác</label>
            <select value={group} onChange={e => { setGroup(e.target.value); setPage(1) }}>
              <option value="">— Tất cả —</option>
              <option value="Customer">Khách hàng (131)</option>
              <option value="Supplier">Nhà cung cấp (331)</option>
              <option value="KOC">KOC / Affiliate</option>
              <option value="Employee">Nhân viên</option>
            </select>
          </div>
          <button type="button" className="btn sm" onClick={() => { setPage(1); load() }}>Tìm kiếm</button>
        </div>
      </div>

      <div className="table-wrap" style={{ borderLeft: 'none', borderRight: 'none', borderRadius: 0 }}>
        <table>
          <thead><tr><th>Mã ĐT</th><th>Tên đối tác</th><th>MST</th><th>Nhóm / Kênh</th><th>TK ngầm định</th><th className="right">Hạn mức</th><th>Hạn TT</th><th>Rủi ro MST</th><th className="right">Thao tác</th></tr></thead>
          <tbody>
            {paged.items.map(p => (
              <tr key={p.id}>
                <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{p.partnerCode}</td>
                <td><div style={{ fontWeight: 600 }}>{p.partnerName}</div>{p.bankName && <div className="muted" style={{ fontSize: 11 }}>{p.bankName} · {p.bankAccountNo}</div>}</td>
                <td className="mono">{p.taxCode || '—'}</td>
                <td><span className="badge primary">{p.partnerGroup}</span> <span className="badge secondary">{p.channelTag}</span></td>
                <td className="mono">{p.defaultAccountCode}</td>
                <td className="right tnum">{fmtMoney(p.creditLimit)}</td>
                <td>{p.paymentTermDays} ngày</td>
                <td><span className={`badge ${p.taxRiskStatus === 'Safe' ? 'success' : p.taxRiskStatus === 'Suspended' ? 'danger' : 'warning'}`}>{p.taxRiskStatus}</span></td>
                <td className="right">
                  <div className="row" style={{ justifyContent: 'flex-end' }}>
                    <button type="button" className="btn ghost xs" onClick={() => setEditItem({ ...p })}>Sửa</button>
                    <button type="button" className="btn danger xs" onClick={() => remove(p)}>Xóa</button>
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <PaginationBar page={paged.page} pageSize={pageSize} total={paged.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />

      {editItem && (
        <Modal title={editItem.id ? `Sửa Đối tác ${editItem.partnerCode}` : 'Thêm Đối tác mới'} onClose={() => setEditItem(null)} wide>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Mã ĐT *</label><input value={editItem.partnerCode} onChange={e => setEditItem({ ...editItem, partnerCode: e.target.value })} /></div>
            <div style={{ flex: 2 }}><label>Tên Đối tác *</label><input value={editItem.partnerName} onChange={e => setEditItem({ ...editItem, partnerName: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Mã số thuế</label><input value={editItem.taxCode || ''} onChange={e => setEditItem({ ...editItem, taxCode: e.target.value })} /></div>
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}>
              <label>Nhóm ĐT</label>
              <select value={editItem.partnerGroup} onChange={e => setEditItem({ ...editItem, partnerGroup: e.target.value })}>
                <option value="Customer">Customer (Khách hàng)</option>
                <option value="Supplier">Supplier (NCC)</option>
                <option value="Both">Both</option>
                <option value="KOC">KOC</option>
                <option value="Employee">Employee</option>
              </select>
            </div>
            <div style={{ flex: 1 }}>
              <label>Kênh</label>
              <select value={editItem.channelTag} onChange={e => setEditItem({ ...editItem, channelTag: e.target.value })}>
                <option value="TikTok">TikTok</option>
                <option value="Shopee">Shopee</option>
                <option value="Showroom">Showroom</option>
                <option value="Import">Import</option>
                <option value="Local">Local</option>
              </select>
            </div>
            <div style={{ flex: 1 }}><label>TK công nợ</label><input value={editItem.defaultAccountCode} onChange={e => setEditItem({ ...editItem, defaultAccountCode: e.target.value })} /></div>
          </div>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Hạn mức tín dụng</label><input type="number" value={editItem.creditLimit} onChange={e => setEditItem({ ...editItem, creditLimit: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Số ngày nợ</label><input type="number" value={editItem.paymentTermDays} onChange={e => setEditItem({ ...editItem, paymentTermDays: e.target.value })} /></div>
            <div style={{ flex: 1 }}>
              <label>Rủi ro MST CQT</label>
              <select value={editItem.taxRiskStatus} onChange={e => setEditItem({ ...editItem, taxRiskStatus: e.target.value })}>
                <option value="Safe">Safe (An toàn)</option>
                <option value="Warning">Warning (Cảnh báo)</option>
                <option value="Suspended">Suspended (Tạm ngưng MST)</option>
              </select>
            </div>
          </div>
          <div className="row" style={{ marginBottom: 14 }}>
            <div style={{ flex: 1 }}><label>Ngân hàng</label><input value={editItem.bankName || ''} onChange={e => setEditItem({ ...editItem, bankName: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Số tài khoản NH</label><input value={editItem.bankAccountNo || ''} onChange={e => setEditItem({ ...editItem, bankAccountNo: e.target.value })} /></div>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setEditItem(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={save}>Lưu Đối tác</button>
          </div>
        </Modal>
      )}
    </div>
  )
}

export function CostCentersPage({ onDownload }) {
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [editItem, setEditItem] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => api.costCenters({ search: q, page, pageSize }).then(r => setPaged(r.data)).catch(e => setMsg({ ok: false, text: e.message }))
  useEffect(() => { load() }, [page, pageSize])

  const exportCostCenters = async (kind) => {
    const res = await api.costCenters({ search: q, page: 1, pageSize: 500 })
    const rows = (res.data?.items || []).map(c => [
      c.code, c.name, c.category, c.managerName || '—', Number(c.monthlyBudget || 0)
    ])
    return api.exportCurrentTable(
      kind,
      'Danh mục Trung tâm Chi phí & Kênh bán hàng',
      ['Mã CC', 'Tên Trung tâm Chi phí', 'Phân loại', 'Người phụ trách', 'Ngân sách tháng'],
      rows,
      'trung-tam-chi-phi'
    )
  }

  useVinaPageExport({
    title: 'Danh mục Trung tâm Chi phí & Kênh bán hàng',
    onExportExcel: () => exportCostCenters('xlsx'),
    onExportPdf: () => exportCostCenters('pdf')
  }, [q])

  const save = async () => {
    try {
      const payload = { ...editItem, monthlyBudget: Number(editItem.monthlyBudget) || 0 }
      if (editItem.id) await api.updateCostCenter(editItem.id, payload)
      else await api.createCostCenter(payload)
      setEditItem(null); setMsg({ ok: true, text: 'Đã lưu Trung tâm chi phí.' }); load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <div className="card" style={{ padding: 0 }}>
      <div className="card-header" style={{ padding: '16px 20px 12px', marginBottom: 0 }}>
        <div>
          <h2 className="card-title">Danh mục Trung tâm Chi phí &amp; Kênh bán hàng (Cost Centers)</h2>
          <div className="muted">Phân bổ chi phí TK 641/642 theo từng kênh TikTok, Shopee, Showroom hoặc chi nhánh</div>
        </div>
        <div className="row">
          <button type="button" className="btn sm" onClick={() => setEditItem({ code: '', name: '', category: 'Channel', managerName: '', monthlyBudget: 50000000, isActive: true })}><Icon.Plus /> Thêm TT Chi phí</button>
        </div>
      </div>
      {msg && <div style={{ padding: '10px 20px 0' }}><Flash msg={msg} onClose={() => setMsg(null)} /></div>}
      <div style={{ padding: '12px 20px' }}>
        <div className="filter-bar" style={{ marginBottom: 0 }}>
          <div className="f-item" style={{ flex: 2 }}><label>Tìm mã / tên / phụ trách</label><input value={q} onChange={e => { setQ(e.target.value); setPage(1) }} placeholder="CC-TIKTOK, Showroom..." /></div>
          <button type="button" className="btn sm" onClick={() => { setPage(1); load() }}>Tìm kiếm</button>
        </div>
      </div>
      <div className="table-wrap" style={{ borderLeft: 'none', borderRight: 'none', borderRadius: 0 }}>
        <table>
          <thead><tr><th>Mã CC</th><th>Tên Trung tâm Chi phí</th><th>Phân loại</th><th>Người phụ trách</th><th className="right">Ngân sách tháng</th><th className="right">Thao tác</th></tr></thead>
          <tbody>
            {paged.items.map(c => (
              <tr key={c.id}>
                <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{c.code}</td>
                <td style={{ fontWeight: 600 }}>{c.name}</td>
                <td><span className="badge info">{c.category}</span></td>
                <td>{c.managerName || '—'}</td>
                <td className="right tnum">{fmtMoney(c.monthlyBudget)}</td>
                <td className="right">
                  <div className="row" style={{ justifyContent: 'flex-end' }}>
                    <button type="button" className="btn ghost xs" onClick={() => setEditItem({ ...c })}>Sửa</button>
                    <button type="button" className="btn danger xs" onClick={async () => { try { await api.deleteCostCenter(c.id); load() } catch (e) { setMsg({ ok: false, text: e.message }) } }}>Xóa</button>
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <PaginationBar page={paged.page} pageSize={pageSize} total={paged.total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />

      {editItem && (
        <Modal title={editItem.id ? `Cập nhật ${editItem.code}` : 'Thêm Trung tâm Chi phí'} onClose={() => setEditItem(null)}>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Mã CC *</label><input value={editItem.code} onChange={e => setEditItem({ ...editItem, code: e.target.value })} /></div>
            <div style={{ flex: 1 }}>
              <label>Phân loại</label>
              <select value={editItem.category} onChange={e => setEditItem({ ...editItem, category: e.target.value })}>
                <option value="Channel">Channel (Kênh TMĐT)</option>
                <option value="Branch">Branch (Chi nhánh)</option>
                <option value="Department">Department (Phòng ban)</option>
                <option value="Project">Project (Dự án)</option>
              </select>
            </div>
          </div>
          <div style={{ marginBottom: 10 }}><label>Tên Trung tâm Chi phí *</label><input value={editItem.name} onChange={e => setEditItem({ ...editItem, name: e.target.value })} /></div>
          <div className="row" style={{ marginBottom: 14 }}>
            <div style={{ flex: 1 }}><label>Phụ trách</label><input value={editItem.managerName || ''} onChange={e => setEditItem({ ...editItem, managerName: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Ngân sách tháng</label><input type="number" value={editItem.monthlyBudget} onChange={e => setEditItem({ ...editItem, monthlyBudget: e.target.value })} /></div>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setEditItem(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={save}>Lưu</button>
          </div>
        </Modal>
      )}
    </div>
  )
}

export function FiscalPeriodsPage({ onDownload }) {
  const [searchParams, setSearchParams] = useSearchParams()
  const [paged, setPaged] = useState({ items: [], total: 0, page: 1, pageSize: 15 })
  const [audits, setAudits] = useState([])
  const [tab, setTab] = useState(searchParams.get('tab') || 'periods')

  useEffect(() => {
    const t = searchParams.get('tab')
    if (t && ['periods', 'audit'].includes(t)) setTab(t)
  }, [searchParams])
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)
  const [checklist, setChecklist] = useState(null)
  const [unlockModal, setUnlockModal] = useState(null)
  const [unlockReason, setUnlockReason] = useState('')
  const [editItem, setEditItem] = useState(null)
  const [msg, setMsg] = useState(null)

  const load = () => {
    api.fiscalPeriods({ page, pageSize }).then(r => setPaged(r.data))
    api.auditLogs(50).then(r => setAudits(r.data || []))
  }
  useEffect(() => { load() }, [page, pageSize])

  const exportPeriodsOrAudit = (kind) => {
    if (tab === 'audit') {
      return api.exportCurrentTable(
        kind,
        'Nhật ký Kiểm toán Kế toán (Audit Trail)',
        ['Thời gian', 'Hành động', 'Đối tượng', 'Người thực hiện', 'Chi tiết'],
        audits.map(a => [
          new Date(a.createdAt).toLocaleString('vi-VN'),
          a.action,
          `${a.entityType} #${a.entityId}`,
          a.actor,
          a.details
        ]),
        'nhat-ky-kiem-toan'
      )
    }
    return api.exportCurrentTable(
      kind,
      'Danh sách Kỳ Kế toán & Trạng thái Khóa sổ',
      ['Mã kỳ', 'Tên kỳ kế toán', 'Từ ngày', 'Đến ngày', 'Trạng thái', 'Người khóa / Lý do'],
      (paged.items || []).map(p => [
        p.periodCode, p.periodName, fmtDate(p.startDate), fmtDate(p.endDate), p.status, p.closedBy || p.unlockReason || 'Đang mở'
      ]),
      'ky-ke-toan-khoa-so'
    )
  }

  useVinaPageExport({
    title: tab === 'audit' ? 'Nhật ký Kiểm toán (Audit Trail)' : 'Kỳ Kế toán & Trạng thái Khóa sổ',
    onExportExcel: () => exportPeriodsOrAudit('xlsx'),
    onExportPdf: () => exportPeriodsOrAudit('pdf')
  }, [tab, paged.items, audits])

  const openChecklist = async (p) => {
    try {
      const r = await api.periodChecklist(p.id)
      setChecklist(r.data)
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const doLock = async (type, id) => {
    try {
      if (type === 'soft') await api.softLockPeriod(id, 'chief_acc')
      else await api.hardLockPeriod(id, 'chief_acc')
      setChecklist(null)
      setMsg({ ok: true, text: type === 'soft' ? 'Đã khóa mềm kỳ kế toán.' : 'Đã khóa cứng kỳ kế toán (Chặn sửa/ghi mới chứng từ).' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const doUnlock = async () => {
    try {
      await api.unlockPeriod(unlockModal.id, 'director', unlockReason)
      setUnlockModal(null); setUnlockReason('')
      setMsg({ ok: true, text: 'Đã mở khóa kỳ kế toán và ghi nhận Audit Trail.' })
      load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  const savePeriod = async () => {
    try {
      if (editItem.id) await api.updateFiscalPeriod(editItem.id, editItem)
      else await api.createFiscalPeriod(editItem)
      setEditItem(null); setMsg({ ok: true, text: 'Đã lưu kỳ kế toán.' }); load()
    } catch (e) { setMsg({ ok: false, text: e.message }) }
  }

  return (
    <div className="card">
      <div className="card-header">
        <div>
          <h2 className="card-title">Kỳ Kế toán, Checklist Khóa sổ &amp; Nhật ký Kiểm toán (Audit Trail)</h2>
          <div className="muted">Kiểm soát 5 điều kiện trước khi Khóa cứng (HardLocked) chống sửa đổi số liệu quá khứ</div>
        </div>
        <div className="row">
          <button type="button" className="btn sm" onClick={() => setEditItem({ periodCode: '2027-01', periodName: 'Tháng 01/2027', fiscalYear: 2027, periodType: 'Month', startDate: '2027-01-01', endDate: '2027-01-31' })}><Icon.Plus /> Mở Kỳ mới</button>
        </div>
      </div>

      <div className="tabs">
        <button type="button" className={`tab-btn ${tab === 'periods' ? 'active' : ''}`} onClick={() => setTab('periods')}>Danh sách Kỳ kế toán ({paged.total})</button>
        <button type="button" className={`tab-btn ${tab === 'audit' ? 'active' : ''}`} onClick={() => setTab('audit')}>Nhật ký Kiểm toán ({audits.length})</button>
      </div>

      <Flash msg={msg} onClose={() => setMsg(null)} />

      {tab === 'periods' ? (
        <>
          <div className="table-wrap">
            <table>
              <thead><tr><th>Mã kỳ</th><th>Tên kỳ kế toán</th><th>Từ ngày</th><th>Đến ngày</th><th>Trạng thái</th><th>Người khóa / Lý do mở</th><th className="right">Thao tác</th></tr></thead>
              <tbody>
                {paged.items.map(p => (
                  <tr key={p.id}>
                    <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{p.periodCode}</td>
                    <td style={{ fontWeight: 600 }}>{p.periodName}</td>
                    <td>{fmtDate(p.startDate)}</td>
                    <td>{fmtDate(p.endDate)}</td>
                    <td><span className={`badge ${p.status === 'HardLocked' ? 'danger' : p.status === 'SoftLocked' ? 'warning' : 'success'}`}>{p.status}</span></td>
                    <td className="muted">{p.closedBy || p.unlockReason || 'Đang mở ghi sổ'}</td>
                    <td className="right">
                      <div className="row" style={{ justifyContent: 'flex-end' }}>
                        <button type="button" className="btn ghost xs" onClick={() => openChecklist(p)}>Checklist</button>
                        {p.status === 'Open' && <button type="button" className="btn warning xs" onClick={() => doLock('soft', p.id)}>Khóa mềm</button>}
                        {p.status !== 'HardLocked' && <button type="button" className="btn danger xs" onClick={() => doLock('hard', p.id)}>Khóa cứng</button>}
                        {p.status !== 'Open' && <button type="button" className="btn ghost xs" onClick={() => setUnlockModal(p)}>Mở khóa</button>}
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
        <div className="table-wrap">
          <table>
            <thead><tr><th>Thời gian</th><th>Hành động</th><th>Đối tượng</th><th>Người thực hiện</th><th>Chi tiết kiểm toán</th></tr></thead>
            <tbody>
              {audits.map(a => (
                <tr key={a.id}>
                  <td className="mono" style={{ fontSize: 12 }}>{new Date(a.createdAt).toLocaleString('vi-VN')}</td>
                  <td><span className="badge primary">{a.action}</span></td>
                  <td className="mono">{a.entityType} #{a.entityId}</td>
                  <td>{a.actor}</td>
                  <td>{a.details}</td>
                </tr>
              ))}
              {audits.length === 0 && <tr><td colSpan={5} className="muted center" style={{ padding: 20 }}>Chưa có bản ghi kiểm toán.</td></tr>}
            </tbody>
          </table>
        </div>
      )}

      {checklist && (
        <Modal title={`Checklist Khóa sổ Kỳ ${checklist.periodCode}`} onClose={() => setChecklist(null)} wide>
          <div style={{ marginBottom: 12 }}>Tiến độ sẵn sàng: <b>{checklist.passedCount} / {checklist.totalCount}</b> hạng mục đạt</div>
          <div className="table-wrap" style={{ marginBottom: 14 }}>
            <table>
              <thead><tr><th>Mã kiểm tra</th><th>Điều kiện khóa sổ</th><th>Chi tiết</th><th>Kết quả</th></tr></thead>
              <tbody>
                {checklist.checks.map(c => (
                  <tr key={c.code}>
                    <td className="mono">{c.code}</td>
                    <td>{c.title}</td>
                    <td className="muted">{c.detail}</td>
                    <td><span className={`badge ${c.passed ? 'success' : 'danger'}`}>{c.passed ? 'Đạt' : 'Chưa đạt'}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setChecklist(null)}>Đóng</button>
            {checklist.status !== 'HardLocked' && (
              <button type="button" className="btn danger sm" disabled={checklist.passedCount < checklist.totalCount} onClick={() => doLock('hard', checklist.periodId)}>Khóa cứng Kỳ ngay</button>
            )}
          </div>
        </Modal>
      )}

      {unlockModal && (
        <Modal title={`Mở khóa Kỳ ${unlockModal.periodCode}`} onClose={() => setUnlockModal(null)}>
          <div style={{ marginBottom: 12 }}>
            <label>Lý do mở khóa kỳ kế toán (Bắt buộc ghi Audit Log) *</label>
            <input value={unlockReason} onChange={e => setUnlockReason(e.target.value)} placeholder="VD: Bổ sung hóa đơn điều chỉnh thuế GTGT tháng..." />
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setUnlockModal(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={doUnlock} disabled={unlockReason.trim().length < 5}>Xác nhận Mở khóa</button>
          </div>
        </Modal>
      )}

      {editItem && (
        <Modal title="Mở Kỳ kế toán mới" onClose={() => setEditItem(null)}>
          <div className="row" style={{ marginBottom: 10 }}>
            <div style={{ flex: 1 }}><label>Mã kỳ *</label><input value={editItem.periodCode} onChange={e => setEditItem({ ...editItem, periodCode: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Năm tài chính</label><input type="number" value={editItem.fiscalYear} onChange={e => setEditItem({ ...editItem, fiscalYear: Number(e.target.value) })} /></div>
          </div>
          <div style={{ marginBottom: 10 }}><label>Tên kỳ *</label><input value={editItem.periodName} onChange={e => setEditItem({ ...editItem, periodName: e.target.value })} /></div>
          <div className="row" style={{ marginBottom: 14 }}>
            <div style={{ flex: 1 }}><label>Từ ngày</label><input type="date" value={editItem.startDate} onChange={e => setEditItem({ ...editItem, startDate: e.target.value })} /></div>
            <div style={{ flex: 1 }}><label>Đến ngày</label><input type="date" value={editItem.endDate} onChange={e => setEditItem({ ...editItem, endDate: e.target.value })} /></div>
          </div>
          <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8 }}>
            <button type="button" className="btn gray sm" onClick={() => setEditItem(null)}>Hủy</button>
            <button type="button" className="btn sm" onClick={savePeriod}>Lưu Kỳ mới</button>
          </div>
        </Modal>
      )}
    </div>
  )
}
