using ClosedXML.Excel;
using MiniAccounting.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace MiniAccounting.Services;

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
}

public sealed class ExportService(IAccountingService acc) : IExportService
{
    private static readonly string PdfFont = OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial";
    private static readonly XLColor TealHeaderBg = XLColor.FromHtml("#0F766E");
    private static readonly XLColor SubtotalBg = XLColor.FromHtml("#F0FDFA");
    private static readonly XLColor BorderGray = XLColor.FromHtml("#CBD5E1");

    static ExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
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
        for (int c = 0; c < accHeaders.Length; c++)
            wsAcc.Cell(1, c + 1).Value = accHeaders[c];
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
        for (int c = 0; c < jHeaders.Length; c++)
            wsJournal.Cell(1, c + 1).Value = jHeaders[c];
        StyleSheetHeader(wsJournal, jHeaders.Length);
        SetColumnWidths(wsJournal, 18, 15, 14, 16, 40, 12, 18, 18, 28);

        r = 2;
        decimal sumJDebit = 0;
        decimal sumJCredit = 0;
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

        // 3. CanDoiPhatSinh (6 cột)
        var wsTb = wb.Worksheets.Add("CanDoiPhatSinh");
        var tbHeaders = new[] { "Mã TK", "Tên tài khoản", "Phân loại", "Đầu kỳ Nợ", "Đầu kỳ Có", "Phát sinh Nợ", "Phát sinh Có", "Cuối kỳ Nợ", "Cuối kỳ Có" };
        for (int c = 0; c < tbHeaders.Length; c++)
            wsTb.Cell(1, c + 1).Value = tbHeaders[c];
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

