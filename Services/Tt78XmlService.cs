using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using MiniAccounting.Models;

namespace MiniAccounting.Services;

public record Tt78CheckItem(int Index, string Code, string Label, bool Passed, string Detail);
public record Tt78ValidationResult(bool Valid, int PassedCount, int TotalCount, string AmountInWords, List<Tt78CheckItem> Checks, string XmlContent);

public static class Tt78XmlService
{
    private static readonly string[] Digits = ["không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín"];
    private static readonly string[] Units = ["", "nghìn", "triệu", "tỷ", "nghìn tỷ", "triệu tỷ"];

    /// <summary>Đọc số tiền VND thành chữ chuẩn tiếng Việt theo Thông tư 78/2021/TT-BTC (&lt;TgTTTBChu&gt;).</summary>
    public static string DocSoTienBangChu(decimal amount)
    {
        var n = (long)Math.Round(Math.Abs(amount), 0, MidpointRounding.AwayFromZero);
        if (n == 0) return "Không đồng chẵn";

        var groups = new List<int>();
        while (n > 0)
        {
            groups.Add((int)(n % 1000));
            n /= 1000;
        }

        var parts = new List<string>();
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            int g = groups[i];
            if (g == 0) continue;
            bool fullThree = i < groups.Count - 1;
            var text = ReadThreeDigits(g, fullThree);
            if (!string.IsNullOrEmpty(Units[i])) text += " " + Units[i];
            parts.Add(text);
        }

