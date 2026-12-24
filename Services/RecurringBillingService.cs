using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MiniAccounting.Data;
using MiniAccounting.Models;

namespace MiniAccounting.Services;

/// <summary>DTO hiển thị lịch lập hóa đơn định kỳ (BillingSchedule).</summary>
public record BillingSchedule(
    int Id,
    string ScheduleCode,
    string ScheduleName,
    int PartnerId,
    string PartnerCode,
    string PartnerName,
    int? SubscriptionPlanId,
    string? PlanCode,
    string? PlanName,
    string Frequency,
    int IntervalCount,
    int DayOfMonth,
    decimal Subtotal,
    decimal VatRate,
    decimal VatAmount,
    decimal TotalAmount,
    decimal NormalizedMrr,
    string PaymentMethod,
    int? CostCenterId,
    string? CostCenterCode,
    bool AutoIssue,
    DateTime StartDate,
    DateTime NextRunDate,
    DateTime? EndDate,
    DateTime? LastRunDate,
    int? LastInvoiceId,
    string? LastInvoiceNo,
    int RunCount,
    string Status,
    DateTime? PausedAt,
    string? PauseReason,
    string? Notes);

public record RecurringInvoice(
    int InvoiceId,
    string InvoiceNo,
    string PartnerName,
    DateTime InvoiceDate,
    DateTime DueDate,
    decimal Subtotal,
    decimal VatAmount,
    decimal TotalAmount,
    string Status,
    int? JournalEntryId,
    string? EntryNo);

public record GenerateRecurringRun(
    BillingSchedule Schedule,
    RecurringInvoice? Invoice,
    RecurringRunHistory History,
    bool Skipped,
    string Message);

public record RecurringScheduleUpsertReq(
    int? Id = null,
    string? ScheduleCode = null,
    string ScheduleName = "",
    int PartnerId = 0,
    int? SubscriptionPlanId = null,
    string Frequency = "Monthly",
    int IntervalCount = 1,
    int DayOfMonth = 1,
    decimal Subtotal = 0m,
    decimal VatRate = 10m,
    string? PaymentMethod = "BankTransfer",
    int? CostCenterId = null,
    bool AutoIssue = true,
    DateTime? StartDate = null,
    DateTime? NextRunDate = null,
    DateTime? EndDate = null,
    string? Notes = null);

public record PauseResumeRecurringReq(
    string? Reason = null,
    DateTime? NextRunDate = null);

public record SubscriptionPlanUpsertReq(
    int? Id = null,
    string? PlanCode = null,
    string PlanName = "",
    string BillingCycle = "Monthly",
    decimal UnitPrice = 0m,
    decimal VatRate = 10m,
    string? RevenueAccountCode = "511",
    string? Description = null,
    bool IsActive = true);

public record RecurringSummaryDto(
    decimal Mrr,
    decimal Arr,
    int ActiveCount,
    int PausedCount,
    int DueCount,
    int TotalGeneratedCount,
    decimal TotalGeneratedRevenue);

public record RecurringSchedulesOverview(
    List<BillingSchedule> Items,
    List<SubscriptionPlan> Plans,
    List<RecurringRunHistory> History,
    RecurringSummaryDto Summary);

public record RecurringForecastItemDto(
    int ScheduleId,
    string ScheduleCode,
    string ScheduleName,
    string PartnerName,
    string Frequency,
    DateTime ProjectedDate,
    decimal Subtotal,
    decimal VatAmount,
    decimal TotalAmount);

public record RecurringForecastMonthDto(
    string MonthCode,
    string MonthLabel,
    DateTime MonthStart,
    DateTime MonthEnd,
    int InvoiceCount,
    decimal ExpectedSubtotal,
    decimal ExpectedVat,
    decimal ExpectedTotal,
    List<RecurringForecastItemDto> Items);

public record RecurringForecastResult(
    int Months,
    decimal CurrentMrr,
    decimal CurrentArr,
    decimal TotalProjectedSubtotal,
    decimal TotalProjectedVat,
    decimal TotalProjectedTotal,
    List<RecurringForecastMonthDto> Buckets);

