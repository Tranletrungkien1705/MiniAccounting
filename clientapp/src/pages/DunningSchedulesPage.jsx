import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { Drawer, Flash, Icon, Modal, PaginationBar, paginateClient } from '../components/UiKit'
import {
  VinaEmptyState,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSkeletonTable,
} from '../vinacore-ui/index.js'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

function fmtOffsetLabel(offset) {
  const n = Number(offset || 0)
  if (n < 0) return `T${n}`
  if (n === 0) return 'T+0'
  return `T+${n}`
}

function fmtDateTimeVi(s) {
  if (!s) return '—'
  const d = new Date(s)
  return Number.isNaN(d.getTime()) ? String(s) : d.toLocaleString('vi-VN')
}

function stageTone(offset, escalate) {
  if (escalate || offset >= 30) return 'danger'
  if (offset >= 10) return 'warning'
  if (offset > 0) return 'primary'
  return 'info'
}

export function PauseDunningToggle({ invoice, busy, onToggle }) {
  const paused = Boolean(invoice?.isDunningPaused)
  return (
    <button
      type="button"
      className={`btn xs ${paused ? 'warning' : 'ghost'}`}
      disabled={busy}
      onClick={() => onToggle(invoice)}
      title={paused ? (invoice.dunningPauseReason || 'Đang tạm dừng nhắc nợ — Bấm để kích hoạt lại') : 'Tạm dừng nhắc nợ hóa đơn này'}
    >
      {paused ? 'Đang tạm dừng · Mở lại' : 'Tạm dừng'}
    </button>
  )
}

