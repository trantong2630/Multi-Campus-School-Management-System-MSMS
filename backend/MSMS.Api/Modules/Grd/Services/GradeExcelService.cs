using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Excel;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;

namespace MSMS.Api.Modules.Grd.Services;

/// <summary>
/// GRD-04 Excel điểm. Mỗi sổ (lớp × môn × học kỳ) có một file: tải về là đủ danh sách học sinh, các cột của sổ và điểm đã có (vừa làm mẫu nhập,
/// vừa là bản xuất). Giáo viên dạy sổ điền ô màu cam rồi đọc lại: kiểm toàn bộ file, có một ô sai là không nhận gì; hợp lệ thì trả các ô thay
/// đổi để điền vào bảng, giáo viên soát rồi bấm Lưu (lưu qua đúng đường gõ tay). Xuất kết quả học tập theo lớp để đối chiếu, nộp ngành.
/// </summary>
public sealed class GradeExcelService(MsmsDbContext db, IClock clock, GradeAccess access, GradebookService gradebooks, ClassSummaryService summaries,
    GradeData data)
{
    private const string BookSheet = "So_diem", MetaSheet = "_msms";
    private const int HeaderRow = 3;
    private const string CodeHeader = "Mã HS";
    private static readonly XLColor LockedGray = XLColor.FromHtml("#F2F2F2");

    /// <summary>File Excel của một sổ: ai xem được sổ thì tải được; cột người tải được nhập tô cam, các ô khác khóa để khỏi sửa nhầm.</summary>
    public async Task<FileContentResult> GradebookFileAsync(int classId, int subjectId, int semesterId)
    {
        var gb = await gradebooks.GetAsync(classId, subjectId, semesterId);
        var sem = await db.Semester.AsNoTracking().Where(s => s.SemesterId == semesterId).Select(s => new { s.SemesterNo, Year = s.AcademicYear.Name }).FirstAsync();
        var isScore = gb.AssessmentType == Grading.Score;
        var cols = gb.Columns.ToList();
        var editable = cols.Any(c => c.Editable);
        var first = 4;                                    // cột đầu tiên của điểm (sau STT, Mã HS, Họ và tên)
        var avgCol = first + cols.Count;
        var last = isScore ? avgCol : avgCol - 1;

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(BookSheet);
        ws.ShowGridLines = false;
        ws.WriteTitle($"SỔ ĐIỂM {gb.SubjectName.ToUpperInvariant()} — LỚP {gb.ClassName} — {gb.SemesterName.ToUpperInvariant()} — NĂM HỌC {sem.Year}", last);
        if (editable)
            ws.WriteNote(2, isScore
                ? "Điền điểm 0–10, lấy tới một chữ số thập phân; ô để trống được bỏ qua. Không thêm, xóa hay đổi thứ tự cột."
                : "Ghi Đ (Đạt) hoặc CĐ (Chưa đạt); ô để trống được bỏ qua. Không thêm, xóa hay đổi thứ tự cột.", last, 30);

        string[] fixedHeaders = ["STT", CodeHeader, "Họ và tên"];
        for (var i = 0; i < fixedHeaders.Length; i++) ws.Cell(HeaderRow, i + 1).Value = fixedHeaders[i];
        for (var i = 0; i < cols.Count; i++) ws.Cell(HeaderRow, first + i).Value = cols[i].Label;
        if (isScore) ws.Cell(HeaderRow, avgCol).Value = "ĐTB học kỳ";
        ws.StyleHeaderRow(HeaderRow, last, 24);

        var row = HeaderRow + 1;
        foreach (var r in gb.Rows)
        {
            ws.Cell(row, 1).Value = row - HeaderRow;
            ws.Cell(row, 2).Value = r.PersonCode;
            ws.Cell(row, 3).Value = r.FullName;
            for (var i = 0; i < cols.Count; i++)
            {
                var cell = ws.Cell(row, first + i);
                var v = r.Cells.FirstOrDefault(c => c.Kind == cols[i].Kind && c.Seq == cols[i].Seq);
                if (isScore) { if (v?.Value is { } d) cell.Value = d; cell.Style.NumberFormat.Format = "0.0"; }
                else if (v?.Passed is { } p) cell.Value = p ? "Đ" : "CĐ";
                cell.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
                if (cols[i].Editable) cell.Style.Protection.SetLocked(false);   // ô được nhập để nền trắng, ô khóa tô xám
            }
            if (isScore) ws.Cell(row, avgCol).FormulaA1 = AverageFormula(row, first, cols);
            row++;
        }
        var lastRow = Math.Max(row - 1, HeaderRow + 1);
        var body = ws.Range(HeaderRow + 1, 1, lastRow, last);
        body.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        body.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        if (editable) ws.Range(HeaderRow + 1, 1, lastRow, 3).Style.Fill.BackgroundColor = LockedGray;
        if (isScore)
        {
            var avg = ws.Range(HeaderRow + 1, avgCol, lastRow, avgCol);
            avg.Style.NumberFormat.Format = "0.0";
            avg.Style.Font.Bold = true;
            avg.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
            avg.Style.Fill.BackgroundColor = LockedGray;
        }
        for (var i = 0; i < cols.Count; i++)
        {
            if (!cols[i].Editable) continue;
            var dv = ws.Range(HeaderRow + 1, first + i, lastRow, first + i).CreateDataValidation();
            if (isScore) dv.Decimal.Between(0, 10);
            else dv.List("\"Đ,CĐ\"", true);
            dv.ErrorTitle = "Giá trị không hợp lệ";
            dv.ErrorMessage = isScore ? "Điểm từ 0 đến 10, lấy tới một chữ số thập phân." : "Chỉ ghi Đ hoặc CĐ.";
        }
        ws.Column(1).Width = 6;
        ws.Column(2).Width = 13;
        ws.Column(3).Width = 28;
        ws.Columns(first, last).Width = 10;
        ws.SheetView.FreezeRows(HeaderRow);
        ws.SheetView.FreezeColumns(3);
        if (editable)
            ws.Protect().AllowElement(XLSheetProtectionElements.FormatColumns | XLSheetProtectionElements.FormatRows
                | XLSheetProtectionElements.SelectLockedCells | XLSheetProtectionElements.SelectUnlockedCells);

        // Mã sổ để khi đọc lại biết file thuộc sổ nào; sheet ẩn hẳn, người dùng không thấy.
        var meta = wb.AddWorksheet(MetaSheet);
        meta.Cell(1, 1).Value = classId;
        meta.Cell(2, 1).Value = subjectId;
        meta.Cell(3, 1).Value = semesterId;
        meta.Visibility = XLWorksheetVisibility.VeryHidden;

        return wb.ToFile(FileName($"So_diem_{gb.ClassName}_{gb.SubjectName}_HK{sem.SemesterNo}"));
    }

    /// <summary>
    /// Đọc file Excel của sổ (BR-30). Chỉ giáo viên dạy sổ, khi sổ đang mở. Kiểm cả file: đúng sổ, đủ cột, mã học sinh thuộc lớp, không trùng,
    /// điểm 0–10 một chữ số thập phân hoặc Đ/CĐ. Có lỗi thì trả danh sách lỗi theo dòng và không nhận gì; hợp lệ thì trả các ô có giá trị khác
    /// với sổ hiện tại. Ô để trống luôn bỏ qua (nhập từng cột được, file cũ không xóa điểm đã có); muốn xóa điểm thì xóa trên sổ. Không ghi cơ sở dữ liệu ở bước này.
    /// </summary>
    public async Task<GradebookImportDto> ReadGradebookFileAsync(int classId, int subjectId, int semesterId, Stream stream)
    {
        var gb = await gradebooks.GetAsync(classId, subjectId, semesterId);
        var editable = gb.Columns.Where(c => c.Editable).ToList();
        if (editable.Count == 0)
            throw gb.LockState is "Open" or "Unlocked"
                ? ApiException.Forbidden("Chỉ giáo viên dạy sổ này nhập điểm từ file.")
                : ApiException.BadRequest(gb.LockMessage ?? "Sổ điểm đang khóa.");

        XLWorkbook wb;
        try { wb = new XLWorkbook(stream); }
        catch { throw ApiException.BadRequest("Không đọc được file. Dùng file .xlsx tải từ nút Tải file mẫu của sổ này."); }
        using (wb)
        {
            if (!wb.TryGetWorksheet(MetaSheet, out var meta))
                throw ApiException.BadRequest("File không phải file mẫu của MSMS. Tải file mẫu của sổ này rồi điền điểm.");
            int.TryParse(meta.Cell(1, 1).Text(), out var fileClass);
            int.TryParse(meta.Cell(2, 1).Text(), out var fileSubject);
            int.TryParse(meta.Cell(3, 1).Text(), out var fileSemester);
            if (fileClass != classId || fileSubject != subjectId || fileSemester != semesterId)
                throw ApiException.BadRequest($"File này không phải sổ {gb.ClassName} · {gb.SubjectName} · {gb.SemesterName}. Mở đúng sổ rồi nhập lại.");

            var ws = wb.FindSheet(BookSheet)!;
            var headers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var lastCol = ws.Row(HeaderRow).LastCellUsed()?.Address.ColumnNumber ?? 0;
            for (var c = 1; c <= lastCol; c++) headers.TryAdd(ws.Cell(HeaderRow, c).Text(), c);
            if (!headers.TryGetValue(CodeHeader, out var codeCol)) throw ApiException.BadRequest($"Không thấy cột \"{CodeHeader}\" ở hàng {HeaderRow}. Tải lại file mẫu.");
            var missing = editable.Where(c => !headers.ContainsKey(c.Label)).Select(c => c.Label).ToList();
            if (missing.Count > 0) throw ApiException.BadRequest($"File thiếu cột {string.Join(", ", missing)}. Tải lại file mẫu, không xóa hay đổi tên cột.");

            var pupils = gb.Rows.ToDictionary(r => r.PersonCode, StringComparer.OrdinalIgnoreCase);
            var isScore = gb.AssessmentType == Grading.Score;
            var errors = new List<GradeImportError>();
            var seen = new HashSet<int>();
            var cells = new List<GradebookCellInput>();
            var lastRow = ws.LastRowUsed()?.RowNumber() ?? HeaderRow;
            for (var row = HeaderRow + 1; row <= lastRow; row++)
            {
                var code = ws.Cell(row, codeCol).Text();
                if (code.Length == 0 && editable.All(c => ws.Cell(row, headers[c.Label]).IsEmpty())) continue;
                var name = ws.Cell(row, 3).Text();
                void Err(string m) => errors.Add(new GradeImportError(row, code, name, m));
                if (!pupils.TryGetValue(code, out var pupil)) { Err($"Mã HS không thuộc lớp {gb.ClassName}. Không thêm dòng mới vào file."); continue; }
                if (!seen.Add(pupil.StudentId)) { Err("Học sinh xuất hiện hai lần trong file."); continue; }
                foreach (var col in editable)
                {
                    var cell = ws.Cell(row, headers[col.Label]);
                    if (cell.IsEmpty() || cell.Text().Length == 0) continue;
                    decimal? value = null;
                    bool? passed = null;
                    if (isScore)
                    {
                        if (!TryScore(cell, out var v)) { Err($"{col.Label}: điểm phải từ 0 đến 10, lấy tới một chữ số thập phân."); continue; }
                        value = v;
                    }
                    else
                    {
                        if (!TryPassed(cell.Text(), out var p)) { Err($"{col.Label}: chỉ ghi Đ hoặc CĐ."); continue; }
                        passed = p;
                    }
                    var current = pupil.Cells.FirstOrDefault(c => c.Kind == col.Kind && c.Seq == col.Seq);
                    if ((current?.Value ?? null) != value || (current?.Passed ?? null) != passed)
                        cells.Add(new GradebookCellInput(pupil.StudentId, col.Kind, col.Seq, value, passed));
                }
            }
            if (seen.Count == 0 && errors.Count == 0) throw ApiException.BadRequest("File không có học sinh nào. Tải file mẫu của sổ này rồi điền điểm.");
            return errors.Count > 0
                ? new GradebookImportDto(false, [], seen.Count, errors.Take(ExcelHelpers.MaxReportedErrors).ToList(), errors.Count)
                : new GradebookImportDto(true, cells, seen.Count, [], 0);
        }
    }

    /// <summary>ĐTB học kỳ trong file, tự cập nhật khi giáo viên điền: cần ít nhất một cột thường xuyên, đủ giữa kỳ và cuối kỳ (BR-30).</summary>
    private static string AverageFormula(int row, int first, List<GradebookColumnDto> cols)
    {
        string At(int i) => ws(row, first + i);
        var tx = cols.Select((c, i) => (c, i)).Where(x => x.c.Kind == Grading.Regular).Select(x => x.i).ToList();
        var gk = At(cols.FindIndex(c => c.Kind == Grading.Midterm));
        var ck = At(cols.FindIndex(c => c.Kind == Grading.Final));
        var txRange = tx.Count == 0 ? "0" : $"{At(tx.First())}:{At(tx.Last())}";
        return $"IF(AND(COUNT({txRange})>0,ISNUMBER({gk}),ISNUMBER({ck})),ROUND((SUM({txRange})+2*{gk}+3*{ck})/(COUNT({txRange})+5),1),\"\")";
        static string ws(int r, int c) => XLHelper.GetColumnLetterFromNumber(c) + r;
    }

    private static bool TryScore(IXLCell cell, out decimal value)
    {
        value = 0;
        if (cell.DataType == XLDataType.Number) value = (decimal)Math.Round(cell.GetDouble(), 6);
        else if (!decimal.TryParse(cell.Text().Replace(',', '.'), System.Globalization.NumberStyles.Number,
                     System.Globalization.CultureInfo.InvariantCulture, out value)) return false;
        return value is >= 0 and <= 10 && value * 10 == decimal.Truncate(value * 10);
    }

    private static bool TryPassed(string text, out bool passed)
    {
        var t = text.Trim().ToUpperInvariant();
        passed = t is "Đ" or "ĐẠT" or "D" or "DAT";
        return passed || t is "CĐ" or "CHƯA ĐẠT" or "CD" or "CHUA DAT";
    }

    private static string FileName(string raw)
    {
        var plain = Common.Text.TextNormalizer.RemoveDiacritics(raw).Replace('đ', 'd').Replace('Đ', 'D');
        var clean = new string(plain.Select(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' ? ch : '_').ToArray());
        return $"MSMS_{clean}.xlsx";
    }

    /// <summary>
    /// Xuất tổng kết (học kỳ I, II hoặc cả năm) theo lớp, mỗi lớp một sheet: điểm trung bình hoặc Đ/CĐ từng môn, học tập, rèn luyện, số ngày nghỉ,
    /// danh hiệu và kết quả cuối năm (nếu đã duyệt). Theo phạm vi người xem: Hiệu trưởng toàn trường, hiệu phó phân hiệu mình, chủ nhiệm lớp mình.
    /// </summary>
    public async Task<FileContentResult> ExportAsync(int yearId, byte term, int? campusId)
    {
        var year = await db.AcademicYear.AsNoTracking().FirstOrDefaultAsync(y => y.AcademicYearId == yearId) ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        if (term is not (1 or 2 or Grading.YearTerm)) throw ApiException.BadRequest("Chọn học kỳ I, học kỳ II hoặc cả năm.");
        var semesters = await data.SemestersAsync(yearId);
        var classes = await db.Class.AsNoTracking().Include(c => c.Campus)
            .Where(c => c.AcademicYearId == yearId && c.IsActive && (campusId == null || c.CampusId == campusId))
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).ToListAsync();
        var outcomes = await db.YearResult.AsNoTracking().Where(r => r.AcademicYearId == yearId)
            .ToDictionaryAsync(r => r.StudentId, r => new { r.Outcome, r.NeedsRetest, r.NeedsSummerTraining });

        using var wb = new XLWorkbook();
        foreach (var cls in classes)
        {
            if (!await access.ManagerSeesAsync(cls.CampusId) && !(access.IsTeacher && await access.IsHomeroomAsync(cls.ClassId, Clamp(clock.Today, year))))
                continue;
            var s = await summaries.ComputeAsync(cls, year, semesters, term);
            if (s.Rows.Count == 0) continue;
            var ws = wb.AddWorksheet(SafeSheetName(wb, cls.Name));
            var headers = new List<string> { "STT", "Mã HS", "Họ và tên" };
            headers.AddRange(s.Subjects.Select(x => x.Abbreviation));
            headers.AddRange(["Học tập", "Rèn luyện", "Nghỉ (ngày)"]);
            if (term == Grading.YearTerm) headers.AddRange(["Danh hiệu", "Kết quả"]);
            ws.WriteTitle($"KẾT QUẢ {(term == Grading.YearTerm ? "CẢ NĂM" : $"HỌC KỲ {(term == 1 ? "I" : "II")}")} — LỚP {cls.Name} — {cls.Campus.Name} — NĂM HỌC {year.Name}", headers.Count);
            for (var i = 0; i < headers.Count; i++) ws.Cell(3, i + 1).Value = headers[i];
            ws.StyleHeaderRow(3, headers.Count, 22);
            var r = 4;
            foreach (var row in s.Rows)
            {
                var c = 1;
                ws.Cell(r, c++).Value = r - 3;
                ws.Cell(r, c++).Value = row.Pupil.PersonCode;
                ws.Cell(r, c++).Value = row.Pupil.FullName;
                foreach (var o in row.Outcomes)
                {
                    var cell = ws.Cell(r, c++);
                    if (o.AssessmentType == Grading.Score) { if (o.Average is { } a) cell.Value = a; }
                    else if (o.Passed is { } p) cell.Value = p ? "Đ" : "CĐ";
                }
                ws.Cell(r, c++).Value = LevelLabel(row.AcademicLevel);
                ws.Cell(r, c++).Value = LevelLabel(row.Conduct);
                ws.Cell(r, c++).Value = row.AbsentDays;
                if (term == Grading.YearTerm)
                {
                    ws.Cell(r, c++).Value = row.Title switch { Grading.Outstanding => "Học sinh Xuất sắc", Grading.Excellent => "Học sinh Giỏi", _ => "" };
                    var o = outcomes.GetValueOrDefault(row.Pupil.StudentId);
                    ws.Cell(r, c++).Value = o is null ? "" : o.Outcome switch
                    {
                        Grading.Promoted => "Lên lớp",
                        Grading.Graduated => "Hoàn thành chương trình THCS",
                        Grading.Retained => "Ở lại lớp",
                        _ => o.NeedsRetest && o.NeedsSummerTraining ? "Kiểm tra lại, rèn luyện hè" : o.NeedsRetest ? "Kiểm tra lại" : "Rèn luyện hè",
                    };
                }
                r++;
            }
            ws.Column(3).Width = 28;
            ws.Columns(4, headers.Count).Width = 9;
            ws.SheetView.FreezeRows(3);
        }
        if (wb.Worksheets.Count == 0) throw ApiException.BadRequest("Không có lớp nào có học sinh trong phạm vi để xuất.");
        return wb.ToFile($"MSMS_Ket_qua_{year.Name}_{(term == Grading.YearTerm ? "Ca_nam" : $"HK{term}")}.xlsx");
    }

    private static DateOnly Clamp(DateOnly d, AcademicYear y) => d < y.StartDate ? y.StartDate : d > y.EndDate ? y.EndDate : d;

    private static string SafeSheetName(XLWorkbook wb, string name)
    {
        var clean = new string(name.Where(ch => !"[]:*?/\\".Contains(ch)).ToArray());
        if (clean.Length > 28) clean = clean[..28];
        var candidate = clean.Length == 0 ? "Lop" : clean;
        for (var i = 2; wb.Worksheets.Contains(candidate); i++) candidate = $"{clean} ({i})";
        return candidate;
    }

    private static string LevelLabel(string? level) => level switch
    {
        Grading.Good => "Tốt", Grading.Fair => "Khá", Grading.Pass => "Đạt", Grading.Fail => "Chưa đạt", _ => "",
    };
}
