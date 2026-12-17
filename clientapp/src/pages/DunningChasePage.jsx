/**
 * DunningChasePage.jsx — Nhắc nợ tự động Đa cấp & VietQR Overdue Chase (AR 131 / AP 331).
 * Sử dụng đầy đủ các khối giao diện dùng chung @vinacore/ui-kit:
 * VinaKpiStrip, VinaListToolbar, VinaSavedViewsBar, VinaFloatingBulkBar, VinaAuditDiffDrawer.
 */
import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { api, fmtDate, fmtMoney } from '../api'
import { Flash, Modal } from '../components/UiKit'
import {
  VinaAuditDiffDrawer,
  VinaEmptyState,
  VinaFloatingBulkBar,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSavedViewsBar,
  VinaSkeletonTable,
} from '../vinacore-ui/index.js'

const BUCKETS = [
  'Quá hạn 1–7 ngày',
  '8–15 ngày',
  '16–30 ngày',
  '>30 ngày',
]

const STAGES = [
  { level: 1, label: 'Nhắc nhẹ trước hạn', badge: 'info' },
  { level: 2, label: 'Nhắc lần 1 + VietQR', badge: 'primary' },
  { level: 3, label: 'Cảnh báo quá hạn lần 2', badge: 'warning' },
  { level: 4, label: 'Chuyển thu hồi công nợ', badge: 'danger' },
]

const AUDIT_FIELD_LABELS = {
  partnerName: 'Tên đối tác công nợ',
  invoiceNo: 'Số chứng từ / Hóa đơn',
  remainingAmount: 'Số dư quá hạn',
  daysOverdue: 'Số ngày quá hạn',
  agingBucket: 'Nhóm tuổi nợ',
  stageLevel: 'Bậc leo thang',
  escalationStage: 'Cấp độ nhắc nợ',
  channel: 'Kênh gửi Brevo / ZNS',
  status: 'Trạng thái hồ sơ',
  reminderCount: 'Số lần đã nhắc',
  vietQrUrl: 'Liên kết VietQR NAPAS 247',
}

function fmtDateTimeVi(s) {
  if (!s) return '—'
  const d = new Date(s)
  return Number.isNaN(d.getTime()) ? String(s) : d.toLocaleString('vi-VN')
}

function stageBadgeClass(level) {
  if (level >= 4) return 'danger'
  if (level === 3) return 'warning'
  if (level === 2) return 'primary'
  return 'info'
}

function bucketBadgeClass(bucket) {
  if (bucket === '>30 ngày') return 'danger'
  if (bucket === '16–30 ngày') return 'warning'
  if (bucket === '8–15 ngày') return 'primary'
  return 'info'
}