export function DunningCadenceEditor({ policy, policies, onSelectPolicy, onSavePolicy, saving }) {
  const [editing, setEditing] = useState(false)
  const [creatingNew, setCreatingNew] = useState(false)
  const [draft, setDraft] = useState(null)

  useEffect(() => {
    if (!policy) return
    setDraft({
      id: policy.id,
      policyCode: policy.policyCode || '',
      policyName: policy.policyName || '',
      description: policy.description || '',
      isDefault: Boolean(policy.isDefault),
      isActive: policy.isActive !== false,
      autoRunEnabled: policy.autoRunEnabled !== false,
      gracePeriodDays: Number(policy.gracePeriodDays ?? 3),
      dailyLateFeeRatePct: Number(policy.dailyLateFeeRatePct ?? 0.05),
      maxLateFeeRatePct: Number(policy.maxLateFeeRatePct ?? 10),
      lateFeeFlatVnd: Number(policy.lateFeeFlatVnd ?? 0),
      includeVietQr: policy.includeVietQr !== false,
      bankBin: policy.bankBin || '970436',
      bankAccountNo: policy.bankAccountNo || '0011008899123',
      bankAccountName: policy.bankAccountName || 'CTY CP VINACORE ENTERPRISE',
      stages: (policy.stages || []).map((s, idx) => ({
        id: s.id,
        stageOrder: s.stageOrder || idx + 1,
        stageCode: s.stageCode || '',
        stageName: s.stageName || '',
        offsetDays: Number(s.offsetDays ?? 0),
        channel: s.channel || 'Email Brevo + Zalo ZNS',
        applyLateFee: Boolean(s.applyLateFee),
        lateFeeRatePct: Number(s.lateFeeRatePct ?? 0),
        escalateToLegal: Boolean(s.escalateToLegal),
        isActive: s.isActive !== false,
      })),
    })
  }, [policy])

  const startCreate = () => {
    setCreatingNew(true)
    setEditing(true)
    setDraft({
      id: null,
      policyCode: '',
      policyName: 'Chính sách Nhắc nợ B2B Mới',
      description: 'Lịch nhắc nợ tự động T-3 / T+3 / T+10 / T+30 kèm VietQR & lãi chậm trả',
      isDefault: false,
      isActive: true,
      autoRunEnabled: true,
      gracePeriodDays: 3,
      dailyLateFeeRatePct: 0.05,
      maxLateFeeRatePct: 10,
      lateFeeFlatVnd: 0,
      includeVietQr: true,
      bankBin: policy?.bankBin || '970436',
      bankAccountNo: policy?.bankAccountNo || '0011008899123',
      bankAccountName: policy?.bankAccountName || 'CTY CP VINACORE ENTERPRISE',
      stages: [
        { stageOrder: 1, stageCode: 'T_MINUS_3', stageName: 'Nhắc nhẹ trước hạn (T-3)', offsetDays: -3, channel: 'Email Brevo', applyLateFee: false, lateFeeRatePct: 0, escalateToLegal: false, isActive: true },
        { stageOrder: 2, stageCode: 'T_PLUS_3', stageName: 'Nhắc lần 1 + VietQR (T+3)', offsetDays: 3, channel: 'Email Brevo + Zalo ZNS', applyLateFee: false, lateFeeRatePct: 0, escalateToLegal: false, isActive: true },
        { stageOrder: 3, stageCode: 'T_PLUS_10', stageName: 'Cảnh báo + Lãi chậm trả (T+10)', offsetDays: 10, channel: 'Email Brevo + Zalo ZNS', applyLateFee: true, lateFeeRatePct: 0.05, escalateToLegal: false, isActive: true },
        { stageOrder: 4, stageCode: 'T_PLUS_30', stageName: 'Thu hồi công nợ & Pháp chế (T+30)', offsetDays: 30, channel: 'Email + ZNS + Pháp chế', applyLateFee: true, lateFeeRatePct: 0.08, escalateToLegal: true, isActive: true },
      ],
    })
  }

  const updateStage = (idx, patch) => {
    setDraft((prev) => ({
      ...prev,
      stages: prev.stages.map((s, i) => (i === idx ? { ...s, ...patch } : s)),
    }))
  }

  const addStage = () => {
    setDraft((prev) => ({
      ...prev,
      stages: [
        ...prev.stages,
        {
          stageOrder: prev.stages.length + 1,
          stageCode: `T_PLUS_${(prev.stages.length + 1) * 7}`,
          stageName: 'Mốc nhắc nợ bổ sung',
          offsetDays: 15,
          channel: 'Email Brevo + Zalo ZNS',
          applyLateFee: true,
          lateFeeRatePct: 0.05,
          escalateToLegal: false,
          isActive: true,
        },
      ],
    }))
  }

  const removeStage = (idx) => {
    setDraft((prev) => ({
      ...prev,
      stages: prev.stages.filter((_, i) => i !== idx),
    }))
  }

  const handleSubmit = async (e) => {
    e.preventDefault()
    if (!draft) return
    const ok = await onSavePolicy(draft)
    if (ok) {
      setEditing(false)
      setCreatingNew(false)
    }
  }

  const stages = policy?.stages || []

  return (
    <div className="card" style={{ marginBottom: 16 }}>
      <div className="card-header">
        <div style={{ minWidth: 0 }}>
          <div className="row" style={{ gap: 8 }}>
            <h2 className="card-title">Lịch Nhắc nợ Tự động (T-3 / T+3 / T+10 / T+30) &amp; Chính sách Phí chậm trả</h2>
            {policy?.autoRunEnabled ? <span className="badge success">Worker Tự động: BẬT</span> : <span className="badge secondary">Worker Tự động: TẮT</span>}
          </div>
          <div className="muted" style={{ marginTop: 2 }}>
            {policy?.description || 'Thiết lập các mốc gửi nhắc trước hạn & quá hạn, đính kèm mã VietQR động và tính lãi chậm trả theo ngày.'}
          </div>
        </div>
        <div className="row">
          {policies.length > 1 && (
            <select
              aria-label="Chọn chính sách nhắc nợ"
              value={policy?.id || ''}
              onChange={(e) => onSelectPolicy(Number(e.target.value))}
              style={{ width: 'auto', minWidth: 220 }}
            >
              {policies.map((p) => (
                <option key={p.id} value={p.id}>{p.policyCode} — {p.policyName}{p.isDefault ? ' (Mặc định)' : ''}</option>
              ))}
            </select>
          )}
          <button type="button" className="btn ghost sm" onClick={() => { setCreatingNew(false); setEditing((v) => !v) }}>
            {editing && !creatingNew ? 'Đóng cấu hình' : 'Chỉnh sửa Cadence'}
          </button>
          <button type="button" className="btn ghost sm" onClick={startCreate}>+ Thêm chính sách</button>
        </div>
      </div>

      {/* Visual T-3 / T+3 / T+10 / T+30 Timeline */}
      <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(210px, 1fr))', gap: 10, marginBottom: editing ? 16 : 0 }}>
        {stages.map((st) => (
          <div
            key={st.id || `${st.stageCode}-${st.offsetDays}`}
            style={{
              border: '1px solid var(--border)',
              borderRadius: 10,
              padding: '10px 12px',
              background: st.isActive ? '#f8fafc' : '#f1f5f9',
              opacity: st.isActive ? 1 : 0.65,
              minWidth: 0,
            }}
          >
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
              <span className={`badge ${stageTone(st.offsetDays, st.escalateToLegal)}`}>{fmtOffsetLabel(st.offsetDays)}</span>
              <span className="muted" style={{ fontSize: 11 }}>{st.channel}</span>
            </div>
            <div style={{ fontWeight: 700, fontSize: 13 }}>{st.stageName}</div>
            <div className="row" style={{ gap: 6, marginTop: 6 }}>
              {st.applyLateFee ? (
                <span className="badge warning">Lãi {(st.lateFeeRatePct > 0 ? st.lateFeeRatePct : policy?.dailyLateFeeRatePct || 0.05)}%/ngày</span>
              ) : (
                <span className="badge secondary">Không tính lãi</span>
              )}
              {st.escalateToLegal && <span className="badge danger">Pháp chế</span>}
            </div>
          </div>
        ))}
      </div>

      {/* Policy Summary Strip */}
      {!editing && policy && (
        <div className="row" style={{ marginTop: 12, paddingTop: 10, borderTop: '1px dashed var(--border)', justifyContent: 'space-between' }}>
          <div className="row" style={{ gap: 12 }}>
            <span className="muted">Ân hạn: <b>{policy.gracePeriodDays} ngày</b></span>
            <span className="muted">Lãi chậm trả mặc định: <b>{policy.dailyLateFeeRatePct}%/ngày</b> (trần {policy.maxLateFeeRatePct}%)</span>
            <span className="muted">VietQR NAPAS 247: <b>{policy.includeVietQr ? `BIN ${policy.bankBin} · ${policy.bankAccountNo}` : 'Tắt'}</b></span>
          </div>
        </div>
      )}

      {/* Interactive Editor Form */}
      {editing && draft && (
        <form onSubmit={handleSubmit} style={{ borderTop: '1px solid var(--border)', paddingTop: 14, display: 'grid', gap: 12 }}>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 200px), 1fr))', gap: 10 }}>
            <div>
              <label>Mã chính sách</label>
              <input value={draft.policyCode} onChange={(e) => setDraft({ ...draft, policyCode: e.target.value })} placeholder="DUN-STD-01" />
            </div>
            <div>
              <label>Tên chính sách nhắc nợ *</label>
              <input required value={draft.policyName} onChange={(e) => setDraft({ ...draft, policyName: e.target.value })} />
            </div>
            <div>
              <label>Số ngày ân hạn (Grace Days)</label>
              <input type="number" min="0" max="90" value={draft.gracePeriodDays} onChange={(e) => setDraft({ ...draft, gracePeriodDays: Number(e.target.value) })} />
            </div>
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(180px, 1fr))', gap: 10 }}>
            <div>
              <label>Lãi chậm trả mặc định (%/ngày)</label>
              <input type="number" min="0" max="5" step="0.01" value={draft.dailyLateFeeRatePct} onChange={(e) => setDraft({ ...draft, dailyLateFeeRatePct: Number(e.target.value) })} />
            </div>
            <div>
              <label>Trần lãi tối đa (%)</label>
              <input type="number" min="0" max="100" step="0.5" value={draft.maxLateFeeRatePct} onChange={(e) => setDraft({ ...draft, maxLateFeeRatePct: Number(e.target.value) })} />
            </div>
            <div>
              <label>Ngân hàng VietQR (BIN / STK)</label>
              <input value={draft.bankAccountNo} onChange={(e) => setDraft({ ...draft, bankAccountNo: e.target.value })} />
            </div>
            <div className="row" style={{ alignItems: 'flex-end', paddingBottom: 6 }}>
              <label style={{ display: 'flex', alignItems: 'center', gap: 6, margin: 0, cursor: 'pointer' }}>
                <input type="checkbox" style={{ width: 16, height: 16 }} checked={draft.autoRunEnabled} onChange={(e) => setDraft({ ...draft, autoRunEnabled: e.target.checked })} />
                Bật Worker chạy tự động
              </label>
              <label style={{ display: 'flex', alignItems: 'center', gap: 6, margin: 0, cursor: 'pointer' }}>
                <input type="checkbox" style={{ width: 16, height: 16 }} checked={draft.includeVietQr} onChange={(e) => setDraft({ ...draft, includeVietQr: e.target.checked })} />
                Đính kèm VietQR
              </label>
            </div>
          </div>

          <div className="section-h">
            <span>Các mốc thời gian Cadence ({draft.stages.length} mốc)</span>
            <button type="button" className="btn ghost xs" onClick={addStage}>+ Thêm mốc giai đoạn</button>
          </div>

          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Mốc ngày (Offset)</th>
                  <th>Mã mốc</th>
                  <th>Tên giai đoạn</th>
                  <th>Kênh gửi</th>
                  <th>Tính lãi</th>
                  <th>Lãi (%/ngày)</th>
                  <th>Pháp chế</th>
                  <th>Kích hoạt</th>
                  <th className="right">Xóa</th>
                </tr>
              </thead>
              <tbody>
                {draft.stages.map((st, idx) => (
                  <tr key={idx}>
                    <td style={{ width: 100 }}>
                      <input type="number" value={st.offsetDays} onChange={(e) => updateStage(idx, { offsetDays: Number(e.target.value) })} />
                    </td>
                    <td style={{ width: 130 }}>
                      <input value={st.stageCode} onChange={(e) => updateStage(idx, { stageCode: e.target.value })} placeholder="T_PLUS_3" />
                    </td>
                    <td>
                      <input required value={st.stageName} onChange={(e) => updateStage(idx, { stageName: e.target.value })} />
                    </td>
                    <td style={{ width: 190 }}>
                      <select value={st.channel} onChange={(e) => updateStage(idx, { channel: e.target.value })}>
                        <option value="Email Brevo">Email Brevo</option>
                        <option value="Email Brevo + Zalo ZNS">Email Brevo + Zalo ZNS</option>
                        <option value="Zalo ZNS">Zalo ZNS</option>
                        <option value="Email + ZNS + Pháp chế">Email + ZNS + Pháp chế</option>
                      </select>
                    </td>
                    <td className="center">
                      <input type="checkbox" style={{ width: 16, height: 16 }} checked={st.applyLateFee} onChange={(e) => updateStage(idx, { applyLateFee: e.target.checked })} />
                    </td>
                    <td style={{ width: 95 }}>
                      <input type="number" step="0.01" min="0" value={st.lateFeeRatePct} onChange={(e) => updateStage(idx, { lateFeeRatePct: Number(e.target.value) })} />
                    </td>
                    <td className="center">
                      <input type="checkbox" style={{ width: 16, height: 16 }} checked={st.escalateToLegal} onChange={(e) => updateStage(idx, { escalateToLegal: e.target.checked })} />
                    </td>
                    <td className="center">
                      <input type="checkbox" style={{ width: 16, height: 16 }} checked={st.isActive} onChange={(e) => updateStage(idx, { isActive: e.target.checked })} />
                    </td>
                    <td className="right">
                      <button type="button" className="btn ghost xs" disabled={draft.stages.length <= 1} onClick={() => removeStage(idx)}>Xóa</button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <div className="row" style={{ justifyContent: 'flex-end' }}>
            <button type="button" className="btn gray sm" onClick={() => { setEditing(false); setCreatingNew(false) }}>Hủy</button>
            <button type="submit" className="btn sm" disabled={saving}>{saving ? 'Đang lưu...' : creatingNew ? 'Tạo chính sách nhắc nợ' : 'Lưu cấu hình Cadence'}</button>
          </div>
        </form>
      )}
    </div>
  )
}

