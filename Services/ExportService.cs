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
        var accHeaders = new[] { "Mã TK", "Tên tài khoản", "Phân loại", "TK Cha", "Trạng thái" };
        for (int c = 0; c < accHeaders.Length; c++)
            wsAcc.Cell(1, c + 1).Value = accHeaders[c];
        StyleSheetHeader(wsAcc, accHeaders.Length);
        SetColumnWidths(wsAcc, 14, 42, 20, 14, 16);

        int r = 2;
        foreach (var a in accounts)
        {
            wsAcc.Cell(r, 1).Value = a.Code;
            wsAcc.Cell(r, 2).Value = a.Name;
            wsAcc.Cell(r, 3).Value = AccountTypeVi(a.Type);
            wsAcc.Cell(r, 4).Value = a.ParentCode ?? "";
            wsAcc.Cell(r, 5).Value = a.IsActive ? "Đang dùng" : "Ngừng dùng";
            r++;
        }

        // 2. SoNhatKyChung
        var wsJournal = wb.Worksheets.Add("SoNhatKyChung");
        var jHeaders = new[] { "Số bút toán", "Ngày hạch toán", "Chứng từ gốc", "Diễn giải nghiệp vụ", "Mã TK", "Phát sinh Nợ", "Phát sinh Có", "Ghi chú" };
        for (int c = 0; c < jHeaders.Length; c++)
            wsJournal.Cell(1, c + 1).Value = jHeaders[c];
        StyleSheetHeader(wsJournal, jHeaders.Length);
        SetColumnWidths(wsJournal, 18, 15, 16, 42, 12, 18, 18, 28);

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
                wsJournal.Cell(r, 3).Value = e.RefNo ?? "";
                wsJournal.Cell(r, 4).Value = e.Description;
                wsJournal.Cell(r, 5).Value = l.AccountCode;
                wsJournal.Cell(r, 6).Value = l.Debit;
                wsJournal.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
                wsJournal.Cell(r, 7).Value = l.Credit;
                wsJournal.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
                wsJournal.Cell(r, 8).Value = l.Note ?? "";
                sumJDebit += l.Debit;
                sumJCredit += l.Credit;
                r++;
            }
        }
        wsJournal.Cell(r, 4).Value = "TỔNG CỘNG PHÁT SINH";
        wsJournal.Cell(r, 6).Value = sumJDebit;
        wsJournal.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
        wsJournal.Cell(r, 7).Value = sumJCredit;
        wsJournal.Cell(r, 7).Style.NumberFormat.Format = "#,##0";
        wsJournal.Range(r, 1, r, 8).Style.Font.Bold = true;
        wsJournal.Range(r, 1, r, 8).Style.Fill.BackgroundColor = SubtotalBg;

        // 3. CanDoiPhatSinh
        var wsTb = wb.Worksheets.Add("CanDoiPhatSinh");
        var tbHeaders = new[] { "Mã TK", "Tên tài khoản", "Phân loại", "Phát sinh Nợ", "Phát sinh Có", "Số dư cuối kỳ" };
        for (int c = 0; c < tbHeaders.Length; c++)
            wsTb.Cell(1, c + 1).Value = tbHeaders[c];
        StyleSheetHeader(wsTb, tbHeaders.Length);
        SetColumnWidths(wsTb, 14, 42, 20, 18, 18, 18);

        r = 2;
        decimal sumTbDebit = 0;
        decimal sumTbCredit = 0;
        foreach (var row in trial)
        {
            wsTb.Cell(r, 1).Value = row.Code;
            wsTb.Cell(r, 2).Value = row.Name;
            wsTb.Cell(r, 3).Value = AccountTypeVi(row.Type);
            wsTb.Cell(r, 4).Value = row.Debit;
            wsTb.Cell(r, 4).Style.NumberFormat.Format = "#,##0";
            wsTb.Cell(r, 5).Value = row.Credit;
            wsTb.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
            wsTb.Cell(r, 6).Value = row.Balance;
            wsTb.Cell(r, 6).Style.NumberFormat.Format = "#,##0";
            sumTbDebit += row.Debit;
            sumTbCredit += row.Credit;
            r++;
        }
        wsTb.Cell(r, 2).Value = "TỔNG CỘNG";
        wsTb.Cell(r, 4).Value = sumTbDebit;
        wsTb.Cell(r, 4).Style.NumberFormat.Format = "#,##0";
        wsTb.Cell(r, 5).Value = sumTbCredit;
        wsTb.Cell(r, 5).Style.NumberFormat.Format = "#,##0";
        wsTb.Range(r, 1, r, 6).Style.Font.Bold = true;
        wsTb.Range(r, 1, r, 6).Style.Fill.BackgroundColor = SubtotalBg;

        // 4. BaoCaoKQKD
        var wsPnl = wb.Worksheets.Add("BaoCaoKQKD");
        var pnlHeaders = new[] { "Chỉ tiêu (B02-DNN)", "Tài khoản", "Số tiền (VND)" };
        for (int c = 0; c < pnlHeaders.Length; c++)
            wsPnl.Cell(1, c + 1).Value = pnlHeaders[c];
        StyleSheetHeader(wsPnl, pnlHeaders.Length);
        SetColumnWidths(wsPnl, 48, 16, 22);

        var pnlRows = new (string Label, string Code, decimal Amount, bool Bold)[]
        {
            ("1. Doanh thu bán hàng và cung cấp dịch vụ", "TK 511", income.Revenue, false),
            ("2. Giá vốn hàng bán", "TK 632", income.Cogs, false),
            ("3. Lợi nhuận gộp về bán hàng và CCDV", "(1 - 2)", income.GrossProfit, true),
            ("4. Doanh thu hoạt động tài chính", "TK 515", income.FinRevenue, false),
            ("5. Chi phí tài chính", "TK 635", income.FinExpense, false),
            ("6. Chi phí quản lý doanh nghiệp", "TK 642", income.AdminExpense, false),
            ("7. Lợi nhuận thuần từ hoạt động kinh doanh", "(3 + 4 - 5 - 6)", income.NetProfit, true)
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
        var bsHeaders = new[] { "Phân mục (B01-DNN)", "Mã TK", "Khoản mục", "Số tiền (VND)" };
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
                page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9f).FontColor("#0F172A"));

                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("MINIACCOUNTING — SỔ SÁCH KẾ TOÁN DOANH NGHIỆP").Bold().FontSize(10).FontColor("#0F766E");
                            left.Item().Text("Chế độ Kế toán theo Thông tư 133/2016/TT-BTC (TT133/200)").FontSize(8.5f).FontColor("#475569");
                        });
                        row.ConstantItem(175).AlignRight().Column(right =>
                        {
                            right.Item().Text("BÁO CÁO TÀI CHÍNH TỔNG HỢP").Bold().FontSize(9.5f).FontColor("#0F172A");
                            right.Item().Text("Đơn vị tính: VND").FontSize(8.5f).FontColor("#475569");
                        });
                    });

                    col.Item().PaddingTop(6).BorderBottom(1.5f).BorderColor("#0F766E").PaddingBottom(6).Column(title =>
                    {
                        title.Item().AlignCenter().Text("BÁO CÁO TÀI CHÍNH TỔNG HỢP").Bold().FontSize(14).FontColor("#0F172A");
                        title.Item().AlignCenter().Text(periodText).FontSize(9).FontColor("#475569");
                    });
                });

                page.Content().PaddingVertical(10).Column(body =>
                {
                    body.Spacing(12);

                    // I. Bảng cân đối phát sinh
                    body.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("I. BẢNG CÂN ĐỐI SỐ PHÁT SINH TÀI KHOẢN").Bold().FontSize(10.5f).FontColor("#0F766E");
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(48);
                                cols.RelativeColumn(3);
                                cols.ConstantColumn(74);
                                cols.ConstantColumn(82);
                                cols.ConstantColumn(82);
                                cols.ConstantColumn(82);
                            });

                            static IContainer HCell(IContainer c) => c.Background("#0F766E").Padding(5).DefaultTextStyle(x => x.FontColor("#FFFFFF").Bold().FontSize(8.5f));
                            static IContainer DCell(IContainer c) => c.BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingVertical(4).PaddingHorizontal(5);
                            static IContainer TCell(IContainer c) => c.Background("#F0FDFA").BorderTop(1).BorderBottom(1).BorderColor("#0F766E").Padding(5).DefaultTextStyle(x => x.Bold());

                            table.Header(h =>
                            {
                                h.Cell().Element(HCell).Text("Mã TK");
                                h.Cell().Element(HCell).Text("Tên tài khoản");
                                h.Cell().Element(HCell).Text("Phân loại");
                                h.Cell().Element(HCell).AlignRight().Text("Phát sinh Nợ");
                                h.Cell().Element(HCell).AlignRight().Text("Phát sinh Có");
                                h.Cell().Element(HCell).AlignRight().Text("Số dư cuối kỳ");
                            });

                            foreach (var row in trial)
                            {
                                table.Cell().Element(DCell).Text(row.Code).Bold();
                                table.Cell().Element(DCell).Text(row.Name);
                                table.Cell().Element(DCell).Text(AccountTypeVi(row.Type));
                                table.Cell().Element(DCell).AlignRight().Text($"{row.Debit:#,##0}");
                                table.Cell().Element(DCell).AlignRight().Text($"{row.Credit:#,##0}");
                                table.Cell().Element(DCell).AlignRight().Text($"{row.Balance:#,##0}");
                            }

                            table.Cell().ColumnSpan(3).Element(TCell).AlignRight().Text("TỔNG CỘNG PHÁT SINH");
                            table.Cell().Element(TCell).AlignRight().Text($"{trial.Sum(x => x.Debit):#,##0}");
                            table.Cell().Element(TCell).AlignRight().Text($"{trial.Sum(x => x.Credit):#,##0}");
                            table.Cell().Element(TCell).Text("");
                        });
                    });

                    // II. Báo cáo Kết quả kinh doanh (B02-DNN)
                    body.Item().ShowEntire().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("II. BÁO CÁO KẾT QUẢ HOẠT ĐỘNG KINH DOANH (MẪU B02-DNN)").Bold().FontSize(10.5f).FontColor("#0F766E");
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.RelativeColumn(4);
                                cols.ConstantColumn(80);
                                cols.ConstantColumn(110);
                            });

                            static IContainer HCell(IContainer c) => c.Background("#0F766E").Padding(5).DefaultTextStyle(x => x.FontColor("#FFFFFF").Bold().FontSize(8.5f));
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
                                ("2. Giá vốn hàng bán", "TK 632", income.Cogs, false),
                                ("3. Lợi nhuận gộp về bán hàng và CCDV", "(1 - 2)", income.GrossProfit, true),
                                ("4. Doanh thu hoạt động tài chính", "TK 515", income.FinRevenue, false),
                                ("5. Chi phí tài chính", "TK 635", income.FinExpense, false),
                                ("6. Chi phí quản lý doanh nghiệp", "TK 642", income.AdminExpense, false),
                                ("7. Lợi nhuận thuần từ hoạt động kinh doanh", "(3 + 4 - 5 - 6)", income.NetProfit, true)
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

                    // III. Bảng Cân đối Kế toán (B01-DNN)
                    body.Item().ShowEntire().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("III. BẢNG CÂN ĐỐI KẾ TOÁN (MẪU B01-DNN)").Bold().FontSize(10.5f).FontColor("#0F766E");
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(cols =>
                            {
                                cols.ConstantColumn(85);
                                cols.ConstantColumn(50);
                                cols.RelativeColumn(3);
                                cols.ConstantColumn(110);
                            });

                            static IContainer HCell(IContainer c) => c.Background("#0F766E").Padding(5).DefaultTextStyle(x => x.FontColor("#FFFFFF").Bold().FontSize(8.5f));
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

                    // Khung ký
                    body.Item().ShowEntire().PaddingTop(10).Column(sig =>
                    {
                        sig.Item().AlignRight().PaddingBottom(6)
                            .Text($"Ngày {DateTime.Today:dd} tháng {DateTime.Today:MM} năm {DateTime.Today:yyyy}")
                            .Italic().FontSize(9).FontColor("#475569");
                        sig.Item().Row(row =>
                        {
                            void SigCol(string title, string sub)
                            {
                                row.RelativeItem().AlignCenter().Column(c =>
                                {
                                    c.Item().AlignCenter().Text(title).Bold().FontSize(9.5f);
                                    c.Item().AlignCenter().Text(sub).Italic().FontSize(8.5f).FontColor("#64748B");
                                    c.Item().Height(48);
                                    c.Item().AlignCenter().Text("........................................").FontSize(8.5f).FontColor("#94A3B8");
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
                        x.Span("Trang ");
                        x.CurrentPageNumber();
                        x.Span(" / ");
                        x.TotalPages();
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
                        title.Item().AlignCenter().Text($"Ngày {entry.Date:dd} tháng {entry.Date:MM} năm {entry.Date:yyyy}").Italic().FontSize(9.5f).FontColor("#475569");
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
                            r.RelativeItem().Text(t => { t.Span("Người lập: ").Bold(); t.Span(string.IsNullOrWhiteSpace(entry.CreatedBy) ? "Kế toán" : entry.CreatedBy); });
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
                        t.Span("Kiểm tra cân đối: ").Bold();
                        t.Span(entry.IsBalanced
                            ? $"Cân đối Nợ = Có ({entry.TotalDebit:#,##0} VND)"
                            : $"Chưa cân đối (Nợ {entry.TotalDebit:#,##0} / Có {entry.TotalCredit:#,##0})");
                    });

                    body.Item().ShowEntire().PaddingTop(14).Column(sig =>
                    {
                        sig.Item().AlignRight().PaddingBottom(6)
                            .Text($"Ngày {entry.Date:dd} tháng {entry.Date:MM} năm {entry.Date:yyyy}")
                            .Italic().FontSize(9).FontColor("#475569");
                        sig.Item().Row(row =>
                        {
                            void SigCol(string title, string sub)
                            {
                                row.RelativeItem().AlignCenter().Column(c =>
                                {
                                    c.Item().AlignCenter().Text(title).Bold().FontSize(9.5f);
                                    c.Item().AlignCenter().Text(sub).Italic().FontSize(8.5f).FontColor("#64748B");
                                    c.Item().Height(50);
                                    c.Item().AlignCenter().Text("........................................").FontSize(8.5f).FontColor("#94A3B8");
                                });
                            }

                            SigCol("Người lập phiếu", "(Ký, ghi rõ họ tên)");
                            SigCol("Kế toán trưởng", "(Ký, ghi rõ họ tên)");
                            SigCol("Giám đốc", "(Ký, họ tên, đóng dấu)");
                        });
                    });
                });

                page.Footer().BorderTop(0.5f).BorderColor("#CBD5E1").PaddingTop(4).Row(row =>
                {
                    row.RelativeItem().Text($"Chứng từ {entry.EntryNo} — MiniAccounting").FontSize(8).FontColor("#64748B");
                    row.RelativeItem().AlignRight().Text(x =>
                    {
                        x.DefaultTextStyle(s => s.FontSize(8).FontColor("#64748B"));
                        x.Span("Trang ");
                        x.CurrentPageNumber();
                        x.Span(" / ");
                        x.TotalPages();
                    });
                });
            });
        });

        return doc.GeneratePdf();
    }
}
