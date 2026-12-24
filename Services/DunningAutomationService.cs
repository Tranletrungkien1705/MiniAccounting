using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MiniAccounting.Data;
using MiniAccounting.Models;

namespace MiniAccounting.Services;

public record LateFeeCalculationResult(
    decimal PrincipalAmount,
    int DaysOverdue,
    int GracePeriodDays,
    int BillableDays,
    decimal DailyRatePct,
    decimal RawPercentFee,
    decimal FlatFeeVnd,
    decimal CapAmount,
    decimal FinalLateFee);

/// <summary>Tính phí / lãi chậm thanh toán công nợ AR theo số ngày quá hạn, thời gian ân hạn và mức trần.</summary>
public static class LateFeeCalculator
{
    public static LateFeeCalculationResult Calculate(
        decimal principal,
        int daysOverdue,
        int gracePeriodDays,
        decimal dailyRatePct,
        decimal maxCapPct = 10.0m,
        decimal flatFeeVnd = 0m)
    {
        if (principal <= 0m || daysOverdue <= Math.Max(0, gracePeriodDays))
        {
            return new LateFeeCalculationResult(principal, Math.Max(0, daysOverdue), Math.Max(0, gracePeriodDays), 0, dailyRatePct, 0m, 0m, 0m, 0m);
        }

        var grace = Math.Max(0, gracePeriodDays);
        var billableDays = daysOverdue - grace;
        var rate = Math.Max(0m, dailyRatePct);
        var rawPercent = Math.Round(principal * (rate / 100m) * billableDays, 0, MidpointRounding.AwayFromZero);
        var flat = Math.Max(0m, flatFeeVnd);
        var combined = rawPercent + flat;
        var cap = maxCapPct > 0m
            ? Math.Round(principal * (maxCapPct / 100m), 0, MidpointRounding.AwayFromZero)
            : combined;
        var finalFee = Math.Min(combined, cap);

        return new LateFeeCalculationResult(
            PrincipalAmount: principal,
            DaysOverdue: daysOverdue,
            GracePeriodDays: grace,
            BillableDays: billableDays,
            DailyRatePct: rate,
            RawPercentFee: rawPercent,
            FlatFeeVnd: flat,
            CapAmount: cap,
            FinalLateFee: finalFee);
    }
}

public record DunningStageInput(
    int? Id = null,
    int StageOrder = 1,
    string? StageCode = null,
    string StageName = "",
    int OffsetDays = 0,
    string? Channel = null,
    string? SubjectTemplate = null,
    string? BodyTemplate = null,
    bool ApplyLateFee = false,
    decimal LateFeeRatePct = 0m,
    bool EscalateToLegal = false,
    bool IsActive = true);

public record DunningPolicyUpsertReq(
    int? Id = null,
    string? PolicyCode = null,
    string PolicyName = "",
    string? Description = null,
    bool IsDefault = true,
    bool IsActive = true,
    bool AutoRunEnabled = true,
    int GracePeriodDays = 3,
    decimal DailyLateFeeRatePct = 0.05m,
    decimal MaxLateFeeRatePct = 10.0m,
    decimal LateFeeFlatVnd = 0m,
    bool IncludeVietQr = true,
    string? BankBin = null,
    string? BankAccountNo = null,
    string? BankAccountName = null,
    List<DunningStageInput>? Stages = null);

public record DunningRunRequest(
    int? PolicyId = null,
    List<int>? InvoiceIds = null,
    DateTime? AsOfDate = null,
    string? ChannelOverride = null,
    string? Note = null,
    bool ApplyLateFeeToInvoice = true,
    bool SkipDuplicates = false);

public record PauseDunningRequest(
    bool Paused = true,
    DateTime? PausedUntil = null,
    string? Reason = null);

public record DunningScheduleInvoiceItem(
    int InvoiceId,
    string InvoiceNo,
    int PartnerId,
    string PartnerCode,
    string PartnerName,
    string? ContactEmail,
    string? ContactPhone,
    DateTime InvoiceDate,
    DateTime DueDate,
    int DaysOffset,
    int DaysOverdue,
    decimal RemainingAmount,
    decimal LateFeeAmount,
    decimal LateFeeAccrued,
    decimal TotalPayableAmount,
    int? MatchedStageId,
    string? MatchedStageCode,
    string? MatchedStageName,
    string Channel,
    bool IsDunningPaused,
    DateTime? DunningPausedUntil,
    string? DunningPauseReason,
    string? DunningPausedBy,
    string VietQrUrl,
    DateTime? LastRemindedAt,
    int ReminderCount);

public record DunningSchedule(
    DunningPolicy ActivePolicy,
    List<DunningPolicy> Policies,
    List<DunningScheduleInvoiceItem> Invoices,
    int TotalOpenInvoices,
    int OverdueCount,
    int PausedCount,
    decimal TotalOverdueAmount,
    decimal TotalLateFeeProjected,
    int TotalRuns,
    int TotalLogsSent);

