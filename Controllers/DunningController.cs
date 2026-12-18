using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniAccounting.Data;
using MiniAccounting.Services;

namespace MiniAccounting.Controllers;

/// <summary>
/// Quản lý Lịch nhắc nợ tự động (T-3 / T+3 / T+10 / T+30), Tính lãi chậm trả, Tạm dừng nhắc nợ theo hóa đơn &amp; Nhật ký gửi.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1")]
[Produces("application/json")]
public sealed class DunningController(
    IDunningAutomationService dunning,
    ICache cache,
    ITenantContext tenant) : ControllerBase
{
    [HttpGet("dunning/schedules")]
    public async Task<IActionResult> GetSchedules(
        [FromQuery] int? policyId,
        [FromQuery] string? status,
        [FromQuery] string? search,
        CancellationToken ct)
    {
        var result = await dunning.GetSchedulesAsync(policyId, status, search, ct);
        return Ok(result);
    }

    [HttpPost("dunning/schedules")]
    public async Task<IActionResult> CreatePolicy([FromBody] DunningPolicyUpsertReq req, CancellationToken ct)
    {
        try
        {
            var created = await dunning.UpsertPolicyAsync(null, req, ResolveActor(), ct);
            return Created($"/api/v1/dunning/schedules?policyId={created.Id}", created);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut("dunning/schedules")]
    public async Task<IActionResult> UpdateDefaultPolicy([FromBody] DunningPolicyUpsertReq req, CancellationToken ct)
    {
        try
        {
            var updated = await dunning.UpsertPolicyAsync(req.Id, req, ResolveActor(), ct);
            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPut("dunning/schedules/{id:int}")]
    public async Task<IActionResult> UpdatePolicyById(int id, [FromBody] DunningPolicyUpsertReq req, CancellationToken ct)
    {
        try
        {
            var updated = await dunning.UpsertPolicyAsync(id, req, ResolveActor(), ct);
            return Ok(updated);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("dunning/run-preview")]
    public async Task<IActionResult> RunPreview([FromBody] DunningRunRequest? req, CancellationToken ct)
    {
        var preview = await dunning.PreviewRunAsync(req, ct);
        return Ok(preview);
    }

    [HttpPost("dunning/execute")]
    public async Task<IActionResult> Execute([FromBody] DunningRunRequest? req, CancellationToken ct)
    {
        var result = await dunning.ExecuteRunAsync(req, ResolveActor(), ct);
        await cache.RemoveByPrefixAsync($"acc:dash:{tenant.OrgId}");
        return Ok(result);
    }

    [HttpPost("invoices/{id:int}/dunning/pause")]
    public async Task<IActionResult> PauseInvoiceDunning(int id, [FromBody] PauseDunningRequest? req, CancellationToken ct)
    {
        var result = await dunning.PauseInvoiceDunningAsync(id, req ?? new PauseDunningRequest(), ResolveActor(), ct);
        if (result is null)
            return NotFound(new { error = "Không tìm thấy hóa đơn công nợ." });
        return Ok(result);
    }

    [HttpGet("dunning/logs")]
    public async Task<IActionResult> GetLogs(
        [FromQuery] int? invoiceId,
        [FromQuery] string? runNo,
        [FromQuery] string? status,
        [FromQuery] string? stageCode,
        [FromQuery] string? search,
        [FromQuery] int take = 100,
        CancellationToken ct = default)
    {
        var result = await dunning.GetLogsAsync(invoiceId, runNo, status, stageCode, search, take, ct);
        return Ok(result);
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