export function ChaseHistoryDrawer({ open, onClose, title, logs, loading, onRefresh }) {
  const [statusFilter, setStatusFilter] = useState('all')
  if (!open) return null

  const filtered = (logs || []).filter((l) => statusFilter === 'all' || l.status === statusFilter)

  return (
    <Drawer
      title={title || 'Nhật ký chạy & Gửi nhắc nợ tự động'}
      subtitle="Theo dõi từng lượt chạy OverdueReminderWorker / Thủ công, phí chậm trả & mã VietQR"
      onClose={onClose}
      footer={
        <>
          <span className="muted">Tổng {filtered.length} bản ghi nhật ký</span>
          <div className="row">
            <button type="button" className="btn ghost sm" onClick={onRefresh}>Làm mới</button>
            <button type="button" className="btn sm" onClick={onClose}>Đóng</button>
          </div>
        </>
      }
    >
      <div className="row" style={{ justifyContent: 'space-between', marginBottom: 12 }}>
        <div className="tabs" style={{ marginBottom: 0 }}>
          {[
            { key: 'all', label: 'Tất cả' },
            { key: 'Sent', label: 'Đã gửi' },
            { key: 'SkippedPaused', label: 'Tạm dừng bỏ qua' },
            { key: 'SkippedDuplicate', label: 'Bỏ qua trùng' },
          ].map((t) => (
            <button key={t.key} type="button" className={`tab-btn ${statusFilter === t.key ? 'active' : ''}`} onClick={() => setStatusFilter(t.key)}>
              {t.label}
            </button>
          ))}
        </div>
      </div>

      {loading ? (
        <VinaSkeletonTable rows={5} columns={4} />
      ) : filtered.length === 0 ? (
        <VinaEmptyState
          title="Chưa có nhật ký nhắc nợ phù hợp"
          description="Chạy xem trước hoặc thực thi đợt nhắc nợ để ghi nhận lịch sử gửi thông báo VietQR."
        />
      ) : (
        <div style={{ display: 'grid', gap: 10 }}>
          {filtered.map((l) => (
            <div key={l.id} style={{ border: '1px solid var(--border)', borderRadius: 10, padding: '10px 12px', background: '#fff' }}>
              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                <div className="row" style={{ gap: 6 }}>
                  <span className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{l.invoiceNo}</span>
                  <span className="badge secondary">{l.stageCode || fmtOffsetLabel(l.offsetDays)}</span>
                  <span className={`badge ${l.status === 'Sent' ? 'success' : l.status === 'SkippedPaused' ? 'warning' : 'secondary'}`}>
                    {l.status === 'Sent' ? 'Đã gửi' : l.status === 'SkippedPaused' ? 'Bỏ qua (Tạm dừng)' : l.status === 'SkippedDuplicate' ? 'Đã gửi 24h qua' : l.status}
                  </span>
                </div>
                <span className="muted mono" style={{ fontSize: 11 }}>{fmtDateTimeVi(l.executedAt)}</span>
              </div>
              <div style={{ fontWeight: 600, fontSize: 13 }}>{l.partnerName}</div>
              <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>{l.message}</div>
              <div className="row" style={{ justifyContent: 'space-between', marginTop: 6, fontSize: 11.5 }}>
                <span className="tnum">Gốc: <b>{fmtMoney(l.principalAmount)}</b> · Phí chậm trả: <b style={{ color: 'var(--warn)' }}>{fmtMoney(l.lateFeeAmount)}</b> · Tổng: <b style={{ color: 'var(--brand)' }}>{fmtMoney(l.totalPayableAmount)}</b></span>
                <span className="mono muted">{l.runNo} · {l.executedBy}</span>
              </div>
            </div>
          ))}
        </div>
      )}
    </Drawer>
  )
}

