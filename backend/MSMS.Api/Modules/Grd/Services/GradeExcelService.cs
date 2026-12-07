using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Excel;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Dtos;

namespace MSMS.Api.Modules.Grd.Services;

/// <summary>
/// GRD-04 Excel điểm. Nhân viên hành chính tải mẫu điểm cuối kỳ theo học kỳ × khối × môn (điền sẵn danh sách học sinh), nhập điểm rồi
/// import: kiểm toàn bộ file, có một lỗi là không ghi gì (như BR-11). Xuất kết quả tổng kết theo lớp để đối chiếu, nộp cơ sở dữ liệu ngành.
/// </summary>
public sealed class GradeExcelService(MsmsDbContext db, IClock clock, GradeAccess access, GradeData data, ClassSummaryService summaries, AuditWriter audit)
{
    private const string SheetName = "Diem_cuoi_ky";
    private const int SemesterRow = 3, GradeRow = 4, SubjectRow = 5, HeaderRow = 7;
    private static readonly string[] Headers = ["STT", "Mã HS", "Họ và tên", "Lớp", "Điểm cuối kỳ"];

    public async Task<FileContentResult> FinalTemplateAsync(int semesterId, byte gradeLevel, int subjectId)
    {
        EnsureOfficeStaff();
        var (semester, subject, classes) = await LoadScopeAsync(semesterId, gradeLevel, subjectId);
        var pupils = await PupilsAsync(semester, classes);
        var scores = await db.Score.AsNoTracking()
            .Where(s => s.SemesterId == semesterId && s.SubjectId == subjectId && s.Kind == Grading.Final)
            .ToDictionaryAsync(s => s.StudentId, s => s.Value);

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(SheetName);
        ws.ShowGridLines = false;
        ws.WriteTitle($"MSMS — ĐIỂM CUỐI KỲ {subject.Name.ToUpperInvariant()} KHỐI {gradeLevel}", Headers.Length);
        ws.WriteNote(2, "Chỉ điền cột Điểm cuối kỳ (0–10, lấy tới một chữ số thập phân; để trống là chưa có điểm). Không sửa ba ô meta, mã HS và hàng tiêu đề. "
            + "Có một ô sai thì cả file không được ghi.", Headers.Length, 30);
        Meta(ws, SemesterRow, "Học kỳ", $"{semester.Name} — {semester.AcademicYear.Name}", semester.SemesterId.ToString());
        Meta(ws, GradeRow, "Khối", gradeLevel.ToString(), gradeLevel.ToString());
        Meta(ws, SubjectRow, "Môn", subject.Name, subject.Abbreviation);
        for (var i = 0; i < Headers.Length; i++) ws.Cell(HeaderRow, i + 1).Value = Headers[i];
        ws.StyleHeaderRow(HeaderRow, Headers.Length, 22);
        double[] widths = [6, 12, 30, 10, 14];
        for (var i = 0; i < widths.Length; i++) ws.Column(i + 1).Width = widths[i];

        var row = HeaderRow + 1;
        foreach (var p in pupils)
        {
            ws.Cell(row, 1).Value = row - HeaderRow;
            ws.Cell(row, 2).Value = p.PersonCode;
            ws.Cell(row, 3).Value = p.FullName;
            ws.Cell(row, 4).Value = p.ClassName;
            if (scores.GetValueOrDefault(p.StudentId) is { } v) ws.Cell(row, 5).Value = v;
            ws.Cell(row, 5).Style.Fill.BackgroundColor = ExcelHelpers.RequiredOrange;
            row++;
        }
        if (pupils.Count > 0)
        {
            var range = ws.Range(HeaderRow + 1, 1, row - 1, Headers.Length);
            range.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            range.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        }
        ws.SheetView.FreezeRows(HeaderRow);
        return wb.ToFile($"MSMS_Diem_cuoi_ky_{subject.Abbreviation}_K{gradeLevel}_HK{semester.SemesterNo}.xlsx");
    }

