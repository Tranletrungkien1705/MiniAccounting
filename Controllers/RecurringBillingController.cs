using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniAccounting.Data;
using MiniAccounting.Services;

namespace MiniAccounting.Controllers;

/// <summary>
/// Quản lý Lịch lập hóa đơn định kỳ, Thuê bao (MRR/ARR), Sinh hóa đơn tự động &amp; Dự báo dòng tiền 6 tháng.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/recurring-schedules")]
[Produces("application/json")]
public sealed class RecurringBillingController(
    IRecurringBillingService recurring,
    ICache cache,
    ITenantContext tenant) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? status,
        [FromQuery] string? frequency,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        return Ok(await recurring.GetSchedulesAsync(status, frequency, search, ct));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] RecurringScheduleUpsertReq req, CancellationToken ct)
    {
        try
        {
            var created = await recurring.UpsertScheduleAsync(null, req, ResolveActor(), ct);
            return Created($"/api/v1/recurring-schedules/{created.Id}", created);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] RecurringScheduleUpsertReq req, CancellationToken ct)
    {
        try
        {
            var updated = await recurring.UpsertScheduleAsync(req.Id, req, ResolveActor(), ct);
            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> UpdateById(int id, [FromBody] RecurringScheduleUpsertReq req, CancellationToken ct)
    {
        try
        {
            var updated = await recurring.UpsertScheduleAsync(id, req, ResolveActor(), ct);
            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("{id:int}/pause")]
    public async Task<IActionResult> Pause(int id, [FromBody] PauseResumeRecurringReq? req, CancellationToken ct)
    {
        try
        {
            var updated = await recurring.PauseScheduleAsync(id, req?.Reason, ResolveActor(), ct);
            if (updated is null)
                return NotFound(new { error = "Không tìm thấy lịch hóa đơn định kỳ." });
            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("{id:int}/resume")]
    public async Task<IActionResult> Resume(int id, [FromBody] PauseResumeRecurringReq? req, CancellationToken ct)
    {
        try
        {
            var updated = await recurring.ResumeScheduleAsync(id, req?.NextRunDate, ResolveActor(), ct);
            if (updated is null)
                return NotFound(new { error = "Không tìm thấy lịch hóa đơn định kỳ." });
            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("{id:int}/run-now")]
    public async Task<IActionResult> RunNow(int id, CancellationToken ct)
    {
        try
        {
            var run = await recurring.GenerateRecurringRunAsync(id, "Manual", ResolveActor(), null, ct);
            await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
            return Ok(run);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpGet("forecast")]
    public async Task<IActionResult> Forecast([FromQuery] int months = 6, CancellationToken ct = default)
    {
        return Ok(await recurring.GetForecastAsync(months, ct));
    }

    [HttpGet("plans")]
    public async Task<IActionResult> Plans(CancellationToken ct)
        => Ok(await recurring.GetPlansAsync(ct));

    [HttpPost("plans")]
    public async Task<IActionResult> SavePlan([FromBody] SubscriptionPlanUpsertReq req, CancellationToken ct)
    {
        try
        {
            return Ok(await recurring.SavePlanAsync(req, ResolveActor(), ct));
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    private string ResolveActor()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return User.Identity?.Name
                ?? User.FindFirstValue("name")
                ?? User.FindFirstValue("email")
                ?? "chief_acc";
        }
        return "chief_acc";
    }
}
