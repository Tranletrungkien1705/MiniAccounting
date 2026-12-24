using System.Text.Json;
using MiniAccounting.Services;
using Xunit;

namespace MiniAccounting.Tests;

public sealed class WideTablePdfTests
{
    [Theory]
    [InlineData(24)]
    [InlineData(50)]
    public void Bang_nhieu_cot_van_xuat_duoc_pdf(int columns)
    {
        var headers = Enumerable.Range(1, columns).Select(i => i == 1 ? "1" : new string('a', 60)).ToList();
        var rows = new List<List<JsonElement>> { headers.Select(h => JsonSerializer.SerializeToElement(h)).ToList() };
        var bytes = new ExportService(null!).ExportTablePdf(new ExportTableRequest("Bảng rộng", null, null, headers, rows));
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
    }
}