public interface IRecurringBillingService
{
    Task<RecurringSchedulesOverview> GetSchedulesAsync(string? status, string? frequency, string? search, CancellationToken ct = default);
    Task<BillingSchedule> UpsertScheduleAsync(int? routeId, RecurringScheduleUpsertReq req, string actor, CancellationToken ct = default);
    Task<BillingSchedule?> PauseScheduleAsync(int id, string? reason, string actor, CancellationToken ct = default);
    Task<BillingSchedule?> ResumeScheduleAsync(int id, DateTime? nextRunDate, string actor, CancellationToken ct = default);
    Task<GenerateRecurringRun> GenerateRecurringRunAsync(int scheduleId, string runMode, string actor, DateTime? billingDateOverride = null, CancellationToken ct = default);
    Task<RecurringForecastResult> GetForecastAsync(int months = 6, CancellationToken ct = default);
    Task<List<SubscriptionPlan>> GetPlansAsync(CancellationToken ct = default);
    Task<SubscriptionPlan> SavePlanAsync(SubscriptionPlanUpsertReq req, string actor, CancellationToken ct = default);
    Task<int> ProcessDueSchedulesAsync(string actor, CancellationToken ct = default);
}

public sealed class RecurringBillingService(AppDbContext db, IAccountingService acc) : IRecurringBillingService
{
    public static decimal ComputeNormalizedMrr(string frequency, int intervalCount, decimal subtotal)
    {
        var interval = Math.Max(1, intervalCount);
        return frequency switch
        {
            "Quarterly" => Math.Round(subtotal / (3m * interval), 0, MidpointRounding.AwayFromZero),
            "Yearly" => Math.Round(subtotal / (12m * interval), 0, MidpointRounding.AwayFromZero),
            _ => Math.Round(subtotal / interval, 0, MidpointRounding.AwayFromZero)
        };
    }

    public static DateTime ComputeNextRunDate(DateTime currentBillingDate, string frequency, int intervalCount, int dayOfMonth)
    {
        var interval = Math.Max(1, intervalCount);
        var nextBase = frequency switch
        {
            "Quarterly" => currentBillingDate.AddMonths(3 * interval),
            "Yearly" => currentBillingDate.AddYears(interval),
            _ => currentBillingDate.AddMonths(interval)
        };
        var targetDay = Math.Clamp(dayOfMonth, 1, 28);
        var clampedDay = Math.Min(targetDay, DateTime.DaysInMonth(nextBase.Year, nextBase.Month));
        return new DateTime(nextBase.Year, nextBase.Month, clampedDay);
    }

    private static string NormalizeFrequency(string? raw)
    {
        var v = (raw ?? "Monthly").Trim();
        if (v.Equals("Quarterly", StringComparison.OrdinalIgnoreCase)) return "Quarterly";
        if (v.Equals("Yearly", StringComparison.OrdinalIgnoreCase) || v.Equals("Annual", StringComparison.OrdinalIgnoreCase)) return "Yearly";
        return "Monthly";
    }

    private static BillingSchedule ToDto(RecurringSchedule s) => new(
        Id: s.Id,
        ScheduleCode: s.ScheduleCode,
        ScheduleName: s.ScheduleName,
        PartnerId: s.PartnerId,
        PartnerCode: s.PartnerCode,
        PartnerName: s.PartnerName,
        SubscriptionPlanId: s.SubscriptionPlanId,
        PlanCode: s.PlanCode,
        PlanName: s.PlanName,
        Frequency: s.Frequency,
        IntervalCount: s.IntervalCount,
        DayOfMonth: s.DayOfMonth,
        Subtotal: s.Subtotal,
        VatRate: s.VatRate,
        VatAmount: s.VatAmount,
        TotalAmount: s.TotalAmount,
        NormalizedMrr: s.Status == "Active" ? ComputeNormalizedMrr(s.Frequency, s.IntervalCount, s.Subtotal) : 0m,
        PaymentMethod: s.PaymentMethod,
        CostCenterId: s.CostCenterId,
        CostCenterCode: s.CostCenterCode,
        AutoIssue: s.AutoIssue,
        StartDate: s.StartDate,
        NextRunDate: s.NextRunDate,
        EndDate: s.EndDate,
        LastRunDate: s.LastRunDate,
        LastInvoiceId: s.LastInvoiceId,
        LastInvoiceNo: s.LastInvoiceNo,
        RunCount: s.RunCount,
        Status: s.Status,
        PausedAt: s.PausedAt,
        PauseReason: s.PauseReason,
        Notes: s.Notes);

