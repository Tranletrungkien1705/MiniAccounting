import React, { useCallback, useEffect, useMemo, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { api, fmtDate, fmtMoney } from '../api'
import { ACC_TYPE_VI, Flash, Icon, PaginationBar, downloadCsv, paginateClient } from '../components/UiKit'
import { openVinaPdfPreview } from '../vinacore-ui/components/VinaTopbarHub'
import { useVinaPageExport } from '../vinacore-ui/components/VinaPageExportContext'

export function AccountLedgerPage() {
  const { accountCode } = useParams()
  const nav = useNavigate()
  const code = decodeURIComponent(accountCode || '')

  const [ledger, setLedger] = useState(null)
  const [loading, setLoading] = useState(true)
  const [err, setErr] = useState('')
  const [busy, setBusy] = useState(false)

  // Filters
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [fiscalPeriodId, setFiscalPeriodId] = useState('')
  const [partnerId, setPartnerId] = useState('')
  const [costCenterId, setCostCenterId] = useState('')
  const [q, setQ] = useState('')
  const [page, setPage] = useState(1)
  const [pageSize, setPageSize] = useState(15)

  // Master data for filters & lookups
  const [accounts, setAccounts] = useState([])
  const [periods, setPeriods] = useState([])
  const [partners, setPartners] = useState([])
  const [costCenters, setCostCenters] = useState([])

  const lookupFailed = (e) => setErr(`Chưa tải đủ danh mục: ${e.message}`)
  useEffect(() => {
    Promise.all([
      api.accounts().then(r => setAccounts(r.data || [])).catch(lookupFailed),
      api.fiscalPeriods({ page: 1, pageSize: 500 }).then(r => setPeriods(r.data?.items || [])).catch(lookupFailed),
      api.partners({ page: 1, pageSize: 500 }).then(r => setPartners(r.data?.items || [])).catch(lookupFailed),
      api.costCenters({ page: 1, pageSize: 500 }).then(r => setCostCenters(r.data?.items || [])).catch(lookupFailed)
    ])
  }, [])

  const loadLedger = useCallback(async () => {
    if (!code) return
    setLoading(true)
    setErr('')
    try {
      const r = await api.ledger(code, { from, to, fiscalPeriodId, partnerId, costCenterId })
      setLedger(r.data)
    } catch (e) {
      setErr(e.message || `Không tìm thấy Sổ cái tài khoản ${code}.`)
      setLedger(null)
    } finally {
      setLoading(false)
    }
  }, [code, from, to, fiscalPeriodId, partnerId, costCenterId])

  useEffect(() => {
    setPage(1)
    loadLedger()
  }, [loadLedger])

  const partnerMap = useMemo(() => Object.fromEntries(partners.map(p => [p.id, p])), [partners])
  const ccMap = useMemo(() => Object.fromEntries(costCenters.map(c => [c.id, c])), [costCenters])

  const filteredRows = useMemo(() => {
    const rows = ledger?.rows || []
    const ql = q.trim().toLowerCase()
    if (!ql) return rows
    return rows.filter(r =>
      `${r.entryNo} ${r.refNo || ''} ${r.description || ''} ${r.note || ''}`.toLowerCase().includes(ql)
    )
  }, [ledger, q])

  const { slice, total, safePage } = paginateClient(filteredRows, page, pageSize)

  const openingBalance = ledger?.openingBalance ?? 0
  const totalDebit = ledger?.totalDebit ?? filteredRows.reduce((s, r) => s + Number(r.debit || 0), 0)
  const totalCredit = ledger?.totalCredit ?? filteredRows.reduce((s, r) => s + Number(r.credit || 0), 0)
  const closingBalance = ledger?.closingBalance ?? (filteredRows.length ? filteredRows[filteredRows.length - 1].running : openingBalance)

  const buildExportRows = useCallback(() => {
    return filteredRows.map(r => [
      fmtDate(r.date),
      r.entryNo,
      r.refNo || '—',
      r.description,
      r.partnerId ? (partnerMap[r.partnerId]?.partnerCode || `#${r.partnerId}`) : '—',
      r.costCenterId ? (ccMap[r.costCenterId]?.code || `#${r.costCenterId}`) : '—',
      Number(r.debit || 0),
      Number(r.credit || 0),
      Number(r.running || 0)
    ])
  }, [filteredRows, partnerMap, ccMap])

  const exportExcel = useCallback(() => {
    const acc = ledger?.account
    return api.exportCurrentTable(
      'xlsx',
      `Sổ cái Tài khoản ${acc?.code || code} — ${acc?.name || ''} (TT133/TT200)`,
      ['Ngày HT', 'Số BT', 'Số CT gốc', 'Diễn giải', 'Đối tác', 'TT Chi phí', 'Phát sinh Nợ', 'Phát sinh Có', 'Số dư lũy kế'],
      buildExportRows(),
      `so-cai-tk-${code}`
    )
  }, [ledger, code, buildExportRows])

  const openPrintPreview = useCallback(async () => {
    setBusy(true)
    try {
      const acc = ledger?.account
      const title = `Sổ cái Tài khoản ${acc?.code || code} — ${acc?.name || ''} (Mẫu S03b-DN / TT133-TT200)`
      const { blob, filename } = await api.fetchTablePdfBlob(
        title,
        ['Ngày', 'Số BT', 'CT gốc', 'Diễn giải', 'Đối tác', 'TTCP', 'Nợ', 'Có', 'Lũy kế'],
        buildExportRows(),
        `so-cai-tk-${code}`
      )
      openVinaPdfPreview(blob, title, filename || `so-cai-tk-${code}.pdf`)
    } catch (e) {
      setErr(e.message || 'Không thể tạo bản xem trước PDF Sổ cái.')
    } finally {
      setBusy(false)
    }
  }, [ledger, code, buildExportRows])

  useVinaPageExport(
    ledger
      ? {
          title: `Sổ cái TK ${ledger.account.code} — ${ledger.account.name}`,
          onExportExcel: exportExcel,
          onExportPdf: openPrintPreview
        }
      : null,
    [ledger, exportExcel, openPrintPreview]
  )

  const handlePeriodChange = (pid) => {
    setFiscalPeriodId(pid)
    const found = periods.find(p => String(p.id) === String(pid))
    if (found) {
      setFrom(String(found.startDate).slice(0, 10))
      setTo(String(found.endDate).slice(0, 10))
    }
    setPage(1)
  }

  const resetFilters = () => {
    setFrom('')
    setTo('')
    setFiscalPeriodId('')
    setPartnerId('')
    setCostCenterId('')
    setQ('')
    setPage(1)
  }

  const acc = ledger?.account
  const accTypeMeta = acc ? (ACC_TYPE_VI[acc.type] || { text: acc.type || 'Tài khoản', css: 'secondary' }) : null

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
      {/* Header + Account Switcher + Export Actions */}
      <div className="card" style={{ marginBottom: 0 }}>
        <div className="row" style={{ justifyContent: 'space-between', marginBottom: 12 }}>
          <div className="row" style={{ gap: 10 }}>
            <button type="button" className="btn ghost sm" onClick={() => nav(-1)}>
              ← Quay lại
            </button>
            <span className="muted">
              <Link to="/trial" style={{ color: 'var(--brand)', textDecoration: 'none', fontWeight: 600 }}>Cân đối phát sinh</Link>
              {' / '}
              <strong style={{ color: 'var(--text)' }}>Sổ cái TK {code}</strong>
            </span>
          </div>
          <div className="row">
            <select
              aria-label="Chuyển nhanh tài khoản sổ cái"
              value={code}
              onChange={e => nav(`/ledger/${encodeURIComponent(e.target.value)}`)}
              style={{ width: 'auto', minWidth: 210 }}
            >
              {accounts.length === 0 && <option value={code}>TK {code}</option>}
              {accounts.map(a => (
                <option key={a.code} value={a.code}>{a.code} — {a.name}</option>
              ))}
            </select>
            <button
              type="button"
              className="btn ghost sm"
              onClick={() =>
                downloadCsv(
                  `so-cai-tk-${code}.csv`,
                  ['Ngay', 'SoBT', 'ChungTuGoc', 'DienGiai', 'No', 'Co', 'LuyKe'],
                  filteredRows.map(r => [fmtDate(r.date), r.entryNo, r.refNo || '', r.description, r.debit, r.credit, r.running])
                )
              }
            >
              <Icon.Download /> CSV
            </button>
            <button type="button" className="btn ghost sm" disabled={busy || !ledger} onClick={exportExcel}>
              <Icon.Download /> Xuất Excel (.xlsx)
            </button>
            <button type="button" className="btn sm" disabled={busy || !ledger} onClick={openPrintPreview}>
              <Icon.Download /> In Sổ cái A4 (TT133/TT200)
            </button>
          </div>
        </div>

        <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'space-between', alignItems: 'center', gap: 10 }}>
          <div>
            <h1 style={{ margin: 0, fontSize: 20, fontWeight: 800, display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
              <span className="mono" style={{ color: 'var(--brand)' }}>SỔ CÁI TK {acc?.code || code}</span>
              <span>— {acc?.name || (loading ? 'Đang tải...' : 'Không xác định')}</span>
              {accTypeMeta && <span className={`badge ${accTypeMeta.css}`}>{accTypeMeta.text}</span>}
              {acc?.regime && <span className="badge primary">{acc.regime}</span>}
            </h1>
            <div className="muted" style={{ marginTop: 4 }}>
              Mẫu S03b-DN (TT133 / TT200) · Tính chất: <b>{acc?.nature === 'Both' ? 'Lưỡng tính' : acc?.nature === 'Credit' ? 'Dư Có' : 'Dư Nợ'}</b>
              {acc?.englishName ? ` · ${acc.englishName}` : ''}
              {' · '}Nhấn vào Số bút toán để mở chi tiết định khoản 15 trường.
            </div>
          </div>
        </div>
      </div>

      {err && <Flash msg={{ ok: false, text: err }} onClose={() => setErr('')} />}

      {/* 4 KPI Cards: Opening, Debit, Credit, Closing */}
      <div className="kpi-grid" style={{ marginBottom: 0 }}>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Số dư Đầu kỳ</span><span className="kpi-icon"><Icon.Ledger /></span></div>
          <div className="kpi-val tnum">{fmtMoney(openingBalance)}</div>
          <div className="kpi-sub"><span>Trước {from ? fmtDate(from) : 'đầu kỳ dữ liệu'}</span><span className="badge secondary">Opening</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng phát sinh Nợ</span><span className="kpi-icon"><Icon.Journal /></span></div>
          <div className="kpi-val tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(totalDebit)}</div>
          <div className="kpi-sub"><span>{filteredRows.filter(r => Number(r.debit) > 0).length} giao dịch ghi Nợ</span><span className="badge primary">Debit</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Tổng phát sinh Có</span><span className="kpi-icon"><Icon.Chart /></span></div>
          <div className="kpi-val tnum">{fmtMoney(totalCredit)}</div>
          <div className="kpi-sub"><span>{filteredRows.filter(r => Number(r.credit) > 0).length} giao dịch ghi Có</span><span className="badge info">Credit</span></div>
        </div>
        <div className="kpi">
          <div className="kpi-top"><span className="kpi-label">Số dư Cuối kỳ</span><span className="kpi-icon"><Icon.Home /></span></div>
          <div className="kpi-val tnum" style={{ color: closingBalance >= 0 ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(closingBalance)}</div>
          <div className="kpi-sub"><span>{filteredRows.length} dòng phát sinh trong kỳ</span><span className="badge success">Closing</span></div>
        </div>
      </div>

      {/* Filters + Paginated Ledger Table */}
      <div className="card" style={{ padding: 0, marginBottom: 0 }}>
        <div style={{ padding: '14px 20px' }}>
          <div className="filter-bar" style={{ marginBottom: 0 }}>
            <div className="f-item">
              <label>Kỳ kế toán (FiscalPeriod)</label>
              <select value={fiscalPeriodId} onChange={e => handlePeriodChange(e.target.value)}>
                <option value="">— Tất cả các kỳ —</option>
                {periods.map(p => <option key={p.id} value={p.id}>{p.periodCode} — {p.periodName}</option>)}
              </select>
            </div>
            <div className="f-item">
              <label>Từ ngày</label>
              <input type="date" value={from} onChange={e => { setFrom(e.target.value); setFiscalPeriodId(''); setPage(1) }} />
            </div>
            <div className="f-item">
              <label>Đến ngày</label>
              <input type="date" value={to} onChange={e => { setTo(e.target.value); setFiscalPeriodId(''); setPage(1) }} />
            </div>
            <div className="f-item">
              <label>Đối tác (Partner)</label>
              <select value={partnerId} onChange={e => { setPartnerId(e.target.value); setPage(1) }}>
                <option value="">— Tất cả đối tác —</option>
                {partners.map(p => <option key={p.id} value={p.id}>{p.partnerCode} — {p.partnerName}</option>)}
              </select>
            </div>
            <div className="f-item">
              <label>Trung tâm Chi phí (CC)</label>
              <select value={costCenterId} onChange={e => { setCostCenterId(e.target.value); setPage(1) }}>
                <option value="">— Tất cả TT Chi phí —</option>
                {costCenters.map(c => <option key={c.id} value={c.id}>{c.code} — {c.name}</option>)}
              </select>
            </div>
            <div className="f-item">
              <label>Lọc nhanh diễn giải / Số BT</label>
              <input value={q} onChange={e => { setQ(e.target.value); setPage(1) }} placeholder="BT26..., HD-..." />
            </div>
            <div className="row">
              <button type="button" className="btn ghost sm" onClick={resetFilters}>Xóa lọc</button>
            </div>
          </div>
        </div>

        <div className="table-wrap" data-no-row-detail="true" style={{ borderLeft: 'none', borderRight: 'none', borderRadius: 0 }}>
          <table style={{ fontSize: 12.5 }}>
            <thead>
              <tr>
                <th style={{ padding: '9px 8px' }}>Ngày HT</th>
                <th style={{ padding: '9px 8px' }}>Số BT</th>
                <th style={{ padding: '9px 8px' }}>CT gốc</th>
                <th style={{ padding: '9px 8px' }}>Diễn giải &amp; Ghi chú</th>
                <th style={{ padding: '9px 8px' }}>ĐT / TTCP</th>
                <th style={{ padding: '9px 8px' }} className="right">PS Nợ</th>
                <th style={{ padding: '9px 8px' }} className="right">PS Có</th>
                <th style={{ padding: '9px 8px' }} className="right">Số dư Lũy kế</th>
              </tr>
            </thead>
            <tbody>
              <tr style={{ background: '#f8fafc', fontWeight: 600 }}>
                <td colSpan={5} className="muted" style={{ padding: '9px 8px' }}>Số dư đầu kỳ mang sang</td>
                <td className="right tnum" style={{ padding: '9px 8px' }}>—</td>
                <td className="right tnum" style={{ padding: '9px 8px' }}>—</td>
                <td className="right tnum" style={{ padding: '9px 8px', whiteSpace: 'nowrap' }}>{fmtMoney(openingBalance)}</td>
              </tr>
              {loading ? (
                <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Đang truy xuất Sổ cái tài khoản {code}...</td></tr>
              ) : (
                slice.map((r, idx) => {
                  const partner = r.partnerId ? partnerMap[r.partnerId] : null
                  const cc = r.costCenterId ? ccMap[r.costCenterId] : null
                  const goEntry = () => {
                    window.getSelection?.()?.removeAllRanges()
                    if (r.entryId) nav(`/journal/${r.entryId}`)
                  }
                  return (
                    <tr
                      key={`${r.entryId}-${idx}`}
                      className={r.entryId ? 'clickable' : ''}
                      onClick={goEntry}
                      onDoubleClick={goEntry}
                    >
                      <td style={{ padding: '9px 8px', whiteSpace: 'nowrap' }}>{fmtDate(r.date)}</td>
                      <td style={{ padding: '9px 8px', whiteSpace: 'nowrap' }}>
                        {r.entryId ? (
                          <button
                            type="button"
                            className="btn ghost xs mono"
                            style={{ color: 'var(--brand)', fontWeight: 700 }}
                            onClick={ev => { ev.stopPropagation(); nav(`/journal/${r.entryId}`) }}
                          >
                            {r.entryNo}
                          </button>
                        ) : (
                          <span className="mono" style={{ fontWeight: 700 }}>{r.entryNo}</span>
                        )}
                      </td>
                      <td className="mono muted" style={{ padding: '9px 8px', whiteSpace: 'nowrap' }}>{r.refNo || '—'}</td>
                      <td style={{ padding: '9px 8px', maxWidth: 280 }}>
                        <div style={{ fontWeight: 500 }}>{r.description}</div>
                        {r.note && <div className="muted" style={{ fontSize: 11 }}>{r.note}</div>}
                      </td>
                      <td style={{ padding: '9px 8px' }}>
                        <div className="row" style={{ gap: 4 }}>
                          {partner && <span className="badge primary">{partner.partnerCode}</span>}
                          {cc && <span className="badge info">{cc.code}</span>}
                          {r.currencyCode && r.currencyCode !== 'VND' && <span className="badge warning mono">{r.currencyCode}</span>}
                          {!partner && !cc && (!r.currencyCode || r.currencyCode === 'VND') && <span className="muted">—</span>}
                        </div>
                      </td>
                      <td className="right tnum" style={{ padding: '9px 8px', whiteSpace: 'nowrap' }}>{r.debit ? fmtMoney(r.debit) : '—'}</td>
                      <td className="right tnum" style={{ padding: '9px 8px', whiteSpace: 'nowrap' }}>{r.credit ? fmtMoney(r.credit) : '—'}</td>
                      <td className="right tnum" style={{ padding: '9px 8px', fontWeight: 700, whiteSpace: 'nowrap' }}>{fmtMoney(r.running)}</td>
                    </tr>
                  )
                })
              )}
              {!loading && slice.length === 0 && (
                <tr><td colSpan={8} className="muted center" style={{ padding: 24 }}>Không có phát sinh phù hợp bộ lọc trên tài khoản {code}.</td></tr>
              )}
            </tbody>
            <tfoot>
              <tr>
                <td colSpan={5} className="right">CỘNG PHÁT SINH &amp; SỐ DƯ CUỐI KỲ</td>
                <td className="right tnum" style={{ color: 'var(--brand)', whiteSpace: 'nowrap' }}>{fmtMoney(totalDebit)}</td>
                <td className="right tnum" style={{ whiteSpace: 'nowrap' }}>{fmtMoney(totalCredit)}</td>
                <td className="right tnum" style={{ color: 'var(--ok)', whiteSpace: 'nowrap' }}>{fmtMoney(closingBalance)}</td>
              </tr>
            </tfoot>
          </table>
        </div>
        <PaginationBar page={safePage} pageSize={pageSize} total={total} onPage={setPage} onPageSize={s => { setPageSize(s); setPage(1) }} />
      </div>
    </div>
  )
}
