using System.Text.Json;
using ClosedXML.Excel;
using MiniAccounting.Models;

namespace MiniAccounting.Services;

public sealed record ExportTableRequest(string? Title, string? SheetName, string? FileName, List<string>? Columns, List<List<JsonElement>>? Rows);

public interface IExportService
{
    Task<byte[]> BuildLedgerWorkbookAsync(DateTime? from = null, DateTime? to = null);
    Task<byte[]> BuildReportsPdfAsync(DateTime? from = null, DateTime? to = null);
    Task<byte[]?> BuildVoucherPdfAsync(int entryId);
    Task<byte[]> BuildPartnersWorkbookAsync();
    Task<byte[]> BuildPartnersPdfAsync();
    Task<byte[]> BuildAgingWorkbookAsync(string kind, DateTime? asOf = null);
    Task<byte[]> BuildAgingPdfAsync(string kind, DateTime? asOf = null);
    Task<byte[]> BuildVatWorkbookAsync(DateTime? from = null, DateTime? to = null);
    Task<byte[]> BuildVatPdfAsync(DateTime? from = null, DateTime? to = null);

    // Wave 2 & Wave 3 Exports (ClosedXML + PdfSharpCore 1.3.65)
    Task<byte[]> BuildFixedAssetsWorkbookAsync();
    Task<byte[]> BuildFixedAssetsPdfAsync();
    Task<byte[]> BuildCashBankWorkbookAsync(int? bankAccountId = null, DateTime? from = null, DateTime? to = null);
    Task<byte[]> BuildCashBankPdfAsync(int? bankAccountId = null, DateTime? from = null, DateTime? to = null);
    Task<byte[]> BuildCashFlowWorkbookAsync(DateTime? from = null, DateTime? to = null);
    Task<byte[]> BuildCashFlowPdfAsync(DateTime? from = null, DateTime? to = null);
    Task<byte[]> BuildChannelPnlWorkbookAsync(DateTime? from = null, DateTime? to = null);
    Task<byte[]> BuildChannelPnlPdfAsync(DateTime? from = null, DateTime? to = null);
    Task<byte[]> BuildFxRevalWorkbookAsync(string? periodCode = null);
    Task<byte[]> BuildFxRevalPdfAsync(string? periodCode = null);
    Task<byte[]> BuildTax01GtgtWorkbookAsync(DateTime? from = null, DateTime? to = null);
    Task<byte[]> BuildTax01GtgtPdfAsync(DateTime? from = null, DateTime? to = null);
    byte[] ExportTableExcel(ExportTableRequest req);
    byte[] ExportTablePdf(ExportTableRequest req);
}

public sealed class ExportService : IExportService
{
    private readonly IAccountingService acc;
    private readonly IEnterpriseModulesService? ent;

    private static readonly XLColor TealHeaderBg = XLColor.FromHtml("#0F766E");
    private static readonly XLColor SubtotalBg = XLColor.FromHtml("#F0FDFA");
    private static readonly XLColor BorderGray = XLColor.FromHtml("#CBD5E1");

    static ExportService()
    {
        LowMemPdfWriter.EnsureFontResolver();
    }

    public ExportService(IAccountingService acc) : this(acc, null) { }

    [Microsoft.Extensions.DependencyInjection.ActivatorUtilitiesConstructor]
    public ExportService(IAccountingService acc, IEnterpriseModulesService? ent)
    {
        this.acc = acc;
        this.ent = ent;
    }

    private static string AccountTypeVi(AccountType type) => type switch
    {
        AccountType.Asset => "Tài sản",
        AccountType.Liability => "Nợ phải trả",
        AccountType.Equity => "Vốn chủ sở hữu",
        AccountType.Revenue => "Doanh thu",
        AccountType.Expense => "Chi phí",
        _ => type.ToString()
    };

    private static void StyleSheetHeader(IXLWorksheet ws, int columnCount)
    {
        ws.SheetView.FreezeRows(1);
        ws.Row(1).Height = 24;
        var headerRange = ws.Range(1, 1, 1, columnCount);
        headerRange.Style.Fill.BackgroundColor = TealHeaderBg;
        headerRange.Style.Font.FontColor = XLColor.White;
        headerRange.Style.Font.Bold = true;
        headerRange.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        headerRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        headerRange.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        headerRange.Style.Border.OutsideBorderColor = BorderGray;
        headerRange.Style.Border.InsideBorderColor = BorderGray;
    }

    private static void SetColumnWidths(IXLWorksheet ws, params double[] widths)
    {
        for (int i = 0; i < widths.Length; i++)
            ws.Column(i + 1).Width = widths[i];
    }

