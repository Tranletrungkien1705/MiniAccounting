/**
 * Vat01CrossCheckPage.jsx — Đối soát Tự động Tờ khai 01/GTGT (Sổ 133/3331 ↔ Cổng HĐĐT CQT)
 * + Cảnh báo MST Bỏ trốn Rủi ro cao + Xuất XML chuẩn HTKK/eTax.
 * Sử dụng đầy đủ các khối dùng chung @vinacore/ui-kit:
 * VinaKpiStrip, VinaListToolbar, VinaSavedViewsBar, VinaFloatingBulkBar, VinaAuditDiffDrawer.
 */
import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { api, fmtDate, fmtMoney } from '../api'
import { Flash, Modal } from '../components/UiKit'
import { useVinaPageExportContext } from '../vinacore-ui/components/VinaPageExportContext'
import {
  VinaAuditDiffDrawer,
  VinaEmptyState,
  VinaFloatingBulkBar,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSavedViewsBar,
  VinaSkeletonTable,
} from '../vinacore-ui/index.js'

const AUDIT_FIELD_LABELS = {
  invoiceNo: 'Ký hiệu & Số hóa đơn',
  partnerTaxCode: 'Mã số thuế đối tác',
  ledgerVatAmount: 'Thuế GTGT trên sổ kế toán',
  cqtVatAmount: 'Thuế GTGT trên Cổng HĐĐT CQT',
  varianceAmount: 'Chênh lệch Sổ ↔ CQT',
  matchStatus: 'Trạng thái khớp số liệu',
  riskStatus: 'Phân loại rủi ro MST',
  deductionStatus: 'Trạng thái khấu trừ 01/GTGT',
  excludedFromDeduction: 'Đã loại khỏi khấu trừ [25]',
  excludedReason: 'Lý do loại khấu trừ',
  deductibleVat: 'Thuế GTGT được khấu trừ',
}

function fmtDateTimeVi(s) {
  if (!s) return '—'
  const d = new Date(s)
  return Number.isNaN(d.getTime()) ? String(s) : d.toLocaleString('vi-VN')
}

function riskBadgeClass(status) {
  if (status === 'Absconded') return 'danger'
  if (status === 'Stopped') return 'danger'
  if (status === 'HighRisk') return 'warning'
  return 'success'
}

function riskShortLabel(status) {
  if (status === 'Absconded') return 'MST Bỏ trốn'
  if (status === 'Stopped') return 'Ngừng / Đóng MST'
  if (status === 'HighRisk') return 'MST Rủi ro cao'
  return 'Đang hoạt động'
}

function matchBadgeMeta(status) {
  if (status === 'Matched') return { cls: 'success', label: 'Khớp Sổ ↔ CQT' }
  if (status === 'MissingOnCqt') return { cls: 'danger', label: 'Thiếu trên Cổng CQT' }
  if (status === 'MissingOnLedger') return { cls: 'warning', label: 'Thiếu trên Sổ kế toán' }
  return { cls: 'warning', label: 'Chênh lệch Sổ ↔ CQT' }
}

function isRisky(status) {
  return status === 'Absconded' || status === 'Stopped' || status === 'HighRisk'
}

