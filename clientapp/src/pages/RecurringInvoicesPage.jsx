import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Flash, Icon, Modal, PaginationBar, paginateClient } from '../components/UiKit'
import {
  VinaEmptyState,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSkeletonTable,
} from '../vinacore-ui/index.js'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

const FREQ_LABEL = {
  Monthly: 'Hàng tháng',
  Quarterly: 'Hàng quý (3 tháng)',
  Yearly: 'Hàng năm (12 tháng)',
}

const STATUS_BADGE = {
  Active: { text: 'Đang chạy', css: 'success' },
  Paused: { text: 'Tạm dừng', css: 'warning' },
  Completed: { text: 'Hoàn tất', css: 'secondary' },
  Cancelled: { text: 'Đã hủy', css: 'danger' },
}

function computeNextDates(startStr, frequency, intervalCount, dayOfMonth, count = 3) {
  const base = startStr ? new Date(startStr) : new Date()
  if (Number.isNaN(base.getTime())) return []
  const stepMonths = frequency === 'Quarterly' ? 3 : frequency === 'Yearly' ? 12 : 1
  const interval = Math.max(1, Number(intervalCount || 1))
  const day = Math.min(28, Math.max(1, Number(dayOfMonth || 1)))
  const dates = []
  let cur = new Date(base.getFullYear(), base.getMonth(), base.getDate())
  for (let i = 0; i < count; i++) {
    dates.push(new Date(cur))
    const next = new Date(cur.getFullYear(), cur.getMonth() + stepMonths * interval, 1)
    const maxDay = new Date(next.getFullYear(), next.getMonth() + 1, 0).getDate()
    cur = new Date(next.getFullYear(), next.getMonth(), Math.min(day, maxDay))
  }
  return dates
}

function calcNormalizedMrr(frequency, intervalCount, subtotal) {
  const amt = Number(subtotal || 0)
  const interval = Math.max(1, Number(intervalCount || 1))
  if (frequency === 'Quarterly') return Math.round(amt / (3 * interval))
  if (frequency === 'Yearly') return Math.round(amt / (12 * interval))
  return Math.round(amt / interval)
}

export function BillingCycleBuilder({ value, onChange }) {
  const previewDates = useMemo(
    () => computeNextDates(value.nextRunDate || value.startDate, value.frequency, value.intervalCount, value.dayOfMonth, 3),
    [value.nextRunDate, value.startDate, value.frequency, value.intervalCount, value.dayOfMonth]
  )
  const mrr = calcNormalizedMrr(value.frequency, value.intervalCount, value.subtotal)
  const arr = mrr * 12

  return (
    <div style={{ border: '1px solid var(--border)', borderRadius: 10, padding: 12, background: '#f8fafc', display: 'grid', gap: 10 }}>
      <div className="row" style={{ justifyContent: 'space-between' }}>
        <span style={{ fontWeight: 700, fontSize: 13 }}>Thiết lập Chu kỳ Lập hóa đơn (BillingCycleBuilder)</span>
        <span className="badge primary tnum">MRR: {fmtMoney(mrr)}/tháng · ARR: {fmtMoney(arr)}/năm</span>
      </div>

      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(150px, 1fr))', gap: 10 }}>
        <div>
          <label>Tần suất thu</label>
          <select value={value.frequency} onChange={(e) => onChange({ frequency: e.target.value })}>
            <option value="Monthly">Hàng tháng (Monthly)</option>
            <option value="Quarterly">Hàng quý (Quarterly)</option>
            <option value="Yearly">Hàng năm (Yearly)</option>
          </select>
        </div>
        <div>
          <label>Số chu kỳ lặp (Interval)</label>
          <input type="number" min="1" max="12" value={value.intervalCount} onChange={(e) => onChange({ intervalCount: Number(e.target.value) || 1 })} />
        </div>
        <div>
          <label>Ngày xuất HĐ trong tháng (1–28)</label>
          <input type="number" min="1" max="28" value={value.dayOfMonth} onChange={(e) => onChange({ dayOfMonth: Math.min(28, Math.max(1, Number(e.target.value) || 1)) })} />
        </div>
        <div>
          <label>Ngày chạy tiếp theo *</label>
          <input type="date" required value={value.nextRunDate} onChange={(e) => onChange({ nextRunDate: e.target.value })} />
        </div>
      </div>

      <div className="row" style={{ gap: 8, fontSize: 12 }}>
        <span className="muted">3 kỳ phát hành dự kiến:</span>
        {previewDates.map((d, idx) => (
          <span key={idx} className="badge secondary mono">{d.toLocaleDateString('vi-VN')}</span>
        ))}
      </div>
    </div>
  )
}