public record DunningRunPreviewItem(
    int InvoiceId,
    string InvoiceNo,
    int PartnerId,
    string PartnerCode,
    string PartnerName,
    DateTime DueDate,
    int DaysOffset,
    int DaysOverdue,
    int? StageId,
    string StageCode,
    string StageName,
    int OffsetDays,
    string Channel,
    decimal PrincipalAmount,
    decimal LateFeeAmount,
    decimal TotalPayableAmount,
    bool IsPaused,
    string? PauseReason,
    bool AlreadySentForStage,
    string ActionStatus,
    string VietQrUrl);

public record DunningRunPreviewResult(
    string RunNo,
    int PolicyId,
    string PolicyName,
    DateTime AsOfDate,
    int TotalEvaluated,
    int EligibleCount,
    int SkippedPausedCount,
    int SkippedDuplicateCount,
    decimal TotalOverdueAmount,
    decimal TotalLateFeeAmount,
    List<DunningRunPreviewItem> Items);

public record DunningExecuteResult(
    DunningRun Run,
    List<DunningExecutionLog> Logs,
    int SentCount,
    int SkippedPausedCount,
    int SkippedDuplicateCount,
    decimal TotalLateFeeAmount,
    string Message);

public record PauseDunningResult(
    int InvoiceId,
    string InvoiceNo,
    bool IsDunningPaused,
    DateTime? DunningPausedUntil,
    string? DunningPauseReason,
    string? DunningPausedBy,
    string Message);

public record DunningLogsResult(
    List<DunningExecutionLog> Items,
    List<DunningRun> Runs,
    int Total);

public interface IDunningAutomationService
{
    Task<DunningSchedule> GetSchedulesAsync(int? policyId, string? status, string? search, CancellationToken ct = default);
    Task<DunningPolicy> UpsertPolicyAsync(int? routeId, DunningPolicyUpsertReq req, string actor, CancellationToken ct = default);
    Task<DunningRunPreviewResult> PreviewRunAsync(DunningRunRequest? req, CancellationToken ct = default);
    Task<DunningExecuteResult> ExecuteRunAsync(DunningRunRequest? req, string actor, CancellationToken ct = default);
    Task<PauseDunningResult?> PauseInvoiceDunningAsync(int invoiceId, PauseDunningRequest req, string actor, CancellationToken ct = default);
    Task<DunningLogsResult> GetLogsAsync(int? invoiceId, string? runNo, string? status, string? stageCode, string? search, int take = 100, CancellationToken ct = default);
}

public sealed class DunningAutomationService(AppDbContext db) : IDunningAutomationService
{
    public async Task<DunningSchedule> GetSchedulesAsync(int? policyId, string? status, string? search, CancellationToken ct = default)
    {
        var policies = await db.DunningPolicies
            .Include(p => p.Stages)
            .AsNoTracking()
            .OrderByDescending(p => p.IsDefault)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);

        foreach (var p in policies)
            p.Stages = p.Stages.OrderBy(s => s.OffsetDays).ThenBy(s => s.StageOrder).ToList();

        var activePolicy = (policyId is > 0 ? policies.FirstOrDefault(p => p.Id == policyId.Value) : null)
            ?? policies.FirstOrDefault(p => p.IsDefault && p.IsActive)
            ?? policies.FirstOrDefault()
            ?? BuildFallbackPolicy();

        var today = DateTime.Today;
        var now = DateTime.Now;

        var openInvoices = (await db.ArApInvoices.AsNoTracking()
            .Where(i => i.InvoiceKind == "AR" && i.Status != "Draft" && i.Status != "Cancelled" && i.Status != "Paid")
            .ToListAsync(ct))
            .Where(i => i.RemainingAmount > 0m)
            .ToList();