export function Vat01CrossCheckPage() {
  const { setExportConfig } = useVinaPageExportContext()
  const [period, setPeriod] = useState('2026-12')
  const [periods, setPeriods] = useState(['2026-12', '2026-11'])
  const [viewMode, setViewMode] = useState('items') // 'items' | 'watchlist' | 'runs'

  const [summary, setSummary] = useState(null)
  const [items, setItems] = useState([])
  const [loading, setLoading] = useState(true)
  const [reconciling, setReconciling] = useState(false)
  const [exportingXml, setExportingXml] = useState(false)
  const [busyId, setBusyId] = useState('')
  const [batchBusy, setBatchBusy] = useState(false)
  const [msg, setMsg] = useState(null)

  // Filters & Saved Views
  const [search, setSearch] = useState('')
  const [directionFilter, setDirectionFilter] = useState('all') // 'all' | 'input' | 'output'
  const [riskOnly, setRiskOnly] = useState(false)
  const [statusFilter, setStatusFilter] = useState('all') // 'all' | 'Variance' | 'Absconded' | 'Excluded'

  // Pagination
  const [pageSize, setPageSize] = useState(15)
  const [page, setPage] = useState(1)

  // Multi-select for VinaFloatingBulkBar
  const [selectedIds, setSelectedIds] = useState([])

  // Audit Diff Drawer
  const [auditTarget, setAuditTarget] = useState(null)

  // Exclude Reason Modal (single)
  const [excludeModal, setExcludeModal] = useState(null)
  const [excludeReason, setExcludeReason] = useState('')

  // XML Preview Modal
  const [xmlPreview, setXmlPreview] = useState(null)

  const flash = useCallback((ok, text) => {
    setMsg({ ok, text })
    if (ok) {
      setTimeout(() => setMsg((prev) => (prev?.text === text ? null : prev)), 6500)
    }
  }, [])

  const loadData = useCallback(async (targetPeriod = period) => {
    setLoading(true)
    try {
      const [sumRes, itemsRes] = await Promise.all([
        api.vatCrossCheckSummary({ period: targetPeriod }),
        api.vatCrossCheckItems({ period: targetPeriod }),
      ])
      const sumData = sumRes?.data || {}
      const listData = itemsRes?.data || {}
      setSummary(sumData)
      if (Array.isArray(sumData.periods) && sumData.periods.length > 0) {
        setPeriods(sumData.periods)
      }
      setItems(Array.isArray(listData.items) ? listData.items : [])
    } catch (e) {
      flash(false, `Không tải được dữ liệu đối soát 01/GTGT: ${e.message}`)
    } finally {
      setLoading(false)
    }
  }, [period, flash])

  useEffect(() => {
    loadData(period)
  }, [period, loadData])

  const watchlist = useMemo(() => (Array.isArray(summary?.watchlist) ? summary.watchlist : []), [summary])
  const recentRuns = useMemo(() => (Array.isArray(summary?.recentRuns) ? summary.recentRuns : []), [summary])
  const latestRun = summary?.latestRun || null
  const kpi = summary?.kpi || null
  const taxLines = summary?.taxLines || null

  const filteredItems = useMemo(() => {
    const q = search.trim().toLowerCase()
    return items.filter((it) => {
      if (directionFilter !== 'all' && it.direction !== directionFilter) return false
      if (riskOnly && !isRisky(it.riskStatus)) return false
      if (statusFilter === 'Variance' && it.matchStatus === 'Matched') return false
      if (statusFilter === 'Absconded' && it.riskStatus !== 'Absconded') return false
      if (statusFilter === 'Excluded' && !it.excludedFromDeduction) return false
      if (q) {
        const hay = `${it.partnerName} ${it.partnerTaxCode} ${it.invoiceSerial} ${it.invoiceNo} ${it.accountCode} ${it.riskLabel} ${it.riskNoticeRef}`.toLowerCase()
        if (!hay.includes(q)) return false
      }
      return true
    })
  }, [items, search, directionFilter, riskOnly, statusFilter])

  const filteredWatchlist = useMemo(() => {
    const q = search.trim().toLowerCase()
    if (!q) return watchlist
    return watchlist.filter((w) =>
      `${w.taxCode} ${w.companyName} ${w.taxAuthority} ${w.riskLabel} ${w.noticeNo} ${w.reason}`.toLowerCase().includes(q)
    )
  }, [watchlist, search])

  const totalPages = Math.max(1, Math.ceil(filteredItems.length / pageSize))
  const safePage = Math.min(page, totalPages)
  const pagedItems = useMemo(
    () => filteredItems.slice((safePage - 1) * pageSize, safePage * pageSize),
    [filteredItems, safePage, pageSize]
  )

  useEffect(() => {
    setPage(1)
  }, [search, directionFilter, riskOnly, statusFilter, period, pageSize])

  useEffect(() => {
    const visible = new Set(filteredItems.map((x) => x.id))
    setSelectedIds((prev) => prev.filter((id) => visible.has(id)))
  }, [filteredItems])

  // Wire global subbar Excel & PDF exports
  useEffect(() => {
    const exportCols = [
      'Kỳ', 'Chiều', 'TK', 'Ký hiệu - Số HĐ', 'Ngày HĐ', 'MST Đối tác',
      'Tên Đối tác', 'VAT Sổ', 'VAT CQT', 'Chênh lệch', 'Trạng thái MST', 'Khấu trừ 01/GTGT'
    ]
    const buildRows = () =>
      filteredItems.map((it) => [
        it.period,
        it.direction === 'input' ? 'Mua vào (133)' : 'Bán ra (3331)',
        it.accountCode,
        `${it.invoiceSerial}-${it.invoiceNo}`,
        it.invoiceDate,
        it.partnerTaxCode,
        it.partnerName,
        String(Math.round(Number(it.ledgerVatAmount || 0))),
        String(Math.round(Number(it.cqtVatAmount || 0))),
        String(Math.round(Number(it.varianceAmount || 0))),
        it.riskLabel,
        it.excludedFromDeduction ? 'Đã loại khỏi [25]' : it.deductionStatus === 'RiskWarning' ? 'Cảnh báo rủi ro' : 'Đủ điều kiện',
      ])

    setExportConfig({
      title: `Đối soát 01/GTGT & MST Rủi ro (${period})`,
      onExportExcel: () =>
        api.exportCurrentTable('xlsx', `Đối soát 01/GTGT kỳ ${period}`, exportCols, buildRows(), `doi-soat-01gtgt-${period}`),
      onExportPdf: () =>
        api.exportCurrentTable('pdf', `Đối soát 01/GTGT & MST Rủi ro kỳ ${period}`, exportCols, buildRows(), `doi-soat-01gtgt-${period}`),
    })
  }, [filteredItems, period, setExportConfig])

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

  const handleRunReconcile = async () => {
    setReconciling(true)
    try {
      const res = await api.vatCrossCheckReconcile({ period })
      const payload = res?.data || {}
      flash(true, payload.message || `Đã hoàn tất chạy đối soát 3 chiều Sổ ↔ CQT ↔ MST kỳ ${period}.`)
      await loadData(period)
    } catch (e) {
      flash(false, `Chạy đối soát 3 chiều thất bại: ${e.message}`)
    } finally {
      setReconciling(false)
    }
  }

  const handleExportXml = async () => {
    setExportingXml(true)
    try {
      await api.vatCrossCheckExportHtkkXml({ period })
      flash(true, `Đã tải xuống XML Tờ khai 01/GTGT chuẩn HTKK/eTax kỳ ${period}.`)
    } catch (e) {
      flash(false, `Xuất XML HTKK thất bại: ${e.message}`)
    } finally {
      setExportingXml(false)
    }
  }

  const handlePreviewXml = async () => {
    setExportingXml(true)
    try {
      const { blob, filename } = await api.vatCrossCheckFetchHtkkXmlBlob({ period })
      const text = await blob.text()
      setXmlPreview({ filename: filename || `ToKhai_01GTGT_HTKK_${period}.xml`, text })
    } catch (e) {
      flash(false, `Không xem trước được XML HTKK: ${e.message}`)
    } finally {
      setExportingXml(false)
    }
  }

  const openExcludeModal = (item) => {
    setExcludeModal(item)
    setExcludeReason(
      item.excludedReason ||
      `Loại khấu trừ thuế GTGT đầu vào TK ${item.accountCode} do MST ${item.partnerTaxCode} thuộc diện [${item.riskLabel}] (${item.riskNoticeRef}).`
    )
  }

  const handleExcludeOrRestore = async (item, { restore = false, reason = '' } = {}) => {
    setBusyId(item.id)
    try {
      const res = await api.vatCrossCheckExcludeRisk(item.id, { restore, reason })
      const payload = res?.data || {}
      setExcludeModal(null)
      flash(true, payload.message || (restore ? 'Đã khôi phục quyền khấu trừ hóa đơn.' : 'Đã loại hóa đơn rủi ro khỏi khấu trừ 01/GTGT.'))
      await loadData(period)
    } catch (e) {
      flash(false, `Cập nhật trạng thái khấu trừ thất bại: ${e.message}`)
    } finally {
      setBusyId('')
    }
  }

  const handleBatchExclude = async (idsToUse = selectedIds) => {
    if (!idsToUse || idsToUse.length === 0) return
    setBatchBusy(true)
    try {
      const res = await api.vatCrossCheckBatchExclude({
        ids: idsToUse,
        period,
        reason: 'Loại hàng loạt hóa đơn MST bỏ trốn / rủi ro cao khỏi chỉ tiêu [25] Tờ khai 01/GTGT.',
      })
      const payload = res?.data || {}
      flash(true, payload.message || `Đã loại khỏi khấu trừ ${payload.processedCount} hóa đơn rủi ro.`)
      setSelectedIds([])
      await loadData(period)
    } catch (e) {
      flash(false, `Loại khấu trừ hàng loạt thất bại: ${e.message}`)
    } finally {
      setBatchBusy(false)
    }
  }

  const openAudit = (item) => {
    setAuditTarget({
      title: `Nhật ký kiểm toán đối soát — ${item.invoiceSerial}-${item.invoiceNo}`,
      subtitle: `${item.partnerName} (MST ${item.partnerTaxCode} · TK ${item.accountCode})`,
      entries: item.auditHistory || [],
    })
  }

  const kpiItems = useMemo(() => {
    const inputLedgerVat = kpi?.inputLedgerVat ?? 0
    const inputDeductibleVat = kpi?.inputDeductibleVat ?? 0
    const outputLedgerVat = kpi?.outputLedgerVat ?? 0
    const totalVarianceVat = kpi?.totalVarianceVat ?? 0
    const varianceCount = kpi?.varianceCount ?? 0
    const riskyInvoiceCount = kpi?.riskyInvoiceCount ?? 0
    const abscondedInvoiceCount = kpi?.abscondedInvoiceCount ?? 0
    const riskyDeductionVatAtRisk = kpi?.riskyDeductionVatAtRisk ?? 0
    const excludedCount = kpi?.excludedCount ?? 0

    return [
      {
        key: 'input133',
        label: 'Thuế GTGT Đầu vào (TK 133)',
        value: fmtMoney(inputLedgerVat),
        subtext: `Được khấu trừ [25]: ${fmtMoney(inputDeductibleVat)} (${kpi?.inputCount ?? 0} HĐ)`,
        tone: 'brand',
        active: directionFilter === 'input' && !riskOnly && statusFilter === 'all',
        onClick: () => {
          setViewMode('items')
          setDirectionFilter(directionFilter === 'input' ? 'all' : 'input')
          setRiskOnly(false)
          setStatusFilter('all')
        },
      },
      {
        key: 'output3331',
        label: 'Thuế GTGT Đầu ra (TK 3331)',
        value: fmtMoney(outputLedgerVat),
        subtext: `Phải nộp [40]: ${fmtMoney(kpi?.vatPayableCt40 ?? 0)} (${kpi?.outputCount ?? 0} HĐ)`,
        tone: 'success',
        active: directionFilter === 'output' && !riskOnly && statusFilter === 'all',
        onClick: () => {
          setViewMode('items')
          setDirectionFilter(directionFilter === 'output' ? 'all' : 'output')
          setRiskOnly(false)
          setStatusFilter('all')
        },
      },
      {
        key: 'variance',
        label: 'Chênh lệch Sổ ↔ Cổng CQT',
        value: fmtMoney(totalVarianceVat),
        subtext: `${varianceCount} hóa đơn lệch / thiếu trên CQT`,
        tone: varianceCount > 0 ? 'warn' : 'success',
        active: statusFilter === 'Variance',
        onClick: () => {
          setViewMode('items')
          setStatusFilter(statusFilter === 'Variance' ? 'all' : 'Variance')
          setRiskOnly(false)
        },
      },
      {
        key: 'risk',
        label: 'HĐ MST Rủi ro / Bỏ trốn (Nguy cơ loại)',
        value: fmtMoney(riskyDeductionVatAtRisk),
        subtext: `${riskyInvoiceCount} HĐ rủi ro (${abscondedInvoiceCount} bỏ trốn · ${excludedCount} đã loại)`,
        tone: riskyDeductionVatAtRisk > 0 ? 'danger' : 'success',
        active: riskOnly,
        onClick: () => {
          setViewMode('items')
          setRiskOnly(!riskOnly)
          setStatusFilter('all')
        },
      },
    ]
  }, [kpi, directionFilter, riskOnly, statusFilter])

  const defaultSavedViews = useMemo(() => [
    {
      id: 'risk_all',
      name: 'MST Bỏ trốn & Rủi ro cao',
      filters: { direction: 'all', riskOnly: true, status: 'all' },
      count: items.filter((x) => isRisky(x.riskStatus)).length,
    },
    {
      id: 'absconded',
      name: 'Bỏ địa chỉ kinh doanh (Bỏ trốn)',
      filters: { direction: 'all', riskOnly: false, status: 'Absconded' },
      count: items.filter((x) => x.riskStatus === 'Absconded').length,
    },
    {
      id: 'variance',
      name: 'Chênh lệch Sổ ↔ CQT',
      filters: { direction: 'all', riskOnly: false, status: 'Variance' },
      count: items.filter((x) => x.matchStatus !== 'Matched').length,
    },
    {
      id: 'dir_input',
      name: 'HĐ Mua vào (TK 133)',
      filters: { direction: 'input', riskOnly: false, status: 'all' },
      count: items.filter((x) => x.direction === 'input').length,
    },
    {
      id: 'dir_output',
      name: 'HĐ Bán ra (TK 3331)',
      filters: { direction: 'output', riskOnly: false, status: 'all' },
      count: items.filter((x) => x.direction === 'output').length,
    },
    {
      id: 'excluded',
      name: 'Đã loại khấu trừ [25]',
      filters: { direction: 'all', riskOnly: false, status: 'Excluded' },
      count: items.filter((x) => x.excludedFromDeduction).length,
    },
  ], [items])

  const currentFilters = useMemo(
    () => ({ direction: directionFilter, riskOnly, status: statusFilter, search }),
    [directionFilter, riskOnly, statusFilter, search]
  )

  const handleApplyView = (f) => {
    setViewMode('items')
    setDirectionFilter(f?.direction || 'all')
    setRiskOnly(Boolean(f?.riskOnly))
    setStatusFilter(f?.status || 'all')
    setSearch(f?.search || '')
  }

  const handleResetFilters = () => {
    setDirectionFilter('all')
    setRiskOnly(false)
    setStatusFilter('all')
    setSearch('')
  }

  return (
    <div style={{ width: '100%', maxWidth: '100%', minWidth: 0 }}>
      {msg && <Flash msg={msg} onClose={() => setMsg(null)} />}

      {/* Header Action Banner: Period selector + Prominent 3-Way Reconcile + 1-Click HTKK XML Export */}
      <div
        className="card"
        style={{
          padding: '14px 16px',
          marginBottom: 14,
          display: 'flex',
          flexWrap: 'wrap',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 12,
          background: 'linear-gradient(135deg, #f0fdf4 0%, #ffffff 60%, #eff6ff 100%)',
          borderColor: 'var(--brand-border)',
        }}
      >
        <div style={{ minWidth: 0 }}>
          <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
            <span className="badge primary">Mẫu 01/GTGT · TT80/2021</span>
            <span className="badge info">Đối soát 3 chiều: Sổ 133/3331 ↔ HĐĐT CQT ↔ MST Rủi ro</span>
            {latestRun && (
              <span className="badge success mono" title={`SHA-256: ${latestRun.sha256Hash}`}>
                SHA-256: {latestRun.sha256Hash.slice(0, 12)}…
              </span>
            )}
          </div>
          <div style={{ fontWeight: 700, fontSize: 15.5, marginTop: 6, color: 'var(--text)' }}>
            Đối soát Tự động Tờ khai 01/GTGT &amp; Cảnh báo Hóa đơn MST Bỏ trốn
          </div>
          <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
            {latestRun
              ? `Phiên đối soát gần nhất: ${fmtDateTimeVi(latestRun.executedAtUtc)} bởi ${latestRun.actor} · ${latestRun.note}`
              : 'Nhấn "Chạy Đối soát 3 chiều Sổ ↔ CQT ↔ MST" để đối chiếu thời gian thực và niêm phong dấu vân tay SHA-256.'}
          </div>
        </div>

        <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
          <select
            aria-label="Chọn kỳ kê khai 01/GTGT"
            value={period}
            onChange={(e) => setPeriod(e.target.value)}
            style={{ width: 'auto', minWidth: 130, fontWeight: 600 }}
          >
            {periods.map((p) => (
              <option key={p} value={p}>Kỳ {p}</option>
            ))}
            <option value="all">Tất cả kỳ</option>
          </select>

          <button
            type="button"
            className="btn"
            disabled={reconciling || loading}
            onClick={handleRunReconcile}
          >
            {reconciling ? 'Đang chạy đối soát 3 chiều...' : 'Chạy Đối soát 3 chiều Sổ ↔ CQT ↔ MST'}
          </button>

          <button
            type="button"
            className="btn ghost"
            disabled={exportingXml || loading}
            onClick={handleExportXml}
            style={{ fontWeight: 700, borderColor: 'var(--brand)', color: 'var(--brand)' }}
          >
            {exportingXml ? 'Đang tạo XML...' : '⬇ Xuất XML HTKK (01/GTGT)'}
          </button>

          <button
            type="button"
            className="btn gray sm"
            disabled={exportingXml || loading}
            onClick={handlePreviewXml}
            title="Xem trước nội dung thẻ XML chuẩn HTKK/eTax trước khi nộp"
          >
            Xem XML
          </button>
        </div>
      </div>

      {/* 1. VinaKpiStrip */}
      <VinaKpiStrip items={kpiItems} loading={loading} />

      {/* Live 01/GTGT Tax Lines Strip ([23], [24], [25], [34], [35], [40] / [43]) */}
      {taxLines && (
        <div
          className="card"
          style={{
            padding: '12px 16px',
            marginBottom: 14,
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fit, minmax(150px, 1fr))',
            gap: 10,
          }}
        >
          {[
            { code: '[23]', label: 'Giá trị HHDV mua vào', val: taxLines.ct23, tone: 'var(--text)' },
            { code: '[24]', label: 'Thuế GTGT mua vào (133)', val: taxLines.ct24, tone: 'var(--text)' },
            { code: '[25]', label: 'Thuế GTGT được khấu trừ', val: taxLines.ct25, tone: 'var(--brand)' },
            { code: '[34]', label: 'Doanh thu bán ra chịu thuế', val: taxLines.ct34, tone: 'var(--text)' },
            { code: '[35]', label: 'Thuế GTGT bán ra (3331)', val: taxLines.ct35, tone: '#0284c7' },
            {
              code: taxLines.ct40 > 0 ? '[40]' : '[43]',
              label: taxLines.ct40 > 0 ? 'Thuế GTGT phải nộp kỳ này' : 'Còn được khấu trừ kỳ sau',
              val: taxLines.ct40 > 0 ? taxLines.ct40 : taxLines.ct43,
              tone: taxLines.ct40 > 0 ? 'var(--err)' : 'var(--brand)',
            },
          ].map((c) => (
            <div
              key={c.code}
              style={{
                padding: '9px 11px',
                borderRadius: 10,
                border: '1px solid var(--border)',
                background: '#f8fafc',
                minWidth: 0,
              }}
            >
              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 3 }}>
                <span className="badge secondary mono">{c.code}</span>
                <span className="muted" style={{ fontSize: 11 }}>HTKK</span>
              </div>
              <div className="tnum" style={{ fontWeight: 800, fontSize: 14.5, color: c.tone }}>
                {fmtMoney(c.val)}
              </div>
              <div className="muted" style={{ fontSize: 11, marginTop: 2 }}>{c.label}</div>
            </div>
          ))}
        </div>
      )}

      {/* 2. VinaSavedViewsBar */}
      <VinaSavedViewsBar
        appCode="miniaccounting"
        screenKey="vat01_crosscheck"
        currentFilters={currentFilters}
        defaultViews={defaultSavedViews}
        onApplyView={handleApplyView}
        onResetFilters={handleResetFilters}
        allLabel={`Tất cả hóa đơn đối soát (${items.length})`}
        saveButtonLabel="Lưu bộ lọc"
      />

      {/* 3. VinaListToolbar */}
      <VinaListToolbar
        searchValue={search}
        onSearchChange={setSearch}
        searchPlaceholder="Tìm theo MST đối tác, tên NCC/KH, ký hiệu - số hóa đơn, mã thông báo CQT..."
        viewMode={viewMode}
        viewModes={[
          { key: 'items', label: `Đối soát HĐ 133/3331 (${items.length})` },
          { key: 'watchlist', label: `Cảnh báo MST CQT (${watchlist.length})` },
          { key: 'runs', label: `Lịch sử Đối soát SHA-256 (${recentRuns.length})` },
        ]}
        onViewModeChange={(m) => {
          setViewMode(m)
          setSelectedIds([])
        }}
        filters={
          viewMode === 'items'
            ? [
                { key: 'all', label: 'Tất cả', active: directionFilter === 'all' && !riskOnly, count: items.length, onClick: () => { setDirectionFilter('all'); setRiskOnly(false) } },
                { key: 'input', label: 'Mua vào (133)', active: directionFilter === 'input', count: items.filter((x) => x.direction === 'input').length, onClick: () => setDirectionFilter('input') },
                { key: 'output', label: 'Bán ra (3331)', active: directionFilter === 'output', count: items.filter((x) => x.direction === 'output').length, onClick: () => setDirectionFilter('output') },
                { key: 'risk', label: 'Chỉ MST Rủi ro', active: riskOnly, count: items.filter((x) => isRisky(x.riskStatus)).length, onClick: () => setRiskOnly(!riskOnly) },
              ]
            : []
        }
        extra={
          <button type="button" className="btn ghost sm" onClick={() => loadData(period)} disabled={loading}>
            Làm mới
          </button>
        }
      />

      {/* Main Content */}
      {loading ? (
        <div className="card">
          <VinaSkeletonTable rows={6} columns={7} />
        </div>
      ) : viewMode === 'items' ? (
        <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
          {filteredItems.length === 0 ? (
            <div style={{ padding: 24 }}>
              <VinaEmptyState
                title="Không tìm thấy hóa đơn đối soát phù hợp"
                description="Thử xóa bộ lọc tìm kiếm hoặc chuyển sang kỳ kê khai khác để kiểm tra sổ 133/3331 và Cổng HĐĐT CQT."
                secondaryAction={{ label: 'Đặt lại bộ lọc', onClick: handleResetFilters }}
              />
            </div>
          ) : (
            <>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th style={{ width: 38, textAlign: 'center' }}>
                        <input
                          type="checkbox"
                          aria-label="Chọn tất cả hóa đơn đối soát"
                          checked={selectedIds.length === filteredItems.length && filteredItems.length > 0}
                          onChange={toggleSelectAll}
                          style={{ width: 15, height: 15, cursor: 'pointer' }}
                        />
                      </th>
                      <th>Chứng từ &amp; TK</th>
                      <th>Đối tác &amp; MST</th>
                      <th className="right">Thuế GTGT Sổ</th>
                      <th className="right">Thuế GTGT CQT</th>
                      <th className="right">Chênh lệch</th>
                      <th>Cảnh báo MST CQT</th>
                      <th>Khấu trừ 01/GTGT</th>
                      <th className="right">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedItems.map((it) => {
                      const checked = selectedIds.includes(it.id)
                      const isBusy = busyId === it.id
                      const matchMeta = matchBadgeMeta(it.matchStatus)
                      const risky = isRisky(it.riskStatus)
                      return (
                        <tr
                          key={it.id}
                          style={
                            checked
                              ? { background: '#ecfdf5' }
                              : it.excludedFromDeduction
                                ? { background: '#fef2f2' }
                                : risky && it.direction === 'input'
                                  ? { background: '#fffbeb' }
                                  : undefined
                          }
                        >
                          <td style={{ textAlign: 'center' }}>
                            <input
                              type="checkbox"
                              aria-label={`Chọn hóa đơn ${it.invoiceSerial}-${it.invoiceNo}`}
                              checked={checked}
                              onChange={() => toggleSelect(it.id)}
                              style={{ width: 15, height: 15, cursor: 'pointer' }}
                            />
                          </td>
                          <td>
                            <div className="row" style={{ gap: 6, marginBottom: 2 }}>
                              <span className={`badge ${it.direction === 'input' ? 'primary' : 'info'}`}>
                                {it.direction === 'input' ? `TK ${it.accountCode} Mua vào` : `TK ${it.accountCode} Bán ra`}
                              </span>
                            </div>
                            <div className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>
                              {it.invoiceSerial}-{it.invoiceNo}
                            </div>
                            <div className="muted" style={{ fontSize: 11.5 }}>
                              Ngày {fmtDate(it.invoiceDate)} · VAT {it.vatRate}%
                            </div>
                          </td>
                          <td style={{ maxWidth: 260 }}>
                            <div style={{ fontWeight: 600 }}>{it.partnerName}</div>
                            <div className="mono muted" style={{ fontSize: 11.5 }}>MST: {it.partnerTaxCode}</div>
                          </td>
                          <td className="right">
                            <div className="tnum" style={{ fontWeight: 700 }}>{fmtMoney(it.ledgerVatAmount)}</div>
                            <div className="muted tnum" style={{ fontSize: 11 }}>Tiền hàng: {fmtMoney(it.ledgerNetAmount)}</div>
                          </td>
                          <td className="right">
                            <div className="tnum" style={{ fontWeight: 700 }}>{fmtMoney(it.cqtVatAmount)}</div>
                            <div className="muted" style={{ fontSize: 11 }}>{it.cqtStatus}</div>
                          </td>
                          <td className="right">
                            <div
                              className="tnum"
                              style={{
                                fontWeight: 800,
                                color: Math.abs(it.varianceAmount) > 0 ? 'var(--err)' : 'var(--brand)',
                              }}
                            >
                              {fmtMoney(it.varianceAmount)}
                            </div>
                            <span className={`badge ${matchMeta.cls}`} style={{ marginTop: 3 }}>{matchMeta.label}</span>
                          </td>
                          <td style={{ maxWidth: 210 }}>
                            <span className={`badge ${riskBadgeClass(it.riskStatus)}`}>
                              {riskShortLabel(it.riskStatus)}
                            </span>
                            <div className="muted" style={{ fontSize: 11, marginTop: 3 }}>
                              {it.riskNoticeRef}
                            </div>
                          </td>
                          <td>
                            {it.excludedFromDeduction ? (
                              <div>
                                <span className="badge danger">Đã loại khỏi [25]</span>
                                <div className="muted" style={{ fontSize: 11, marginTop: 2 }}>
                                  {it.excludedBy || 'Kế toán thuế'}
                                </div>
                              </div>
                            ) : it.deductionStatus === 'RiskWarning' ? (
                              <span className="badge warning">Nguy cơ bị loại khấu trừ</span>
                            ) : (
                              <span className="badge success">Đủ điều kiện</span>
                            )}
                          </td>
                          <td className="right">
                            <div className="row" style={{ justifyContent: 'flex-end', gap: 6, flexWrap: 'nowrap' }}>
                              {it.direction === 'input' && !it.excludedFromDeduction && (
                                <button
                                  type="button"
                                  className={`btn xs ${risky ? 'danger' : 'ghost'}`}
                                  disabled={isBusy || batchBusy}
                                  onClick={() => openExcludeModal(it)}
                                  title="Loại hóa đơn khỏi chỉ tiêu [25] khấu trừ thuế GTGT"
                                >
                                  {isBusy ? 'Đang xử lý...' : 'Loại khấu trừ'}
                                </button>
                              )}
                              {it.direction === 'input' && it.excludedFromDeduction && (
                                <button
                                  type="button"
                                  className="btn xs ghost"
                                  disabled={isBusy || batchBusy}
                                  onClick={() => handleExcludeOrRestore(it, { restore: true })}
                                  title="Khôi phục hóa đơn về diện được khấu trừ"
                                >
                                  Khôi phục
                                </button>
                              )}
                              <button
                                type="button"
                                className="btn xs gray"
                                onClick={() => openAudit(it)}
                                title="Xem lịch sử thay đổi Before/After (VinaAuditDiffDrawer)"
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

              {/* Pagination bar */}
              <div
                className="row"
                style={{
                  justifyContent: 'space-between',
                  padding: '10px 14px',
                  borderTop: '1px solid var(--border)',
                  flexWrap: 'wrap',
                  gap: 8,
                }}
              >
                <div className="muted" style={{ fontSize: 12.5 }}>
                  Trang <b>{safePage}</b> / <b>{totalPages}</b> · Tổng <b>{filteredItems.length}</b> hóa đơn đối soát
                </div>
                <div className="row" style={{ gap: 6 }}>
                  <select
                    aria-label="Số dòng mỗi trang"
                    value={pageSize}
                    onChange={(e) => setPageSize(Number(e.target.value))}
                    style={{ width: 'auto', padding: '4px 8px', fontSize: 12.5 }}
                  >
                    <option value={15}>15 dòng / trang</option>
                    <option value={25}>25 dòng / trang</option>
                    <option value={50}>50 dòng / trang</option>
                  </select>
                  <button
                    type="button"
                    className="btn xs ghost"
                    disabled={safePage <= 1}
                    onClick={() => setPage((p) => Math.max(1, p - 1))}
                  >
                    ← Trước
                  </button>
                  <button
                    type="button"
                    className="btn xs ghost"
                    disabled={safePage >= totalPages}
                    onClick={() => setPage((p) => Math.min(totalPages, p + 1))}
                  >
                    Sau →
                  </button>
                </div>
              </div>
            </>
          )}
        </div>
      ) : viewMode === 'watchlist' ? (
        <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
          <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
            <table>
              <thead>
                <tr>
                  <th>Mã số thuế</th>
                  <th>Tên Doanh nghiệp / Đối tác</th>
                  <th>Cơ quan Thuế quản lý</th>
                  <th>Trạng thái Rủi ro CQT</th>
                  <th className="right">Điểm rủi ro</th>
                  <th>Thông báo CQT &amp; Lý do</th>
                </tr>
              </thead>
              <tbody>
                {filteredWatchlist.map((w) => (
                  <tr key={w.id}>
                    <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{w.taxCode}</td>
                    <td style={{ fontWeight: 600 }}>{w.companyName}</td>
                    <td className="muted" style={{ fontSize: 12.5 }}>{w.taxAuthority}</td>
                    <td>
                      <span className={`badge ${riskBadgeClass(w.riskStatus)}`}>{w.riskLabel}</span>
                    </td>
                    <td className="right tnum" style={{ fontWeight: 800, color: w.riskScore >= 70 ? 'var(--err)' : 'var(--brand)' }}>
                      {w.riskScore}/100
                    </td>
                    <td style={{ maxWidth: 340 }}>
                      <div className="mono" style={{ fontSize: 11.5, fontWeight: 600 }}>{w.noticeNo} ({fmtDate(w.noticeDate)})</div>
                      <div className="muted" style={{ fontSize: 12 }}>{w.reason}</div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      ) : (
        <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
          {recentRuns.length === 0 ? (
            <div style={{ padding: 24 }}>
              <VinaEmptyState
                title="Chưa có phiên chạy đối soát 3 chiều nào được lưu"
                description="Nhấn 'Chạy Đối soát 3 chiều Sổ ↔ CQT ↔ MST' ở đầu trang để thực hiện đối chiếu và tạo mã băm niêm phong SHA-256."
                action={{ label: 'Chạy Đối soát 3 chiều ngay', onClick: handleRunReconcile }}
              />
            </div>
          ) : (
            <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
              <table>
                <thead>
                  <tr>
                    <th>Thời điểm chạy</th>
                    <th>Kỳ</th>
                    <th>Kết quả Đối soát</th>
                    <th className="right">Khấu trừ [25]</th>
                    <th className="right">Phải nộp [40]</th>
                    <th className="right">Nguy cơ loại</th>
                    <th>Mã băm niêm phong SHA-256</th>
                    <th>Người thực hiện</th>
                  </tr>
                </thead>
                <tbody>
                  {recentRuns.map((r) => (
                    <tr key={r.id}>
                      <td className="mono" style={{ whiteSpace: 'nowrap', fontSize: 12 }}>{fmtDateTimeVi(r.executedAtUtc)}</td>
                      <td><span className="badge primary mono">{r.period}</span></td>
                      <td style={{ fontSize: 12.5 }}>
                        <b>{r.totalInvoices}</b> HĐ · <span style={{ color: 'var(--brand)' }}>{r.matchedCount} khớp</span> ·{' '}
                        <span style={{ color: '#b45309' }}>{r.varianceCount} lệch</span> ·{' '}
                        <span style={{ color: 'var(--err)' }}>{r.riskyInvoiceCount} rủi ro ({r.excludedCount} đã loại)</span>
                      </td>
                      <td className="right tnum" style={{ fontWeight: 700 }}>{fmtMoney(r.inputDeductibleVat)}</td>
                      <td className="right tnum" style={{ fontWeight: 700, color: 'var(--err)' }}>{fmtMoney(r.vatPayableCt40)}</td>
                      <td className="right tnum" style={{ fontWeight: 700, color: r.riskyVatAtRisk > 0 ? 'var(--err)' : 'var(--brand)' }}>
                        {fmtMoney(r.riskyVatAtRisk)}
                      </td>
                      <td className="mono" style={{ fontSize: 11.5, maxWidth: 210, wordBreak: 'break-all' }}>{r.sha256Hash}</td>
                      <td style={{ fontSize: 12.5 }}>{r.actor}</td>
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
        unitLabel="hóa đơn đối soát"
        onSelectAll={toggleSelectAll}
        onClearSelection={() => setSelectedIds([])}
        actions={[
          {
            key: 'batch-exclude-risk',
            label: 'Loại khấu trừ HĐ rủi ro hàng loạt',
            loadingLabel: 'Đang loại khấu trừ hàng loạt...',
            loading: batchBusy,
            variant: 'danger',
            onClick: () => handleBatchExclude(selectedIds),
          },
        ]}
      />

      {/* 5. VinaAuditDiffDrawer */}
      <VinaAuditDiffDrawer
        open={Boolean(auditTarget)}
        onClose={() => setAuditTarget(null)}
        title={auditTarget?.title || 'Lịch sử đối soát 01/GTGT'}
        subtitle={auditTarget?.subtitle || ''}
        entries={auditTarget?.entries || []}
        fieldLabels={AUDIT_FIELD_LABELS}
        initialChangedOnly={true}
      />

      {/* Single Invoice Exclude Risk Modal */}
      {excludeModal && (
        <Modal
          title={`Loại khỏi khấu trừ 01/GTGT — ${excludeModal.invoiceSerial}-${excludeModal.invoiceNo}`}
          onClose={() => setExcludeModal(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setExcludeModal(null)}>Hủy</button>
              <button
                type="button"
                className="btn danger sm"
                disabled={busyId === excludeModal.id}
                onClick={() => handleExcludeOrRestore(excludeModal, { restore: false, reason: excludeReason })}
              >
                {busyId === excludeModal.id ? 'Đang ghi sổ...' : 'Xác nhận loại khỏi chỉ tiêu [25]'}
              </button>
            </>
          }
        >
          <div className="dl" style={{ marginBottom: 12 }}>
            <div className="dl-item"><span className="k">Nhà cung cấp</span><span className="v"><b>{excludeModal.partnerName}</b></span></div>
            <div className="dl-item"><span className="k">Mã số thuế</span><span className="v mono">{excludeModal.partnerTaxCode} · {excludeModal.riskLabel}</span></div>
            <div className="dl-item"><span className="k">Thông báo CQT</span><span className="v">{excludeModal.riskNoticeRef} — {excludeModal.riskReason}</span></div>
            <div className="dl-item"><span className="k">Thuế GTGT sẽ loại</span><span className="v tnum" style={{ color: 'var(--err)', fontWeight: 800 }}>{fmtMoney(excludeModal.ledgerVatAmount)}</span></div>
          </div>
          <div>
            <label htmlFor="vat-exclude-reason">Lý do loại khấu trừ (lưu nhật ký xử lý)</label>
            <textarea
              id="vat-exclude-reason"
              rows={3}
              value={excludeReason}
              onChange={(e) => setExcludeReason(e.target.value)}
            />
          </div>
        </Modal>
      )}

      {/* XML HTKK 01/GTGT Preview Modal */}
      {xmlPreview && (
        <Modal
          title={`Xem trước XML Tờ khai 01/GTGT chuẩn HTKK/eTax — ${xmlPreview.filename}`}
          wide
          onClose={() => setXmlPreview(null)}
          footer={
            <>
              <button type="button" className="btn gray sm" onClick={() => setXmlPreview(null)}>Đóng</button>
              <button type="button" className="btn sm" onClick={handleExportXml}>
                ⬇ Tải xuống tệp XML HTKK
              </button>
            </>
          }
        >
          <pre
            className="mono"
            style={{
              margin: 0,
              padding: 12,
              background: '#0f172a',
              color: '#e2e8f0',
              borderRadius: 10,
              fontSize: 12,
              maxHeight: '58vh',
              overflow: 'auto',
              whiteSpace: 'pre-wrap',
              wordBreak: 'break-word',
            }}
          >
            {xmlPreview.text}
          </pre>
        </Modal>
      )}
    </div>
  )
}