    public async Task<RecurringSchedulesOverview> GetSchedulesAsync(string? status, string? frequency, string? search, CancellationToken ct = default)
    {
        var all = await db.RecurringSchedules.AsNoTracking()
            .OrderByDescending(s => s.Status == "Active")
            .ThenBy(s => s.NextRunDate)
            .ThenByDescending(s => s.Id)
            .ToListAsync(ct);

        var plans = await db.SubscriptionPlans.AsNoTracking()
            .OrderBy(p => p.PlanCode)
            .ToListAsync(ct);

        var history = await db.RecurringRunHistories.AsNoTracking()
            .OrderByDescending(h => h.ExecutedAt)
            .ThenByDescending(h => h.Id)
            .Take(80)
            .ToListAsync(ct);

        var today = DateTime.Today;
        var active = all.Where(s => s.Status == "Active").ToList();
        var mrr = active.Sum(s => ComputeNormalizedMrr(s.Frequency, s.IntervalCount, s.Subtotal));
        var arr = mrr * 12m;
        var allSuccessHistory = await db.RecurringRunHistories.AsNoTracking()
            .Where(h => h.Status == "Success")
            .ToListAsync(ct);

        var summary = new RecurringSummaryDto(
            Mrr: mrr,
            Arr: arr,
            ActiveCount: active.Count,
            PausedCount: all.Count(s => s.Status == "Paused"),
            DueCount: active.Count(s => s.NextRunDate.Date <= today),
            TotalGeneratedCount: allSuccessHistory.Count,
            TotalGeneratedRevenue: allSuccessHistory.Sum(h => h.Subtotal));

        IEnumerable<RecurringSchedule> q = all;
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            q = q.Where(s => s.Status.Equals(status.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(frequency) && !frequency.Equals("all", StringComparison.OrdinalIgnoreCase))
            q = q.Where(s => s.Frequency.Equals(frequency.Trim(), StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            q = q.Where(s =>
                s.ScheduleCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.ScheduleName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || s.PartnerName.Contains(term, StringComparison.OrdinalIgnoreCase)
                || (s.PlanName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false));
        }

        return new RecurringSchedulesOverview(
            Items: q.Select(ToDto).ToList(),
            Plans: plans,
            History: history,
            Summary: summary);
    }

    public async Task<BillingSchedule> UpsertScheduleAsync(int? routeId, RecurringScheduleUpsertReq req, string actor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.ScheduleName))
            throw new InvalidOperationException("Tên lịch hóa đơn định kỳ không được để trống.");

        var partner = await db.Partners.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.PartnerId, ct)
            ?? throw new InvalidOperationException("Vui lòng chọn Khách hàng / Đối tác công nợ hợp lệ.");

        SubscriptionPlan? plan = null;
        if (req.SubscriptionPlanId is > 0)
        {
            plan = await db.SubscriptionPlans.AsNoTracking().FirstOrDefaultAsync(p => p.Id == req.SubscriptionPlanId.Value, ct)
                ?? throw new InvalidOperationException("Không tìm thấy gói dịch vụ đã chọn.");
        }

        var subtotal = req.Subtotal > 0m ? req.Subtotal : (plan?.UnitPrice ?? 0m);
        if (subtotal <= 0m)
            throw new InvalidOperationException("Giá trị hóa đơn định kỳ trước thuế phải lớn hơn 0.");

        var freq = NormalizeFrequency(string.IsNullOrWhiteSpace(req.Frequency) && plan != null ? plan.BillingCycle : req.Frequency);
        var vatRate = req.VatRate >= 0m ? req.VatRate : (plan?.VatRate ?? 10m);
        var vatAmount = Math.Round(subtotal * vatRate / 100m, 0, MidpointRounding.AwayFromZero);
        var totalAmount = subtotal + vatAmount;
        var interval = Math.Clamp(req.IntervalCount, 1, 12);
        var dayOfMonth = Math.Clamp(req.DayOfMonth, 1, 28);
        var startDate = (req.StartDate ?? DateTime.Today).Date;
        var nextRun = (req.NextRunDate ?? startDate).Date;
        if (req.EndDate.HasValue && req.EndDate.Value.Date < startDate)
            throw new InvalidOperationException("Ngày kết thúc hợp đồng định kỳ phải lớn hơn hoặc bằng ngày bắt đầu.");

        CostCenter? cc = null;
        if (req.CostCenterId is > 0)
            cc = await db.CostCenters.AsNoTracking().FirstOrDefaultAsync(c => c.Id == req.CostCenterId.Value, ct);

        var targetId = routeId ?? req.Id;
        RecurringSchedule entity;
        if (targetId is > 0)
        {
            entity = await db.RecurringSchedules.FirstOrDefaultAsync(s => s.Id == targetId.Value, ct)
                ?? throw new InvalidOperationException("Không tìm thấy lịch hóa đơn định kỳ.");
        }
        else
        {
            var seq = await db.RecurringSchedules.CountAsync(ct) + 1;
            var code = string.IsNullOrWhiteSpace(req.ScheduleCode)
                ? $"REC-{DateTime.Today:yyMM}-{seq:D4}"
                : req.ScheduleCode.Trim().ToUpperInvariant();
            if (await db.RecurringSchedules.AnyAsync(s => s.ScheduleCode == code, ct))
                throw new InvalidOperationException($"Mã lịch định kỳ '{code}' đã tồn tại.");
            entity = new RecurringSchedule
            {
                ScheduleCode = code,
                Status = "Active",
                CreatedAt = DateTime.Now
            };
            db.RecurringSchedules.Add(entity);
        }