    public async Task<FinalScoreImportResult> ImportFinalAsync(Stream stream)
    {
        EnsureOfficeStaff();
        XLWorkbook wb;
        try { wb = new XLWorkbook(stream); }
        catch { throw ApiException.BadRequest("Không đọc được file. Dùng file .xlsx tải từ nút \"Tải mẫu\"."); }
        using (wb)
        {
            var ws = wb.FindSheet(SheetName) ?? throw ApiException.BadRequest("File không có sheet nào.");
            if (!int.TryParse(ws.Cell(SemesterRow, 4).Text(), out var semesterId) || !byte.TryParse(ws.Cell(GradeRow, 4).Text(), out var grade))
                throw ApiException.BadRequest("Ô meta của file đã bị sửa. Tải lại mẫu từ hệ thống rồi điền điểm.");
            var abbr = ws.Cell(SubjectRow, 4).Text();
            var subjectId = await db.Subject.Where(s => s.Abbreviation == abbr).Select(s => (int?)s.SubjectId).FirstOrDefaultAsync()
                ?? throw ApiException.BadRequest("Không nhận ra môn trong file. Tải lại mẫu từ hệ thống.");
            for (var i = 0; i < Headers.Length; i++)
                if (!string.Equals(ws.Cell(HeaderRow, i + 1).Text(), Headers[i], StringComparison.OrdinalIgnoreCase))
                    throw ApiException.BadRequest($"Hàng tiêu đề bị sửa: cột {i + 1} phải là \"{Headers[i]}\". Tải lại mẫu, không sửa hàng tiêu đề.");

            var (semester, subject, classes) = await LoadScopeAsync(semesterId, grade, subjectId);
            var pupils = (await PupilsAsync(semester, classes)).ToDictionary(p => p.PersonCode, StringComparer.OrdinalIgnoreCase);
            var locks = new Dictionary<int, GradeLockState>();
            foreach (var c in classes) locks[c.ClassId] = await access.LockAsync(c.ClassId, subjectId, semester, semester.AcademicYear);

            var errors = new List<FinalScoreImportError>();
            var values = new Dictionary<int, decimal?>();
            var last = ws.LastRowUsed()?.RowNumber() ?? HeaderRow;
            for (var row = HeaderRow + 1; row <= last; row++)
            {
                var code = ws.Cell(row, 2).Text();
                if (code.Length == 0 && ws.Cell(row, 5).IsEmpty()) continue;
                var name = ws.Cell(row, 3).Text();
                void Err(string m) => errors.Add(new FinalScoreImportError(row, code, name, m));
                if (!pupils.TryGetValue(code, out var pupil)) { Err($"Mã HS không thuộc khối {grade} trong {semester.Name}. Không thêm dòng mới vào mẫu."); continue; }
                if (values.ContainsKey(pupil.StudentId)) { Err("Học sinh xuất hiện hai lần trong file."); continue; }
                if (!locks[pupil.ClassId].Editable) { Err($"Lớp {pupil.ClassName}: {locks[pupil.ClassId].Message}"); continue; }

                decimal? value = null;
                var text = ws.Cell(row, 5).Text().Replace(',', '.');
                if (text.Length > 0)
                {
                    if (!decimal.TryParse(text, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var v)
                        || v < 0 || v > 10 || v * 10 != decimal.Truncate(v * 10))
                    { Err("Điểm phải từ 0 đến 10, lấy tới một chữ số thập phân."); continue; }
                    value = v;
                }
                values[pupil.StudentId] = value;
            }
            if (errors.Count > 0) return new FinalScoreImportResult(false, 0, 0, errors.Take(ExcelHelpers.MaxReportedErrors).ToList(), errors.Count);

            var ids = values.Keys.ToList();
            var existing = await db.Score.Where(s => ids.Contains(s.StudentId) && s.SemesterId == semesterId && s.SubjectId == subjectId && s.Kind == Grading.Final)
                .ToDictionaryAsync(s => s.StudentId);
            var now = clock.Now;
            int updated = 0, cleared = 0;
            foreach (var (studentId, value) in values)
            {
                existing.TryGetValue(studentId, out var row);
                if (value is null)
                {
                    if (row is not null) { db.Score.Remove(row); cleared++; }
                    continue;
                }
                if (row is null) db.Score.Add(row = new Score { StudentId = studentId, SubjectId = subjectId, SemesterId = semesterId, Kind = Grading.Final, Seq = 1 });
                if (row.Value == value && row.ScoreId != 0) continue;
                row.Value = value;
                row.UpdatedByPersonId = access.PersonId;
                row.UpdatedAt = now;
                updated++;
            }
            audit.Add(AuditCategories.Grades, AuditActions.ImportFinalScores, classes.Select(c => c.ClassId),
                ("Học kỳ", semesterId), ("Môn", subjectId), ("Khối", grade), ("Số điểm cập nhật", updated), ("Số điểm xóa", cleared));
            await db.SaveChangesAsync();
            return new FinalScoreImportResult(true, updated, cleared, [], 0);
        }
    }