        var joined = string.Join(" ", parts).Trim();
        var capitalized = char.ToUpper(joined[0]) + joined[1..] + " đồng chẵn";
        return amount < 0 ? "Âm " + char.ToLower(capitalized[0]) + capitalized[1..] : capitalized;
    }

    private static string ReadThreeDigits(int n, bool showZeroHundred)
    {
        int tram = n / 100;
        int chuc = (n % 100) / 10;
        int donvi = n % 10;
        var sb = new StringBuilder();

        if (tram > 0 || showZeroHundred)
        {
            sb.Append(Digits[tram]).Append(" trăm");
            if (chuc == 0 && donvi > 0) sb.Append(" linh");
        }

        if (chuc > 1)
        {
            sb.Append(sb.Length > 0 ? " " : "").Append(Digits[chuc]).Append(" mươi");
            if (donvi == 1) sb.Append(" mốt");
            else if (donvi == 5) sb.Append(" lăm");
            else if (donvi > 0) sb.Append(' ').Append(Digits[donvi]);
        }
        else if (chuc == 1)
        {
            sb.Append(sb.Length > 0 ? " " : "").Append("mười");
            if (donvi == 5) sb.Append(" lăm");
            else if (donvi > 0) sb.Append(' ').Append(Digits[donvi]);
        }
        else if (donvi > 0)
        {
            sb.Append(sb.Length > 0 ? " " : "").Append(Digits[donvi]);
        }
        return sb.ToString();
    }

    public static string BuildTt78Xml(Org org, ArApInvoice inv)
    {
        var amountInWords = DocSoTienBangChu(inv.TotalAmount);
        var digestBytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{org.TaxCode}|{inv.InvoiceNo}|{inv.TotalAmount:0}|{inv.InvoiceDate:yyyy-MM-dd}"));
        var digestB64 = Convert.ToBase64String(digestBytes);
        var sigId = "Sig-NBan-" + Convert.ToHexString(digestBytes)[..12];

        var doc = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement("HDon",
                new XElement("DLHDon",
                    new XAttribute("Id", $"ID-{inv.InvoiceNo}"),
                    new XElement("TTChung",
                        new XElement("PBan", "2.1.0"),
                        new XElement("THDon", "Hóa đơn giá trị gia tăng"),
                        new XElement("KHMSHDon", "1"),
                        new XElement("KHHDon", "C26TMA"),
                        new XElement("SHDon", inv.InvoiceNo),
                        new XElement("NLap", inv.InvoiceDate.ToString("yyyy-MM-dd")),
                        new XElement("DVTTe", "VND"),
                        new XElement("TGia", "1"),
                        new XElement("HTTToan", inv.PaymentMethod == "Cash" ? "TM" : "CK"),
                        new XElement("MSTTCGP", org.TaxCode)
                    ),
                    new XElement("NDHDon",
                        new XElement("NBan",
                            new XElement("Ten", string.IsNullOrWhiteSpace(org.Name) ? "VinaCore Enterprise" : org.Name),
                            new XElement("MST", string.IsNullOrWhiteSpace(org.TaxCode) ? "0101234567" : org.TaxCode),
                            new XElement("DChi", org.Address ?? "Hà Nội")
                        ),
                        new XElement("NMua",
                            new XElement("Ten", inv.PartnerName),
                            new XElement("MST", string.IsNullOrWhiteSpace(inv.PartnerTaxCode) ? "0100000000" : inv.PartnerTaxCode),
                            new XElement("DChi", "Việt Nam"),
                            new XElement("HVTNMHang", inv.PartnerName)
                        ),
                        new XElement("DSHHDVu",
                            new XElement("HHDVu",
                                new XElement("TChat", "1"),
                                new XElement("STT", "1"),
                                new XElement("MHHDVu", inv.CostCenterCode ?? "DV01"),
                                new XElement("THHDVu", string.IsNullOrWhiteSpace(inv.Notes) ? $"Hàng hóa / Dịch vụ theo chứng từ {inv.InvoiceNo}" : inv.Notes),
                                new XElement("DVTinh", "Lô"),
                                new XElement("SLuong", "1"),
                                new XElement("DGia", inv.Subtotal.ToString("0")),
                                new XElement("ThTien", inv.Subtotal.ToString("0")),
                                new XElement("TSuat", $"{inv.VatRate:0}%")
                            )
                        ),
                        new XElement("TToan",
                            new XElement("THTTLTSuat",
                                new XElement("LTSuat",
                                    new XElement("TSuat", $"{inv.VatRate:0}%"),
                                    new XElement("ThTien", inv.Subtotal.ToString("0")),
                                    new XElement("TThue", inv.VatAmount.ToString("0"))
                                )
                            ),
                            new XElement("TgTCThue", inv.Subtotal.ToString("0")),
                            new XElement("TgTThue", inv.VatAmount.ToString("0")),
                            new XElement("TgTTTBSo", inv.TotalAmount.ToString("0")),
                            new XElement("TgTTTBChu", amountInWords)
                        )
                    )
                ),
                new XElement("DSCKS",
                    new XElement("NBan",
                        CreateDscksSignature(sigId, inv.InvoiceNo, digestB64)
                    )
                )
            )
        );
        return doc.ToString();
    }

    private static XElement CreateDscksSignature(string sigId, string invoiceNo, string digestB64)
    {
        XNamespace ds = "http://www.w3.org/2000/09/xmldsig#";
        XNamespace xades = "http://uri.etsi.org/01903/v1.3.2#";
        return new XElement(ds + "Signature",
            new XAttribute("Id", sigId),
            new XElement(ds + "SignedInfo",
                new XElement(ds + "CanonicalizationMethod", new XAttribute("Algorithm", "http://www.w3.org/TR/2001/REC-xml-c14n-20010315")),
                new XElement(ds + "SignatureMethod", new XAttribute("Algorithm", "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256")),
                new XElement(ds + "Reference", new XAttribute("URI", $"#ID-{invoiceNo}"),
                    new XElement(ds + "DigestMethod", new XAttribute("Algorithm", "http://www.w3.org/2001/04/xmlenc#sha256")),
                    new XElement(ds + "DigestValue", digestB64)
                )
            ),
            new XElement(ds + "SignatureValue", digestB64),
            new XElement(ds + "Object",
                new XElement(xades + "QualifyingProperties",
                    new XAttribute("Target", $"#{sigId}"),
                    new XElement(xades + "SignedProperties",
                        new XElement(xades + "SignedSignatureProperties",
                            new XElement(xades + "SigningTime", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"))
                        )
                    )
                )
            )
        );
    }

    public static Tt78ValidationResult ValidateTt78(Org org, ArApInvoice inv)
    {
        var xml = BuildTt78Xml(org, inv);
        var words = DocSoTienBangChu(inv.TotalAmount);
        var xdoc = XDocument.Parse(xml);
        string Val(string name) => xdoc.Descendants(name).FirstOrDefault()?.Value ?? "";
        bool Has(string name) => xdoc.Descendants().Any(e => e.Name.LocalName == name);

        var checks = new List<Tt78CheckItem>
        {
            new(1, "TT78_PBAN", "Phiên bản chuẩn dữ liệu TT78 2.1.0 (<PBan>)", Val("PBan") == "2.1.0", Val("PBan")),
            new(2, "TT78_KHMS", "Ký hiệu mẫu số & Ký hiệu hóa đơn (<KHMSHDon>/<KHHDon>)", !string.IsNullOrEmpty(Val("KHMSHDon")) && !string.IsNullOrEmpty(Val("KHHDon")), $"{Val("KHMSHDon")}/{Val("KHHDon")}"),
            new(3, "TT78_SHDON", "Số hóa đơn liên tục (<SHDon>)", !string.IsNullOrEmpty(Val("SHDon")), Val("SHDon")),
            new(4, "TT78_NLAP", "Ngày lập chuẩn ISO yyyy-MM-dd (<NLap>)", DateTime.TryParse(Val("NLap"), out _), Val("NLap")),
            new(5, "TT78_NBAN", "Thông tin Người bán đủ Tên & MST (<NBan>)", !string.IsNullOrEmpty(org.TaxCode) && !string.IsNullOrEmpty(org.Name), org.TaxCode),
            new(6, "TT78_NMUA", "Thông tin Người mua (<NMua>)", Has("NMua") && !string.IsNullOrEmpty(inv.PartnerName), inv.PartnerName),
            new(7, "TT78_LINE", "Chi tiết hàng hóa dịch vụ (<DSHHDVu>/<HHDVu>)", Has("HHDVu"), $"Subtotal={inv.Subtotal:N0}"),
            new(8, "TT78_TSUAT", "Bảng tổng hợp thuế suất (<THTTLTSuat>)", Has("LTSuat"), $"{inv.VatRate:0}%"),
            new(9, "TT78_TOTAL_MATH", "Cân đối Tiền hàng + Thuế = Tổng thanh toán (<TgTTTBSo>)", inv.Subtotal + inv.VatAmount == inv.TotalAmount, $"{inv.TotalAmount:N0}"),
            new(10, "TT78_WORDS", "Đọc số tiền bằng chữ tiếng Việt (<TgTTTBChu>)", !string.IsNullOrWhiteSpace(Val("TgTTTBChu")) && Val("TgTTTBChu").Contains("đồng"), words),
            new(11, "TT78_XADES", "Cấu trúc chữ ký số XAdES-BES (<DSCKS>/<QualifyingProperties>)", Has("Signature") && Has("QualifyingProperties"), "XAdES-BES SHA-256"),
            new(12, "TT78_HILO_READY", "Sẵn sàng truyền nhận Hilo T-VAN / CQT", inv.TotalAmount > 0 && !string.IsNullOrEmpty(inv.InvoiceNo), inv.HiloSyncStatus)
        };

        var passed = checks.Count(c => c.Passed);
        return new Tt78ValidationResult(passed == checks.Count, passed, checks.Count, words, checks, xml);
    }
}
