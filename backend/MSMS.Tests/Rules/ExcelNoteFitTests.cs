using ClosedXML.Excel;
using MSMS.Api.Common.Excel;

namespace MSMS.Tests.Rules;

/// <summary>Hàng ghi chú gộp ô của file mẫu Excel phải đủ cao để chữ không bị cắt (Excel không tự co giãn hàng của ô gộp).</summary>
public class ExcelNoteFitTests
{
    private static IXLWorksheet Sheet(string text, double columnWidth, int columns, double presetHeight)
    {
        var ws = new XLWorkbook().AddWorksheet("t");
        for (var c = 1; c <= columns; c++) ws.Column(c).Width = columnWidth;
        ws.WriteNote(2, text, columns, presetHeight);
        return ws;
    }

    [Fact]
    public void LongNoteInNarrowColumns_GrowsTheRow()
    {
        var ws = Sheet(new string('a', 400), 10, 4, presetHeight: 32);
        ws.FitNote(2, 4);
        var lines = ExcelHelpers.NoteLines(ws.Cell(2, 1).GetString(), 40);
        Assert.True(lines >= 8);
        Assert.True(ws.Row(2).Height >= lines * 14);
        Assert.True(ws.Row(2).Height > 32);
    }

    [Fact]
    public void ShortNote_KeepsThePresetHeight()
    {
        var ws = Sheet("Ngắn.", 30, 4, presetHeight: 40);
        ws.FitNote(2, 4);
        Assert.Equal(40, ws.Row(2).Height);
    }

    [Fact]
    public void FitNote_NeverShrinksATallerPresetHeight()
    {
        var ws = Sheet(new string('a', 100), 30, 4, presetHeight: 200);
        ws.FitNote(2, 4);
        Assert.Equal(200, ws.Row(2).Height);
    }

    [Fact]
    public void WiderColumns_NeedFewerLines()
    {
        var text = new string('a', 300);
        Assert.True(ExcelHelpers.NoteLines(text, 100) < ExcelHelpers.NoteLines(text, 40));
    }
}