export function SubscriptionScheduleModal({ open, initial, partners, plans, costCenters, saving, onClose, onSave }) {
  const [form, setForm] = useState(null)

  useEffect(() => {
    if (!open) return
    const todayIso = new Date().toISOString().slice(0, 10)
    if (initial) {
      setForm({
        id: initial.id,
        scheduleCode: initial.scheduleCode || '',
        scheduleName: initial.scheduleName || '',
        partnerId: String(initial.partnerId || ''),
        subscriptionPlanId: initial.subscriptionPlanId ? String(initial.subscriptionPlanId) : '',
        frequency: initial.frequency || 'Monthly',
        intervalCount: Number(initial.intervalCount || 1),
        dayOfMonth: Number(initial.dayOfMonth || 1),
        subtotal: Number(initial.subtotal || 0),
        vatRate: Number(initial.vatRate ?? 10),
        paymentMethod: initial.paymentMethod || 'BankTransfer',
        costCenterId: initial.costCenterId ? String(initial.costCenterId) : '',
        autoIssue: initial.autoIssue !== false,
        startDate: initial.startDate ? String(initial.startDate).slice(0, 10) : todayIso,
        nextRunDate: initial.nextRunDate ? String(initial.nextRunDate).slice(0, 10) : todayIso,
        endDate: initial.endDate ? String(initial.endDate).slice(0, 10) : '',
        notes: initial.notes || '',
      })
    } else {
      const firstPlan = plans?.[0]
      setForm({
        id: null,
        scheduleCode: '',
        scheduleName: firstPlan ? `${firstPlan.planName}` : 'Hợp đồng Thuê bao Định kỳ',
        partnerId: partners?.[0]?.id ? String(partners[0].id) : '',
        subscriptionPlanId: firstPlan ? String(firstPlan.id) : '',
        frequency: firstPlan?.billingCycle || 'Monthly',
        intervalCount: 1,
        dayOfMonth: 5,
        subtotal: firstPlan ? Number(firstPlan.unitPrice) : 12000000,
        vatRate: firstPlan ? Number(firstPlan.vatRate) : 10,
        paymentMethod: 'BankTransfer',
        costCenterId: '',
        autoIssue: true,
        startDate: todayIso,
        nextRunDate: todayIso,
        endDate: '',
        notes: '',
      })
    }
  }, [open, initial, partners, plans])

  if (!open || !form) return null

  const patch = (p) => setForm((prev) => ({ ...prev, ...p }))

  const handlePlanChange = (planIdStr) => {
    const plan = (plans || []).find((p) => String(p.id) === String(planIdStr))
    if (!plan) {
      patch({ subscriptionPlanId: '' })
      return
    }
    patch({
      subscriptionPlanId: String(plan.id),
      scheduleName: form.id ? form.scheduleName : plan.planName,
      frequency: plan.billingCycle || 'Monthly',
      subtotal: Number(plan.unitPrice || 0),
      vatRate: Number(plan.vatRate ?? 10),
    })
  }

  const totalPreview = Math.round((Number(form.subtotal) || 0) * (1 + (Number(form.vatRate) || 0) / 100))

  const handleSubmit = async (e) => {
    e.preventDefault()
    await onSave({
      id: form.id || undefined,
      scheduleCode: form.scheduleCode.trim() || undefined,
      scheduleName: form.scheduleName.trim(),
      partnerId: Number(form.partnerId),
      subscriptionPlanId: form.subscriptionPlanId ? Number(form.subscriptionPlanId) : null,
      frequency: form.frequency,
      intervalCount: Number(form.intervalCount) || 1,
      dayOfMonth: Number(form.dayOfMonth) || 1,
      subtotal: Number(form.subtotal) || 0,
      vatRate: Number(form.vatRate) || 0,
      paymentMethod: form.paymentMethod,
      costCenterId: form.costCenterId ? Number(form.costCenterId) : null,
      autoIssue: Boolean(form.autoIssue),
      startDate: form.startDate || null,
      nextRunDate: form.nextRunDate || null,
      endDate: form.endDate || null,
      notes: form.notes.trim(),
    })
  }

  return (
    <Modal
      title={form.id ? `Chỉnh sửa Lịch định kỳ — ${form.scheduleCode}` : 'Tạo Lịch Lập hóa đơn Định kỳ / Thuê bao mới'}
      wide
      onClose={onClose}
      footer={
        <>
          <div className="tnum" style={{ fontWeight: 700 }}>
            Tổng mỗi kỳ (gồm VAT): <span style={{ color: 'var(--brand)' }}>{fmtMoney(totalPreview)}</span>
          </div>
          <div className="row">
            <button type="button" className="btn gray sm" onClick={onClose}>Hủy</button>
            <button type="submit" form="recurring-schedule-form" className="btn sm" disabled={saving || !form.partnerId}>
              {saving ? 'Đang lưu...' : form.id ? 'Cập nhật Lịch' : 'Lưu Lịch định kỳ'}
            </button>
          </div>
        </>
      }
    >
      <form id="recurring-schedule-form" onSubmit={handleSubmit} style={{ display: 'grid', gap: 12 }}>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 10 }}>
          <div>
            <label>Khách hàng / Đối tác (TK 131) *</label>
            <select required value={form.partnerId} onChange={(e) => patch({ partnerId: e.target.value })}>
              <option value="">— Chọn khách hàng —</option>
              {(partners || []).map((p) => (
                <option key={p.id} value={p.id}>{p.partnerCode} — {p.partnerName}</option>
              ))}
            </select>
          </div>
          <div>
            <label>Gói dịch vụ (Subscription Plan)</label>
            <select value={form.subscriptionPlanId} onChange={(e) => handlePlanChange(e.target.value)}>
              <option value="">— Tự nhập giá trị hợp đồng —</option>
              {(plans || []).map((p) => (
                <option key={p.id} value={p.id}>{p.planCode} — {p.planName} ({fmtMoney(p.unitPrice)})</option>
              ))}
            </select>
          </div>
        </div>

        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 220px), 1fr))', gap: 10 }}>
          <div>
            <label>Tên hợp đồng / Lịch định kỳ *</label>
            <input required value={form.scheduleName} onChange={(e) => patch({ scheduleName: e.target.value })} placeholder="VD: Thuê bao ERP Kế toán hàng tháng" />
          </div>
          <div>
            <label>Mã lịch (tự sinh nếu trống)</label>
            <input value={form.scheduleCode} onChange={(e) => patch({ scheduleCode: e.target.value })} placeholder="REC-2026-..." />
          </div>
        </div>

        <BillingCycleBuilder value={form} onChange={patch} />

        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(150px, 1fr))', gap: 10 }}>
          <div>
            <label>Tiền trước thuế (VND) *</label>
            <input required type="number" min="1000" step="1000" value={form.subtotal} onChange={(e) => patch({ subtotal: Number(e.target.value) })} />
          </div>
          <div>
            <label>Thuế GTGT (%)</label>
            <select value={form.vatRate} onChange={(e) => patch({ vatRate: Number(e.target.value) })}>
              <option value={0}>0% / KCT</option>
              <option value={5}>5%</option>
              <option value={8}>8%</option>
              <option value={10}>10%</option>
            </select>
          </div>
          <div>
            <label>Trung tâm chi phí / Kênh</label>
            <select value={form.costCenterId} onChange={(e) => patch({ costCenterId: e.target.value })}>
              <option value="">— Không gắn —</option>
              {(costCenters || []).map((c) => (
                <option key={c.id} value={c.id}>{c.code} — {c.name}</option>
              ))}
            </select>
          </div>
          <div>
            <label>Ngày kết thúc (tùy chọn)</label>
            <input type="date" value={form.endDate} onChange={(e) => patch({ endDate: e.target.value })} />
          </div>
        </div>

        <div className="row" style={{ justifyContent: 'space-between' }}>
          <label style={{ display: 'flex', alignItems: 'center', gap: 8, margin: 0, cursor: 'pointer' }}>
            <input type="checkbox" style={{ width: 16, height: 16 }} checked={form.autoIssue} onChange={(e) => patch({ autoIssue: e.target.checked })} />
            Tự động phát hành &amp; ghi sổ cái (Nợ 131 / Có 511 / Có 33311) khi sinh hóa đơn
          </label>
        </div>

        <div>
          <label>Ghi chú hợp đồng</label>
          <input value={form.notes} onChange={(e) => patch({ notes: e.target.value })} placeholder="Điều khoản thanh toán hoặc mã hợp đồng gốc..." />
        </div>
      </form>
    </Modal>
  )
}