    /// <summary>
    /// Xuất tổng kết (học kỳ I, II hoặc cả năm) theo lớp, mỗi lớp một sheet: điểm trung bình hoặc Đ/CĐ từng môn, học tập, rèn luyện, số buổi nghỉ,
    /// danh hiệu và kết quả cuối năm (nếu đã duyệt). Theo phạm vi người xem.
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
            if (!await access.ManagerSeesAsync(cls.CampusId)) continue;
            var s = await summaries.ComputeAsync(cls, year, semesters, term);
            if (s.Rows.Count == 0) continue;
            var ws = wb.AddWorksheet(SafeSheetName(wb, cls.Name));
            var headers = new List<string> { "STT", "Mã HS", "Họ và tên" };
            headers.AddRange(s.Subjects.Select(x => x.Abbreviation));
            headers.AddRange(["Học tập", "Rèn luyện", "Nghỉ (buổi)"]);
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
                ws.Cell(r, c++).Value = row.AbsentSessions;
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

    private sealed record ImportPupil(int StudentId, string PersonCode, string FullName, int ClassId, string ClassName);

    private async Task<(Semester, Subject, List<Class>)> LoadScopeAsync(int semesterId, byte gradeLevel, int subjectId)
    {
        var semester = await db.Semester.AsNoTracking().Include(s => s.AcademicYear).FirstOrDefaultAsync(s => s.SemesterId == semesterId)
            ?? throw ApiException.NotFound("Không tìm thấy học kỳ.");
        var subject = await db.Subject.AsNoTracking().FirstOrDefaultAsync(s => s.SubjectId == subjectId) ?? throw ApiException.NotFound("Không tìm thấy môn.");
        if (subject.AssessmentType != Grading.Score)
            throw ApiException.BadRequest($"Môn {subject.Name} đánh giá bằng nhận xét; giáo viên bộ môn ghi Đạt / Chưa đạt trực tiếp ở Sổ điểm.");
        var classIds = await PublishedTimetable.LatestEntries(db, semesterId).Where(e => e.SubjectId == subjectId && e.Class.GradeLevel == gradeLevel)
            .Select(e => e.ClassId).Distinct().ToListAsync();
        if (classIds.Count == 0) throw ApiException.BadRequest($"Khối {gradeLevel} không có lớp nào học môn {subject.Name} trong {semester.Name}.");
        var classes = await db.Class.AsNoTracking().Where(c => classIds.Contains(c.ClassId)).OrderBy(c => c.Name).ToListAsync();
        return (semester, subject, classes);
    }

    private async Task<List<ImportPupil>> PupilsAsync(Semester semester, List<Class> classes)
    {
        var today = clock.Today;
        var on = today < semester.StartDate ? semester.StartDate : today > semester.EndDate ? semester.EndDate : today;
        var list = new List<ImportPupil>();
        foreach (var c in classes)
            list.AddRange((await data.PupilsAsync(c.ClassId, on)).Select(p => new ImportPupil(p.StudentId, p.PersonCode, p.FullName, c.ClassId, c.Name)));
        return list;
    }

    private static void Meta(IXLWorksheet ws, int row, string label, string value, string code)
    {
        ws.Cell(row, 1).Value = label;
        ws.Cell(row, 1).Style.Font.Bold = true;
        ws.Range(row, 2, row, 3).Merge().Value = value;
        ws.Cell(row, 2).Style.Fill.BackgroundColor = ExcelHelpers.MetaYellow;
        ws.Cell(row, 4).Value = code;   // mã để hệ thống nhận diện khi import
        ws.Cell(row, 4).Style.Font.FontColor = XLColor.Gray;
    }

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

    private void EnsureOfficeStaff()
    {
        if (!access.IsOfficeStaff) throw ApiException.Forbidden("Chỉ nhân viên hành chính nhập điểm cuối kỳ từ file.");
    }
}