    public async Task<byte[]> BuildLedgerWorkbookAsync(DateTime? from = null, DateTime? to = null)
    {
        var accounts = await acc.GetAccountsAsync();
        var entries = await acc.GetEntriesAsync(from, to);
        var trial = await acc.TrialBalanceAsync(from, to);
        var income = await acc.IncomeStatementAsync(from, to);
        var bs = await acc.BalanceSheetAsync(to);

        using var wb = new XLWorkbook();

        // 1. HeThongTaiKhoan
        var wsAcc = wb.Worksheets.Add("HeThongTaiKhoan");
        var accHeaders = new[] { "Mã TK", "Tên tài khoản", "Phân loại", "TK Cha", "Chế độ", "Trạng thái" };
        for (int c = 0; c < accHeaders.Length; c++) wsAcc.Cell(1, c + 1).Value = accHeaders[c];
        StyleSheetHeader(wsAcc, accHeaders.Length);
        SetColumnWidths(wsAcc, 14, 42, 20, 12, 12, 16);

        int r = 2;
        foreach (var a in accounts)
        {
            wsAcc.Cell(r, 1).Value = a.Code;
            wsAcc.Cell(r, 2).Value = a.Name;
            wsAcc.Cell(r, 3).Value = AccountTypeVi(a.Type);
            wsAcc.Cell(r, 4).Value = a.ParentCode ?? "";
            wsAcc.Cell(r, 5).Value = a.Regime;
            wsAcc.Cell(r, 6).Value = a.IsActive ? "Đang dùng" : "Ngừng dùng";
            r++;
        }

        // 2. SoNhatKyChung
        var wsJournal = wb.Worksheets.Add("SoNhatKyChung");
        var jHeaders = new[] { "Số bút toán", "Ngày hạch toán", "Trạng thái", "Chứng từ gốc", "Diễn giải nghiệp vụ", "Mã TK", "Phát sinh Nợ", "Phát sinh Có", "Ghi chú" };
        for (int c = 0; c < jHeaders.Length; c++) wsJournal.Cell(1, c + 1).Value = jHeaders[c];
        StyleSheetHeader(wsJournal, jHeaders.Length);
        SetColumnWidths(wsJournal, 18, 15, 14, 16, 40, 12, 18, 18, 28);

        r = 2;
        decimal sumJDebit = 0, sumJCredit = 0;
        foreach (var e in entries.OrderBy(x => x.Date).ThenBy(x => x.Id))
        {
            foreach (var l in e.Lines)
            {
                wsJournal.Cell(r, 1).Value = e.EntryNo;
                wsJournal.Cell(r, 2).Value = e.Date;
                wsJournal.Cell(r, 2).Style.DateFormat.Format = "dd/MM/yyyy";
                wsJournal.Cell(r, 3).Value = e.Status;
                wsJournal.Cell(r, 4).Value = e.RefNo ?? "";
                wsJournal.Cell(r, 5).Value = e.Description;
                wsJournal.Cell(r, 6).Value = l.AccountCode;
                wsJournal.Cell(r, 7).Value = l.Debit;
                wsJournal.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
                wsJournal.Cell(r, 8).Value = l.Credit;
                wsJournal.Cell(r, 8).Style.NumberFormat.Format = "#,##0";
                wsJournal.Cell(r, 9).Value = l.Note ?? "";
                sumJDebit += l.Debit;
                sumJCredit += l.Credit;
                r++;
            }
        }
        wsJournal.Cell(r, 5).Value = "TỔNG CỘNG PHÁT SINH";
        wsJournal.Cell(r, 7).Value = sumJDebit;
        wsJournal.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
        wsJournal.Cell(r, 8).Value = sumJCredit;
        wsJournal.Cell(r, 8).Style.NumberFormat.Format = "#,##0";
        wsJournal.Range(r, 1, r, 9).Style.Font.Bold = true;
        wsJournal.Range(r, 1, r, 9).Style.Fill.BackgroundColor = SubtotalBg;

        // 3. CanDoiPhatSinh
        var wsTb = wb.Worksheets.Add("CanDoiPhatSinh");
        var tbHeaders = new[] { "Mã TK", "Tên tài khoản", "Phân loại", "Đầu kỳ Nợ", "Đầu kỳ Có", "Phát sinh Nợ", "Phát sinh Có", "Cuối kỳ Nợ", "Cuối kỳ Có" };
        for (int c = 0; c < tbHeaders.Length; c++) wsTb.Cell(1, c + 1).Value = tbHeaders[c];
        StyleSheetHeader(wsTb, tbHeaders.Length);
        SetColumnWidths(wsTb, 12, 38, 18, 16, 16, 16, 16, 16, 16);

        r = 2;
        foreach (var row in trial)
        {
            wsTb.Cell(r, 1).Value = row.Code;
            wsTb.Cell(r, 2).Value = row.Name;
            wsTb.Cell(r, 3).Value = AccountTypeVi(row.Type);
            wsTb.Cell(r, 4).Value = row.OpeningDebit;
            wsTb.Cell(r, 5).Value = row.OpeningCredit;
            wsTb.Cell(r, 6).Value = row.Debit;
            wsTb.Cell(r, 7).Value = row.Credit;
            wsTb.Cell(r, 8).Value = row.ClosingDebit;
            wsTb.Cell(r, 9).Value = row.ClosingCredit;
            for (int c = 4; c <= 9; c++) wsTb.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            r++;
        }
        wsTb.Cell(r, 2).Value = "TỔNG CỘNG";
        wsTb.Cell(r, 4).Value = trial.Sum(x => x.OpeningDebit);
        wsTb.Cell(r, 5).Value = trial.Sum(x => x.OpeningCredit);
        wsTb.Cell(r, 6).Value = trial.Sum(x => x.Debit);
        wsTb.Cell(r, 7).Value = trial.Sum(x => x.Credit);
        wsTb.Cell(r, 8).Value = trial.Sum(x => x.ClosingDebit);
        wsTb.Cell(r, 9).Value = trial.Sum(x => x.ClosingCredit);
        for (int c = 4; c <= 9; c++) wsTb.Cell(r, c).Style.NumberFormat.Format = "#,##0";
        wsTb.Range(r, 1, r, 9).Style.Font.Bold = true;
        wsTb.Range(r, 1, r, 9).Style.Fill.BackgroundColor = SubtotalBg;

        // 4. BaoCaoKQKD
        var wsPnl = wb.Worksheets.Add("BaoCaoKQKD");
        var pnlHeaders = new[] { "Chỉ tiêu (B02-DN)", "Tài khoản", "Số tiền (VND)" };
        for (int c = 0; c < pnlHeaders.Length; c++) wsPnl.Cell(1, c + 1).Value = pnlHeaders[c];
        StyleSheetHeader(wsPnl, pnlHeaders.Length);
        SetColumnWidths(wsPnl, 48, 16, 22);

        var pnlRows = new (string Label, string Code, decimal Amount, bool Bold)[]
        {
            ("1. Doanh thu bán hàng và cung cấp dịch vụ", "TK 511", income.Revenue, false),
            ("2. Các khoản giảm trừ doanh thu", "TK 521", income.Deductions, false),
            ("3. Doanh thu thuần về bán hàng và CCDV", "(1 - 2)", income.NetRevenue, true),
            ("4. Giá vốn hàng bán", "TK 632", income.Cogs, false),
            ("5. Lợi nhuận gộp về bán hàng và CCDV", "(3 - 4)", income.GrossProfit, true),
            ("6. Doanh thu hoạt động tài chính", "TK 515", income.FinRevenue, false),
            ("7. Chi phí tài chính", "TK 635", income.FinExpense, false),
            ("8. Chi phí bán hàng (Sàn TMĐT, Ads, KOC)", "TK 641", income.SellingExpense, false),
            ("9. Chi phí quản lý doanh nghiệp", "TK 642", income.AdminExpense, false),
            ("10. Lợi nhuận thuần từ hoạt động kinh doanh", "(5 + 6 - 7 - 8 - 9)", income.OperatingProfit, true),
            ("11. Thu nhập khác / Chi phí khác (ròng)", "TK 711 - 811", income.OtherIncome - income.OtherExpense, false),
            ("12. Tổng lợi nhuận kế toán trước thuế", "(10 + 11)", income.ProfitBeforeTax, true),
            ("13. Chi phí thuế TNDN hiện hành", "TK 8211", income.CitExpense, false),
            ("14. Lợi nhuận sau thuế TNDN", "(12 - 13)", income.NetProfit, true)
        };
        r = 2;
        foreach (var item in pnlRows)
        {
            wsPnl.Cell(r, 1).Value = item.Label;
            wsPnl.Cell(r, 2).Value = item.Code;
            wsPnl.Cell(r, 3).Value = item.Amount;
            wsPnl.Cell(r, 3).Style.NumberFormat.Format = "#,##0";
            if (item.Bold)
            {
                wsPnl.Range(r, 1, r, 3).Style.Font.Bold = true;
                wsPnl.Range(r, 1, r, 3).Style.Fill.BackgroundColor = SubtotalBg;
            }
            r++;
        }

        // 5. CanDoiKeToan
        var wsBs = wb.Worksheets.Add("CanDoiKeToan");
        var bsHeaders = new[] { "Phân mục (B01-DN)", "Mã TK", "Khoản mục", "Số tiền (VND)" };
        for (int c = 0; c < bsHeaders.Length; c++) wsBs.Cell(1, c + 1).Value = bsHeaders[c];
        StyleSheetHeader(wsBs, bsHeaders.Length);
        SetColumnWidths(wsBs, 20, 14, 44, 22);

        r = 2;
        void WriteBsGroup(string groupName, List<BsRow> rows, string totalLabel, decimal totalValue)
        {
            foreach (var item in rows)
            {
                wsBs.Cell(r, 1).Value = groupName;
                wsBs.Cell(r, 2).Value = item.Code;
                wsBs.Cell(r, 3).Value = item.Name;
                wsBs.Cell(r, 4).Value = item.Amount;
                wsBs.Cell(r, 4).Style.NumberFormat.Format = "#,##0";
                r++;
            }
            wsBs.Cell(r, 1).Value = groupName;
            wsBs.Cell(r, 3).Value = totalLabel;
            wsBs.Cell(r, 4).Value = totalValue;
            wsBs.Cell(r, 4).Style.NumberFormat.Format = "#,##0";
            wsBs.Range(r, 1, r, 4).Style.Font.Bold = true;
            wsBs.Range(r, 1, r, 4).Style.Fill.BackgroundColor = SubtotalBg;
            r++;
        }

        WriteBsGroup("Tài sản", bs.Assets, "TỔNG CỘNG TÀI SẢN", bs.TotalAssets);
        WriteBsGroup("Nợ phải trả", bs.Liabilities, "Tổng Nợ phải trả", bs.TotalLiab);
        WriteBsGroup("Vốn chủ sở hữu", bs.Equity, "Tổng Vốn chủ sở hữu", bs.TotalEquity);

        wsBs.Cell(r, 1).Value = "Nguồn vốn";
        wsBs.Cell(r, 3).Value = "TỔNG CỘNG NGUỒN VỐN (Nợ + Vốn CSH)";
        wsBs.Cell(r, 4).Value = bs.TotalLiab + bs.TotalEquity;
        wsBs.Cell(r, 4).Style.NumberFormat.Format = "#,##0";
        wsBs.Range(r, 1, r, 4).Style.Font.Bold = true;
        wsBs.Range(r, 1, r, 4).Style.Fill.BackgroundColor = SubtotalBg;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildReportsPdfAsync(DateTime? from = null, DateTime? to = null)
    {
        var trial = await acc.TrialBalanceAsync(from, to);
        var income = await acc.IncomeStatementAsync(from, to);
        var bs = await acc.BalanceSheetAsync(to);

        var periodText = (from, to) switch
        {
            (not null, not null) => $"Kỳ báo cáo: từ {from:dd/MM/yyyy} đến {to:dd/MM/yyyy}",
            (not null, null) => $"Kỳ báo cáo: từ {from:dd/MM/yyyy} đến {DateTime.Today:dd/MM/yyyy}",
            (null, not null) => $"Tính đến ngày: {to:dd/MM/yyyy}",
            _ => $"Tính đến ngày: {DateTime.Today:dd/MM/yyyy}"
        };

        using var pdf = new LowMemPdfWriter(
            "MINIACCOUNTING — SỔ SÁCH KẾ TOÁN DOANH NGHIỆP (TT133 / TT200)",
            "BÁO CÁO TÀI CHÍNH TỔNG HỢP (CĐPS 6 CỘT · B02-DN · B01-DN)",
            periodText,
            "Đơn vị tính: VND",
            $"MiniAccounting · PdfSharpCore · Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}",
            landscape: false);

        pdf.AddKpiRow(
        [
            ("Doanh thu thuần", $"{income.NetRevenue:#,##0} đ"),
            ("Lợi nhuận gộp", $"{income.GrossProfit:#,##0} đ"),
            ("Lợi nhuận sau thuế", $"{income.NetProfit:#,##0} đ"),
            ("Tổng Tài sản", $"{bs.TotalAssets:#,##0} đ")
        ]);

        pdf.AddSectionHeading("I. BẢNG CÂN ĐỐI SỐ PHÁT SINH TÀI KHOẢN (6 CỘT)");
        pdf.AddTable(
            ["Mã TK", "Tên tài khoản", "Đầu Nợ", "Đầu Có", "PS Nợ", "PS Có", "Cuối Nợ", "Cuối Có"],
            [0.65, 2.2, 0.9, 0.9, 0.95, 0.95, 0.95, 0.95],
            trial.Select(row => (IReadOnlyList<string>)new[]
            {
                row.Code, row.Name,
                $"{row.OpeningDebit:#,##0}", $"{row.OpeningCredit:#,##0}",
                $"{row.Debit:#,##0}", $"{row.Credit:#,##0}",
                $"{row.ClosingDebit:#,##0}", $"{row.ClosingCredit:#,##0}"
            }).ToList(),
            footerRow: new[]
            {
                "TỔNG", "Cân đối Nợ = Có",
                $"{trial.Sum(x => x.OpeningDebit):#,##0}", $"{trial.Sum(x => x.OpeningCredit):#,##0}",
                $"{trial.Sum(x => x.Debit):#,##0}", $"{trial.Sum(x => x.Credit):#,##0}",
                $"{trial.Sum(x => x.ClosingDebit):#,##0}", $"{trial.Sum(x => x.ClosingCredit):#,##0}"
            },
            rightAlign: [false, false, true, true, true, true, true, true]);

        pdf.AddSectionHeading("II. BÁO CÁO KẾT QUẢ HOẠT ĐỘNG KINH DOANH (B02-DN)");
        pdf.AddTable(
            ["Chỉ tiêu", "Tài khoản", "Số tiền (VND)"],
            [3.6, 1.0, 1.4],
            new List<IReadOnlyList<string>>
            {
                new[] { "1. Doanh thu bán hàng và cung cấp dịch vụ", "TK 511", $"{income.Revenue:#,##0}" },
                new[] { "2. Các khoản giảm trừ doanh thu", "TK 521", $"{income.Deductions:#,##0}" },
                new[] { "3. Doanh thu thuần về bán hàng và CCDV", "(1 - 2)", $"{income.NetRevenue:#,##0}" },
                new[] { "4. Giá vốn hàng bán", "TK 632", $"{income.Cogs:#,##0}" },
                new[] { "5. Lợi nhuận gộp về bán hàng và CCDV", "(3 - 4)", $"{income.GrossProfit:#,##0}" },
                new[] { "6. Doanh thu hoạt động tài chính", "TK 515", $"{income.FinRevenue:#,##0}" },
                new[] { "7. Chi phí tài chính", "TK 635", $"{income.FinExpense:#,##0}" },
                new[] { "8. Chi phí bán hàng (Sàn, Ads, KOC)", "TK 641", $"{income.SellingExpense:#,##0}" },
                new[] { "9. Chi phí quản lý doanh nghiệp", "TK 642", $"{income.AdminExpense:#,##0}" },
                new[] { "10. Lợi nhuận thuần từ HĐKD", "(5+6-7-8-9)", $"{income.OperatingProfit:#,##0}" },
                new[] { "11. Chi phí thuế TNDN hiện hành", "TK 8211", $"{income.CitExpense:#,##0}" }
            },
            footerRow: new[] { "12. LỢI NHUẬN SAU THUẾ TNDN", "(10 - 11)", $"{income.NetProfit:#,##0}" },
            rightAlign: [false, false, true]);

        pdf.AddSectionHeading("III. BẢNG CÂN ĐỐI KẾ TOÁN (B01-DN)");
        var bsRows = new List<IReadOnlyList<string>>();
        foreach (var a in bs.Assets) bsRows.Add(new[] { "Tài sản", a.Code, a.Name, $"{a.Amount:#,##0}" });
        bsRows.Add(new[] { "Tài sản", "∑", "TỔNG CỘNG TÀI SẢN", $"{bs.TotalAssets:#,##0}" });
        foreach (var l in bs.Liabilities) bsRows.Add(new[] { "Nợ phải trả", l.Code, l.Name, $"{l.Amount:#,##0}" });
        foreach (var eq in bs.Equity) bsRows.Add(new[] { "Vốn CSH", eq.Code, eq.Name, $"{eq.Amount:#,##0}" });

        pdf.AddTable(
            ["Phần", "Mã TK", "Khoản mục", "Số tiền (VND)"],
            [1.0, 0.65, 3.0, 1.35],
            bsRows,
            footerRow: new[] { "Nguồn vốn", "∑", "TỔNG CỘNG NGUỒN VỐN", $"{(bs.TotalLiab + bs.TotalEquity):#,##0}" },
            rightAlign: [false, false, false, true]);

        pdf.AddThreeSignatures($"Ngày {DateTime.Today:dd} tháng {DateTime.Today:MM} năm {DateTime.Today:yyyy}");
        return pdf.Finish();
    }

    public async Task<byte[]?> BuildVoucherPdfAsync(int entryId)
    {
        var entry = await acc.GetEntryAsync(entryId);
        if (entry == null) return null;
        var accounts = (await acc.GetAccountsAsync()).ToDictionary(a => a.Code, a => a.Name);

        using var pdf = new LowMemPdfWriter(
            "MINIACCOUNTING — MẪU SỐ 01-TT (TT133 / TT200)",
            $"PHIẾU KẾ TOÁN / CHỨNG TỪ GHI SỔ {entry.EntryNo}",
            $"Ngày {entry.Date:dd} tháng {entry.Date:MM} năm {entry.Date:yyyy} · Trạng thái: {entry.Status}",
            $"Số CT: {entry.EntryNo}",
            $"Chứng từ {entry.EntryNo} · MiniAccounting PdfSharpCore",
            landscape: false);

        pdf.AddKeyValueGridWithQr(
        [
            ("Số bút toán", entry.EntryNo),
            ("Ngày hạch toán", entry.Date.ToString("dd/MM/yyyy")),
            ("Chứng từ gốc", string.IsNullOrWhiteSpace(entry.RefNo) ? "Ghi sổ nội bộ" : entry.RefNo),
            ("Người lập / Duyệt", $"{entry.CreatedBy} / {entry.ApprovedBy ?? "—"}"),
            ("Loại chứng từ", entry.EntryType),
            ("Tổng phát sinh", $"{entry.TotalDebit:#,##0} VND")
        ], $"MINIACC|{entry.EntryNo}|{entry.TotalDebit:0}", entry.EntryNo);

        pdf.AddNoteBox("Diễn giải nghiệp vụ", entry.Description);
        pdf.AddSectionHeading($"CHI TIẾT ĐỊNH KHOẢN ({entry.Lines.Count} DÒNG)");

        pdf.AddTable(
            ["STT", "TK Nợ", "TK Có", "Tên tài khoản", "Ghi chú", "Số tiền Nợ", "Số tiền Có"],
            [0.4, 0.6, 0.6, 1.8, 1.5, 1.0, 1.0],
            entry.Lines.Select((l, idx) => (IReadOnlyList<string>)new[]
            {
                (idx + 1).ToString(),
                l.Debit > 0 ? l.AccountCode : "",
                l.Credit > 0 ? l.AccountCode : "",
                accounts.GetValueOrDefault(l.AccountCode, ""),
                l.Note ?? "",
                l.Debit > 0 ? $"{l.Debit:#,##0}" : "—",
                l.Credit > 0 ? $"{l.Credit:#,##0}" : "—"
            }).ToList(),
            footerRow: new[] { "", "", "", "TỔNG CỘNG PHÁT SINH (VND)", "", $"{entry.TotalDebit:#,##0}", $"{entry.TotalCredit:#,##0}" },
            rightAlign: [false, false, false, false, false, true, true]);

        pdf.AddNoteBox("Số tiền bằng chữ", Tt78XmlService.DocSoTienBangChu(entry.TotalDebit));
        pdf.AddThreeSignatures($"Ngày {entry.Date:dd} tháng {entry.Date:MM} năm {entry.Date:yyyy}");
        return pdf.Finish();
    }

    public async Task<byte[]> BuildPartnersWorkbookAsync()
    {
        var data = await acc.QueryPartnersAsync(null, null, 1, 50);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("DoiTacCongNo");
        var headers = new[] { "Mã ĐT", "Tên Đối tác", "MST", "Nhóm", "Kênh", "TK Mặc định", "Hạn mức nợ", "Hạn TT (ngày)", "Rủi ro thuế" };
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        StyleSheetHeader(ws, headers.Length);
        SetColumnWidths(ws, 16, 36, 16, 14, 14, 14, 18, 14, 14);
        int r = 2;
        foreach (var p in data.Items)
        {
            ws.Cell(r, 1).Value = p.PartnerCode;
            ws.Cell(r, 2).Value = p.PartnerName;
            ws.Cell(r, 3).Value = p.TaxCode ?? "";
            ws.Cell(r, 4).Value = p.PartnerGroup;
            ws.Cell(r, 5).Value = p.ChannelTag;
            ws.Cell(r, 6).Value = p.DefaultAccountCode;
            ws.Cell(r, 7).Value = p.CreditLimit;
            ws.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
            ws.Cell(r, 8).Value = p.PaymentTermDays;
            ws.Cell(r, 9).Value = p.TaxRiskStatus;
            r++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildPartnersPdfAsync()
    {
        var data = await acc.QueryPartnersAsync(null, null, 1, 50);
        return BuildSimpleTablePdf(
            "DANH MỤC ĐỐI TÁC CÔNG NỢ (KHÁCH HÀNG 131 / NCC 331)",
            $"Tổng số: {data.Total} đối tác",
            ["Mã ĐT", "Tên đối tác", "MST", "Nhóm", "TK", "Hạn mức nợ"],
            data.Items.Select(p => new[] { p.PartnerCode, p.PartnerName, p.TaxCode ?? "—", p.PartnerGroup, p.DefaultAccountCode, $"{p.CreditLimit:#,##0}" }).ToList());
    }

    public async Task<byte[]> BuildAgingWorkbookAsync(string kind, DateTime? asOf = null)
    {
        var report = await acc.GetAgingReportAsync(kind, asOf);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add($"TuoiNo_{report.Kind}");
        var headers = new[] { "Mã ĐT", "Đối tác", "Trong hạn", "0-30 ngày", "31-60 ngày", "61-90 ngày", ">90 ngày", "Tổng còn lại" };
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        StyleSheetHeader(ws, headers.Length);
        SetColumnWidths(ws, 16, 36, 18, 18, 18, 18, 18, 20);
        int r = 2;
        foreach (var p in report.Partners)
        {
            ws.Cell(r, 1).Value = p.PartnerCode;
            ws.Cell(r, 2).Value = p.PartnerName;
            ws.Cell(r, 3).Value = p.Current;
            ws.Cell(r, 4).Value = p.Days1To30;
            ws.Cell(r, 5).Value = p.Days31To60;
            ws.Cell(r, 6).Value = p.Days61To90;
            ws.Cell(r, 7).Value = p.Over90Days;
            ws.Cell(r, 8).Value = p.TotalRemaining;
            for (int c = 3; c <= 8; c++) ws.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            r++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildAgingPdfAsync(string kind, DateTime? asOf = null)
    {
        var report = await acc.GetAgingReportAsync(kind, asOf);
        return BuildSimpleTablePdf(
            $"BÁO CÁO TUỔI NỢ {(report.Kind == "AR" ? "PHẢI THU (131)" : "PHẢI TRẢ (331)")}",
            $"Tính đến ngày {report.AsOf:dd/MM/yyyy} · Tổng nợ: {report.TotalRemaining:#,##0} đ · Quá hạn: {report.OverdueRemaining:#,##0} đ",
            ["Mã ĐT", "Đối tác", "Trong hạn", "0-30n", "31-60n", "61-90n", ">90n", "Tổng nợ"],
            report.Partners.Select(p => new[]
            {
                p.PartnerCode, p.PartnerName, $"{p.Current:#,##0}", $"{p.Days1To30:#,##0}",
                $"{p.Days31To60:#,##0}", $"{p.Days61To90:#,##0}", $"{p.Over90Days:#,##0}", $"{p.TotalRemaining:#,##0}"
            }).ToList());
    }

    public async Task<byte[]> BuildVatWorkbookAsync(DateTime? from = null, DateTime? to = null)
    {
        var wsData = await acc.GetVatWorksheetAsync(from, to);
        using var wb = new XLWorkbook();
        var wsSum = wb.Worksheets.Add("BangKeThueGTGT");
        var headers = new[] { "Phân loại", "Số hóa đơn", "Đối tác", "MST", "Ngày HĐ", "Giá trị chưa VAT", "Thuế suất", "Tiền VAT", "Khấu trừ 1331" };
        for (int i = 0; i < headers.Length; i++) wsSum.Cell(1, i + 1).Value = headers[i];
        StyleSheetHeader(wsSum, headers.Length);
        SetColumnWidths(wsSum, 14, 20, 34, 16, 14, 18, 12, 16, 18);
        int r = 2;
        foreach (var line in wsData.OutputLines.Concat(wsData.InputLines))
        {
            wsSum.Cell(r, 1).Value = line.InvoiceKind == "AR" ? "Đầu ra (3331)" : "Đầu vào (1331)";
            wsSum.Cell(r, 2).Value = line.InvoiceNo;
            wsSum.Cell(r, 3).Value = line.PartnerName;
            wsSum.Cell(r, 4).Value = line.PartnerTaxCode ?? "";
            wsSum.Cell(r, 5).Value = line.InvoiceDate.ToString("dd/MM/yyyy");
            wsSum.Cell(r, 6).Value = line.Subtotal;
            wsSum.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
            wsSum.Cell(r, 7).Value = $"{line.VatRate:0}%";
            wsSum.Cell(r, 8).Value = line.VatAmount;
            wsSum.Cell(r, 8).Style.NumberFormat.Format = "#,##0";
            wsSum.Cell(r, 9).Value = line.InvoiceKind == "AR" ? "Đầu ra" : (line.VatEligible ? "Đủ ĐK" : "Không đủ ĐK");
            r++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildVatPdfAsync(DateTime? from = null, DateTime? to = null)
    {
        var wsData = await acc.GetVatWorksheetAsync(from, to);
        return BuildSimpleTablePdf(
            "BẢNG KÊ & ĐỐI CHIẾU KHẤU TRỪ THUẾ GTGT (TK 1331 vs 3331)",
            $"Kỳ {wsData.PeriodLabel} · VAT Đầu ra: {wsData.OutputVatGl:#,##0}đ · Đầu vào: {wsData.InputVatGl:#,##0}đ · Khấu trừ: {wsData.NetDeductibleVat:#,##0}đ",
            ["Loại", "Số HĐ", "Đối tác", "Ngày", "Chưa VAT", "VAT", "Trạng thái"],
            wsData.OutputLines.Concat(wsData.InputLines).Select(l => new[]
            {
                l.InvoiceKind, l.InvoiceNo, l.PartnerName, l.InvoiceDate.ToString("dd/MM/yyyy"),
                $"{l.Subtotal:#,##0}", $"{l.VatAmount:#,##0}", l.VatEligible ? "Hợp lệ" : "Không ĐK"
            }).ToList());
    }

    // ==================== Wave 2 & Wave 3 Exports ====================

    public async Task<byte[]> BuildFixedAssetsWorkbookAsync()
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var assets = (await svc.QueryFixedAssetsAsync(null, null, null, 1, 50)).Items;
        var runs = await svc.GetDepreciationRunsAsync();

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("BangKhauHaoTSCD");
        var headers = new[] { "Mã TS", "Tên TSCĐ / CCDC", "Nhóm", "Bộ phận", "Nguyên giá", "Số tháng", "KH / Tháng", "HM Lũy kế", "Giá trị còn lại", "Trạng thái" };
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        StyleSheetHeader(ws, headers.Length);
        SetColumnWidths(ws, 16, 38, 16, 12, 18, 11, 16, 18, 18, 16);
        int r = 2;
        foreach (var a in assets)
        {
            ws.Cell(r, 1).Value = a.AssetCode; ws.Cell(r, 2).Value = a.AssetName;
            ws.Cell(r, 3).Value = a.AssetGroup; ws.Cell(r, 4).Value = a.CostCenterCode ?? "HQ";
            ws.Cell(r, 5).Value = a.OriginalCost; ws.Cell(r, 6).Value = a.UsefulLifeMonths;
            ws.Cell(r, 7).Value = a.MonthlyDepreciation; ws.Cell(r, 8).Value = a.AccumulatedDep;
            ws.Cell(r, 9).Value = a.NetBookValue; ws.Cell(r, 10).Value = a.Status;
            foreach (var c in new[] { 5, 7, 8, 9 }) ws.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            r++;
        }

        var wsRuns = wb.Worksheets.Add("LichSuKhauHaoTT45");
        var rh = new[] { "Kỳ KH", "Ngày chạy", "Số TS", "Tổng khấu hao (VND)", "Số bút toán", "Trạng thái" };
        for (int i = 0; i < rh.Length; i++) wsRuns.Cell(1, i + 1).Value = rh[i];
        StyleSheetHeader(wsRuns, rh.Length);
        SetColumnWidths(wsRuns, 14, 15, 10, 22, 18, 14);
        int rr = 2;
        foreach (var run in runs)
        {
            wsRuns.Cell(rr, 1).Value = run.PeriodCode;
            wsRuns.Cell(rr, 2).Value = run.RunDate.ToString("dd/MM/yyyy");
            wsRuns.Cell(rr, 3).Value = run.AssetCount;
            wsRuns.Cell(rr, 4).Value = run.TotalDepreciation;
            wsRuns.Cell(rr, 4).Style.NumberFormat.Format = "#,##0";
            wsRuns.Cell(rr, 5).Value = run.EntryNo ?? "";
            wsRuns.Cell(rr, 6).Value = run.Status;
            rr++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildFixedAssetsPdfAsync()
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var assets = (await svc.QueryFixedAssetsAsync(null, null, null, 1, 50)).Items;
        return BuildSimpleTablePdf(
            "BẢNG QUẢN LÝ TÀI SẢN CỐ ĐỊNH (211/213) & PHÂN BỔ CCDC (242) — TT45",
            $"Tổng nguyên giá: {assets.Sum(a => a.OriginalCost):#,##0}đ · Giá trị còn lại: {assets.Sum(a => a.NetBookValue):#,##0}đ",
            ["Mã TS", "Tên TSCĐ / CCDC", "Bộ phận", "Nguyên giá", "KH/Tháng", "Lũy kế", "Còn lại", "Trạng thái"],
            assets.Select(a => new[]
            {
                a.AssetCode, a.AssetName, a.CostCenterCode ?? "HQ",
                $"{a.OriginalCost:#,##0}", $"{a.MonthlyDepreciation:#,##0}",
                $"{a.AccumulatedDep:#,##0}", $"{a.NetBookValue:#,##0}", a.Status
            }).ToList());
    }

    public async Task<byte[]> BuildCashBankWorkbookAsync(int? bankAccountId = null, DateTime? from = null, DateTime? to = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var book = await svc.GetCashBankBookAsync(bankAccountId, from, to);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("SoQuy_TienGui_S07_S08");
        var headers = new[] { "Ngày", "Số CT", "Tham chiếu", "Diễn giải", "Thu (Nợ)", "Chi (Có)", "Tồn lũy kế" };
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        StyleSheetHeader(ws, headers.Length);
        SetColumnWidths(ws, 14, 18, 18, 42, 18, 18, 20);
        int r = 2;
        foreach (var l in book.BookLines)
        {
            ws.Cell(r, 1).Value = l.Date.ToString("dd/MM/yyyy");
            ws.Cell(r, 2).Value = l.EntryNo; ws.Cell(r, 3).Value = l.RefNo;
            ws.Cell(r, 4).Value = l.Description;
            ws.Cell(r, 5).Value = l.Receipt; ws.Cell(r, 6).Value = l.Payment; ws.Cell(r, 7).Value = l.RunningBalance;
            for (int c = 5; c <= 7; c++) ws.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            r++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildCashBankPdfAsync(int? bankAccountId = null, DateTime? from = null, DateTime? to = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var book = await svc.GetCashBankBookAsync(bankAccountId, from, to);
        var kindName = book.Account.AccountKind == "Cash" ? "SỔ QUỸ TIỀN MẶT (S07-DN)" : "SỔ TIỀN GỬI NGÂN HÀNG (S08-DN)";
        return BuildSimpleTablePdf(
            $"{kindName} — {book.Account.Code} ({book.Account.BankName})",
            $"Tồn đầu: {book.OpeningBalance:#,##0}đ · Thu: {book.TotalReceipts:#,##0}đ · Chi: {book.TotalPayments:#,##0}đ · Tồn cuối: {book.ClosingBalance:#,##0}đ",
            ["Ngày", "Số BT", "Tham chiếu", "Diễn giải", "Thu (VND)", "Chi (VND)", "Tồn lũy kế"],
            book.BookLines.Select(l => new[]
            {
                l.Date.ToString("dd/MM/yyyy"), l.EntryNo, l.RefNo, l.Description,
                $"{l.Receipt:#,##0}", $"{l.Payment:#,##0}", $"{l.RunningBalance:#,##0}"
            }).ToList());
    }

    public async Task<byte[]> BuildCashFlowWorkbookAsync(DateTime? from = null, DateTime? to = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var cf = await svc.GetCashFlowStatementAsync(from, to);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("LuuChuyenTienTe_B03");
        var headers = new[] { "Mã CT", "Chỉ tiêu (B03-DN Phương pháp Trực tiếp)", "Phân mục", "TK đối ứng", "Số tiền (VND)" };
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        StyleSheetHeader(ws, headers.Length);
        SetColumnWidths(ws, 10, 50, 12, 22, 22);
        int r = 2;
        foreach (var l in cf.Lines)
        {
            ws.Cell(r, 1).Value = l.Code; ws.Cell(r, 2).Value = l.Label;
            ws.Cell(r, 3).Value = l.Section; ws.Cell(r, 4).Value = l.ContraAccounts;
            ws.Cell(r, 5).Value = l.Amount; ws.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
            if (l.IsSubtotal) { ws.Range(r, 1, r, 5).Style.Font.Bold = true; ws.Range(r, 1, r, 5).Style.Fill.BackgroundColor = SubtotalBg; }
            r++;
        }
        var wsFc = wb.Worksheets.Add("DuBaoDongTien13Tuan");
        var fh = new[] { "Tuần", "Từ ngày", "Đến ngày", "Tồn đầu tuần", "Thu dự kiến", "Chi dự kiến", "Tồn cuối tuần" };
        for (int i = 0; i < fh.Length; i++) wsFc.Cell(1, i + 1).Value = fh[i];
        StyleSheetHeader(wsFc, fh.Length);
        SetColumnWidths(wsFc, 16, 14, 14, 18, 18, 18, 18);
        int rf = 2;
        foreach (var w in cf.Forecast13Weeks)
        {
            wsFc.Cell(rf, 1).Value = w.WeekLabel;
            wsFc.Cell(rf, 2).Value = w.StartDate.ToString("dd/MM/yyyy");
            wsFc.Cell(rf, 3).Value = w.EndDate.ToString("dd/MM/yyyy");
            wsFc.Cell(rf, 4).Value = w.OpeningCash; wsFc.Cell(rf, 5).Value = w.ExpectedInflow;
            wsFc.Cell(rf, 6).Value = w.ExpectedOutflow; wsFc.Cell(rf, 7).Value = w.ClosingCash;
            for (int c = 4; c <= 7; c++) wsFc.Cell(rf, c).Style.NumberFormat.Format = "#,##0";
            rf++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildCashFlowPdfAsync(DateTime? from = null, DateTime? to = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var cf = await svc.GetCashFlowStatementAsync(from, to);
        return BuildSimpleTablePdf(
            "BÁO CÁO LƯU CHUYỂN TIỀN TỆ (B03-DN — PHƯƠNG PHÁP TRỰC TIẾP)",
            $"Kỳ {cf.From:dd/MM/yyyy} – {cf.To:dd/MM/yyyy} · CFO: {cf.Cfo:#,##0}đ · Tiền cuối kỳ: {cf.ClosingCash:#,##0}đ (Khớp B01: {(cf.IsReconciled ? "Đạt" : "Lệch")})",
            ["Mã", "Chỉ tiêu B03-DN", "Nhóm", "TK đối ứng", "Giá trị (VND)"],
            cf.Lines.Select(l => new[] { l.Code, l.Label, l.Section, l.ContraAccounts, $"{l.Amount:#,##0}" }).ToList());
    }

    public async Task<byte[]> BuildChannelPnlWorkbookAsync(DateTime? from = null, DateTime? to = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var bi = await svc.GetCostCenterBudgetBiAsync(from, to);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Budget_vs_Actual_CostCenter");
        var headers = new[] { "Mã Kênh/BP", "Tên Trung tâm Chi phí", "Doanh thu", "Giá vốn", "Thực chi (641+642)", "Ngân sách tháng", "% Dùng NS", "Lãi/Lỗ ròng", "Biên LN (%)" };
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        StyleSheetHeader(ws, headers.Length);
        SetColumnWidths(ws, 14, 32, 18, 18, 18, 18, 12, 18, 12);
        int r = 2;
        foreach (var c in bi.Channels)
        {
            ws.Cell(r, 1).Value = c.Code; ws.Cell(r, 2).Value = c.Name;
            ws.Cell(r, 3).Value = c.Revenue; ws.Cell(r, 4).Value = c.Cogs;
            ws.Cell(r, 5).Value = c.ActualSpend; ws.Cell(r, 6).Value = c.MonthlyBudget;
            ws.Cell(r, 7).Value = c.BudgetUsedPct; ws.Cell(r, 8).Value = c.NetProfit; ws.Cell(r, 9).Value = c.NetMarginPct;
            foreach (var col in new[] { 3, 4, 5, 6, 8 }) ws.Cell(r, col).Style.NumberFormat.Format = "#,##0";
            r++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildChannelPnlPdfAsync(DateTime? from = null, DateTime? to = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var bi = await svc.GetCostCenterBudgetBiAsync(from, to);
        return BuildSimpleTablePdf(
            "BÁO CÁO LÃI LỖ ĐA CHIỀU & NGÂN SÁCH THEO TRUNG TÂM CHI PHÍ",
            $"Tổng DT: {bi.TotalRevenue:#,##0}đ · Thực chi: {bi.TotalActualSpend:#,##0}đ / Ngân sách: {bi.TotalBudget:#,##0}đ",
            ["Mã CC", "Kênh / Bộ phận", "Doanh thu", "Thực chi", "Ngân sách", "% NS", "LN Ròng", "Biên %"],
            bi.Channels.Select(c => new[]
            {
                c.Code, c.Name, $"{c.Revenue:#,##0}", $"{c.ActualSpend:#,##0}",
                $"{c.MonthlyBudget:#,##0}", $"{c.BudgetUsedPct}%", $"{c.NetProfit:#,##0}", $"{c.NetMarginPct}%"
            }).ToList());
    }

    public async Task<byte[]> BuildFxRevalWorkbookAsync(string? periodCode = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var fx = await svc.GetFxRevaluationPreviewAsync(periodCode);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("DanhGiaTyGia_TK413");
        var headers = new[] { "TK", "Khoản mục / Đối tác", "NT", "Số dư NT", "Tỷ giá ghi sổ", "Tỷ giá cuối kỳ", "Giá trị sổ (VND)", "Đánh giá lại (VND)", "Lãi/Lỗ 413" };
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        StyleSheetHeader(ws, headers.Length);
        SetColumnWidths(ws, 10, 36, 8, 14, 15, 15, 20, 20, 18);
        int r = 2;
        foreach (var item in fx.Items)
        {
            ws.Cell(r, 1).Value = item.AccountCode; ws.Cell(r, 2).Value = $"{item.AccountName} ({item.PartnerName})";
            ws.Cell(r, 3).Value = item.CurrencyCode; ws.Cell(r, 4).Value = item.ForeignAmount;
            ws.Cell(r, 5).Value = item.BookRate; ws.Cell(r, 6).Value = item.ClosingRate;
            ws.Cell(r, 7).Value = item.BookVnd; ws.Cell(r, 8).Value = item.RevaluedVnd; ws.Cell(r, 9).Value = item.GainOrLossVnd;
            foreach (var col in new[] { 4, 5, 6, 7, 8, 9 }) ws.Cell(r, col).Style.NumberFormat.Format = "#,##0";
            r++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildFxRevalPdfAsync(string? periodCode = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var fx = await svc.GetFxRevaluationPreviewAsync(periodCode);
        return BuildSimpleTablePdf(
            $"BẢNG ĐÁNH GIÁ LẠI NGOẠI TỆ CUỐI KỲ {fx.PeriodCode} (TK 413 → 515/635)",
            $"Tổng Lãi: {fx.TotalGain:#,##0}đ · Tổng Lỗ: {fx.TotalLoss:#,##0}đ · Chênh lệch ròng: {fx.NetGainOrLoss:#,##0}đ",
            ["TK", "Đối tác / Khoản mục", "NT", "Số dư NT", "TG Sổ", "TG Cuối kỳ", "Sổ (VND)", "ĐG Lại (VND)", "Lãi/Lỗ 413"],
            fx.Items.Select(i => new[]
            {
                i.AccountCode, i.PartnerName, i.CurrencyCode, $"{i.ForeignAmount:#,##0}",
                $"{i.BookRate:#,##0}", $"{i.ClosingRate:#,##0}", $"{i.BookVnd:#,##0}", $"{i.RevaluedVnd:#,##0}", $"{i.GainOrLossVnd:#,##0}"
            }).ToList());
    }

    public async Task<byte[]> BuildTax01GtgtWorkbookAsync(DateTime? from = null, DateTime? to = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var decls = await svc.GetTaxDeclarationsAsync();
        var wsData = await acc.GetVatWorksheetAsync(from, to);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("ToKhai_01GTGT");
        var headers = new[] { "Mã tờ khai", "Mẫu", "Kỳ", "Đầu vào [24]", "Đủ ĐK [25]", "Đầu ra [35]", "Phải nộp [40]", "Chuyển kỳ sau [43]", "HĐ TT78 CQT", "Trạng thái" };
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        StyleSheetHeader(ws, headers.Length);
        SetColumnWidths(ws, 20, 12, 12, 18, 18, 18, 18, 18, 14, 14);
        int r = 2;
        foreach (var d in decls)
        {
            ws.Cell(r, 1).Value = d.DeclarationNo; ws.Cell(r, 2).Value = d.FormCode; ws.Cell(r, 3).Value = d.PeriodCode;
            ws.Cell(r, 4).Value = d.InputVat24; ws.Cell(r, 5).Value = d.EligibleInputVat25;
            ws.Cell(r, 6).Value = d.OutputVat35; ws.Cell(r, 7).Value = d.TaxPayable40; ws.Cell(r, 8).Value = d.CarryForwardNext43;
            ws.Cell(r, 9).Value = d.Tt78AcceptedCount; ws.Cell(r, 10).Value = d.Status;
            foreach (var c in new[] { 4, 5, 6, 7, 8 }) ws.Cell(r, c).Style.NumberFormat.Format = "#,##0";
            r++;
        }
        var wsDetail = wb.Worksheets.Add("ChiTiet_HDon_VAT");
        var dh = new[] { "Loại", "Số HĐ", "Đối tác", "MST", "Doanh số", "VAT", "Trạng thái CQT / Khấu trừ" };
        for (int i = 0; i < dh.Length; i++) wsDetail.Cell(1, i + 1).Value = dh[i];
        StyleSheetHeader(wsDetail, dh.Length);
        SetColumnWidths(wsDetail, 12, 20, 34, 16, 18, 16, 24);
        int rd = 2;
        foreach (var l in wsData.OutputLines.Concat(wsData.InputLines))
        {
            wsDetail.Cell(rd, 1).Value = l.InvoiceKind; wsDetail.Cell(rd, 2).Value = l.InvoiceNo;
            wsDetail.Cell(rd, 3).Value = l.PartnerName; wsDetail.Cell(rd, 4).Value = l.PartnerTaxCode ?? "";
            wsDetail.Cell(rd, 5).Value = l.Subtotal; wsDetail.Cell(rd, 6).Value = l.VatAmount;
            wsDetail.Cell(rd, 7).Value = l.InvoiceKind == "AR" ? (l.CqtCode ?? l.HiloSyncStatus) : (l.VatEligible ? "Đủ ĐK 1331" : "Loại TM >= 5tr");
            wsDetail.Cell(rd, 5).Style.NumberFormat.Format = "#,##0";
            wsDetail.Cell(rd, 6).Style.NumberFormat.Format = "#,##0";
            rd++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public async Task<byte[]> BuildTax01GtgtPdfAsync(DateTime? from = null, DateTime? to = null)
    {
        var svc = ent ?? throw new InvalidOperationException("Enterprise service unavailable.");
        var decls = await svc.GetTaxDeclarationsAsync();
        return BuildSimpleTablePdf(
            "TỔNG HỢP TỜ KHAI THUẾ GTGT (MẪU 01/GTGT) & ĐỐI CHIẾU XML TT78",
            $"Tổng số tờ khai đã lập: {decls.Count} · Tự động kiểm tra Luật GTGT 48/2024",
            ["Số tờ khai", "Mẫu", "Kỳ", "Đầu vào [25]", "Đầu ra [35]", "Phải nộp [40]", "Khấu trừ [43]", "Trạng thái"],
            decls.Select(d => new[]
            {
                d.DeclarationNo, d.FormCode, d.PeriodCode,
                $"{d.EligibleInputVat25:#,##0}", $"{d.OutputVat35:#,##0}",
                $"{d.TaxPayable40:#,##0}", $"{d.CarryForwardNext43:#,##0}", d.Status
            }).ToList());
    }

    public byte[] ExportTableExcel(ExportTableRequest req)
    {
        var cols = req.Columns is { Count: > 0 } ? req.Columns : ["Dữ liệu"];
        var rows = req.Rows ?? [];
        var sheetName = SanitizeSheetName(req.SheetName ?? req.Title ?? "DuLieuKeToan");

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(sheetName);
        for (int c = 0; c < cols.Count; c++)
        {
            ws.Cell(1, c + 1).Value = cols[c];
            ws.Column(c + 1).Width = Math.Clamp(cols[c].Length + 8, 14.0, 38.0);
        }
        StyleSheetHeader(ws, cols.Count);

        int r = 2;
        foreach (var row in rows)
        {
            for (int c = 0; c < cols.Count; c++)
            {
                var cell = ws.Cell(r, c + 1);
                if (c < row.Count)
                {
                    var el = row[c];
                    if (el.ValueKind == JsonValueKind.Number && el.TryGetDecimal(out var dec))
                    {
                        cell.Value = dec;
                        cell.Style.NumberFormat.Format = "#,##0";
                    }
                    else
                    {
                        cell.Value = JsonCellToString(el);
                    }
                }
                else
                {
                    cell.Value = "";
                }
                cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
                cell.Style.Border.OutsideBorderColor = BorderGray;
            }
            r++;
        }

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public byte[] ExportTablePdf(ExportTableRequest req)
    {
        var title = string.IsNullOrWhiteSpace(req.Title) ? "BÁO CÁO KẾ TOÁN" : req.Title.Trim();
        var cols = req.Columns is { Count: > 0 } ? req.Columns.ToArray() : ["Nội dung"];
        var rows = (req.Rows ?? [])
            .Select(r => Enumerable.Range(0, cols.Length).Select(i => i < r.Count ? JsonCellToString(r[i]) : "").ToArray())
            .ToList();
        return BuildSimpleTablePdf(
            title,
            $"MiniAccounting · Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm} · {rows.Count:N0} dòng dữ liệu",
            cols,
            rows);
    }

    private static string JsonCellToString(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.String => el.GetString() ?? "",
        JsonValueKind.Number => el.TryGetDecimal(out var d) ? d.ToString("#,##0.##") : el.ToString(),
        JsonValueKind.True => "Có",
        JsonValueKind.False => "Không",
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        _ => el.ToString()
    };

    private static string SanitizeSheetName(string name)
    {
        var invalid = new[] { '\\', '/', '?', '*', '[', ']', ':' };
        var cleaned = new string(name.Where(ch => !invalid.Contains(ch)).ToArray()).Trim();
        if (string.IsNullOrEmpty(cleaned)) cleaned = "DuLieu";
        return cleaned.Length > 31 ? cleaned[..31] : cleaned;
    }

    private static byte[] BuildSimpleTablePdf(string title, string subtitle, string[] headers, List<string[]> rows)
    {
        using var pdf = new LowMemPdfWriter(
            "MINIACCOUNTING — KẾ TOÁN DOANH NGHIỆP (TT133 / TT200 / TT88)",
            title,
            subtitle,
            $"Xuất lúc: {DateTime.Now:dd/MM/yyyy HH:mm}",
            "MiniAccounting Enterprise · PdfSharpCore 1.3.65",
            landscape: headers.Length > 6,
            size: LowMemPdfWriter.SizeFor(headers.Length));

        var weights = Enumerable.Repeat(1.0, headers.Length).ToArray();
        var mappedRows = rows.Select(r => (IReadOnlyList<string>)r).ToList();
        pdf.AddTable(headers, weights, mappedRows);
        return pdf.Finish();
    }
}