        var partners = await db.Partners.AsNoTracking().ToDictionaryAsync(p => p.Id, ct);
        var logsByInv = (await db.DunningExecutionLogs.AsNoTracking()
            .Where(l => l.Status == "Sent")
            .OrderByDescending(l => l.ExecutedAt)
            .ToListAsync(ct))
            .GroupBy(l => l.InvoiceId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var rows = new List<DunningScheduleInvoiceItem>(openInvoices.Count);
        foreach (var inv in openInvoices)
        {
            var remain = inv.RemainingAmount;
            var daysOffset = (today - inv.DueDate.Date).Days;
            var daysOverdue = Math.Max(0, daysOffset);
            var matchedStage = MatchStage(activePolicy.Stages, daysOffset);
            var ratePct = matchedStage is { LateFeeRatePct: > 0m } ? matchedStage.LateFeeRatePct : activePolicy.DailyLateFeeRatePct;
            var fee = matchedStage?.ApplyLateFee == true || daysOverdue > activePolicy.GracePeriodDays
                ? LateFeeCalculator.Calculate(remain, daysOverdue, activePolicy.GracePeriodDays, ratePct, activePolicy.MaxLateFeeRatePct, activePolicy.LateFeeFlatVnd).FinalLateFee
                : 0m;

            var paused = IsPaused(inv, now);
            partners.TryGetValue(inv.PartnerId, out var partner);
            logsByInv.TryGetValue(inv.Id, out var invLogs);
            var addInfo = $"TT {inv.InvoiceNo} {inv.PartnerCode}".Trim();
            var qrUrl = activePolicy.IncludeVietQr
                ? VietQrPayloadHelper.BuildVietQrImageUrl(activePolicy.BankBin, activePolicy.BankAccountNo, remain + fee, addInfo, activePolicy.BankAccountName)
                : string.Empty;

            rows.Add(new DunningScheduleInvoiceItem(
                InvoiceId: inv.Id,
                InvoiceNo: inv.InvoiceNo,
                PartnerId: inv.PartnerId,
                PartnerCode: inv.PartnerCode,
                PartnerName: inv.PartnerName,
                ContactEmail: partner?.Email,
                ContactPhone: partner?.Phone,
                InvoiceDate: inv.InvoiceDate,
                DueDate: inv.DueDate,
                DaysOffset: daysOffset,
                DaysOverdue: daysOverdue,
                RemainingAmount: remain,
                LateFeeAmount: fee,
                LateFeeAccrued: inv.LateFeeAccrued,
                TotalPayableAmount: remain + fee,
                MatchedStageId: matchedStage?.Id,
                MatchedStageCode: matchedStage?.StageCode,
                MatchedStageName: matchedStage?.StageName,
                Channel: matchedStage?.Channel ?? "Email Brevo + Zalo ZNS",
                IsDunningPaused: paused,
                DunningPausedUntil: paused ? inv.DunningPausedUntil : null,
                DunningPauseReason: paused ? inv.DunningPauseReason : null,
                DunningPausedBy: paused ? inv.DunningPausedBy : null,
                VietQrUrl: qrUrl,
                LastRemindedAt: invLogs?.FirstOrDefault()?.ExecutedAt,
                ReminderCount: invLogs?.Count ?? 0));
        }

        IEnumerable<DunningScheduleInvoiceItem> filtered = rows;
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
        {
            if (status.Equals("paused", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(r => r.IsDunningPaused);
            else if (status.Equals("active", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(r => !r.IsDunningPaused);
            else if (status.Equals("overdue", StringComparison.OrdinalIgnoreCase))
                filtered = filtered.Where(r => r.DaysOverdue > 0);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            filtered = filtered.Where(r =>
                r.InvoiceNo.Contains(term, StringComparison.OrdinalIgnoreCase)
                || r.PartnerName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || r.PartnerCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (r.MatchedStageName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        var ordered = filtered.OrderByDescending(r => r.DaysOffset).ThenByDescending(r => r.RemainingAmount).ToList();
        var totalRuns = await db.DunningRuns.AsNoTracking().CountAsync(r => !r.IsDryRun, ct);
        var totalLogsSent = await db.DunningExecutionLogs.AsNoTracking().CountAsync(l => l.Status == "Sent", ct);

        return new DunningSchedule(
            ActivePolicy: activePolicy,
            Policies: policies,
            Invoices: ordered,
            TotalOpenInvoices: rows.Count,
            OverdueCount: rows.Count(r => r.DaysOverdue > 0),
            PausedCount: rows.Count(r => r.IsDunningPaused),
            TotalOverdueAmount: rows.Where(r => r.DaysOverdue > 0).Sum(r => r.RemainingAmount),
            TotalLateFeeProjected: rows.Sum(r => r.LateFeeAmount),
            TotalRuns: totalRuns,
            TotalLogsSent: totalLogsSent);
    }

    public async Task<DunningPolicy> UpsertPolicyAsync(int? routeId, DunningPolicyUpsertReq req, string actor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.PolicyName))
            throw new InvalidOperationException("Tên chính sách nhắc nợ không được để trống.");
        if (req.GracePeriodDays < 0 || req.GracePeriodDays > 90)
            throw new InvalidOperationException("Số ngày ân hạn phải trong khoảng 0 đến 90 ngày.");
        if (req.DailyLateFeeRatePct < 0m || req.DailyLateFeeRatePct > 5m)
            throw new InvalidOperationException("Tỷ lệ lãi chậm trả theo ngày phải trong khoảng 0% đến 5%/ngày.");

        var targetId = routeId ?? req.Id;
        var stagesInput = req.Stages is { Count: > 0 } ? req.Stages : DefaultStagesInput();
        if (stagesInput.Any(s => string.IsNullOrWhiteSpace(s.StageName)))
            throw new InvalidOperationException("Mỗi mốc giai đoạn nhắc nợ phải có tên hiển thị.");

        DunningPolicy entity;
        if (targetId is > 0)
        {
            entity = await db.DunningPolicies.Include(p => p.Stages).FirstOrDefaultAsync(p => p.Id == targetId.Value, ct)
                ?? throw new InvalidOperationException("Không tìm thấy chính sách nhắc nợ.");
            db.DunningStages.RemoveRange(entity.Stages);
            entity.Stages.Clear();
        }
        else
        {
            var seq = await db.DunningPolicies.CountAsync(ct) + 1;
            entity = new DunningPolicy
            {
                PolicyCode = string.IsNullOrWhiteSpace(req.PolicyCode) ? $"DUN-POL-{seq:D2}" : req.PolicyCode.Trim().ToUpperInvariant(),
                CreatedAt = DateTime.Now
            };
            if (await db.DunningPolicies.AnyAsync(p => p.PolicyCode == entity.PolicyCode, ct))
                throw new InvalidOperationException($"Mã chính sách '{entity.PolicyCode}' đã tồn tại.");
            db.DunningPolicies.Add(entity);
        }

        if (req.IsDefault)
        {
            var others = await db.DunningPolicies.Where(p => p.Id != entity.Id && p.IsDefault).ToListAsync(ct);
            foreach (var o in others) o.IsDefault = false;
        }

        if (!string.IsNullOrWhiteSpace(req.PolicyCode) && targetId is > 0)
            entity.PolicyCode = req.PolicyCode.Trim().ToUpperInvariant();

        entity.PolicyName = req.PolicyName.Trim();
        entity.Description = req.Description?.Trim();
        entity.IsDefault = req.IsDefault;
        entity.IsActive = req.IsActive;
        entity.AutoRunEnabled = req.AutoRunEnabled;
        entity.GracePeriodDays = req.GracePeriodDays;
        entity.DailyLateFeeRatePct = req.DailyLateFeeRatePct;
        entity.MaxLateFeeRatePct = req.MaxLateFeeRatePct > 0m ? req.MaxLateFeeRatePct : 10.0m;
        entity.LateFeeFlatVnd = Math.Max(0m, req.LateFeeFlatVnd);
        entity.IncludeVietQr = req.IncludeVietQr;
        entity.BankBin = (req.BankBin ?? "").Trim();
        entity.BankAccountNo = (req.BankAccountNo ?? "").Trim();
        entity.BankAccountName = (req.BankAccountName ?? "").Trim();
        if (entity.BankAccountNo.Length == 0)
        {
            var bank = await db.BankAccounts.AsNoTracking()
                .Where(b => b.IsActive && b.AccountKind == "Bank" && b.AccountNumber != "")
                .OrderByDescending(b => b.IsDefault).ThenBy(b => b.Id).FirstOrDefaultAsync(ct);
            entity.BankBin = bank?.VietQrBin ?? "";
            entity.BankAccountNo = bank?.AccountNumber ?? "";
            entity.BankAccountName = bank?.AccountHolder ?? "";
        }
        if (entity.IncludeVietQr && (entity.BankBin.Length == 0 || entity.BankAccountNo.Length == 0))
            throw new InvalidOperationException("Hãy nhập mã BIN và số tài khoản nhận tiền, hoặc tắt mã VietQR.");
        entity.UpdatedAt = DateTime.Now;

        var order = 1;
        foreach (var st in stagesInput.OrderBy(x => x.OffsetDays).ThenBy(x => x.StageOrder))
        {
            var stageCode = string.IsNullOrWhiteSpace(st.StageCode)
                ? (st.OffsetDays < 0 ? $"T_MINUS_{Math.Abs(st.OffsetDays)}" : $"T_PLUS_{st.OffsetDays}")
                : st.StageCode.Trim().ToUpperInvariant();
            entity.Stages.Add(new DunningStage
            {
                StageOrder = order++,
                StageCode = stageCode,
                StageName = st.StageName.Trim(),
                OffsetDays = st.OffsetDays,
                Channel = string.IsNullOrWhiteSpace(st.Channel) ? "Email Brevo + Zalo ZNS" : st.Channel.Trim(),
                SubjectTemplate = string.IsNullOrWhiteSpace(st.SubjectTemplate)
                    ? $"[Nhắc thanh toán] Hóa đơn {{InvoiceNo}} - {{PartnerName}}"
                    : st.SubjectTemplate.Trim(),
                BodyTemplate = string.IsNullOrWhiteSpace(st.BodyTemplate)
                    ? $"Kính gửi {{PartnerName}}, hóa đơn {{InvoiceNo}} còn phải thanh toán {{TotalPayable}}đ (quá hạn {{DaysOverdue}} ngày). Vui lòng quét mã VietQR đính kèm."
                    : st.BodyTemplate.Trim(),
                ApplyLateFee = st.ApplyLateFee,
                LateFeeRatePct = Math.Max(0m, st.LateFeeRatePct),
                EscalateToLegal = st.EscalateToLegal,
                IsActive = st.IsActive
            });
        }

        db.AuditLogs.Add(new AuditLog
        {
            Action = targetId is > 0 ? "UPDATE_DUNNING_POLICY" : "CREATE_DUNNING_POLICY",
            EntityType = "DunningPolicy",
            EntityId = entity.PolicyCode,
            Actor = actor,
            Details = $"Cấu hình lịch nhắc nợ {entity.PolicyName} ({entity.Stages.Count} mốc giai đoạn, ân hạn {entity.GracePeriodDays} ngày, lãi {entity.DailyLateFeeRatePct}%/ngày)",
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync(ct);
        entity.Stages = entity.Stages.OrderBy(s => s.OffsetDays).ThenBy(s => s.StageOrder).ToList();
        return entity;
    }

    public async Task<DunningRunPreviewResult> PreviewRunAsync(DunningRunRequest? req, CancellationToken ct = default)
    {
        var policy = await ResolvePolicyAsync(req?.PolicyId, ct);
        var asOf = (req?.AsOfDate ?? DateTime.Today).Date;
        var now = DateTime.Now;
        var previewRunNo = $"PREVIEW-{DateTime.Now:yyMMddHHmmss}";

        var items = await EvaluateCandidatesAsync(policy, req?.InvoiceIds, asOf, now, req?.ChannelOverride, ct);
        var eligible = items.Where(i => i.ActionStatus == "Ready").ToList();

        return new DunningRunPreviewResult(
            RunNo: previewRunNo,
            PolicyId: policy.Id,
            PolicyName: policy.PolicyName,
            AsOfDate: asOf,
            TotalEvaluated: items.Count,
            EligibleCount: eligible.Count,
            SkippedPausedCount: items.Count(i => i.ActionStatus == "SkippedPaused"),
            SkippedDuplicateCount: items.Count(i => i.ActionStatus == "SkippedDuplicate"),
            TotalOverdueAmount: eligible.Where(i => i.DaysOverdue > 0).Sum(i => i.PrincipalAmount),
            TotalLateFeeAmount: eligible.Sum(i => i.LateFeeAmount),
            Items: items);
    }

    public async Task<DunningExecuteResult> ExecuteRunAsync(DunningRunRequest? req, string actor, CancellationToken ct = default)
    {
        var policy = await ResolvePolicyAsync(req?.PolicyId, ct);
        var asOf = (req?.AsOfDate ?? DateTime.Today).Date;
        var now = DateTime.Now;
        var skipDup = req?.SkipDuplicates ?? false;

        var candidates = await EvaluateCandidatesAsync(policy, req?.InvoiceIds, asOf, now, req?.ChannelOverride, ct);
        var seq = await db.DunningRuns.CountAsync(ct) + 1;
        var runNo = $"DRUN-{now:yyMMdd}-{seq:D4}";

        var run = new DunningRun
        {
            RunNo = runNo,
            DunningPolicyId = policy.Id,
            PolicyName = policy.PolicyName,
            IsDryRun = false,
            TriggeredBy = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            TotalEvaluated = candidates.Count,
            ExecutedAt = now
        };
        db.DunningRuns.Add(run);
        await db.SaveChangesAsync(ct);

        var targetIds = candidates.Select(c => c.InvoiceId).ToHashSet();
        var trackedInvoices = targetIds.Count > 0
            ? await db.ArApInvoices.Where(i => targetIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct)
            : new Dictionary<int, ArApInvoice>();

        var trackedSchedules = await db.ArDunningSchedules
            .Where(s => s.InvoiceId.HasValue && targetIds.Contains(s.InvoiceId.Value))
            .ToListAsync(ct);
        var scheduleByInvoiceId = trackedSchedules
            .GroupBy(s => s.InvoiceId!.Value)
            .ToDictionary(g => g.Key, g => g.First());

        var logs = new List<DunningExecutionLog>(candidates.Count);
        var sentCount = 0;
        var pausedCount = 0;
        var dupCount = 0;
        decimal totalLateFee = 0m;
        decimal totalOverdue = 0m;

        foreach (var item in candidates)
        {
            string logStatus;
            string providerRef;
            string message;

            if (item.IsPaused)
            {
                logStatus = "SkippedPaused";
                providerRef = "-";
                message = string.IsNullOrWhiteSpace(item.PauseReason)
                    ? "Bỏ qua: hóa đơn đang tạm dừng nhắc nợ."
                    : $"Bỏ qua (Tạm dừng nhắc nợ): {item.PauseReason}";
                pausedCount++;
            }
            else if (skipDup && item.AlreadySentForStage)
            {
                logStatus = "SkippedDuplicate";
                providerRef = "-";
                message = $"Bỏ qua: đã gửi nhắc mốc {item.StageCode} trong 24 giờ gần nhất.";
                dupCount++;
            }
            else
            {
                logStatus = "Sent";
                var prefix = item.Channel.Contains("ZNS", StringComparison.OrdinalIgnoreCase) ? "BREVO+ZNS" : "BREVO";
                providerRef = $"{prefix}-{now:yyMMddHHmm}-{item.PartnerCode}";
                message = string.IsNullOrWhiteSpace(req?.Note)
                    ? $"Đã gửi [{item.StageName}] kèm VietQR ({item.TotalPayableAmount:N0}đ, phí chậm trả {item.LateFeeAmount:N0}đ)."
                    : req!.Note!.Trim();
                sentCount++;
                totalLateFee += item.LateFeeAmount;
                if (item.DaysOverdue > 0) totalOverdue += item.PrincipalAmount;

                if ((req?.ApplyLateFeeToInvoice ?? true) && item.LateFeeAmount > 0m && trackedInvoices.TryGetValue(item.InvoiceId, out var inv))
                {
                    if (item.LateFeeAmount > inv.LateFeeAccrued)
                        inv.LateFeeAccrued = item.LateFeeAmount;
                }

                if (scheduleByInvoiceId.TryGetValue(item.InvoiceId, out var arSch))
                {
                    arSch.SentCount += 1;
                    arSch.LastSentAt = now;
                    arSch.LastBatchRef = runNo;
                    arSch.Status = item.StageCode == "T_PLUS_30" ? "Escalated" : "Sent";
                    arSch.UpdatedAt = now;
                }
            }

            var log = new DunningExecutionLog
            {
                DunningRunId = run.Id,
                RunNo = runNo,
                InvoiceId = item.InvoiceId,
                InvoiceNo = item.InvoiceNo,
                PartnerId = item.PartnerId,
                PartnerCode = item.PartnerCode,
                PartnerName = item.PartnerName,
                StageId = item.StageId,
                StageCode = item.StageCode,
                StageName = item.StageName,
                OffsetDays = item.OffsetDays,
                DaysOverdue = item.DaysOverdue,
                Channel = item.Channel,
                PrincipalAmount = item.PrincipalAmount,
                LateFeeAmount = item.LateFeeAmount,
                TotalPayableAmount = item.TotalPayableAmount,
                VietQrUrl = item.VietQrUrl,
                ProviderRef = providerRef,
                Status = logStatus,
                Message = message,
                ExecutedBy = run.TriggeredBy,
                ExecutedAt = now
            };
            logs.Add(log);
            db.DunningExecutionLogs.Add(log);
        }

        run.EligibleCount = sentCount;
        run.SkippedPausedCount = pausedCount;
        run.SentCount = sentCount;
        run.TotalOverdueAmount = totalOverdue;
        run.TotalLateFeeAmount = totalLateFee;
        run.Status = sentCount == 0 && pausedCount > 0 ? "Partial" : "Completed";

        db.AuditLogs.Add(new AuditLog
        {
            Action = "DUNNING_RUN_EXECUTED",
            EntityType = "DunningRun",
            EntityId = runNo,
            Actor = run.TriggeredBy,
            Details = $"Chạy nhắc nợ {runNo} ({policy.PolicyName}): Đã gửi {sentCount}, Tạm dừng bỏ qua {pausedCount}, Phí chậm trả {totalLateFee:N0}đ",
            CreatedAt = now
        });

        await db.SaveChangesAsync(ct);

        return new DunningExecuteResult(
            Run: run,
            Logs: logs,
            SentCount: sentCount,
            SkippedPausedCount: pausedCount,
            SkippedDuplicateCount: dupCount,
            TotalLateFeeAmount: totalLateFee,
            Message: $"Hoàn tất đợt nhắc nợ {runNo}: Đã gửi {sentCount} thông báo kèm VietQR (bỏ qua {pausedCount} hóa đơn tạm dừng).");
    }

    public async Task<PauseDunningResult?> PauseInvoiceDunningAsync(int invoiceId, PauseDunningRequest req, string actor, CancellationToken ct = default)
    {
        var inv = await db.ArApInvoices.FirstOrDefaultAsync(i => i.Id == invoiceId, ct);
        if (inv is null) return null;

        var effectiveActor = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim();
        inv.IsDunningPaused = req.Paused;
        inv.DunningPausedUntil = req.Paused ? req.PausedUntil : null;
        inv.DunningPauseReason = req.Paused
            ? (string.IsNullOrWhiteSpace(req.Reason) ? "Tạm dừng nhắc nợ theo thỏa thuận gia hạn với khách hàng" : req.Reason.Trim())
            : null;
        inv.DunningPausedBy = req.Paused ? effectiveActor : null;

        db.AuditLogs.Add(new AuditLog
        {
            Action = req.Paused ? "PAUSE_INVOICE_DUNNING" : "RESUME_INVOICE_DUNNING",
            EntityType = "ArApInvoice",
            EntityId = inv.InvoiceNo,
            Actor = effectiveActor,
            Details = req.Paused
                ? $"Tạm dừng nhắc nợ HĐ {inv.InvoiceNo}: {inv.DunningPauseReason}"
                : $"Kích hoạt lại nhắc nợ HĐ {inv.InvoiceNo}",
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync(ct);

        return new PauseDunningResult(
            InvoiceId: inv.Id,
            InvoiceNo: inv.InvoiceNo,
            IsDunningPaused: inv.IsDunningPaused,
            DunningPausedUntil: inv.DunningPausedUntil,
            DunningPauseReason: inv.DunningPauseReason,
            DunningPausedBy: inv.DunningPausedBy,
            Message: inv.IsDunningPaused
                ? $"Đã tạm dừng nhắc nợ hóa đơn {inv.InvoiceNo}."
                : $"Đã kích hoạt lại nhắc nợ cho hóa đơn {inv.InvoiceNo}.");
    }

    public async Task<DunningLogsResult> GetLogsAsync(int? invoiceId, string? runNo, string? status, string? stageCode, string? search, int take = 100, CancellationToken ct = default)
    {
        var limit = Math.Clamp(take, 1, 500);
        IQueryable<DunningExecutionLog> query = db.DunningExecutionLogs.AsNoTracking();
        if (invoiceId is > 0) query = query.Where(l => l.InvoiceId == invoiceId.Value);
        if (!string.IsNullOrWhiteSpace(runNo)) query = query.Where(l => l.RunNo == runNo.Trim());
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            query = query.Where(l => l.Status == status.Trim());
        if (!string.IsNullOrWhiteSpace(stageCode) && !stageCode.Equals("all", StringComparison.OrdinalIgnoreCase))
            query = query.Where(l => l.StageCode == stageCode.Trim());

        var logs = await query.OrderByDescending(l => l.ExecutedAt).ThenByDescending(l => l.Id).Take(limit).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            logs = logs.Where(l =>
                l.InvoiceNo.Contains(term, StringComparison.OrdinalIgnoreCase)
                || l.PartnerName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || l.RunNo.Contains(term, StringComparison.OrdinalIgnoreCase)
                || l.ProviderRef.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var runs = await db.DunningRuns.AsNoTracking().OrderByDescending(r => r.ExecutedAt).Take(30).ToListAsync(ct);
        return new DunningLogsResult(logs, runs, logs.Count);
    }

    private async Task<DunningPolicy> ResolvePolicyAsync(int? policyId, CancellationToken ct)
    {
        DunningPolicy? policy = null;
        if (policyId is > 0)
        {
            policy = await db.DunningPolicies.Include(p => p.Stages).AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == policyId.Value, ct);
        }
        policy ??= await db.DunningPolicies.Include(p => p.Stages).AsNoTracking()
            .OrderByDescending(p => p.IsDefault).ThenBy(p => p.Id)
            .FirstOrDefaultAsync(p => p.IsActive, ct);

        policy ??= BuildFallbackPolicy();
        policy.Stages = policy.Stages.OrderBy(s => s.OffsetDays).ThenBy(s => s.StageOrder).ToList();
        return policy;
    }

    private async Task<List<DunningRunPreviewItem>> EvaluateCandidatesAsync(
        DunningPolicy policy,
        List<int>? invoiceIds,
        DateTime asOfDate,
        DateTime now,
        string? channelOverride,
        CancellationToken ct)
    {
        var openInvoices = (await db.ArApInvoices.AsNoTracking()
            .Where(i => i.InvoiceKind == "AR" && i.Status != "Draft" && i.Status != "Cancelled" && i.Status != "Paid")
            .ToListAsync(ct))
            .Where(i => i.RemainingAmount > 0m)
            .ToList();

        if (invoiceIds is { Count: > 0 })
        {
            var idSet = invoiceIds.ToHashSet();
            openInvoices = openInvoices.Where(i => idSet.Contains(i.Id)).ToList();
        }

        var cutoff24h = now.AddHours(-24);
        var recentSent = await db.DunningExecutionLogs.AsNoTracking()
            .Where(l => l.Status == "Sent" && l.ExecutedAt >= cutoff24h)
            .Select(l => new { l.InvoiceId, l.StageCode })
            .ToListAsync(ct);
        var sentSet = recentSent.Select(x => $"{x.InvoiceId}:{x.StageCode}").ToHashSet(StringComparer.OrdinalIgnoreCase);

        var items = new List<DunningRunPreviewItem>();
        foreach (var inv in openInvoices.OrderBy(i => i.DueDate))
        {
            var remain = inv.RemainingAmount;
            var daysOffset = (asOfDate - inv.DueDate.Date).Days;
            var daysOverdue = Math.Max(0, daysOffset);
            var stage = MatchStage(policy.Stages, daysOffset);
            if (stage is null) continue;

            var ratePct = stage.LateFeeRatePct > 0m ? stage.LateFeeRatePct : policy.DailyLateFeeRatePct;
            var lateFee = stage.ApplyLateFee
                ? LateFeeCalculator.Calculate(remain, daysOverdue, policy.GracePeriodDays, ratePct, policy.MaxLateFeeRatePct, policy.LateFeeFlatVnd).FinalLateFee
                : 0m;
            var totalPayable = remain + lateFee;
            var paused = IsPaused(inv, now);
            var dup = sentSet.Contains($"{inv.Id}:{stage.StageCode}");
            var channel = string.IsNullOrWhiteSpace(channelOverride) ? stage.Channel : channelOverride.Trim();
            var addInfo = $"TT {inv.InvoiceNo} {inv.PartnerCode}".Trim();
            var qrUrl = policy.IncludeVietQr
                ? VietQrPayloadHelper.BuildVietQrImageUrl(policy.BankBin, policy.BankAccountNo, totalPayable, addInfo, policy.BankAccountName)
                : string.Empty;

            var actionStatus = paused ? "SkippedPaused" : dup ? "SkippedDuplicate" : "Ready";
            items.Add(new DunningRunPreviewItem(
                InvoiceId: inv.Id,
                InvoiceNo: inv.InvoiceNo,
                PartnerId: inv.PartnerId,
                PartnerCode: inv.PartnerCode,
                PartnerName: inv.PartnerName,
                DueDate: inv.DueDate,
                DaysOffset: daysOffset,
                DaysOverdue: daysOverdue,
                StageId: stage.Id > 0 ? stage.Id : null,
                StageCode: stage.StageCode,
                StageName: stage.StageName,
                OffsetDays: stage.OffsetDays,
                Channel: channel,
                PrincipalAmount: remain,
                LateFeeAmount: lateFee,
                TotalPayableAmount: totalPayable,
                IsPaused: paused,
                PauseReason: paused ? inv.DunningPauseReason : null,
                AlreadySentForStage: dup,
                ActionStatus: actionStatus,
                VietQrUrl: qrUrl));
        }

        return items;
    }

    private static DunningStage? MatchStage(List<DunningStage> stages, int daysOffset)
    {
        var active = stages.Where(s => s.IsActive).OrderBy(s => s.OffsetDays).ThenBy(s => s.StageOrder).ToList();
        DunningStage? matched = null;
        foreach (var st in active)
        {
            if (daysOffset >= st.OffsetDays) matched = st;
        }
        return matched;
    }

    private static bool IsPaused(ArApInvoice inv, DateTime now)
        => inv.IsDunningPaused && (!inv.DunningPausedUntil.HasValue || inv.DunningPausedUntil.Value > now);

    private static List<DunningStageInput> DefaultStagesInput() =>
    [
        new(null, 1, "T_MINUS_3", "Nhắc nhẹ trước hạn (T-3)", -3, "Email Brevo", null, null, false, 0m, false, true),
        new(null, 2, "T_PLUS_3", "Nhắc lần 1 quá hạn + VietQR (T+3)", 3, "Email Brevo + Zalo ZNS", null, null, false, 0m, false, true),
        new(null, 3, "T_PLUS_10", "Cảnh báo quá hạn + Phí chậm trả (T+10)", 10, "Email Brevo + Zalo ZNS", null, null, true, 0.05m, false, true),
        new(null, 4, "T_PLUS_30", "Thông báo thu hồi công nợ & Pháp chế (T+30)", 30, "Email + ZNS + Pháp chế", null, null, true, 0.05m, true, true)
    ];

    private static DunningPolicy BuildFallbackPolicy() => new()
    {
        PolicyCode = "DUN-STD-01",
        PolicyName = "Chính sách nhắc nợ B2B Chuẩn (T-3 → T+30)",
        IsDefault = true,
        IsActive = true,
        AutoRunEnabled = true,
        GracePeriodDays = 3,
        DailyLateFeeRatePct = 0.05m,
        MaxLateFeeRatePct = 10.0m,
        IncludeVietQr = true,
        Stages = DefaultStagesInput().Select((s, idx) => new DunningStage
        {
            StageOrder = idx + 1,
            StageCode = s.StageCode!,
            StageName = s.StageName,
            OffsetDays = s.OffsetDays,
            Channel = s.Channel!,
            ApplyLateFee = s.ApplyLateFee,
            LateFeeRatePct = s.LateFeeRatePct,
            EscalateToLegal = s.EscalateToLegal,
            IsActive = true
        }).ToList()
    };
}

/// <summary>Worker nền định kỳ kiểm tra hóa đơn quá hạn và chạy lịch nhắc nợ tự động theo chính sách từng đơn vị.</summary>
public sealed class OverdueReminderWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<OverdueReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalMin = int.TryParse(Environment.GetEnvironmentVariable("DUNNING_WORKER_INTERVAL_MINUTES"), out var m) && m >= 1
            ? m
            : 15;

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(12), stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "OverdueReminderWorker cycle encountered an error and will retry next interval.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(intervalMin), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async Task<int> RunCycleAsync(CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // Hai tiến trình cùng chạy lúc deploy: tiến trình sau đợi rồi mới xét, để không làm trùng.
        await using var one = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(db.Database.GetConnectionString()!, "miniaccounting-dunning", ct);
        var orgIds = await db.Orgs.AsNoTracking().Select(o => o.Id).ToListAsync(ct);
        var totalSent = 0;

        foreach (var orgId in orgIds)
        {
            using var orgScope = scopeFactory.CreateScope();
            var tenant = orgScope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenant.OrgId = orgId;
            var orgDb = orgScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var svc = orgScope.ServiceProvider.GetRequiredService<IDunningAutomationService>();

            var autoEnabled = await orgDb.DunningPolicies.AsNoTracking()
                .AnyAsync(p => p.IsActive && p.AutoRunEnabled, ct);
            if (!autoEnabled) continue;

            var preview = await svc.PreviewRunAsync(new DunningRunRequest(SkipDuplicates: true), ct);
            if (preview.EligibleCount == 0 || preview.Items.All(i => i.AlreadySentForStage || i.IsPaused)) continue;

            var res = await svc.ExecuteRunAsync(new DunningRunRequest(SkipDuplicates: true, ApplyLateFeeToInvoice: true), "OverdueReminderWorker", ct);
            totalSent += res.SentCount;
        }

        return totalSent;
    }
}