export function DunningChasePage() {
  const [viewMode, setViewMode] = useState('schedules') // 'schedules' | 'history'
  const [items, setItems] = useState([])
  const [history, setHistory] = useState([])
  const [kpi, setKpi] = useState(null)
  const [loading, setLoading] = useState(true)
  const [busyId, setBusyId] = useState('')
  const [batchBusy, setBatchBusy] = useState(false)
  const [msg, setMsg] = useState(null)

  // Filters & Saved Views
  const [search, setSearch] = useState('')
  const [bucketFilter, setBucketFilter] = useState('all')
  const [stageFilter, setStageFilter] = useState('all')
  const [accTypeFilter, setAccTypeFilter] = useState('all')

  // Multi-select for VinaFloatingBulkBar
  const [selectedIds, setSelectedIds] = useState([])

  // Audit Diff Drawer
  const [auditTarget, setAuditTarget] = useState(null)

  // VietQR Preview & Chase Modal
  const [qrModal, setQrModal] = useState(null)
  const [qrChannel, setQrChannel] = useState('Email Brevo + Zalo ZNS')
  const [qrNote, setQrNote] = useState('')
  const [qrImgFailed, setQrImgFailed] = useState(false)

  // Create Modal
  const [createOpen, setCreateOpen] = useState(false)
  const [creating, setCreating] = useState(false)
  const [form, setForm] = useState({
    accountType: 'AR',
    accountCode: '131',
    partnerCode: '',
    partnerName: '',
    taxCode: '',
    contactEmail: '',
    contactPhone: '',
    invoiceNo: '',
    remainingAmount: '25000000',
    daysOverdue: '10',
    escalationStage: 'Nhắc lần 1 + VietQR',
    channel: 'Email Brevo + Zalo ZNS',
    notes: '',
  })

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    if (ok) {
      setTimeout(() => setMsg((prev) => (prev?.text === text ? null : prev)), 6000)
    }
  }, [])

  const loadData = useCallback(async () => {
    setLoading(true)
    try {
      const res = await api.dunningChaseList()
      const data = res?.data || {}
      setItems(Array.isArray(data.items) ? data.items : [])
      setHistory(Array.isArray(data.history) ? data.history : [])
      setKpi(data.kpi || null)
    } catch (e) {
      flash(false, `Không tải được dữ liệu nhắc nợ tự động: ${e.message}`)
    } finally {
      setLoading(false)
    }
  }, [flash])

  useEffect(() => {
    loadData()
  }, [loadData])

  const filteredItems = useMemo(() => {
    const q = search.trim().toLowerCase()
    return items.filter((it) => {
      if (bucketFilter !== 'all' && it.agingBucket !== bucketFilter) return false
      if (stageFilter !== 'all' && it.escalationStage !== stageFilter) return false
      if (accTypeFilter !== 'all' && it.accountType !== accTypeFilter) return false
      if (q) {
        const hay = `${it.partnerName} ${it.partnerCode} ${it.taxCode} ${it.invoiceNo} ${it.accountCode} ${it.escalationStage}`.toLowerCase()
        if (!hay.includes(q)) return false
      }
      return true
    })
  }, [items, search, bucketFilter, stageFilter, accTypeFilter])

  const filteredHistory = useMemo(() => {
    const q = search.trim().toLowerCase()
    if (!q) return history
    return history.filter((h) =>
      `${h.invoiceNo} ${h.partnerName} ${h.channel} ${h.stageTo} ${h.providerRef}`.toLowerCase().includes(q)
    )
  }, [history, search])

  useEffect(() => {
    const visible = new Set(filteredItems.map((x) => x.id))
    setSelectedIds((prev) => prev.filter((id) => visible.has(id)))
  }, [filteredItems])

  const toggleSelect = (id) => {
    setSelectedIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]))
  }

  const toggleSelectAll = () => {
    if (selectedIds.length === filteredItems.length && filteredItems.length > 0) {
      setSelectedIds([])
    } else {
      setSelectedIds(filteredItems.map((x) => x.id))
    }
  }

  const handleSendReminder = async (item, opts = {}) => {
    setBusyId(item.id)
    try {
      const res = await api.dunningChaseSendReminder(item.id, {
        channel: opts.channel || 'Email Brevo + Zalo ZNS',
        note: opts.note || '',
      })
      const payload = res?.data || {}
      if (payload.schedule && qrModal?.id === item.id) {
        setQrModal(payload.schedule)
      }
      flash(true, payload.dispatchNote || `Đã gửi nhắc nợ + VietQR cho ${item.partnerName} (${item.invoiceNo}).`)
      await loadData()
    } catch (e) {
      flash(false, `Gửi nhắc nợ thất bại: ${e.message}`)
    } finally {
      setBusyId('')
    }
  }

  const handleBatchChase = async (channel = 'Email Brevo + Zalo ZNS') => {
    if (selectedIds.length === 0) return
    setBatchBusy(true)
    try {
      const res = await api.dunningChaseBatchChase({
        ids: selectedIds,
        channel,
      })
      const data = res?.data || {}
      flash(true, `Đã gửi nhắc nợ + VietQR hàng loạt cho ${data.processedCount}/${selectedIds.length} tài khoản công nợ qua ${channel}.`)
      setSelectedIds([])
      await loadData()
    } catch (e) {
      flash(false, `Gửi nhắc nợ hàng loạt thất bại: ${e.message}`)
    } finally {
      setBatchBusy(false)
    }
  }

  const handleCreate = async (e) => {
    e.preventDefault()
    if (!form.partnerName.trim() || !form.invoiceNo.trim()) {
      flash(false, 'Vui lòng nhập Tên đối tác và Số hóa đơn.')
      return
    }
    setCreating(true)
    try {
      await api.dunningChaseCreate({
        accountType: form.accountType,
        accountCode: form.accountCode || (form.accountType === 'AP' ? '331' : '131'),
        partnerCode: form.partnerCode.trim() || undefined,
        partnerName: form.partnerName.trim(),
        taxCode: form.taxCode.trim() || '0101234567',
        contactEmail: form.contactEmail.trim() || 'ketoan@doitac.vn',
        contactPhone: form.contactPhone.trim() || '0909112233',
        invoiceNo: form.invoiceNo.trim(),
        remainingAmount: Number(form.remainingAmount) || 0,
        daysOverdue: Number(form.daysOverdue) || 1,
        escalationStage: form.escalationStage,
        channel: form.channel,
        notes: form.notes.trim(),
      })
      setCreateOpen(false)
      setForm({
        accountType: 'AR',
        accountCode: '131',
        partnerCode: '',
        partnerName: '',
        taxCode: '',
        contactEmail: '',
        contactPhone: '',
        invoiceNo: '',
        remainingAmount: '25000000',
        daysOverdue: '10',
        escalationStage: 'Nhắc lần 1 + VietQR',
        channel: 'Email Brevo + Zalo ZNS',
        notes: '',
      })
      flash(true, 'Đã thêm mới hồ sơ nhắc nợ tự động kèm mã VietQR.')
      await loadData()
    } catch (ex) {
      flash(false, ex.message)
    } finally {
      setCreating(false)
    }
  }

  const copyText = (txt, label) => {
    if (!txt) return
    navigator.clipboard?.writeText(txt).then(
      () => flash(true, `Đã sao chép ${label}.`),
      () => flash(false, 'Không thể sao chép tự động trên trình duyệt này.')
    )
  }

  const kpiItems = useMemo(() => {
    const totalAmt = kpi?.totalOverdueAmount ?? items.reduce((s, x) => s + Number(x.remainingAmount || 0), 0)
    const over30Cnt = kpi?.over30Count ?? items.filter((x) => x.agingBucket === '>30 ngày').length
    const over30Amt = kpi?.over30Amount ?? 0
    const escalated = kpi?.escalatedCount ?? items.filter((x) => x.stageLevel >= 4).length
    const totalSent = kpi?.totalRemindersSent ?? items.reduce((s, x) => s + Number(x.reminderCount || 0), 0)

    return [
      {
        key: 'total',
        label: 'Tổng công nợ quá hạn (131/331)',
        value: fmtMoney(totalAmt),
        subtext: `${kpi?.totalAccounts ?? items.length} hồ sơ cần theo dõi`,
        tone: 'brand',
        active: bucketFilter === 'all' && stageFilter === 'all',
        onClick: () => { setViewMode('schedules'); setBucketFilter('all'); setStageFilter('all') },
      },
      {
        key: 'over30',
        label: 'Nợ quá hạn trên 30 ngày',
        value: fmtMoney(over30Amt),
        subtext: `${over30Cnt} khách hàng rủi ro cao`,
        tone: 'danger',
        active: bucketFilter === '>30 ngày',
        onClick: () => { setViewMode('schedules'); setBucketFilter(bucketFilter === '>30 ngày' ? 'all' : '>30 ngày') },
      },
      {
        key: 'escalated',
        label: 'Chuyển thu hồi công nợ (Cấp 4)',
        value: `${escalated} hồ sơ`,
        subtext: 'Cảnh báo pháp chế & trích lập 2293',
        tone: 'warn',
        active: stageFilter === 'Chuyển thu hồi công nợ',
        onClick: () => { setViewMode('schedules'); setStageFilter(stageFilter === 'Chuyển thu hồi công nợ' ? 'all' : 'Chuyển thu hồi công nợ') },
      },
      {
        key: 'dispatches',
        label: 'Lượt gửi nhắc Brevo / Zalo ZNS',
        value: `${totalSent} lượt`,
        subtext: `${history.length} nhật ký đính kèm VietQR`,
        tone: 'success',
        active: viewMode === 'history',
        onClick: () => setViewMode(viewMode === 'history' ? 'schedules' : 'history'),
      },
    ]
  }, [kpi, items, history, bucketFilter, stageFilter, viewMode])

  const defaultSavedViews = useMemo(() => [
    { id: 'bkt_1_7', name: 'Quá hạn 1–7 ngày', filters: { bucket: 'Quá hạn 1–7 ngày', stage: 'all', accType: 'all' }, count: items.filter((x) => x.agingBucket === 'Quá hạn 1–7 ngày').length },
    { id: 'bkt_8_15', name: '8–15 ngày', filters: { bucket: '8–15 ngày', stage: 'all', accType: 'all' }, count: items.filter((x) => x.agingBucket === '8–15 ngày').length },
    { id: 'bkt_16_30', name: '16–30 ngày', filters: { bucket: '16–30 ngày', stage: 'all', accType: 'all' }, count: items.filter((x) => x.agingBucket === '16–30 ngày').length },
    { id: 'bkt_over30', name: '>30 ngày (Ưu tiên)', filters: { bucket: '>30 ngày', stage: 'all', accType: 'all' }, count: items.filter((x) => x.agingBucket === '>30 ngày').length },
    { id: 'stg_4', name: 'Chuyển thu hồi công nợ', filters: { bucket: 'all', stage: 'Chuyển thu hồi công nợ', accType: 'all' }, count: items.filter((x) => x.stageLevel >= 4).length },
    { id: 'type_ar', name: 'Phải thu KH (TK 131)', filters: { bucket: 'all', stage: 'all', accType: 'AR' }, count: items.filter((x) => x.accountType === 'AR').length },
  ], [items])

  const currentFilters = useMemo(
    () => ({ bucket: bucketFilter, stage: stageFilter, accType: accTypeFilter, search }),
    [bucketFilter, stageFilter, accTypeFilter, search]
  )

  const handleApplyView = (f) => {
    setBucketFilter(f?.bucket || 'all')
    setStageFilter(f?.stage || 'all')
    setAccTypeFilter(f?.accType || 'all')
    setSearch(f?.search || '')
  }

  const handleResetFilters = () => {
    setBucketFilter('all')
    setStageFilter('all')
    setAccTypeFilter('all')
    setSearch('')
  }

  const openQr = (item) => {
    setQrModal(item)
    setQrImgFailed(false)
    setQrChannel(item.channel || 'Email Brevo + Zalo ZNS')
    setQrNote('')
  }

  const openAudit = (item) => {
    setAuditTarget({
      title: `Lịch sử nhắc nợ & leo thang — ${item.invoiceNo}`,
      subtitle: `${item.partnerName} (TK ${item.accountCode} · ${item.agingBucket})`,
      entries: item.auditHistory || [],
    })
  }

  return (
    <div style={{ width: '100%', maxWidth: '100%', minWidth: 0 }}>
      {msg && <Flash msg={msg} onClose={() => setMsg(null)} />}

      {/* 1. VinaKpiStrip */}
      <VinaKpiStrip items={kpiItems} loading={loading} />

      {/* 4-Stage Escalation Pipeline Strip */}
      <div
        className="card"
        style={{
          padding: '12px 16px',
          marginBottom: 14,
          display: 'grid',
          gridTemplateColumns: 'repeat(auto-fit, minmax(190px, 1fr))',
          gap: 10,
        }}
      >
        {STAGES.map((st) => {
          const cnt = items.filter((x) => x.stageLevel === st.level).length
          const amt = items.filter((x) => x.stageLevel === st.level).reduce((s, x) => s + Number(x.remainingAmount || 0), 0)
          const active = stageFilter === st.label
          return (
            <button
              key={st.level}
              type="button"
              onClick={() => { setViewMode('schedules'); setStageFilter(active ? 'all' : st.label) }}
              style={{
                textAlign: 'left',
                padding: '10px 12px',
                borderRadius: 10,
                border: active ? '1.5px solid var(--brand)' : '1px solid var(--border)',
                background: active ? 'var(--brand-soft)' : '#f8fafc',
                cursor: 'pointer',
                fontFamily: 'inherit',
                minWidth: 0,
              }}
            >
              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                <span className={`badge ${st.badge}`}>Bậc {st.level}</span>
                <span className="tnum" style={{ fontWeight: 700, fontSize: 12.5 }}>{cnt} hồ sơ</span>
              </div>
              <div style={{ fontWeight: 700, fontSize: 13, color: 'var(--text)' }}>{st.label}</div>
              <div className="muted tnum" style={{ fontSize: 11.5, marginTop: 2 }}>{fmtMoney(amt)}</div>
            </button>
          )
        })}
      </div>

      {/* 2. VinaSavedViewsBar */}
      <VinaSavedViewsBar
        appCode="miniaccounting"
        screenKey="dunning_chase"
        currentFilters={currentFilters}
        defaultViews={defaultSavedViews}
        onApplyView={handleApplyView}
        onResetFilters={handleResetFilters}
        allLabel={`Tất cả công nợ quá hạn (${items.length})`}
        saveButtonLabel="Lưu bộ lọc"
      />

      {/* 3. VinaListToolbar */}
      <VinaListToolbar
        searchValue={search}
        onSearchChange={setSearch}
        searchPlaceholder="Tìm theo đối tác, mã KH/NCC, MST, số hóa đơn, cấp độ nhắc nợ..."
        viewMode={viewMode}
        viewModes={[
          { key: 'schedules', label: `Danh sách nhắc nợ (${items.length})` },
          { key: 'history', label: `Nhật ký Brevo & ZNS (${history.length})` },
        ]}
        onViewModeChange={(m) => {
          setViewMode(m)
          setSelectedIds([])
        }}
        filters={
          viewMode === 'schedules'
            ? [
                { key: 'all', label: 'Tất cả TK', active: accTypeFilter === 'all', count: items.length, onClick: () => setAccTypeFilter('all') },
                { key: 'AR', label: 'Phải thu (131)', active: accTypeFilter === 'AR', count: items.filter((x) => x.accountType === 'AR').length, onClick: () => setAccTypeFilter('AR') },
                { key: 'AP', label: 'Phải trả (331)', active: accTypeFilter === 'AP', count: items.filter((x) => x.accountType === 'AP').length, onClick: () => setAccTypeFilter('AP') },
              ]
            : []
        }
        extra={
          <button type="button" className="btn ghost sm" onClick={loadData} disabled={loading}>
            Làm mới
          </button>
        }
        primaryAction={{
          label: 'Thêm hồ sơ nhắc nợ',
          onClick: () => setCreateOpen(true),
        }}
      />

      {/* Main Content */}
      {loading ? (
        <div className="card">
          <VinaSkeletonTable rows={6} columns={6} />
        </div>
      ) : viewMode === 'schedules' ? (
        <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
          {filteredItems.length === 0 ? (
            <div style={{ padding: 24 }}>
              <VinaEmptyState
                title="Không có hồ sơ công nợ quá hạn phù hợp"
                description="Thử đặt lại bộ lọc tuổi nợ hoặc thêm mới một khoản công nợ cần theo dõi nhắc thanh toán VietQR."
                action={{ label: '+ Thêm hồ sơ nhắc nợ', onClick: () => setCreateOpen(true) }}
                secondaryAction={{ label: 'Đặt lại bộ lọc', onClick: handleResetFilters }}
              />
            </div>
          ) : (
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table>
                <thead>
                  <tr>
                    <th style={{ width: 38, textAlign: 'center' }}>
                      <input
                        type="checkbox"
                        aria-label="Chọn tất cả hồ sơ nhắc nợ"
                        checked={selectedIds.length === filteredItems.length && filteredItems.length > 0}
                        onChange={toggleSelectAll}
                        style={{ width: 15, height: 15, cursor: 'pointer' }}
                      />
                    </th>
                    <th>Đối tác &amp; TK Công nợ</th>
                    <th>Hóa đơn / Hạn TT</th>
                    <th className="right">Số dư quá hạn</th>
                    <th>Nhóm tuổi nợ</th>
                    <th>Cấp độ leo thang</th>
                    <th>Ngân hàng &amp; VietQR</th>
                    <th>Kênh &amp; Trạng thái</th>
                    <th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredItems.map((it) => {
                    const checked = selectedIds.includes(it.id)
                    const isBusy = busyId === it.id
                    return (
                      <tr key={it.id} style={checked ? { background: '#ecfdf5' } : undefined}>
                        <td style={{ textAlign: 'center' }}>
                          <input
                            type="checkbox"
                            aria-label={`Chọn hồ sơ ${it.invoiceNo}`}
                            checked={checked}
                            onChange={() => toggleSelect(it.id)}
                            style={{ width: 15, height: 15, cursor: 'pointer' }}
                          />
                        </td>
                        <td style={{ maxWidth: 290 }}>
                          <div className="row" style={{ gap: 6, marginBottom: 2 }}>
                            <span className={`badge ${it.accountType === 'AR' ? 'primary' : 'secondary'}`}>
                              TK {it.accountCode}
                            </span>
                            <span className="mono" style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>{it.partnerCode}</span>
                          </div>
                          <div style={{ fontWeight: 600 }}>{it.partnerName}</div>
                          <div className="muted" style={{ fontSize: 11.5 }}>
                            MST {it.taxCode} · {it.contactEmail}
                          </div>
                        </td>
                        <td>
                          <div className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{it.invoiceNo}</div>
                          <div className="muted" style={{ fontSize: 11.5 }}>Hạn: {fmtDate(it.dueDate)}</div>
                        </td>
                        <td className="right">
                          <div className="tnum" style={{ fontWeight: 800, color: 'var(--err)' }}>{fmtMoney(it.remainingAmount)}</div>
                          {it.originalAmount > it.remainingAmount && (
                            <div className="muted tnum" style={{ fontSize: 11 }}>Gốc: {fmtMoney(it.originalAmount)}</div>
                          )}
                        </td>
                        <td>
                          <span className={`badge ${bucketBadgeClass(it.agingBucket)}`}>{it.agingBucket}</span>
                          <div className="muted" style={{ fontSize: 11.5, marginTop: 3 }}>Quá hạn <b>{it.daysOverdue}</b> ngày</div>
                        </td>
                        <td>
                          <span className={`badge ${stageBadgeClass(it.stageLevel)}`}>
                            Bậc {it.stageLevel}: {it.escalationStage}
                          </span>
                          <div className="muted" style={{ fontSize: 11, marginTop: 3 }}>
                            Hẹn tiếp: {fmtDate(it.nextFollowUpDate)}
                          </div>
                        </td>
                        <td>
                          <div className="mono" style={{ fontSize: 11.5 }}>BIN {it.bankBin} · {it.bankAccountNo}</div>
                          {it.vietQrUrl ? (
                            <button
                              type="button"
                              className="btn ghost xs"
                              style={{ marginTop: 3 }}
                              onClick={() => openQr(it)}
                              title={it.vietQrUrl}
                            >
                              Liên kết VietQR
                            </button>
                          ) : '—'}
                        </td>
                        <td>
                          <div style={{ fontSize: 12, fontWeight: 600 }}>{it.channel}</div>
                          <div className="row" style={{ gap: 6, marginTop: 3 }}>
                            <span className={`badge ${it.status === 'Paid' ? 'success' : it.status === 'Escalated' ? 'danger' : it.status === 'Reminded' ? 'primary' : 'secondary'}`}>
                              {it.status === 'Paid' ? 'Đã tất toán' : it.status === 'Escalated' ? 'Thu hồi' : it.status === 'Reminded' ? 'Đã nhắc' : 'Đang mở'}
                            </span>
                            <span className="muted" style={{ fontSize: 11.5 }}>({it.reminderCount} lần)</span>
                          </div>
                        </td>
                        <td className="right">
                          <div className="row" style={{ justifyContent: 'flex-end', gap: 6, flexWrap: 'nowrap' }}>
                            <button
                              type="button"
                              className="btn xs ghost"
                              onClick={() => openQr(it)}
                              title="Xem mã VietQR và gửi nhắc nợ tùy chỉnh"
                            >
                              VietQR
                            </button>
                            <button
                              type="button"
                              className="btn xs"
                              disabled={isBusy || batchBusy}
                              onClick={() => handleSendReminder(it)}
                              title="Gửi nhắc nợ Brevo/ZNS kèm VietQR & tự động leo thang cấp tiếp theo"
                            >
                              {isBusy ? 'Đang gửi...' : 'Nhắc & Leo thang'}
                            </button>
                            <button
                              type="button"
                              className="btn xs gray"
                              onClick={() => openAudit(it)}
                              title="Xem lịch sử thay đổi (Audit Diff)"
                            >
                              Lịch sử
                            </button>
                          </div>
                        </td>
                      </tr>
                    )
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>
      ) : (
        /* Dispatch History Table */
        <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
          {filteredHistory.length === 0 ? (
            <div style={{ padding: 24 }}>
              <VinaEmptyState
                title="Chưa có nhật ký gửi nhắc nợ nào"
                description="Thực hiện gửi nhắc nợ VietQR từ danh sách công nợ quá hạn để ghi nhận nhật ký Brevo / Zalo ZNS."
              />
            </div>
          ) : (
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table>
                <thead>
                  <tr>
                    <th>Thời gian gửi</th>
                    <th>Mã vận đơn (Brevo / ZNS)</th>
                    <th>Hóa đơn &amp; Đối tác</th>
                    <th>Kênh gửi</th>
                    <th>Leo thang cấp độ</th>
                    <th>Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredHistory.map((h) => (
                    <tr key={h.id}>
                      <td className="mono" style={{ whiteSpace: 'nowrap', fontSize: 12 }}>{fmtDateTimeVi(h.sentAtUtc)}</td>
                      <td className="mono" style={{ fontWeight: 600, color: 'var(--brand)' }}>{h.providerRef}</td>
                      <td>
                        <div style={{ fontWeight: 600 }}>{h.partnerName}</div>
                        <div className="muted" style={{ fontSize: 11.5 }}>{h.invoiceNo} · {h.messageSummary}</div>
                      </td>
                      <td><span className="badge info">{h.channel}</span></td>
                      <td style={{ fontSize: 12 }}>
                        <span className="muted">{h.stageFrom}</span> → <b>{h.stageTo}</b>
                      </td>
                      <td>
                        <span className="badge success">{h.deliveryStatus === 'Delivered' ? 'Đã nhận' : 'Đã gửi'}</span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      {/* 4. VinaFloatingBulkBar */}
      <VinaFloatingBulkBar
        selectedCount={selectedIds.length}
        totalCount={filteredItems.length}
        unitLabel="khoản công nợ"
        onSelectAll={toggleSelectAll}
        onClearSelection={() => setSelectedIds([])}
        actions={[
          {
            key: 'batch-all',
            label: 'Nhắc nợ + VietQR hàng loạt (Brevo + ZNS)',
            loadingLabel: 'Đang gửi hàng loạt...',
            loading: batchBusy,
            variant: 'primary',
            onClick: () => handleBatchChase('Email Brevo + Zalo ZNS'),
          },
          {
            key: 'batch-zns',
            label: 'Gửi nhanh qua Zalo ZNS',
            disabled: batchBusy,
            onClick: () => handleBatchChase('Zalo ZNS'),
          },
        ]}
      />

      {/* 5. VinaAuditDiffDrawer */}
      <VinaAuditDiffDrawer
        open={Boolean(auditTarget)}
        onClose={() => setAuditTarget(null)}
        title={auditTarget?.title || 'Lịch sử nhắc nợ'}
        subtitle={auditTarget?.subtitle || ''}
        entries={auditTarget?.entries || []}
        fieldLabels={AUDIT_FIELD_LABELS}
        initialChangedOnly={true}
      />

      {/* Live VietQR & Brevo/ZNS Dispatch Modal */}
      {qrModal && (
        <Modal
          title={`Thẻ VietQR & Gửi nhắc nợ — ${qrModal.invoiceNo}`}
          wide
          onClose={() => setQrModal(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setQrModal(null)}>Đóng</button>
              <button type="button" className="btn ghost sm" onClick={() => copyText(qrModal.vietQrUrl, 'liên kết VietQR')}>
                Sao chép link VietQR
              </button>
              <button
                type="button"
                className="btn sm"
                disabled={busyId === qrModal.id}
                onClick={() => handleSendReminder(qrModal, { channel: qrChannel, note: qrNote })}
              >
                {busyId === qrModal.id ? 'Đang gửi...' : 'Gửi nhắc nợ & Leo thang cấp tiếp'}
              </button>
            </>
          }
        >
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))', gap: 16, alignItems: 'start' }}>
            <div style={{ border: '1px solid var(--brand-border)', borderRadius: 12, padding: 14, background: '#f0fdf4', textAlign: 'center' }}>
              <div style={{ fontWeight: 700, color: 'var(--brand)', marginBottom: 8 }}>Mã thanh toán VietQR (NAPAS 247)</div>
              {!qrImgFailed ? (
                <img
                  src={qrModal.vietQrUrl}
                  alt={`VietQR ${qrModal.invoiceNo}`}
                  style={{ width: '100%', maxWidth: 230, borderRadius: 10, background: '#fff', padding: 6, border: '1px solid #d1fae5' }}
                  onError={() => setQrImgFailed(true)}
                />
              ) : (
                <div style={{ padding: 24, background: '#fff', borderRadius: 10, border: '1px dashed #a7f3d0' }}>
                  <div style={{ fontWeight: 700, color: 'var(--brand)' }}>VietQR NAPAS 247</div>
                  <div className="muted" style={{ marginTop: 6 }}>Liên kết VietQR đã được tạo tự động để đính kèm Email Brevo / Zalo ZNS.</div>
                </div>
              )}
              <div className="mono" style={{ fontSize: 11, color: '#475569', wordBreak: 'break-all', marginTop: 8 }}>
                {qrModal.vietQrUrl}
              </div>
            </div>

            <div style={{ display: 'grid', gap: 10 }}>
              <div className="dl">
                <div className="dl-item"><span className="k">Đối tác</span><span className="v"><b>{qrModal.partnerName}</b></span></div>
                <div className="dl-item"><span className="k">Tài khoản / MST</span><span className="v mono">TK {qrModal.accountCode} ({qrModal.accountType}) · MST {qrModal.taxCode}</span></div>
                <div className="dl-item"><span className="k">Số dư quá hạn</span><span className="v tnum" style={{ color: 'var(--err)', fontWeight: 800 }}>{fmtMoney(qrModal.remainingAmount)}</span></div>
                <div className="dl-item"><span className="k">Tuổi nợ / Cấp độ</span><span className="v">{qrModal.agingBucket} ({qrModal.daysOverdue} ngày) · Bậc {qrModal.stageLevel}: {qrModal.escalationStage}</span></div>
                <div className="dl-item"><span className="k">Ngân hàng nhận</span><span className="v mono">BIN {qrModal.bankBin} · STK {qrModal.bankAccountNo}</span></div>
              </div>

              <div>
                <label htmlFor="acc-qr-channel">Kênh gửi thông báo nhắc nợ</label>
                <select id="acc-qr-channel" value={qrChannel} onChange={(e) => setQrChannel(e.target.value)}>
                  <option value="Email Brevo + Zalo ZNS">Email Brevo + Zalo ZNS (Đa kênh)</option>
                  <option value="Email Brevo">Email Brevo (kèm bảng đối chiếu + VietQR)</option>
                  <option value="Zalo ZNS">Zalo ZNS (Tin nhắn mẫu doanh nghiệp)</option>
                  <option value="Email + ZNS + Thu hồi">Email + ZNS + Chuyển bộ phận thu hồi</option>
                </select>
              </div>
              <div>
                <label htmlFor="acc-qr-note">Ghi chú kèm thông báo (tùy chọn)</label>
                <textarea
                  id="acc-qr-note"
                  rows={2}
                  value={qrNote}
                  onChange={(e) => setQrNote(e.target.value)}
                  placeholder="Nhập ghi chú trao đổi hoặc để trống để dùng mẫu tự động..."
                />
              </div>
            </div>
          </div>
        </Modal>
      )}

      {/* Create Overdue Dunning Account Modal */}
      {createOpen && (
        <Modal
          title="Thêm mới hồ sơ Nhắc nợ Công nợ & VietQR"
          wide
          onClose={() => setCreateOpen(false)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setCreateOpen(false)}>Hủy</button>
              <button type="submit" form="acc-create-dunning-form" className="btn sm" disabled={creating}>
                {creating ? 'Đang lưu...' : 'Lưu hồ sơ nhắc nợ'}
              </button>
            </>
          }
        >
          <form id="acc-create-dunning-form" onSubmit={handleCreate} style={{ display: 'grid', gap: 12 }}>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))', gap: 12 }}>
              <div>
                <label>Loại công nợ</label>
                <select
                  value={form.accountType}
                  onChange={(e) => setForm({ ...form, accountType: e.target.value, accountCode: e.target.value === 'AP' ? '331' : '131' })}
                >
                  <option value="AR">Phải thu khách hàng (TK 131)</option>
                  <option value="AP">Phải trả nhà cung cấp (TK 331)</option>
                </select>
              </div>
              <div>
                <label>Số hóa đơn / Chứng từ *</label>
                <input required value={form.invoiceNo} onChange={(e) => setForm({ ...form, invoiceNo: e.target.value })} placeholder="HD-2026-0901" />
              </div>
              <div>
                <label>Mã đối tác</label>
                <input value={form.partnerCode} onChange={(e) => setForm({ ...form, partnerCode: e.target.value })} placeholder="KH-2026" />
              </div>
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 12 }}>
              <div>
                <label>Tên khách hàng / Đối tác *</label>
                <input required value={form.partnerName} onChange={(e) => setForm({ ...form, partnerName: e.target.value })} placeholder="Công ty TNHH Thương mại Minh Phát" />
              </div>
              <div>
                <label>Mã số thuế</label>
                <input value={form.taxCode} onChange={(e) => setForm({ ...form, taxCode: e.target.value })} placeholder="0101234567" />
              </div>
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 12 }}>
              <div>
                <label>Email liên hệ (Brevo)</label>
                <input type="email" value={form.contactEmail} onChange={(e) => setForm({ ...form, contactEmail: e.target.value })} placeholder="ketoan@doitac.vn" />
              </div>
              <div>
                <label>Số điện thoại (Zalo ZNS)</label>
                <input value={form.contactPhone} onChange={(e) => setForm({ ...form, contactPhone: e.target.value })} placeholder="0909123456" />
              </div>
              <div>
                <label>Số tiền công nợ quá hạn (VNĐ) *</label>
                <input required type="number" min="1000" step="1000" value={form.remainingAmount} onChange={(e) => setForm({ ...form, remainingAmount: e.target.value })} />
              </div>
            </div>

            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 12 }}>
              <div>
                <label>Số ngày quá hạn</label>
                <input type="number" min="1" value={form.daysOverdue} onChange={(e) => setForm({ ...form, daysOverdue: e.target.value })} />
              </div>
              <div>
                <label>Cấp độ nhắc nợ khởi điểm</label>
                <select value={form.escalationStage} onChange={(e) => setForm({ ...form, escalationStage: e.target.value })}>
                  {STAGES.map((s) => (
                    <option key={s.level} value={s.label}>Bậc {s.level}: {s.label}</option>
                  ))}
                </select>
              </div>
              <div>
                <label>Kênh gửi mặc định</label>
                <select value={form.channel} onChange={(e) => setForm({ ...form, channel: e.target.value })}>
                  <option value="Email Brevo + Zalo ZNS">Email Brevo + Zalo ZNS</option>
                  <option value="Email Brevo">Email Brevo</option>
                  <option value="Zalo ZNS">Zalo ZNS</option>
                </select>
              </div>
            </div>

            <div>
              <label>Ghi chú theo dõi công nợ</label>
              <textarea rows={2} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} placeholder="Nhập điều khoản công nợ hoặc lịch hẹn thanh toán..." />
            </div>
          </form>
        </Modal>
      )}
    </div>
  )
}
