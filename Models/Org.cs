namespace MiniAccounting.Models;

/// <summary>Tổ chức/khách hàng thuê bao (multi-tenant). Mỗi Org bộ sổ kế toán riêng, cô lập.</summary>
public class Org
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string TaxCode { get; set; } = "0101234567";
    public string Address { get; set; } = "Tầng 6, Tòa nhà AC, Cầu Giấy, Hà Nội";
    public string AccountingRegime { get; set; } = "TT133"; // TT133 | TT200 | TT88
    public decimal NonCashVatThreshold { get; set; } = 5_000_000m;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

/// <summary>Bảng dữ liệu thuộc về 1 Org — bị lọc theo tenant hiện tại + tự đóng dấu OrgId khi tạo.</summary>
public interface IOrgOwned
{
    Guid OrgId { get; set; }
}