        if (!string.IsNullOrWhiteSpace(req.ScheduleCode) && targetId is > 0)
            entity.ScheduleCode = req.ScheduleCode.Trim().ToUpperInvariant();

        entity.ScheduleName = req.ScheduleName.Trim();
        entity.PartnerId = partner.Id;
        entity.PartnerCode = partner.PartnerCode;
        entity.PartnerName = partner.PartnerName;
        entity.SubscriptionPlanId = plan?.Id;
        entity.PlanCode = plan?.PlanCode;
        entity.PlanName = plan?.PlanName;
        entity.InvoiceKind = "AR";
        entity.Frequency = freq;
        entity.IntervalCount = interval;
        entity.DayOfMonth = dayOfMonth;
        entity.Subtotal = subtotal;
        entity.VatRate = vatRate;
        entity.VatAmount = vatAmount;
        entity.TotalAmount = totalAmount;
        entity.PaymentMethod = string.IsNullOrWhiteSpace(req.PaymentMethod) ? "BankTransfer" : req.PaymentMethod.Trim();
        entity.CostCenterId = cc?.Id;
        entity.CostCenterCode = cc?.Code;
        entity.AutoIssue = req.AutoIssue;
        entity.StartDate = startDate;
        entity.NextRunDate = nextRun;
        entity.EndDate = req.EndDate?.Date;
        entity.Notes = req.Notes?.Trim();
        entity.UpdatedAt = DateTime.Now;