        // 4. BaoCaoKQKD (B02-DN đầy đủ 641 & 8211)
        var wsPnl = wb.Worksheets.Add("BaoCaoKQKD");
        var pnlHeaders = new[] { "Chỉ tiêu (B02-DN)", "Tài khoản", "Số tiền (VND)" };
        for (int c = 0; c < pnlHeaders.Length; c++)
            wsPnl.Cell(1, c + 1).Value = pnlHeaders[c];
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
        for (int c = 0; c < bsHeaders.Length; c++)
            wsBs.Cell(1, c + 1).Value = bsHeaders[c];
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

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.4f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.5f).FontColor("#0F172A"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("MINIACCOUNTING — SỔ SÁCH KẾ TOÁN DOANH NGHIỆP").Bold().FontSize(10).FontColor("#0F766E");
                            left.Item().Text("Chế độ Kế toán Thông tư 133/2016/TT-BTC · TT200 · TT88").FontSize(8).FontColor("#475569");
                        });
                        row.ConstantItem(175).AlignRight().Column(right =>
                        {
                            right.Item().Text("BÁO CÁO TÀI CHÍNH TỔNG HỢP").Bold().FontSize(9.5f).FontColor("#0F172A");
                            right.Item().Text("Đơn vị tính: VND").FontSize(8).FontColor("#475569");
                        });
                    });

                    col.Item().PaddingTop(6).BorderBottom(1.5f).BorderColor("#0F766E").PaddingBottom(6).Column(title =>
                    {
                        title.Item().AlignCenter().Text("BÁO CÁO TÀI CHÍNH TỔNG HỢP").Bold().FontSize(13.5f).FontColor("#0F172A");
                        title.Item().AlignCenter().Text(periodText).FontSize(8.5f).FontColor("#475569");
                    });
                });

                page.Content().PaddingVertical(10).Column(body =>
                {
                    body.Spacing(12);

                    // I. CĐPS 6 cột
                    body.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("I. BẢNG CÂN ĐỐI SỐ PHÁT SINH TÀI KHOẢN (6 CỘT)").Bold().FontSize(10).FontColor("#0F766E");
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(38);
                                cols.RelativeColumn(2.4f);
                                cols.ConstantColumn(60);
                                cols.ConstantColumn(60);
                                cols.ConstantColumn(64);
                                cols.ConstantColumn(64);
                                cols.ConstantColumn(64);
                                cols.ConstantColumn(64);
                            });

                            static IContainer HCell(IContainer c) => c.Background("#0F766E").Padding(4).DefaultTextStyle(x => x.FontColor("#FFFFFF").Bold().FontSize(7.5f));
                            static IContainer DCell(IContainer c) => c.BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(3.5f).PaddingHorizontal(4);
                            static IContainer TCell(IContainer c) => c.Background("#F0FDFA").BorderTop(1).BorderBottom(1).BorderColor("#0F766E").Padding(4).DefaultTextStyle(x => x.Bold().FontSize(7.8f));

                            table.Header(h =>
                            {
                                h.Cell().Element(HCell).Text("Mã TK");
                                h.Cell().Element(HCell).Text("Tên tài khoản");
                                h.Cell().Element(HCell).AlignRight().Text("Đầu Nợ");
                                h.Cell().Element(HCell).AlignRight().Text("Đầu Có");
                                h.Cell().Element(HCell).AlignRight().Text("PS Nợ");
                                h.Cell().Element(HCell).AlignRight().Text("PS Có");
                                h.Cell().Element(HCell).AlignRight().Text("Cuối Nợ");
                                h.Cell().Element(HCell).AlignRight().Text("Cuối Có");
                            });

                            foreach (var row in trial)
                            {
                                table.Cell().Element(DCell).Text(row.Code).Bold();
                                table.Cell().Element(DCell).Text(row.Name);
                                table.Cell().Element(DCell).AlignRight().Text($"{row.OpeningDebit:#,##0}");
                                table.Cell().Element(DCell).AlignRight().Text($"{row.OpeningCredit:#,##0}");
                                table.Cell().Element(DCell).AlignRight().Text($"{row.Debit:#,##0}");
                                table.Cell().Element(DCell).AlignRight().Text($"{row.Credit:#,##0}");
                                table.Cell().Element(DCell).AlignRight().Text($"{row.ClosingDebit:#,##0}");
                                table.Cell().Element(DCell).AlignRight().Text($"{row.ClosingCredit:#,##0}");
                            }

                            table.Cell().ColumnSpan(2).Element(TCell).AlignRight().Text("TỔNG CỘNG");
                            table.Cell().Element(TCell).AlignRight().Text($"{trial.Sum(x => x.OpeningDebit):#,##0}");
                            table.Cell().Element(TCell).AlignRight().Text($"{trial.Sum(x => x.OpeningCredit):#,##0}");
                            table.Cell().Element(TCell).AlignRight().Text($"{trial.Sum(x => x.Debit):#,##0}");
                            table.Cell().Element(TCell).AlignRight().Text($"{trial.Sum(x => x.Credit):#,##0}");
                            table.Cell().Element(TCell).AlignRight().Text($"{trial.Sum(x => x.ClosingDebit):#,##0}");
                            table.Cell().Element(TCell).AlignRight().Text($"{trial.Sum(x => x.ClosingCredit):#,##0}");
                        });
                    });

                    // II. B02-DN
                    body.Item().ShowEntire().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("II. BÁO CÁO KẾT QUẢ HOẠT ĐỘNG KINH DOANH (B02-DN)").Bold().FontSize(10).FontColor("#0F766E");
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(4);
                                cols.ConstantColumn(80);
                                cols.ConstantColumn(110);
                            });

                            static IContainer HCell(IContainer c) => c.Background("#0F766E").Padding(5).DefaultTextStyle(x => x.FontColor("#FFFFFF").Bold().FontSize(8.2f));
                            static IContainer DCell(IContainer c) => c.BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(4).PaddingHorizontal(5);
                            static IContainer BCell(IContainer c) => c.Background("#F0FDFA").BorderBottom(0.75f).BorderColor("#0F766E").PaddingVertical(4).PaddingHorizontal(5).DefaultTextStyle(x => x.Bold());

                            table.Header(h =>
                            {
                                h.Cell().Element(HCell).Text("Chỉ tiêu");
                                h.Cell().Element(HCell).AlignCenter().Text("Tài khoản");
                                h.Cell().Element(HCell).AlignRight().Text("Số tiền (VND)");
                            });

                            var items = new (string Name, string Code, decimal Val, bool Highlight)[]
                            {
                                ("1. Doanh thu bán hàng và cung cấp dịch vụ", "TK 511", income.Revenue, false),
                                ("2. Giảm trừ doanh thu", "TK 521", income.Deductions, false),
                                ("3. Doanh thu thuần", "(1 - 2)", income.NetRevenue, true),
                                ("4. Giá vốn hàng bán", "TK 632", income.Cogs, false),
                                ("5. Lợi nhuận gộp về bán hàng và CCDV", "(3 - 4)", income.GrossProfit, true),
                                ("6. Doanh thu hoạt động tài chính", "TK 515", income.FinRevenue, false),
                                ("7. Chi phí tài chính", "TK 635", income.FinExpense, false),
                                ("8. Chi phí bán hàng", "TK 641", income.SellingExpense, false),
                                ("9. Chi phí quản lý doanh nghiệp", "TK 642", income.AdminExpense, false),
                                ("10. Lợi nhuận thuần từ hoạt động kinh doanh", "(5+6-7-8-9)", income.OperatingProfit, true),
                                ("11. Chi phí thuế TNDN hiện hành", "TK 8211", income.CitExpense, false),
                                ("12. Lợi nhuận sau thuế TNDN", "(10 - 11)", income.NetProfit, true)
                            };

                            foreach (var it in items)
                            {
                                var style = it.Highlight ? (Func<IContainer, IContainer>)BCell : DCell;
                                table.Cell().Element(style).Text(it.Name);
                                table.Cell().Element(style).AlignCenter().Text(it.Code);
                                table.Cell().Element(style).AlignRight().Text($"{it.Val:#,##0}");
                            }
                        });
                    });

                    // III. B01-DN
                    body.Item().ShowEntire().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("III. BẢNG CÂN ĐỐI KẾ TOÁN (B01-DN)").Bold().FontSize(10).FontColor("#0F766E");
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(85);
                                cols.ConstantColumn(50);
                                cols.RelativeColumn(3);
                                cols.ConstantColumn(110);
                            });

                            static IContainer HCell(IContainer c) => c.Background("#0F766E").Padding(5).DefaultTextStyle(x => x.FontColor("#FFFFFF").Bold().FontSize(8.2f));
                            static IContainer DCell(IContainer c) => c.BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(4).PaddingHorizontal(5);
                            static IContainer TCell(IContainer c) => c.Background("#F0FDFA").BorderTop(1).BorderBottom(1).BorderColor("#0F766E").Padding(5).DefaultTextStyle(x => x.Bold());

                            table.Header(h =>
                            {
                                h.Cell().Element(HCell).Text("Phần");
                                h.Cell().Element(HCell).Text("Mã TK");
                                h.Cell().Element(HCell).Text("Khoản mục");
                                h.Cell().Element(HCell).AlignRight().Text("Số tiền (VND)");
                            });

                            foreach (var a in bs.Assets)
                            {
                                table.Cell().Element(DCell).Text("Tài sản");
                                table.Cell().Element(DCell).Text(a.Code).Bold();
                                table.Cell().Element(DCell).Text(a.Name);
                                table.Cell().Element(DCell).AlignRight().Text($"{a.Amount:#,##0}");
                            }
                            table.Cell().ColumnSpan(3).Element(TCell).AlignRight().Text("TỔNG CỘNG TÀI SẢN");
                            table.Cell().Element(TCell).AlignRight().Text($"{bs.TotalAssets:#,##0}");

                            foreach (var l in bs.Liabilities)
                            {
                                table.Cell().Element(DCell).Text("Nợ phải trả");
                                table.Cell().Element(DCell).Text(l.Code).Bold();
                                table.Cell().Element(DCell).Text(l.Name);
                                table.Cell().Element(DCell).AlignRight().Text($"{l.Amount:#,##0}");
                            }
                            foreach (var eq in bs.Equity)
                            {
                                table.Cell().Element(DCell).Text("Vốn CSH");
                                table.Cell().Element(DCell).Text(eq.Code).Bold();
                                table.Cell().Element(DCell).Text(eq.Name);
                                table.Cell().Element(DCell).AlignRight().Text($"{eq.Amount:#,##0}");
                            }
                            table.Cell().ColumnSpan(3).Element(TCell).AlignRight().Text("TỔNG CỘNG NGUỒN VỐN (Nợ + Vốn CSH)");
                            table.Cell().Element(TCell).AlignRight().Text($"{(bs.TotalLiab + bs.TotalEquity):#,##0}");
                        });
                    });

                    body.Item().ShowEntire().PaddingTop(10).Column(sig =>
                    {
                        sig.Item().AlignRight().PaddingBottom(6)
                            .Text($"Ngày {DateTime.Today:dd} tháng {DateTime.Today:MM} năm {DateTime.Today:yyyy}")
                            .Italic().FontSize(8.5f).FontColor("#475569");
                        sig.Item().Row(row =>
                        {
                            void SigCol(string title, string sub)
                            {
                                row.RelativeItem().AlignCenter().Column(c =>
                                {
                                    c.Item().AlignCenter().Text(title).Bold().FontSize(9);
                                    c.Item().AlignCenter().Text(sub).Italic().FontSize(8).FontColor("#64748B");
                                    c.Item().Height(42);
                                    c.Item().AlignCenter().Text("........................................").FontSize(8).FontColor("#94A3B8");
                                });
                            }
                            SigCol("Người lập biểu", "(Ký, ghi rõ họ tên)");
                            SigCol("Kế toán trưởng", "(Ký, ghi rõ họ tên)");
                            SigCol("Giám đốc", "(Ký, họ tên, đóng dấu)");
                        });
                    });
                });

                page.Footer().BorderTop(0.5f).BorderColor("#CBD5E1").PaddingTop(4).Row(row =>
                {
                    row.RelativeItem().Text($"MiniAccounting — Xuất lúc {DateTime.Now:dd/MM/yyyy HH:mm}").FontSize(8).FontColor("#64748B");
                    row.RelativeItem().AlignRight().Text(x =>
                    {
                        x.DefaultTextStyle(s => s.FontSize(8).FontColor("#64748B"));
                        x.Span("Trang "); x.CurrentPageNumber(); x.Span(" / "); x.TotalPages();
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }

    public async Task<byte[]?> BuildVoucherPdfAsync(int entryId)
    {
        var entry = await acc.GetEntryAsync(entryId);
        if (entry == null) return null;
        var accounts = (await acc.GetAccountsAsync()).ToDictionary(a => a.Code, a => a.Name);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(1.5f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9.5f).FontColor("#0F172A"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("MINIACCOUNTING — KẾ TOÁN DOANH NGHIỆP").Bold().FontSize(10).FontColor("#0F766E");
                            left.Item().Text("Chế độ kế toán theo Thông tư 133/2016/TT-BTC").FontSize(8.5f).FontColor("#475569");
                        });
                        row.ConstantItem(180).AlignRight().Column(right =>
                        {
                            right.Item().Text("Mẫu số: 01-TT (TT133)").Bold().FontSize(9);
                            right.Item().Text($"Số chứng từ: {entry.EntryNo}").FontSize(9).FontColor("#0F766E").Bold();
                        });
                    });
                    col.Item().PaddingTop(8).BorderBottom(1.5f).BorderColor("#0F766E").PaddingBottom(8).Column(title =>
                    {
                        title.Item().AlignCenter().Text("PHIẾU KẾ TOÁN / CHỨNG TỪ GHI SỔ").Bold().FontSize(15).FontColor("#0F172A");
                        title.Item().AlignCenter().Text($"Ngày {entry.Date:dd} tháng {entry.Date:MM} năm {entry.Date:yyyy} · Trạng thái: {entry.Status}").Italic().FontSize(9).FontColor("#475569");
                    });
                });

                page.Content().PaddingVertical(12).Column(body =>
                {
                    body.Spacing(12);
                    body.Item().Background("#F8FAFC").Border(0.75f).BorderColor("#CBD5E1").Padding(10).Column(meta =>
                    {
                        meta.Spacing(4);
                        meta.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t => { t.Span("Số bút toán: ").Bold(); t.Span(entry.EntryNo); });
                            r.RelativeItem().Text(t => { t.Span("Ngày hạch toán: ").Bold(); t.Span(entry.Date.ToString("dd/MM/yyyy")); });
                        });
                        meta.Item().Row(r =>
                        {
                            r.RelativeItem().Text(t => { t.Span("Chứng từ gốc: ").Bold(); t.Span(string.IsNullOrWhiteSpace(entry.RefNo) ? "Ghi sổ nội bộ" : entry.RefNo); });
                            r.RelativeItem().Text(t => { t.Span("Người lập / Duyệt: ").Bold(); t.Span($"{entry.CreatedBy} / {entry.ApprovedBy ?? "—"}"); });
                        });
                        meta.Item().Text(t => { t.Span("Diễn giải nghiệp vụ: ").Bold(); t.Span(entry.Description); });
                    });

                    body.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(30);
                            cols.ConstantColumn(48);
                            cols.ConstantColumn(48);
                            cols.RelativeColumn(2.2f);
                            cols.RelativeColumn(1.8f);
                            cols.ConstantColumn(82);
                            cols.ConstantColumn(82);
                        });

                        static IContainer HCell(IContainer c) => c.Background("#0F766E").Padding(5).DefaultTextStyle(x => x.FontColor("#FFFFFF").Bold().FontSize(8.5f));
                        static IContainer DCell(IContainer c) => c.BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(5).PaddingHorizontal(5);
                        static IContainer TCell(IContainer c) => c.Background("#F0FDFA").BorderTop(1).BorderBottom(1).BorderColor("#0F766E").Padding(5).DefaultTextStyle(x => x.Bold());

                        table.Header(h =>
                        {
                            h.Cell().Element(HCell).AlignCenter().Text("STT");
                            h.Cell().Element(HCell).AlignCenter().Text("TK Nợ");
                            h.Cell().Element(HCell).AlignCenter().Text("TK Có");
                            h.Cell().Element(HCell).Text("Tên tài khoản");
                            h.Cell().Element(HCell).Text("Ghi chú");
                            h.Cell().Element(HCell).AlignRight().Text("Số tiền Nợ");
                            h.Cell().Element(HCell).AlignRight().Text("Số tiền Có");
                        });

                        int idx = 1;
                        foreach (var l in entry.Lines)
                        {
                            var accName = accounts.GetValueOrDefault(l.AccountCode, "");
                            table.Cell().Element(DCell).AlignCenter().Text(idx.ToString());
                            table.Cell().Element(DCell).AlignCenter().Text(l.Debit > 0 ? l.AccountCode : "").Bold();
                            table.Cell().Element(DCell).AlignCenter().Text(l.Credit > 0 ? l.AccountCode : "").Bold();
                            table.Cell().Element(DCell).Text(accName);
                            table.Cell().Element(DCell).Text(l.Note ?? "");
                            table.Cell().Element(DCell).AlignRight().Text(l.Debit > 0 ? $"{l.Debit:#,##0}" : "—");
                            table.Cell().Element(DCell).AlignRight().Text(l.Credit > 0 ? $"{l.Credit:#,##0}" : "—");
                            idx++;
                        }

                        table.Cell().ColumnSpan(5).Element(TCell).AlignRight().Text("TỔNG CỘNG PHÁT SINH (VND)");
                        table.Cell().Element(TCell).AlignRight().Text($"{entry.TotalDebit:#,##0}");
                        table.Cell().Element(TCell).AlignRight().Text($"{entry.TotalCredit:#,##0}");
                    });

                    body.Item().Text(t =>
                    {
                        t.DefaultTextStyle(s => s.FontSize(9).FontColor(entry.IsBalanced ? "#059669" : "#DC2626"));
                        t.Span("Bằng chữ: ").Bold();
                        t.Span(Tt78XmlService.DocSoTienBangChu(entry.TotalDebit));
                    });
                });

                page.Footer().BorderTop(0.5f).BorderColor("#CBD5E1").PaddingTop(4).Row(row =>
                {
                    row.RelativeItem().Text($"Chứng từ {entry.EntryNo} — MiniAccounting").FontSize(8).FontColor("#64748B");
                    row.RelativeItem().AlignRight().Text(x =>
                    {
                        x.DefaultTextStyle(s => s.FontSize(8).FontColor("#64748B"));
                        x.Span("Trang "); x.CurrentPageNumber(); x.Span(" / "); x.TotalPages();
                    });
                });
            });
        });

        return doc.GeneratePdf();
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

    private static byte[] BuildSimpleTablePdf(string title, string subtitle, string[] headers, List<string[]> rows)
    {
        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(headers.Length > 6 ? PageSizes.A4.Landscape() : PageSizes.A4);
                page.Margin(1.2f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(8.5f).FontColor("#0F172A"));

                page.Header().Column(col =>
                {
                    col.Item().Text("MINIACCOUNTING — KẾ TOÁN DOANH NGHIỆP").Bold().FontSize(9.5f).FontColor("#0F766E");
                    col.Item().Text(title).Bold().FontSize(13);
                    col.Item().PaddingBottom(6).BorderBottom(1.2f).BorderColor("#0F766E").Text(subtitle).FontSize(8.5f).FontColor("#475569");
                });

                page.Content().PaddingVertical(10).Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        foreach (var _ in headers) cols.RelativeColumn(1);
                    });
                    table.Header(h =>
                    {
                        foreach (var hd in headers)
                            h.Cell().Background("#0F766E").Padding(5).Text(hd).Bold().FontSize(8).FontColor("#FFFFFF");
                    });
                    foreach (var r in rows)
                    {
                        foreach (var val in r)
                            table.Cell().BorderBottom(0.5f).BorderColor("#E2E8F0").Padding(4).Text(val).FontSize(8);
                    }
                });

                page.Footer().AlignRight().Text(x =>
                {
                    x.DefaultTextStyle(s => s.FontSize(8).FontColor("#64748B"));
                    x.Span("Trang "); x.CurrentPageNumber(); x.Span(" / "); x.TotalPages();
                });
            });
        });
        return doc.GeneratePdf();
    }
}