export function DunningSchedulesPage() {
  const nav = useNavigate()
  const [data, setData] = useState(null)
  const [policyId, setPolicyId] = useState(null)
  const [statusFilter, setStatusFilter] = useState('all')
  const [search, setSearch] = useState('')
  const [loading, setLoading] = useState(true)
  const [savingPolicy, setSavingPolicy] = useState(false)
  const [busyId, setBusyId] = useState(null)
  const [msg, setMsg] = useState(null)
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  // Preview & Execute Modal
  const [previewData, setPreviewData] = useState(null)
  const [previewBusy, setPreviewBusy] = useState(false)
  const [execBusy, setExecBusy] = useState(false)

  // Pause Modal
  const [pauseTarget, setPauseTarget] = useState(null)
  const [pauseReason, setPauseReason] = useState('')
  const [pauseUntil, setPauseUntil] = useState('')

  // History Drawer
  const [drawerOpen, setDrawerOpen] = useState(false)
  const [drawerInvoice, setDrawerInvoice] = useState(null)
  const [logs, setLogs] = useState([])
  const [logsLoading, setLogsLoading] = useState(false)

  // VietQR Preview Modal
  const [qrTarget, setQrTarget] = useState(null)

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    if (ok) {
      setTimeout(() => setMsg((prev) => (prev?.text === text ? null : prev)), 6000)
    }
  }, [])

  const loadSchedules = useCallback(async () => {
    setLoading(true)
    try {
      const r = await api.dunningSchedules({ policyId: policyId || undefined, status: statusFilter, search })
      setData(r.data)
    } catch (e) {
      flash(false, e.message || 'Không tải được lịch nhắc nợ tự động.')
    } finally {
      setLoading(false)
    }
  }, [policyId, statusFilter, search, flash])

  useEffect(() => {
    loadSchedules()
  }, [loadSchedules])

  const loadLogs = useCallback(async (invoiceId = null) => {
    setLogsLoading(true)
    try {
      const r = await api.dunningLogs({ invoiceId: invoiceId || undefined, take: 120 })
      setLogs(r.data?.items || [])
    } catch (e) {
      flash(false, e.message || 'Không tải được nhật ký gửi nhắc nợ.')
    } finally {
      setLogsLoading(false)
    }
  }, [flash])

  const handleSavePolicy = async (draft) => {
    setSavingPolicy(true)
    try {
      const r = await api.saveDunningPolicy(draft)
      setPolicyId(r.data?.id || null)
      flash(true, `Đã lưu chính sách nhắc nợ "${r.data?.policyName}".`)
      await loadSchedules()
      return true
    } catch (e) {
      flash(false, e.message || 'Lưu chính sách nhắc nợ thất bại.')
      return false
    } finally {
      setSavingPolicy(false)
    }
  }

  const handleRunPreview = async () => {
    setPreviewBusy(true)
    try {
      const r = await api.dunningRunPreview({ policyId: data?.activePolicy?.id || policyId || undefined })
      setPreviewData(r.data)
    } catch (e) {
      flash(false, e.message || 'Không chạy được bản xem trước nhắc nợ.')
    } finally {
      setPreviewBusy(false)
    }
  }

  const handleExecuteRun = async (invoiceIds = null) => {
    setExecBusy(true)
    try {
      const r = await api.dunningExecute({
        policyId: data?.activePolicy?.id || policyId || undefined,
        invoiceIds: Array.isArray(invoiceIds) && invoiceIds.length > 0 ? invoiceIds : undefined,
        applyLateFeeToInvoice: true,
      })
      setPreviewData(null)
      flash(true, r.data?.message || 'Đã thực thi đợt nhắc nợ tự động.')
      await loadSchedules()
      if (drawerOpen) await loadLogs(drawerInvoice?.invoiceId || null)
    } catch (e) {
      flash(false, e.message || 'Thực thi nhắc nợ thất bại.')
    } finally {
      setExecBusy(false)
    }
  }

  const handlePauseToggle = (inv) => {
    if (inv.isDunningPaused) {
      setBusyId(inv.invoiceId)
      api.pauseInvoiceDunning(inv.invoiceId, { paused: false })
        .then((r) => {
          flash(true, r.data?.message || `Đã kích hoạt lại nhắc nợ ${inv.invoiceNo}.`)
          loadSchedules()
        })
        .catch((e) => flash(false, e.message))
        .finally(() => setBusyId(null))
      return
    }
    setPauseTarget(inv)
    setPauseReason('Khách hàng đã cam kết lộ trình thanh toán gia hạn')
    setPauseUntil('')
  }

  const submitPause = async (e) => {
    e.preventDefault()
    if (!pauseTarget) return
    setBusyId(pauseTarget.invoiceId)
    try {
      const r = await api.pauseInvoiceDunning(pauseTarget.invoiceId, {
        paused: true,
        pausedUntil: pauseUntil || null,
        reason: pauseReason,
      })
      setPauseTarget(null)
      flash(true, r.data?.message || `Đã tạm dừng nhắc nợ ${pauseTarget.invoiceNo}.`)
      await loadSchedules()
    } catch (ex) {
      flash(false, ex.message)
    } finally {
      setBusyId(null)
    }
  }

  const openHistoryDrawer = (inv = null) => {
    setDrawerInvoice(inv)
    setDrawerOpen(true)
    loadLogs(inv?.invoiceId || null)
  }

  const invoices = data?.invoices || []
  const paged = useMemo(() => paginateClient(invoices, page, pageSize), [invoices, page, pageSize])

  const exportTable = (kind) => api.exportCurrentTable(
    kind,
    'Lịch Nhắc nợ Tự động & Phí Chậm trả Công nợ AR 131',
    ['Số HĐ', 'Đối tác', 'Hạn TT', 'Chênh lệch (ngày)', 'Mốc Cadence', 'Còn nợ', 'Phí chậm trả', 'Tổng phải thu', 'Trạng thái nhắc'],
    invoices.map((r) => [
      r.invoiceNo,
      r.partnerName,
      fmtDate(r.dueDate),
      r.daysOffset,
      r.matchedStageName || 'Chưa đến mốc',
      Number(r.remainingAmount || 0),
      Number(r.lateFeeAmount || 0),
      Number(r.totalPayableAmount || 0),
      r.isDunningPaused ? 'Đang tạm dừng' : 'Đang kích hoạt',
    ]),
    'lich-nhac-no-tu-dong-cadence'
  )

  useVinaPageExport({
    title: 'Lịch Nhắc nợ Tự động & Quá hạn (T-3 → T+30)',
    onExportExcel: () => exportTable('xlsx'),
    onExportPdf: () => exportTable('pdf'),
  }, [invoices])

  const kpiItems = useMemo(() => [
    {
      key: 'overdue',
      label: 'Công nợ quá hạn theo dõi',
      value: fmtMoney(data?.totalOverdueAmount || 0),
      subtext: `${data?.overdueCount || 0} / ${data?.totalOpenInvoices || 0} hóa đơn đang mở`,
      tone: 'danger',
      active: statusFilter === 'overdue',
      onClick: () => setStatusFilter(statusFilter === 'overdue' ? 'all' : 'overdue'),
    },
    {
      key: 'latefee',
      label: 'Lãi chậm trả dự kiến',
      value: fmtMoney(data?.totalLateFeeProjected || 0),
      subtext: `Ân hạn ${data?.activePolicy?.gracePeriodDays ?? 3} ngày · ${data?.activePolicy?.dailyLateFeeRatePct ?? 0.05}%/ngày`,
      tone: 'warn',
    },
    {
      key: 'paused',
      label: 'Hóa đơn tạm dừng nhắc nợ',
      value: `${data?.pausedCount || 0} hóa đơn`,
      subtext: 'Không gửi tự động khi đang gia hạn',
      tone: 'brand',
      active: statusFilter === 'paused',
      onClick: () => setStatusFilter(statusFilter === 'paused' ? 'all' : 'paused'),
    },
    {
      key: 'runs',
      label: 'Đợt chạy & Thông báo đã gửi',
      value: `${data?.totalLogsSent || 0} lượt`,
      subtext: `${data?.totalRuns || 0} đợt DunningRun đã ghi nhận`,
      tone: 'success',
      onClick: () => openHistoryDrawer(null),
    },
  ], [data, statusFilter])

  return (
    <div style={{ width: '100%', maxWidth: '100%', minWidth: 0 }}>
      {msg && <Flash msg={msg} onClose={() => setMsg(null)} />}

      <VinaKpiStrip items={kpiItems} loading={loading && !data} />

      <DunningCadenceEditor
        policy={data?.activePolicy}
        policies={data?.policies || []}
        onSelectPolicy={(id) => setPolicyId(id)}
        onSavePolicy={handleSavePolicy}
        saving={savingPolicy}
      />

      <VinaListToolbar
        searchValue={search}
        onSearchChange={(v) => { setSearch(v); setPage(1) }}
        searchPlaceholder="Tìm số hóa đơn, tên khách hàng, mã đối tác, mốc giai đoạn..."
        filters={[
          { key: 'all', label: 'Tất cả HĐ mở', active: statusFilter === 'all', count: data?.totalOpenInvoices || 0, onClick: () => { setStatusFilter('all'); setPage(1) } },
          { key: 'overdue', label: 'Đang quá hạn', active: statusFilter === 'overdue', count: data?.overdueCount || 0, onClick: () => { setStatusFilter('overdue'); setPage(1) } },
          { key: 'active', label: 'Đang bật nhắc', active: statusFilter === 'active', onClick: () => { setStatusFilter('active'); setPage(1) } },
          { key: 'paused', label: 'Tạm dừng', active: statusFilter === 'paused', count: data?.pausedCount || 0, onClick: () => { setStatusFilter('paused'); setPage(1) } },
        ]}
        extra={
          <div className="row" style={{ gap: 6 }}>
            <button type="button" className="btn ghost sm" onClick={() => openHistoryDrawer(null)}>Nhật ký gửi</button>
            <button type="button" className="btn ghost sm" disabled={previewBusy} onClick={handleRunPreview}>
              {previewBusy ? 'Đang tính...' : 'Xem trước (Dry-Run)'}
            </button>
          </div>
        }
        primaryAction={{
          label: execBusy ? 'Đang thực thi...' : 'Chạy nhắc nợ ngay',
          onClick: () => handleExecuteRun(null),
        }}
      />

      <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
        {loading && !data ? (
          <div style={{ padding: 16 }}><VinaSkeletonTable rows={6} columns={7} /></div>
        ) : paged.slice.length === 0 ? (
          <div style={{ padding: 24 }}>
            <VinaEmptyState
              title="Không có hóa đơn công nợ phù hợp bộ lọc"
              description="Thử đặt lại bộ lọc hoặc lập hóa đơn AR mới để đưa vào luồng nhắc nợ tự động."
              action={{ label: 'Đặt lại bộ lọc', onClick: () => { setStatusFilter('all'); setSearch('') } }}
            />
          </div>
        ) : (
          <>
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table>
                <thead>
                  <tr>
                    <th>Hóa đơn &amp; Đối tác</th>
                    <th>Hạn TT / Tuổi nợ</th>
                    <th>Mốc Cadence</th>
                    <th className="right">Còn phải thu</th>
                    <th className="right">Phí chậm trả</th>
                    <th className="right">Tổng thanh toán</th>
                    <th>Trạng thái nhắc</th>
                    <th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {paged.slice.map((r) => (
                    <tr key={r.invoiceId}>
                      <td>
                        <div className="row" style={{ gap: 6 }}>
                          <button
                            type="button"
                            className="btn ghost xs mono"
                            style={{ fontWeight: 700, color: 'var(--brand)' }}
                            onClick={() => nav(`/ar-ap/${r.invoiceId}`)}
                          >
                            {r.invoiceNo}
                          </button>
                          <span className="muted mono" style={{ fontSize: 11 }}>{r.partnerCode}</span>
                        </div>
                        <div style={{ fontWeight: 600, marginTop: 2 }}>{r.partnerName}</div>
                      </td>
                      <td>
                        <div>Hạn: {fmtDate(r.dueDate)}</div>
                        <div className="muted" style={{ fontSize: 11.5 }}>
                          {r.daysOverdue > 0
                            ? <span style={{ color: 'var(--err)', fontWeight: 700 }}>Quá hạn {r.daysOverdue} ngày</span>
                            : <span>Còn {Math.abs(r.daysOffset)} ngày</span>}
                        </div>
                      </td>
                      <td>
                        {r.matchedStageName ? (
                          <>
                            <span className={`badge ${stageTone(r.daysOffset, r.matchedStageCode === 'T_PLUS_30')}`}>
                              {r.matchedStageCode}
                            </span>
                            <div className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>{r.matchedStageName}</div>
                          </>
                        ) : (
                          <span className="badge secondary">Chưa vào mốc T-3</span>
                        )}
                      </td>
                      <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(r.remainingAmount)}</td>
                      <td className="right tnum" style={{ color: r.lateFeeAmount > 0 ? 'var(--warn)' : 'var(--text-muted)', fontWeight: r.lateFeeAmount > 0 ? 700 : 400 }}>
                        {fmtMoney(r.lateFeeAmount)}
                      </td>
                      <td className="right tnum" style={{ fontWeight: 800, color: 'var(--brand)' }}>{fmtMoney(r.totalPayableAmount)}</td>
                      <td>
                        {r.isDunningPaused ? (
                          <div>
                            <span className="badge warning">Tạm dừng nhắc</span>
                            {r.dunningPausedUntil && <div className="muted" style={{ fontSize: 11 }}>Đến {fmtDate(r.dunningPausedUntil)}</div>}
                          </div>
                        ) : (
                          <div>
                            <span className="badge success">Đang theo dõi</span>
                            <div className="muted" style={{ fontSize: 11 }}>{r.reminderCount} lượt đã gửi</div>
                          </div>
                        )}
                      </td>
                      <td className="right">
                        <div className="row" style={{ justifyContent: 'flex-end', gap: 6, flexWrap: 'nowrap' }}>
                          {r.vietQrUrl && (
                            <button type="button" className="btn ghost xs" onClick={() => setQrTarget(r)}>VietQR</button>
                          )}
                          <PauseDunningToggle invoice={r} busy={busyId === r.invoiceId} onToggle={handlePauseToggle} />
                          <button type="button" className="btn gray xs" onClick={() => openHistoryDrawer(r)}>Lịch sử</button>
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <PaginationBar
              page={paged.safePage}
              pageSize={pageSize}
              total={paged.total}
              onPage={setPage}
              onPageSize={(s) => { setPageSize(s); setPage(1) }}
            />
          </>
        )}
      </div>

      {/* Dry-run Preview Modal */}
      {previewData && (
        <Modal
          title={`Xem trước Đợt Nhắc nợ (Dry-Run) — ${previewData.policyName}`}
          wide
          onClose={() => setPreviewData(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setPreviewData(null)}>Đóng</button>
              <button
                type="button"
                className="btn sm"
                disabled={execBusy || previewData.eligibleCount === 0}
                onClick={() => handleExecuteRun(null)}
              >
                {execBusy ? 'Đang gửi...' : `Thực thi gửi ${previewData.eligibleCount} hóa đơn hợp lệ`}
              </button>
            </>
          }
        >
          <div className="dl">
            <div className="dl-item"><span className="k">Đủ điều kiện gửi</span><span className="v" style={{ color: 'var(--brand)' }}>{previewData.eligibleCount} hóa đơn</span></div>
            <div className="dl-item"><span className="k">Tạm dừng (bỏ qua)</span><span className="v" style={{ color: 'var(--warn)' }}>{previewData.skippedPausedCount} hóa đơn</span></div>
            <div className="dl-item"><span className="k">Nợ quá hạn</span><span className="v tnum">{fmtMoney(previewData.totalOverdueAmount)}</span></div>
            <div className="dl-item"><span className="k">Phí chậm trả tính toán</span><span className="v tnum" style={{ color: 'var(--warn)' }}>{fmtMoney(previewData.totalLateFeeAmount)}</span></div>
          </div>

          <div className="table-wrap" style={{ maxHeight: 340 }}>
            <table>
              <thead>
                <tr>
                  <th>Hóa đơn</th>
                  <th>Đối tác</th>
                  <th>Mốc giai đoạn</th>
                  <th>Kênh</th>
                  <th className="right">Gốc</th>
                  <th className="right">Phí chậm trả</th>
                  <th>Kết quả dự kiến</th>
                </tr>
              </thead>
              <tbody>
                {(previewData.items || []).map((it) => (
                  <tr key={it.invoiceId}>
                    <td className="mono" style={{ fontWeight: 700 }}>{it.invoiceNo}</td>
                    <td>{it.partnerName}</td>
                    <td><span className="badge info">{it.stageCode}</span></td>
                    <td>{it.channel}</td>
                    <td className="right tnum">{fmtMoney(it.principalAmount)}</td>
                    <td className="right tnum">{fmtMoney(it.lateFeeAmount)}</td>
                    <td>
                      <span className={`badge ${it.actionStatus === 'Ready' ? 'success' : it.actionStatus === 'SkippedPaused' ? 'warning' : 'secondary'}`}>
                        {it.actionStatus === 'Ready' ? 'Sẵn sàng gửi' : it.actionStatus === 'SkippedPaused' ? 'Bỏ qua (Tạm dừng)' : 'Đã gửi 24h qua'}
                      </span>
                    </td>
                  </tr>
                ))}
                {(previewData.items || []).length === 0 && (
                  <tr><td colSpan={7} className="muted center" style={{ padding: 20 }}>Không có hóa đơn nào nằm trong mốc T-3 trở lên ở thời điểm hiện tại.</td></tr>
                )}
              </tbody>
            </table>
          </div>
        </Modal>
      )}

      {/* Pause Dunning Modal */}
      {pauseTarget && (
        <Modal
          title={`Tạm dừng nhắc nợ — ${pauseTarget.invoiceNo}`}
          small
          onClose={() => setPauseTarget(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setPauseTarget(null)}>Hủy</button>
              <button type="submit" form="pause-dunning-form" className="btn warning sm" disabled={busyId === pauseTarget.invoiceId}>
                Xác nhận Tạm dừng
              </button>
            </>
          }
        >
          <form id="pause-dunning-form" onSubmit={submitPause} style={{ display: 'grid', gap: 12 }}>
            <div className="muted">Khách hàng: <b>{pauseTarget.partnerName}</b> · Còn nợ: <b>{fmtMoney(pauseTarget.remainingAmount)}</b></div>
            <div>
              <label>Tạm dừng đến ngày (để trống = vô thời hạn cho đến khi mở lại)</label>
              <input type="date" value={pauseUntil} onChange={(e) => setPauseUntil(e.target.value)} />
            </div>
            <div>
              <label>Lý do tạm dừng nhắc nợ *</label>
              <textarea required rows={3} value={pauseReason} onChange={(e) => setPauseReason(e.target.value)} />
            </div>
          </form>
        </Modal>
      )}

      {/* VietQR Modal */}
      {qrTarget && (
        <Modal
          title={`Mã VietQR & Lãi chậm trả — ${qrTarget.invoiceNo}`}
          wide
          onClose={() => setQrTarget(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setQrTarget(null)}>Đóng</button>
              <button
                type="button"
                className="btn sm"
                disabled={execBusy || qrTarget.isDunningPaused}
                onClick={() => { handleExecuteRun([qrTarget.invoiceId]); setQrTarget(null) }}
              >
                Gửi nhắc nợ kèm VietQR này
              </button>
            </>
          }
        >
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 16 }}>
            <div style={{ textAlign: 'center', padding: 14, background: '#f0fdf4', borderRadius: 12, border: '1px solid var(--brand-border)' }}>
              <img src={qrTarget.vietQrUrl} alt={`VietQR ${qrTarget.invoiceNo}`} style={{ width: '100%', maxWidth: 220, borderRadius: 8, background: '#fff', padding: 6 }} />
              <div className="mono muted" style={{ fontSize: 11, wordBreak: 'break-all', marginTop: 8 }}>{qrTarget.vietQrUrl}</div>
            </div>
            <div className="dl" style={{ alignContent: 'start' }}>
              <div className="dl-item"><span className="k">Đối tác</span><span className="v">{qrTarget.partnerName}</span></div>
              <div className="dl-item"><span className="k">Nợ gốc còn lại</span><span className="v tnum">{fmtMoney(qrTarget.remainingAmount)}</span></div>
              <div className="dl-item"><span className="k">Phí chậm trả</span><span className="v tnum" style={{ color: 'var(--warn)' }}>{fmtMoney(qrTarget.lateFeeAmount)}</span></div>
              <div className="dl-item"><span className="k">Tổng cần chuyển</span><span className="v tnum" style={{ color: 'var(--brand)', fontWeight: 800 }}>{fmtMoney(qrTarget.totalPayableAmount)}</span></div>
            </div>
          </div>
        </Modal>
      )}

      <ChaseHistoryDrawer
        open={drawerOpen}
        onClose={() => setDrawerOpen(false)}
        title={drawerInvoice ? `Lịch sử nhắc nợ — ${drawerInvoice.invoiceNo}` : 'Nhật ký chạy & Gửi nhắc nợ tự động'}
        logs={logs}
        loading={logsLoading}
        onRefresh={() => loadLogs(drawerInvoice?.invoiceId || null)}
      />
    </div>
  )
}

export default DunningSchedulesPage
