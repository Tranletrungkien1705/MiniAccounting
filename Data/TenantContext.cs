namespace MiniAccounting.Data;

/// <summary>Ngữ cảnh tenant của request hiện tại. Middleware set OrgId (từ X-Api-Key), DbContext đọc để lọc.</summary>
public interface ITenantContext
{
    Guid OrgId { get; set; }
    /// <summary>Tài khoản đăng nhập thật, ghi vào nhật ký kiểm toán cạnh vai trò người dùng tự chọn.</summary>
    string? UserName { get; set; }
}

public sealed class TenantContext : ITenantContext
{
    /// <summary>Org mặc định (sổ seed + UI không kèm ApiKey). Cố định để ổn định qua các lần khởi động.</summary>
    public static readonly Guid DefaultOrgId = new("22222222-2222-2222-2222-222222222222");
    public const string DefaultApiKey = "demo-accounting";

    public Guid OrgId { get; set; } = DefaultOrgId;
    public string? UserName { get; set; }
}