export function PauseResumeSubscription({ schedule, busy, onPause, onResume }) {
  if (schedule.status === 'Active') {
    return (
      <button type="button" className="btn ghost xs" disabled={busy} onClick={() => onPause(schedule)}>
        Tạm dừng
      </button>
    )
  }
  if (schedule.status === 'Paused') {
    return (
      <button type="button" className="btn success xs" disabled={busy} onClick={() => onResume(schedule)}>
        Khôi phục
      </button>
    )
  }
  return null
}

export function RecurringInvoicesPage() {
  const nav = useNavigate()
  const [tab, setTab] = useState('schedules') // schedules | forecast | history | plans
  const [overview, setOverview] = useState(null)
  const [forecast, setForecast] = useState(null)
  const [partners, setPartners] = useState([])
  const [costCenters, setCostCenters] = useState([])
  const [statusFilter, setStatusFilter] = useState('all')
  const [freqFilter, setFreqFilter] = useState('all')
  const [search, setSearch] = useState('')
  const [loading, setLoading] = useState(true)
  const [busyId, setBusyId] = useState(null)
  const [saving, setSaving] = useState(false)
  const [msg, setMsg] = useState(null)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  // Modals
  const [modalOpen, setModalOpen] = useState(false)
  const [editTarget, setEditTarget] = useState(null)
  const [pauseTarget, setPauseTarget] = useState(null)
  const [pauseReason, setPauseReason] = useState('')
  const [planModalOpen, setPlanModalOpen] = useState(false)
  const [planForm, setPlanForm] = useState({ planCode: '', planName: '', billingCycle: 'Monthly', unitPrice: 15000000, vatRate: 10, description: '' })

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    if (ok) {
      setTimeout(() => setMsg((prev) => (prev?.text === text ? null : prev)), 6500)
    }
  }, [])

  const loadAll = useCallback(async () => {
    setLoading(true)
    try {
      const [ov, fc] = await Promise.all([
        api.recurringSchedules({ status: statusFilter, frequency: freqFilter, search }),
        api.recurringForecast(6),
      ])
      setOverview(ov.data)
      setForecast(fc.data)
    } catch (e) {
      flash(false, e.message || 'Không tải được dữ liệu hóa đơn định kỳ.')
    } finally {
      setLoading(false)
    }
  }, [statusFilter, freqFilter, search, flash])

  useEffect(() => {
    loadAll()
  }, [loadAll])

  useEffect(() => {
    Promise.all([
      api.partners({ page: 1, pageSize: 50 }).then((r) => setPartners(r.data?.items || [])).catch((err) => console.warn('[MiniAccounting]', err?.message || err)),
      api.costCenters({ page: 1, pageSize: 50 }).then((r) => setCostCenters(r.data?.items || [])).catch((err) => console.warn('[MiniAccounting]', err?.message || err)),
    ])
  }, [])

  const handleSaveSchedule = async (payload) => {
    setSaving(true)
    try {
      const r = await api.saveRecurringSchedule(payload)
      setModalOpen(false)
      setEditTarget(null)
      flash(true, `Đã lưu lịch định kỳ ${r.data?.scheduleCode} — ${r.data?.scheduleName}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message || 'Lưu lịch định kỳ thất bại.')
    } finally {
      setSaving(false)
    }
  }

  const handleRunNow = async (sch) => {
    setBusyId(sch.id)
    try {
      const r = await api.runNowRecurringSchedule(sch.id)
      flash(true, r.data?.message || `Đã phát hành hóa đơn định kỳ từ ${sch.scheduleCode}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message || 'Sinh hóa đơn định kỳ thất bại.')
    } finally {
      setBusyId(null)
    }
  }

  const openPause = (sch) => {
    setPauseTarget(sch)
    setPauseReason('Tạm ngưng gia hạn theo yêu cầu khách hàng')
  }

  const submitPause = async (e) => {
    e.preventDefault()
    if (!pauseTarget) return
    setBusyId(pauseTarget.id)
    try {
      await api.pauseRecurringSchedule(pauseTarget.id, { reason: pauseReason })
      setPauseTarget(null)
      flash(true, `Đã tạm dừng lịch định kỳ ${pauseTarget.scheduleCode}.`)
      await loadAll()
    } catch (ex) {
      flash(false, ex.message)
    } finally {
      setBusyId(null)
    }
  }

  const handleResume = async (sch) => {
    setBusyId(sch.id)
    try {
      await api.resumeRecurringSchedule(sch.id, {})
      flash(true, `Đã kích hoạt lại lịch định kỳ ${sch.scheduleCode}.`)
      await loadAll()
    } catch (e) {
      flash(false, e.message)
    } finally {
      setBusyId(null)
    }
  }

  const handleCreatePlan = async (e) => {
    e.preventDefault()
    setSaving(true)
    try {
      const r = await api.saveRecurringPlan({
        planCode: planForm.planCode.trim() || undefined,
        planName: planForm.planName.trim(),
        billingCycle: planForm.billingCycle,
        unitPrice: Number(planForm.unitPrice) || 0,
        vatRate: Number(planForm.vatRate) || 0,
        description: planForm.description.trim(),
      })
      setPlanModalOpen(false)
      setPlanForm({ planCode: '', planName: '', billingCycle: 'Monthly', unitPrice: 15000000, vatRate: 10, description: '' })
      flash(true, `Đã tạo gói dịch vụ ${r.data?.planCode} — ${r.data?.planName}.`)
      await loadAll()
    } catch (ex) {
      flash(false, ex.message)
    } finally {
      setSaving(false)
    }
  }

  const items = overview?.items || []
  const plans = overview?.plans || []
  const history = overview?.history || []
  const summary = overview?.summary

  const paged = useMemo(() => paginateClient(items, page, pageSize), [items, page, pageSize])
  const maxForecast = useMemo(
    () => Math.max(1, ...(forecast?.buckets || []).map((b) => Number(b.expectedTotal || 0))),
    [forecast]
  )

  const exportCurrent = (kind) => {
    if (tab === 'forecast') {
      return api.exportCurrentTable(
        kind,
        'Dự báo Doanh thu & Dòng tiền Định kỳ 6 Tháng',
        ['Tháng', 'Số HĐ dự kiến', 'Doanh thu trước thuế', 'Thuế GTGT', 'Tổng dòng tiền thu'],
        (forecast?.buckets || []).map((b) => [
          b.monthLabel, b.invoiceCount, Number(b.expectedSubtotal || 0), Number(b.expectedVat || 0), Number(b.expectedTotal || 0),
        ]),
        'du-bao-doanh-thu-dinh-ky-6-thang'
      )
    }
    return api.exportCurrentTable(
      kind,
      'Danh sách Lịch Lập Hóa đơn Định kỳ & Thuê bao (MRR/ARR)',
      ['Mã lịch', 'Tên hợp đồng', 'Khách hàng', 'Chu kỳ', 'Trước thuế', 'Tổng (gồm VAT)', 'MRR quy đổi', 'Kỳ chạy tiếp', 'Số lần chạy', 'Trạng thái'],
      items.map((s) => [
        s.scheduleCode, s.scheduleName, s.partnerName, FREQ_LABEL[s.frequency] || s.frequency,
        Number(s.subtotal || 0), Number(s.totalAmount || 0), Number(s.normalizedMrr || 0),
        fmtDate(s.nextRunDate), s.runCount, STATUS_BADGE[s.status]?.text || s.status,
      ]),
      'hoa-don-dinh-ky-thue-bao'
    )
  }

  useVinaPageExport({
    title: tab === 'forecast' ? 'Dự báo Doanh thu Định kỳ 6 Tháng' : 'Hóa đơn Định kỳ & Thuê bao (MRR / ARR)',
    onExportExcel: () => exportCurrent('xlsx'),
    onExportPdf: () => exportCurrent('pdf'),
  }, [tab, items, forecast])

  const kpiItems = useMemo(() => [
    {
      key: 'mrr',
      label: 'Doanh thu định kỳ hàng tháng (MRR)',
      value: fmtMoney(summary?.mrr || 0),
      subtext: `${summary?.activeCount || 0} hợp đồng đang chạy`,
      tone: 'brand',
    },
    {
      key: 'arr',
      label: 'Doanh thu quy năm (ARR)',
      value: fmtMoney(summary?.arr || 0),
      subtext: 'Chuẩn hóa từ Monthly / Quarterly / Yearly',
      tone: 'success',
    },
    {
      key: 'forecast6m',
      label: 'Dự báo dòng tiền thu 6 tháng',
      value: fmtMoney(forecast?.totalProjectedTotal || 0),
      subtext: `Trước thuế ${fmtMoney(forecast?.totalProjectedSubtotal || 0)}`,
      tone: 'info',
      active: tab === 'forecast',
      onClick: () => setTab('forecast'),
    },
    {
      key: 'generated',
      label: 'Hóa đơn đã phát hành tự động',
      value: `${summary?.totalGeneratedCount || 0} hóa đơn`,
      subtext: `Doanh thu lũy kế ${fmtMoney(summary?.totalGeneratedRevenue || 0)} · ${summary?.pausedCount || 0} tạm dừng`,
      tone: 'warn',
      active: tab === 'history',
      onClick: () => setTab('history'),
    },
  ], [summary, forecast, tab])

  return (
    <div style={{ width: '100%', maxWidth: '100%', minWidth: 0 }}>
      {msg && <Flash msg={msg} onClose={() => setMsg(null)} />}

      <VinaKpiStrip items={kpiItems} loading={loading && !overview} />

      <div className="card" style={{ paddingBottom: 14 }}>
        <div className="card-header">
          <div>
            <h2 className="card-title">Hóa đơn Định kỳ &amp; Quản trị Thuê bao (Recurring Billing · MRR / ARR)</h2>
            <div className="muted">Tự động sinh hóa đơn AR 131 + hạch toán 511/33311 theo chu kỳ Tháng / Quý / Năm &amp; Dự báo dòng tiền 6 tháng</div>
          </div>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={() => setPlanModalOpen(true)}>+ Gói dịch vụ</button>
            <button type="button" className="btn sm" onClick={() => { setEditTarget(null); setModalOpen(true) }}>
              <Icon.Plus /> Tạo Lịch định kỳ
            </button>
          </div>
        </div>

        <div className="tabs">
          <button type="button" className={`tab-btn ${tab === 'schedules' ? 'active' : ''}`} onClick={() => setTab('schedules')}>
            Lịch thu định kỳ ({items.length})
          </button>
          <button type="button" className={`tab-btn ${tab === 'forecast' ? 'active' : ''}`} onClick={() => setTab('forecast')}>
            Dự báo dòng tiền 6 tháng
          </button>
          <button type="button" className={`tab-btn ${tab === 'history' ? 'active' : ''}`} onClick={() => setTab('history')}>
            Lịch sử sinh hóa đơn ({history.length})
          </button>
          <button type="button" className={`tab-btn ${tab === 'plans' ? 'active' : ''}`} onClick={() => setTab('plans')}>
            Gói dịch vụ ({plans.length})
          </button>
        </div>

        {tab === 'schedules' && (
          <>
            <VinaListToolbar
              searchValue={search}
              onSearchChange={(v) => { setSearch(v); setPage(1) }}
              searchPlaceholder="Tìm mã lịch, tên hợp đồng, khách hàng, gói dịch vụ..."
              filters={[
                { key: 'all', label: 'Tất cả trạng thái', active: statusFilter === 'all', onClick: () => { setStatusFilter('all'); setPage(1) } },
                { key: 'Active', label: 'Đang chạy', active: statusFilter === 'Active', count: summary?.activeCount || 0, onClick: () => { setStatusFilter('Active'); setPage(1) } },
                { key: 'Paused', label: 'Tạm dừng', active: statusFilter === 'Paused', count: summary?.pausedCount || 0, onClick: () => { setStatusFilter('Paused'); setPage(1) } },
              ]}
              extra={
                <select
                  aria-label="Lọc theo chu kỳ"
                  value={freqFilter}
                  onChange={(e) => { setFreqFilter(e.target.value); setPage(1) }}
                  style={{ width: 'auto', minWidth: 140 }}
                >
                  <option value="all">Mọi chu kỳ</option>
                  <option value="Monthly">Hàng tháng</option>
                  <option value="Quarterly">Hàng quý</option>
                  <option value="Yearly">Hàng năm</option>
                </select>
              }
            />

            {loading && !overview ? (
              <VinaSkeletonTable rows={5} columns={7} />
            ) : paged.slice.length === 0 ? (
              <VinaEmptyState
                title="Chưa có lịch hóa đơn định kỳ phù hợp"
                description="Tạo hợp đồng thuê bao mới để hệ thống tự động phát hành hóa đơn AR 131 và dự báo MRR/ARR."
                action={{ label: '+ Tạo Lịch định kỳ', onClick: () => { setEditTarget(null); setModalOpen(true) } }}
              />
            ) : (
              <>
                <div className="table-wrap">
                  <table>
                    <thead>
                      <tr>
                        <th>Mã lịch / Hợp đồng</th>
                        <th>Khách hàng (TK 131)</th>
                        <th>Chu kỳ</th>
                        <th className="right">Giá trị / Kỳ</th>
                        <th className="right">MRR quy đổi</th>
                        <th>Kỳ chạy tiếp</th>
                        <th>HĐ gần nhất</th>
                        <th>Trạng thái</th>
                        <th className="right">Thao tác</th>
                      </tr>
                    </thead>
                    <tbody>
                      {paged.slice.map((s) => {
                        const st = STATUS_BADGE[s.status] || { text: s.status, css: 'secondary' }
                        const isBusy = busyId === s.id
                        return (
                          <tr key={s.id}>
                            <td>
                              <div className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{s.scheduleCode}</div>
                              <div style={{ fontWeight: 600 }}>{s.scheduleName}</div>
                              {s.planName && <div className="muted" style={{ fontSize: 11 }}>{s.planCode} · {s.planName}</div>}
                            </td>
                            <td>
                              <div style={{ fontWeight: 600 }}>{s.partnerName}</div>
                              <div className="muted mono" style={{ fontSize: 11 }}>{s.partnerCode}</div>
                            </td>
                            <td>
                              <span className="badge info">{FREQ_LABEL[s.frequency] || s.frequency}</span>
                              <div className="muted" style={{ fontSize: 11, marginTop: 2 }}>Ngày {s.dayOfMonth} · {s.autoIssue ? 'Tự ghi sổ' : 'Tạo nháp'}</div>
                            </td>
                            <td className="right tnum">
                              <div style={{ fontWeight: 700 }}>{fmtMoney(s.totalAmount)}</div>
                              <div className="muted" style={{ fontSize: 11 }}>Trước thuế: {fmtMoney(s.subtotal)}</div>
                            </td>
                            <td className="right tnum" style={{ fontWeight: 700, color: 'var(--brand)' }}>
                              {fmtMoney(s.normalizedMrr)}
                            </td>
                            <td>
                              <div className="mono" style={{ fontWeight: 600 }}>{fmtDate(s.nextRunDate)}</div>
                              <div className="muted" style={{ fontSize: 11 }}>Đã chạy {s.runCount} kỳ</div>
                            </td>
                            <td>
                              {s.lastInvoiceId ? (
                                <button type="button" className="btn ghost xs mono" onClick={() => nav(`/ar-ap/${s.lastInvoiceId}`)}>
                                  {s.lastInvoiceNo || `#${s.lastInvoiceId}`}
                                </button>
                              ) : (
                                <span className="mono muted">{s.lastInvoiceNo || '—'}</span>
                              )}
                            </td>
                            <td>
                              <span className={`badge ${st.css}`}>{st.text}</span>
                              {s.status === 'Paused' && s.pauseReason && (
                                <div className="muted" style={{ fontSize: 11, maxWidth: 160 }}>{s.pauseReason}</div>
                              )}
                            </td>
                            <td className="right">
                              <div className="row" style={{ justifyContent: 'flex-end', gap: 6, flexWrap: 'nowrap' }}>
                                <button
                                  type="button"
                                  className="btn xs"
                                  disabled={isBusy || s.status === 'Completed' || s.status === 'Cancelled'}
                                  onClick={() => handleRunNow(s)}
                                  title="Sinh hóa đơn ngay 1-click"
                                >
                                  {isBusy ? 'Đang tạo...' : 'Chạy ngay'}
                                </button>
                                <PauseResumeSubscription schedule={s} busy={isBusy} onPause={openPause} onResume={handleResume} />
                                <button type="button" className="btn ghost xs" onClick={() => { setEditTarget(s); setModalOpen(true) }}>Sửa</button>
                              </div>
                            </td>
                          </tr>
                        )
                      })}
                    </tbody>
                  </table>
                </div>
                <PaginationBar
                  page={paged.safePage}
                  pageSize={pageSize}
                  total={paged.total}
                  onPage={setPage}
                  onPageSize={(sz) => { setPageSize(sz); setPage(1) }}
                />
              </>
            )}
          </>
        )}

        {tab === 'forecast' && (
          <div style={{ display: 'grid', gap: 16 }}>
            <div className="dl">
              <div className="dl-item"><span className="k">MRR hiện tại</span><span className="v tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(forecast?.currentMrr || 0)}</span></div>
              <div className="dl-item"><span className="k">ARR hiện tại</span><span className="v tnum">{fmtMoney(forecast?.currentArr || 0)}</span></div>
              <div className="dl-item"><span className="k">Tổng thu dự kiến 6 tháng (gồm VAT)</span><span className="v tnum" style={{ color: 'var(--ok)' }}>{fmtMoney(forecast?.totalProjectedTotal || 0)}</span></div>
              <div className="dl-item"><span className="k">Thuế GTGT dự kiến</span><span className="v tnum">{fmtMoney(forecast?.totalProjectedVat || 0)}</span></div>
            </div>

            <div style={{ border: '1px solid var(--border)', borderRadius: 12, padding: 14, background: '#fafbfd' }}>
              <div style={{ fontWeight: 700, marginBottom: 10 }}>Biểu đồ Dòng tiền Thu định kỳ 6 tháng tới</div>
              {(forecast?.buckets || []).map((b) => {
                const pct = Math.max(4, Math.round((Number(b.expectedTotal || 0) / maxForecast) * 100))
                return (
                  <div key={b.monthCode} className="bar-row">
                    <div className="bar-lbl">{b.monthLabel}</div>
                    <div className="bar-track">
                      <div className="bar-fill" style={{ width: `${pct}%`, background: 'var(--brand)' }} />
                    </div>
                    <div className="bar-val">{fmtMoney(b.expectedTotal)} ({b.invoiceCount} HĐ)</div>
                  </div>
                )
              })}
            </div>

            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Kỳ tháng</th>
                    <th className="right">Số hóa đơn dự kiến</th>
                    <th className="right">Doanh thu trước thuế</th>
                    <th className="right">Thuế GTGT</th>
                    <th className="right">Tổng tiền thu dự kiến</th>
                    <th>Chi tiết hợp đồng</th>
                  </tr>
                </thead>
                <tbody>
                  {(forecast?.buckets || []).map((b) => (
                    <tr key={b.monthCode}>
                      <td style={{ fontWeight: 700 }}>{b.monthLabel}</td>
                      <td className="right tnum">{b.invoiceCount}</td>
                      <td className="right tnum">{fmtMoney(b.expectedSubtotal)}</td>
                      <td className="right tnum">{fmtMoney(b.expectedVat)}</td>
                      <td className="right tnum" style={{ fontWeight: 800, color: 'var(--brand)' }}>{fmtMoney(b.expectedTotal)}</td>
                      <td className="muted" style={{ fontSize: 12 }}>
                        {(b.items || []).map((it) => `${it.scheduleCode} (${fmtMoney(it.totalAmount)})`).join(' · ') || 'Không có kỳ đến hạn'}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        )}

        {tab === 'history' && (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Thời gian chạy</th>
                  <th>Mã lượt / Lịch</th>
                  <th>Khách hàng</th>
                  <th>Kỳ cước</th>
                  <th>Hóa đơn / Bút toán GL</th>
                  <th className="right">Tổng tiền</th>
                  <th>Chế độ &amp; Trạng thái</th>
                </tr>
              </thead>
              <tbody>
                {history.map((h) => (
                  <tr key={h.id}>
                    <td className="mono" style={{ fontSize: 12, whiteSpace: 'nowrap' }}>{new Date(h.executedAt).toLocaleString('vi-VN')}</td>
                    <td>
                      <div className="mono" style={{ fontWeight: 700 }}>{h.runNo}</div>
                      <div className="muted mono" style={{ fontSize: 11 }}>{h.scheduleCode}</div>
                    </td>
                    <td style={{ fontWeight: 600 }}>{h.partnerName}</td>
                    <td>{h.billingPeriodLabel}</td>
                    <td>
                      {h.invoiceId ? (
                        <button type="button" className="btn ghost xs mono" onClick={() => nav(`/ar-ap/${h.invoiceId}`)}>
                          {h.invoiceNo}
                        </button>
                      ) : (
                        <span className="mono">{h.invoiceNo || '—'}</span>
                      )}
                      {h.entryNo && <div className="muted mono" style={{ fontSize: 11 }}>GL: {h.entryNo}</div>}
                    </td>
                    <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(h.totalAmount)}</td>
                    <td>
                      <span className={`badge ${h.status === 'Success' ? 'success' : 'secondary'}`}>{h.runMode} · {h.status}</span>
                    </td>
                  </tr>
                ))}
                {history.length === 0 && (
                  <tr><td colSpan={7} className="muted center" style={{ padding: 24 }}>Chưa có lịch sử sinh hóa đơn định kỳ.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        )}

        {tab === 'plans' && (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Mã gói</th>
                  <th>Tên gói dịch vụ</th>
                  <th>Chu kỳ mặc định</th>
                  <th className="right">Đơn giá trước thuế</th>
                  <th className="right">Thuế GTGT</th>
                  <th>TK Doanh thu</th>
                  <th>Trạng thái</th>
                </tr>
              </thead>
              <tbody>
                {plans.map((p) => (
                  <tr key={p.id}>
                    <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{p.planCode}</td>
                    <td>
                      <div style={{ fontWeight: 600 }}>{p.planName}</div>
                      {p.description && <div className="muted" style={{ fontSize: 11.5 }}>{p.description}</div>}
                    </td>
                    <td><span className="badge info">{FREQ_LABEL[p.billingCycle] || p.billingCycle}</span></td>
                    <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(p.unitPrice)}</td>
                    <td className="right tnum">{p.vatRate}%</td>
                    <td className="mono">TK {p.revenueAccountCode}</td>
                    <td><span className={`badge ${p.isActive ? 'success' : 'secondary'}`}>{p.isActive ? 'Đang bán' : 'Ngưng'}</span></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      <SubscriptionScheduleModal
        open={modalOpen}
        initial={editTarget}
        partners={partners}
        plans={plans}
        costCenters={costCenters}
        saving={saving}
        onClose={() => { setModalOpen(false); setEditTarget(null) }}
        onSave={handleSaveSchedule}
      />

      {pauseTarget && (
        <Modal
          title={`Tạm dừng Thuê bao — ${pauseTarget.scheduleCode}`}
          small
          onClose={() => setPauseTarget(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setPauseTarget(null)}>Hủy</button>
              <button type="submit" form="pause-sub-form" className="btn warning sm" disabled={busyId === pauseTarget.id}>
                Xác nhận Tạm dừng
              </button>
            </>
          }
        >
          <form id="pause-sub-form" onSubmit={submitPause} style={{ display: 'grid', gap: 10 }}>
            <div className="muted">Hợp đồng: <b>{pauseTarget.scheduleName}</b> ({pauseTarget.partnerName})</div>
            <div>
              <label>Lý do tạm dừng *</label>
              <textarea required rows={3} value={pauseReason} onChange={(e) => setPauseReason(e.target.value)} />
            </div>
          </form>
        </Modal>
      )}

      {planModalOpen && (
        <Modal
          title="Thêm mới Gói Dịch vụ Định kỳ (Subscription Plan)"
          onClose={() => setPlanModalOpen(false)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setPlanModalOpen(false)}>Hủy</button>
              <button type="submit" form="create-plan-form" className="btn sm" disabled={saving}>Lưu gói dịch vụ</button>
            </>
          }
        >
          <form id="create-plan-form" onSubmit={handleCreatePlan} style={{ display: 'grid', gap: 10 }}>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))', gap: 10 }}>
              <div>
                <label>Mã gói (tự sinh nếu trống)</label>
                <input value={planForm.planCode} onChange={(e) => setPlanForm({ ...planForm, planCode: e.target.value })} placeholder="PLAN-..." />
              </div>
              <div>
                <label>Chu kỳ mặc định</label>
                <select value={planForm.billingCycle} onChange={(e) => setPlanForm({ ...planForm, billingCycle: e.target.value })}>
                  <option value="Monthly">Hàng tháng</option>
                  <option value="Quarterly">Hàng quý</option>
                  <option value="Yearly">Hàng năm</option>
                </select>
              </div>
            </div>
            <div>
              <label>Tên gói dịch vụ *</label>
              <input required value={planForm.planName} onChange={(e) => setPlanForm({ ...planForm, planName: e.target.value })} placeholder="Gói Dịch vụ Kế toán & Báo cáo Thuế..." />
            </div>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))', gap: 10 }}>
              <div>
                <label>Đơn giá trước thuế (VND) *</label>
                <input required type="number" min="1000" step="1000" value={planForm.unitPrice} onChange={(e) => setPlanForm({ ...planForm, unitPrice: e.target.value })} />
              </div>
              <div>
                <label>Thuế GTGT (%)</label>
                <input type="number" min="0" max="20" value={planForm.vatRate} onChange={(e) => setPlanForm({ ...planForm, vatRate: e.target.value })} />
              </div>
            </div>
            <div>
              <label>Mô tả gói</label>
              <textarea rows={2} value={planForm.description} onChange={(e) => setPlanForm({ ...planForm, description: e.target.value })} />
            </div>
          </form>
        </Modal>
      )}
    </div>
  )
}

export default RecurringInvoicesPage