        db.AuditLogs.Add(new AuditLog
        {
            Action = targetId is > 0 ? "UPDATE_RECURRING_SCHEDULE" : "CREATE_RECURRING_SCHEDULE",
            EntityType = "RecurringSchedule",
            EntityId = entity.ScheduleCode,
            Actor = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            Details = $"{entity.ScheduleName} — {partner.PartnerName}, {freq}, {totalAmount:N0}đ/kỳ",
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<BillingSchedule?> PauseScheduleAsync(int id, string? reason, string actor, CancellationToken ct = default)
    {
        var sch = await db.RecurringSchedules.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sch is null) return null;
        if (sch.Status == "Completed" || sch.Status == "Cancelled")
            throw new InvalidOperationException($"Không thể tạm dừng lịch định kỳ đang ở trạng thái {sch.Status}.");

        sch.Status = "Paused";
        sch.PausedAt = DateTime.Now;
        sch.PauseReason = string.IsNullOrWhiteSpace(reason) ? "Tạm dừng theo yêu cầu điều chỉnh gói dịch vụ" : reason.Trim();
        sch.UpdatedAt = DateTime.Now;

        db.AuditLogs.Add(new AuditLog
        {
            Action = "PAUSE_RECURRING_SCHEDULE",
            EntityType = "RecurringSchedule",
            EntityId = sch.ScheduleCode,
            Actor = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            Details = $"Tạm dừng lịch {sch.ScheduleCode} ({sch.PartnerName}): {sch.PauseReason}",
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync(ct);
        return ToDto(sch);
    }

    public async Task<BillingSchedule?> ResumeScheduleAsync(int id, DateTime? nextRunDate, string actor, CancellationToken ct = default)
    {
        var sch = await db.RecurringSchedules.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (sch is null) return null;
        if (sch.Status == "Cancelled")
            throw new InvalidOperationException("Không thể khôi phục lịch định kỳ đã hủy.");

        sch.Status = "Active";
        sch.PausedAt = null;
        sch.PauseReason = null;
        if (nextRunDate.HasValue)
            sch.NextRunDate = nextRunDate.Value.Date;
        else if (sch.NextRunDate.Date < DateTime.Today)
            sch.NextRunDate = DateTime.Today;
        sch.UpdatedAt = DateTime.Now;

        db.AuditLogs.Add(new AuditLog
        {
            Action = "RESUME_RECURRING_SCHEDULE",
            EntityType = "RecurringSchedule",
            EntityId = sch.ScheduleCode,
            Actor = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            Details = $"Kích hoạt lại lịch {sch.ScheduleCode} ({sch.PartnerName}), kỳ chạy tiếp theo {sch.NextRunDate:dd/MM/yyyy}",
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync(ct);
        return ToDto(sch);
    }

    public async Task<GenerateRecurringRun> GenerateRecurringRunAsync(
        int scheduleId,
        string runMode,
        string actor,
        DateTime? billingDateOverride = null,
        CancellationToken ct = default)
    {
        var sch = await db.RecurringSchedules.FirstOrDefaultAsync(s => s.Id == scheduleId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy lịch hóa đơn định kỳ.");

        if (sch.Status is "Cancelled" or "Completed")
            throw new InvalidOperationException($"Lịch {sch.ScheduleCode} đã ở trạng thái {sch.Status}, không thể phát hành hóa đơn.");

        if (runMode == "AutoRenewalWorker" && sch.Status != "Active")
        {
            var skipHist = new RecurringRunHistory
            {
                RunNo = $"RRUN-SKIP-{DateTime.Now:yyMMddHHmmss}",
                RecurringScheduleId = sch.Id,
                ScheduleCode = sch.ScheduleCode,
                PartnerName = sch.PartnerName,
                BillingPeriodLabel = $"Kỳ {sch.NextRunDate:MM/yyyy}",
                BillingDate = sch.NextRunDate.Date,
                Subtotal = sch.Subtotal,
                VatAmount = sch.VatAmount,
                TotalAmount = sch.TotalAmount,
                RunMode = runMode,
                Status = "Skipped",
                Message = $"Bỏ qua vì lịch đang ở trạng thái {sch.Status}.",
                ExecutedBy = actor,
                ExecutedAt = DateTime.Now
            };
            return new GenerateRecurringRun(ToDto(sch), null, skipHist, true, skipHist.Message);
        }

        var billingDate = (billingDateOverride ?? sch.NextRunDate).Date;
        if (runMode == "AutoRenewalWorker")
        {
            var alreadyGenerated = await db.RecurringRunHistories.AsNoTracking()
                .AnyAsync(h => h.RecurringScheduleId == sch.Id && h.BillingDate == billingDate && h.Status == "Success", ct);
            if (alreadyGenerated)
            {
                var dupHist = new RecurringRunHistory
                {
                    RunNo = $"RRUN-DUP-{DateTime.Now:yyMMddHHmmss}",
                    RecurringScheduleId = sch.Id,
                    ScheduleCode = sch.ScheduleCode,
                    PartnerName = sch.PartnerName,
                    BillingPeriodLabel = $"Kỳ {billingDate:MM/yyyy}",
                    BillingDate = billingDate,
                    Subtotal = sch.Subtotal,
                    VatAmount = sch.VatAmount,
                    TotalAmount = sch.TotalAmount,
                    RunMode = runMode,
                    Status = "Skipped",
                    Message = $"Đã sinh hóa đơn cho kỳ {billingDate:dd/MM/yyyy} trước đó.",
                    ExecutedBy = actor,
                    ExecutedAt = DateTime.Now
                };
                return new GenerateRecurringRun(ToDto(sch), null, dupHist, true, dupHist.Message);
            }
        }

        var partner = await db.Partners.AsNoTracking().FirstOrDefaultAsync(p => p.Id == sch.PartnerId, ct)
            ?? throw new InvalidOperationException("Không tìm thấy đối tác gắn với lịch định kỳ.");

        var effectiveActor = string.IsNullOrWhiteSpace(actor) ? "recurring_billing" : actor.Trim();
        var periodLabel = sch.Frequency switch
        {
            "Quarterly" => $"Quý {((billingDate.Month - 1) / 3) + 1}/{billingDate.Year}",
            "Yearly" => $"Năm {billingDate.Year}",
            _ => $"Tháng {billingDate:MM/yyyy}"
        };

        // Tạo HĐ và ghi sổ phải cùng thành công: kỳ bị khóa mà chỉ lỗi ở bước ghi sổ sẽ để lại một HĐ nháp mỗi vòng chạy.
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Nhận kỳ trước: nút bấm tay và tác vụ nền cùng lúc thì chỉ một bên lập được hóa đơn.
        var nextDate = ComputeNextRunDate(billingDate, sch.Frequency, sch.IntervalCount, sch.DayOfMonth);
        var claimed = await db.RecurringSchedules
            .Where(s => s.Id == sch.Id && s.NextRunDate == sch.NextRunDate)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.NextRunDate, nextDate), ct);
        if (claimed == 0)
            throw new InvalidOperationException("Lịch này vừa được phát hành, hãy tải lại.");
        var invCount = await db.ArApInvoices.CountAsync(ct) + 1;
        var candidateInvNo = $"HD-REC-{billingDate:yyMM}-{invCount:D4}";
        while (await db.ArApInvoices.AnyAsync(i => i.InvoiceNo == candidateInvNo, ct))
        {
            invCount++;
            candidateInvNo = $"HD-REC-{billingDate:yyMM}-{invCount:D4}";
        }

        var dueDate = billingDate.AddDays(Math.Max(1, partner.PaymentTermDays));
        var createdInv = await acc.CreateInvoiceAsync(new ArApInvoice
        {
            InvoiceNo = candidateInvNo,
            InvoiceKind = "AR",
            PartnerId = sch.PartnerId,
            PartnerCode = sch.PartnerCode,
            PartnerName = sch.PartnerName,
            InvoiceDate = billingDate,
            DueDate = dueDate,
            Subtotal = sch.Subtotal,
            VatRate = sch.VatRate,
            VatAmount = sch.VatAmount,
            PaymentMethod = sch.PaymentMethod,
            CostCenterId = sch.CostCenterId,
            CostCenterCode = sch.CostCenterCode,
            Notes = $"Hóa đơn định kỳ [{sch.ScheduleCode}] {sch.ScheduleName} — {periodLabel}"
        });

        var trackedInv = await db.ArApInvoices.FirstOrDefaultAsync(i => i.Id == createdInv.Id, ct);
        if (trackedInv != null)
        {
            trackedInv.RecurringScheduleId = sch.Id;
            await db.SaveChangesAsync(ct);
        }

        if (sch.AutoIssue)
        {
            createdInv = await acc.IssueInvoiceAsync(createdInv.Id, effectiveActor);
        }

        string? entryNo = null;
        if (createdInv.JournalEntryId.HasValue)
        {
            entryNo = await db.JournalEntries.AsNoTracking()
                .Where(e => e.Id == createdInv.JournalEntryId.Value)
                .Select(e => e.EntryNo)
                .FirstOrDefaultAsync(ct);
        }

        var runSeq = await db.RecurringRunHistories.CountAsync(ct) + 1;
        var runNo = $"RRUN-{DateTime.Now:yyMMdd}-{runSeq:D4}";
        while (await db.RecurringRunHistories.AnyAsync(h => h.RunNo == runNo, ct))
        {
            runSeq++;
            runNo = $"RRUN-{DateTime.Now:yyMMdd}-{runSeq:D4}";
        }

        var hist = new RecurringRunHistory
        {
            RunNo = runNo,
            RecurringScheduleId = sch.Id,
            ScheduleCode = sch.ScheduleCode,
            PartnerName = sch.PartnerName,
            InvoiceId = createdInv.Id,
            InvoiceNo = createdInv.InvoiceNo,
            JournalEntryId = createdInv.JournalEntryId,
            EntryNo = entryNo,
            BillingPeriodLabel = periodLabel,
            BillingDate = billingDate,
            Subtotal = createdInv.Subtotal,
            VatAmount = createdInv.VatAmount,
            TotalAmount = createdInv.TotalAmount,
            RunMode = runMode,
            Status = "Success",
            Message = sch.AutoIssue
                ? $"Đã tạo & phát hành HĐ {createdInv.InvoiceNo} (Bút toán {entryNo ?? "GL"}) cho {periodLabel}."
                : $"Đã tạo HĐ nháp {createdInv.InvoiceNo} cho {periodLabel}.",
            ExecutedBy = effectiveActor,
            ExecutedAt = DateTime.Now
        };
        db.RecurringRunHistories.Add(hist);

        sch.LastRunDate = billingDate;
        sch.LastInvoiceId = createdInv.Id;
        sch.LastInvoiceNo = createdInv.InvoiceNo;
        sch.RunCount += 1;
        sch.NextRunDate = nextDate;
        if (sch.EndDate.HasValue && nextDate > sch.EndDate.Value.Date)
            sch.Status = "Completed";
        sch.UpdatedAt = DateTime.Now;

        db.AuditLogs.Add(new AuditLog
        {
            Action = "GENERATE_RECURRING_INVOICE",
            EntityType = "RecurringSchedule",
            EntityId = sch.ScheduleCode,
            Actor = effectiveActor,
            Details = $"Sinh HĐ định kỳ {createdInv.InvoiceNo} ({createdInv.TotalAmount:N0}đ) từ lịch {sch.ScheduleCode} — {periodLabel}",
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var recInvoice = new RecurringInvoice(
            InvoiceId: createdInv.Id,
            InvoiceNo: createdInv.InvoiceNo,
            PartnerName: createdInv.PartnerName,
            InvoiceDate: createdInv.InvoiceDate,
            DueDate: createdInv.DueDate,
            Subtotal: createdInv.Subtotal,
            VatAmount: createdInv.VatAmount,
            TotalAmount: createdInv.TotalAmount,
            Status: createdInv.Status,
            JournalEntryId: createdInv.JournalEntryId,
            EntryNo: entryNo);

        return new GenerateRecurringRun(ToDto(sch), recInvoice, hist, false, hist.Message);
    }

    public async Task<RecurringForecastResult> GetForecastAsync(int months = 6, CancellationToken ct = default)
    {
        var horizon = Math.Clamp(months, 1, 24);
        var active = await db.RecurringSchedules.AsNoTracking()
            .Where(s => s.Status == "Active")
            .OrderBy(s => s.NextRunDate)
            .ToListAsync(ct);

        var currentMrr = active.Sum(s => ComputeNormalizedMrr(s.Frequency, s.IntervalCount, s.Subtotal));
        var currentArr = currentMrr * 12m;

        var baseMonth = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var buckets = new List<RecurringForecastMonthDto>(horizon);

        // Precompute occurrences per schedule over the forecast window
        var horizonEnd = baseMonth.AddMonths(horizon).AddDays(-1);
        var occurrencesByMonth = new Dictionary<string, List<RecurringForecastItemDto>>();
        for (var i = 0; i < horizon; i++)
        {
            var mStart = baseMonth.AddMonths(i);
            occurrencesByMonth[$"{mStart:yyyy-MM}"] = [];
        }

        foreach (var sch in active)
        {
            var cursor = sch.NextRunDate.Date;
            if (cursor < baseMonth)
            {
                // Advance overdue cursor up to current horizon if needed for projection, keeping first occurrence in current month
                cursor = new DateTime(baseMonth.Year, baseMonth.Month, Math.Min(Math.Clamp(sch.DayOfMonth, 1, 28), DateTime.DaysInMonth(baseMonth.Year, baseMonth.Month)));
            }

            var guard = 0;
            while (cursor <= horizonEnd && guard < 48)
            {
                guard++;
                if (sch.EndDate.HasValue && cursor > sch.EndDate.Value.Date) break;

                var key = $"{cursor:yyyy-MM}";
                if (occurrencesByMonth.TryGetValue(key, out var list))
                {
                    list.Add(new RecurringForecastItemDto(
                        ScheduleId: sch.Id,
                        ScheduleCode: sch.ScheduleCode,
                        ScheduleName: sch.ScheduleName,
                        PartnerName: sch.PartnerName,
                        Frequency: sch.Frequency,
                        ProjectedDate: cursor,
                        Subtotal: sch.Subtotal,
                        VatAmount: sch.VatAmount,
                        TotalAmount: sch.TotalAmount));
                }

                cursor = ComputeNextRunDate(cursor, sch.Frequency, sch.IntervalCount, sch.DayOfMonth);
            }
        }

        for (var i = 0; i < horizon; i++)
        {
            var mStart = baseMonth.AddMonths(i);
            var mEnd = mStart.AddMonths(1).AddDays(-1);
            var key = $"{mStart:yyyy-MM}";
            var items = occurrencesByMonth[key].OrderBy(x => x.ProjectedDate).ToList();
            buckets.Add(new RecurringForecastMonthDto(
                MonthCode: key,
                MonthLabel: $"Tháng {mStart:MM/yyyy}",
                MonthStart: mStart,
                MonthEnd: mEnd,
                InvoiceCount: items.Count,
                ExpectedSubtotal: items.Sum(x => x.Subtotal),
                ExpectedVat: items.Sum(x => x.VatAmount),
                ExpectedTotal: items.Sum(x => x.TotalAmount),
                Items: items));
        }

        return new RecurringForecastResult(
            Months: horizon,
            CurrentMrr: currentMrr,
            CurrentArr: currentArr,
            TotalProjectedSubtotal: buckets.Sum(b => b.ExpectedSubtotal),
            TotalProjectedVat: buckets.Sum(b => b.ExpectedVat),
            TotalProjectedTotal: buckets.Sum(b => b.ExpectedTotal),
            Buckets: buckets);
    }

    public async Task<List<SubscriptionPlan>> GetPlansAsync(CancellationToken ct = default)
        => await db.SubscriptionPlans.AsNoTracking().OrderBy(p => p.PlanCode).ToListAsync(ct);

    public async Task<SubscriptionPlan> SavePlanAsync(SubscriptionPlanUpsertReq req, string actor, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.PlanName))
            throw new InvalidOperationException("Tên gói dịch vụ không được để trống.");
        if (req.UnitPrice <= 0m)
            throw new InvalidOperationException("Đơn giá gói dịch vụ phải lớn hơn 0.");

        SubscriptionPlan entity;
        if (req.Id is > 0)
        {
            entity = await db.SubscriptionPlans.FirstOrDefaultAsync(p => p.Id == req.Id.Value, ct)
                ?? throw new InvalidOperationException("Không tìm thấy gói dịch vụ.");
        }
        else
        {
            var seq = await db.SubscriptionPlans.CountAsync(ct) + 1;
            var code = string.IsNullOrWhiteSpace(req.PlanCode) ? $"PLAN-{seq:D3}" : req.PlanCode.Trim().ToUpperInvariant();
            if (await db.SubscriptionPlans.AnyAsync(p => p.PlanCode == code, ct))
                throw new InvalidOperationException($"Mã gói dịch vụ '{code}' đã tồn tại.");
            entity = new SubscriptionPlan { PlanCode = code, CreatedAt = DateTime.Now };
            db.SubscriptionPlans.Add(entity);
        }

        if (!string.IsNullOrWhiteSpace(req.PlanCode) && req.Id is > 0)
            entity.PlanCode = req.PlanCode.Trim().ToUpperInvariant();
        entity.PlanName = req.PlanName.Trim();
        entity.BillingCycle = NormalizeFrequency(req.BillingCycle);
        entity.UnitPrice = req.UnitPrice;
        entity.VatRate = Math.Max(0m, req.VatRate);
        entity.RevenueAccountCode = string.IsNullOrWhiteSpace(req.RevenueAccountCode) ? "511" : req.RevenueAccountCode.Trim();
        entity.Description = req.Description?.Trim();
        entity.IsActive = req.IsActive;

        db.AuditLogs.Add(new AuditLog
        {
            Action = req.Id is > 0 ? "UPDATE_SUBSCRIPTION_PLAN" : "CREATE_SUBSCRIPTION_PLAN",
            EntityType = "SubscriptionPlan",
            EntityId = entity.PlanCode,
            Actor = string.IsNullOrWhiteSpace(actor) ? "chief_acc" : actor.Trim(),
            Details = $"Gói {entity.PlanName} ({entity.BillingCycle}, {entity.UnitPrice:N0}đ)",
            CreatedAt = DateTime.Now
        });

        await db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<int> ProcessDueSchedulesAsync(string actor, CancellationToken ct = default)
    {
        var today = DateTime.Today;
        var dueIds = await db.RecurringSchedules.AsNoTracking()
            .Where(s => s.Status == "Active" && s.NextRunDate <= today && (!s.EndDate.HasValue || s.NextRunDate <= s.EndDate.Value))
            .Select(s => s.Id)
            .ToListAsync(ct);

        var processed = 0;
        foreach (var id in dueIds)
        {
            try
            {
                var run = await GenerateRecurringRunAsync(id, "AutoRenewalWorker", actor, null, ct);
                if (!run.Skipped) processed++;
            }
            catch (InvalidOperationException ex)
            {
                // Một lịch lỗi không được chặn các lịch còn lại; ghi lý do lên lịch để người dùng thấy.
                db.ChangeTracker.Clear();
                var sch = await db.RecurringSchedules.FirstAsync(s => s.Id == id, ct);
                var note = $"[Lỗi tự động lập HĐ] {ex.Message}";
                if (sch.Notes?.Contains(note) != true)
                {
                    sch.Notes = $"{sch.Notes} {note}".Trim();
                    await db.SaveChangesAsync(ct);
                }
            }
        }
        return processed;
    }
}

/// <summary>Worker nền tự động gia hạn &amp; lập hóa đơn cho các lịch định kỳ đến hạn mỗi chu kỳ.</summary>
public sealed class AutoRenewalWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<AutoRenewalWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalMin = int.TryParse(Environment.GetEnvironmentVariable("RECURRING_WORKER_INTERVAL_MINUTES"), out var m) && m >= 1
            ? m
            : 15;

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);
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
                logger.LogWarning(ex, "AutoRenewalWorker cycle encountered an error and will retry next interval.");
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
        await using var one = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(db.Database.GetConnectionString()!, "miniaccounting-recurring", ct);
        var orgIds = await db.Orgs.AsNoTracking().Select(o => o.Id).ToListAsync(ct);
        var generated = 0;

        foreach (var orgId in orgIds)
        {
            using var orgScope = scopeFactory.CreateScope();
            var tenant = orgScope.ServiceProvider.GetRequiredService<ITenantContext>();
            tenant.OrgId = orgId;
            var svc = orgScope.ServiceProvider.GetRequiredService<IRecurringBillingService>();
            generated += await svc.ProcessDueSchedulesAsync("AutoRenewalWorker", ct);
        }

        return generated;
    }
}
