using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Excel;
using MSMS.Api.Common.Text;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Ppl.Dtos;

namespace MSMS.Api.Modules.Ppl.Services;

/// <summary>
/// BR-11 — import một bước: validate TOÀN BỘ file rồi ghi trong một transaction; có một lỗi là không ghi gì.
/// Người đã có (trùng Số định danh) bị bỏ qua cả dòng, import không bao giờ cập nhật hồ sơ cũ.
/// </summary>
public sealed class StaffImportService(MsmsDbContext db, IClock clock)
{
    private const int HeaderRow = 4;
    private static readonly string[] Headers =
    [
        "Họ và tên", "Ngày sinh", "Giới tính", "Số điện thoại", "Email",
        "Tổ chuyên môn", "Phân hiệu chính", "Viết tắt GV", "Số định danh", "Bằng cấp", "Chuyên môn giảng dạy",
        "Nơi đào tạo", "Năm tốt nghiệp", "Ngày vào làm",
    ];
    private static readonly int[] RequiredColumns = [1, 2, 5, 7, 9];

    private const string SheetName = "02_Can_bo";
    private const int InputRows = 200;
    private static readonly double[] ColumnWidths = [26, 13, 10, 15, 26, 20, 18, 12, 16, 14, 24, 26, 14, 14];

    /// <summary>Mẫu cố định, bố cục và kiểu dáng khớp sheet 02_Can_bo của MSMS_Excel_Import_Templates.xlsx.</summary>
    public FileContentResult BuildTemplate()
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet(SheetName);
        ws.ShowGridLines = false;
        var last = Headers.Length;

        ws.WriteTitle("MSMS — MẪU NHẬP CÁN BỘ", last);
        ws.WriteNote(2,
            "Bắt buộc (ô tô cam): Họ và tên, Ngày sinh, Email, Phân hiệu chính, Số định danh. Tùy chọn: Giới tính, Số điện thoại, Tổ chuyên môn, Viết tắt GV, "
            + "Bằng cấp (Cao đẳng / Đại học / Thạc sĩ / Tiến sĩ), Chuyên môn giảng dạy (tên môn đã khai trong hệ thống, nhiều môn ngăn bằng dấu phẩy, ví dụ Toán, Tin học), "
            + "Nơi đào tạo, Năm tốt nghiệp (4 chữ số) — ghi theo bằng cấp cao nhất, Ngày vào làm. "
            + "KHÔNG có cột mã hồ sơ — hệ thống tự sinh mã CB và tên đăng nhập. Viết tắt GV chỉ điền cho giáo viên, duy nhất toàn trường, chỉ chữ và số. "
            + "Số định danh là 12 chữ số, duy nhất toàn trường, dùng để nhận diện người đã có (nên định dạng cột là Text để giữ số 0 đầu). Người đã có thì bỏ qua cả dòng. Ngày sinh và Ngày vào làm dd/mm/yyyy. Nhập từ Excel chỉ tạo hồ sơ, không tạo tài khoản.",
            last, 40);

        for (var i = 0; i < Headers.Length; i++)
        {
            ws.Cell(HeaderRow, i + 1).Value = Headers[i];
            ws.Column(i + 1).Width = ColumnWidths[i];
        }
        ws.StyleHeaderRow(HeaderRow, last, 26);
        ws.FitNote(2, last);

        // Vùng nhập 200 dòng: viền mảnh, ô cam là cột bắt buộc.
        var input = ws.Range(HeaderRow + 1, 1, HeaderRow + InputRows, last);
        input.Style.Font.FontSize = 10;
        input.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        input.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        foreach (var c in RequiredColumns)
            ws.Range(HeaderRow + 1, c, HeaderRow + InputRows, c).Style.Fill.BackgroundColor = ExcelHelpers.RequiredOrange;

        ws.Range(HeaderRow + 1, 4, HeaderRow + InputRows, 4).Style.NumberFormat.Format = "@";
        ws.Range(HeaderRow + 1, 9, HeaderRow + InputRows, 9).Style.NumberFormat.Format = "@";
        ws.SheetView.FreezeRows(HeaderRow);
        return wb.ToFile("MSMS_Mau_Nhap_Can_bo.xlsx");
    }

    public async Task<StaffImportResult> ImportAsync(Stream stream)
    {
        XLWorkbook wb;
        try { wb = new XLWorkbook(stream); }
        catch { throw ApiException.BadRequest("Không đọc được file. Dùng file .xlsx tải từ nút \"Tải file mẫu\"."); }

        using (wb)
        {
            var ws = wb.FindSheet(SheetName) ?? throw ApiException.BadRequest("File không có sheet nào.");
            var errors = new List<ImportError>();

            // Hàng tiêu đề là chữ ký nhận diện mẫu: sửa một chữ là từ chối cả file.
            for (var i = 0; i < Headers.Length; i++)
            {
                var actual = ws.Cell(HeaderRow, i + 1).Text();
                if (!string.Equals(actual, Headers[i], StringComparison.OrdinalIgnoreCase))
                    errors.Add(new ImportError(ws.Cell(HeaderRow, i + 1).Address(), Headers[i], actual,
                        $"Hàng tiêu đề bị sửa. Cột này phải là \"{Headers[i]}\". Tải lại file mẫu, không sửa hàng tiêu đề."));
            }
            if (errors.Count > 0) return Rejected(errors, []);

            var campuses = await db.Campus.AsNoTracking().ToDictionaryAsync(c => c.Name, c => c, StringComparer.OrdinalIgnoreCase);
            var departments = (await db.SubjectDepartment.AsNoTracking().Select(d => new { d.Name, d.DepartmentId, d.IsActive }).ToListAsync())
                .ToDictionary(d => d.Name, d => (Id: d.DepartmentId, Active: d.IsActive), StringComparer.OrdinalIgnoreCase);
            var subjects = (await db.Subject.AsNoTracking().Select(s => new { s.Name, s.SubjectId, s.IsActive }).ToListAsync())
                .ToDictionary(s => s.Name, s => (Id: s.SubjectId, Active: s.IsActive), StringComparer.OrdinalIgnoreCase);
            var existingAbbrs = (await db.StaffProfile.Where(s => s.TeacherAbbr != null).Select(s => s.TeacherAbbr!).ToListAsync())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var existingIds = await db.Person.Where(p => p.NationalId != null)
                .ToDictionaryAsync(p => p.NationalId!, p => p.PersonCode);
            // Email cán bộ dùng nhận mã OTP nên không được dùng chung giữa hai cán bộ.
            var existingEmails = (await db.Person.AsNoTracking().Where(p => p.PersonType == "Staff" && p.Email != null)
                    .Select(p => new { p.Email, p.PersonCode }).ToListAsync())
                .GroupBy(p => p.Email!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().PersonCode, StringComparer.OrdinalIgnoreCase);
            var fileEmails = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            var skipped = new List<StaffImportSkipped>();
            var valid = new List<(int Row, string Name, DateOnly Dob, string NationalId, string? Gender, string? Phone, string? Email, int? DeptId, int CampusId, string? Abbr,
                string? Qualification, List<int> Specializations, string? GraduatedFrom, short? GraduationYear, DateOnly? HireDate)>();
            var fileIds = new Dictionary<string, int>();
            var fileAbbrs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            var lastRow = ws.LastRowUsed()?.RowNumber() ?? HeaderRow;
            for (var row = HeaderRow + 1; row <= lastRow; row++)
            {
                if (Enumerable.Range(1, Headers.Length).All(c => ws.Cell(row, c).IsEmpty())) continue;

                var rowErrors = errors.Count;
                void Err(int col, string reason) =>
                    errors.Add(new ImportError($"Dòng {row}", Headers[col - 1], ws.Cell(row, col).Text(), reason));

                var name = ws.Cell(row, 1).Text();
                if (name.Length == 0) Err(1, "Thiếu họ và tên. Điền họ và tên đầy đủ.");
                else if (name.Length > 150) Err(1, "Họ và tên tối đa 150 ký tự.");

                DateOnly dob = default;
                if (!ws.Cell(row, 2).TryReadDate(out dob))
                    Err(2, ws.Cell(row, 2).IsEmpty() ? "Thiếu ngày sinh. Điền theo dạng dd/mm/yyyy." : "Ngày sinh sai định dạng. Điền theo dạng dd/mm/yyyy.");
                else if (dob > clock.Today) Err(2, "Ngày sinh ở tương lai. Kiểm tra lại năm sinh.");
                else if (!Guard.StaffAgeOk(dob, clock.Today)) Err(2, Guard.StaffAgeMessage);

                var nationalId = ws.Cell(row, 9).NationalIdText();
                if (nationalId.Length == 0) Err(9, "Thiếu số định danh. Điền đủ 12 chữ số.");
                else if (!Guard.IsNationalId(nationalId)) Err(9, "Số định danh phải gồm đúng 12 chữ số.");

                // Khóa nhận diện hợp lệ thì mới tra người đã có; người đã có thì bỏ qua cả dòng, không kiểm các cột còn lại.
                if (errors.Count == rowErrors)
                {
                    if (existingIds.TryGetValue(nationalId, out var existingCode))
                    {
                        skipped.Add(new StaffImportSkipped(row, name, $"Đã có hồ sơ {existingCode} cùng số định danh, bỏ qua cả dòng.", existingCode));
                        continue;
                    }
                    if (fileIds.TryGetValue(nationalId, out var firstRow))
                        Err(9, $"Trùng số định danh với dòng {firstRow} trong cùng file. Xóa hoặc sửa một trong hai dòng.");
                    else fileIds[nationalId] = row;
                }

                var genderText = ws.Cell(row, 3).Text();
                var gender = Genders.Parse(genderText);
                if (gender == "?") { Err(3, "Giới tính chỉ gồm Nam, Nữ hoặc Khác."); gender = null; }

                var phone = StudentImportService.ReadPhone(ws.Cell(row, 4));   // ô số mất số 0 đầu thì bù lại
                if (phone.Length > 0 && !Guard.IsMobilePhone(phone)) Err(4, Guard.PhoneRuleMessage);

                var email = ws.Cell(row, 5).Text();
                if (email.Length == 0) Err(5, "Thiếu email. Email dùng để nhận mã OTP của tài khoản.");
                else if (!Guard.IsEmail(email) || email.Length > 150) Err(5, "Email chưa đúng định dạng.");
                else if (existingEmails.TryGetValue(email, out var emailOwner))
                    Err(5, $"Email này đã thuộc hồ sơ {emailOwner}. Mỗi cán bộ dùng một email riêng.");
                else if (fileEmails.TryGetValue(email, out var emailRow))
                    Err(5, $"Trùng email với dòng {emailRow} trong cùng file. Xóa hoặc sửa một trong hai dòng.");
                else fileEmails[email] = row;

                int? deptId = null;
                var deptName = ws.Cell(row, 6).Text();
                if (deptName.Length > 0)
                {
                    if (departments.TryGetValue(deptName, out var d))
                    {
                        if (d.Active) deptId = d.Id;
                        else Err(6, $"Tổ chuyên môn \"{deptName}\" đã ngừng hoạt động. Chọn tổ còn hoạt động.");
                    }
                    else Err(6, $"Tổ chuyên môn \"{deptName}\" chưa khai trong hệ thống. Khai ở Cơ cấu nhà trường hoặc sửa lại tên cho đúng.");
                }

                var campusId = 0;
                var campusName = ws.Cell(row, 7).Text();
                if (campusName.Length == 0) Err(7, "Thiếu phân hiệu chính. Điền đúng tên phân hiệu đã khai trong hệ thống.");
                else if (!campuses.TryGetValue(campusName, out var campus)) Err(7, $"Phân hiệu \"{campusName}\" chưa khai trong hệ thống. Sửa lại cho đúng tên đã khai.");
                else if (!campus.IsActive) Err(7, $"Phân hiệu \"{campusName}\" đã ngừng hoạt động.");
                else campusId = campus.CampusId;

                string? abbr = null;
                var abbrText = ws.Cell(row, 8).Text();
                if (abbrText.Length > 0)
                {
                    if (abbrText.Length > 10 || !Guard.IsAlnum(abbrText)) Err(8, "Viết tắt GV chỉ gồm chữ và số, tối đa 10 ký tự.");
                    else if (existingAbbrs.Contains(abbrText)) Err(8, $"Viết tắt \"{abbrText}\" đã được cán bộ khác dùng. Viết tắt phải duy nhất toàn trường.");
                    else if (fileAbbrs.TryGetValue(abbrText, out var abbrRow)) Err(8, $"Viết tắt \"{abbrText}\" trùng với dòng {abbrRow} trong cùng file.");
                    else { abbr = abbrText; fileAbbrs[abbrText] = row; }
                }

                var qualification = StaffService.ParseQualification(ws.Cell(row, 10).Text());
                if (qualification == "?") Err(10, "Bằng cấp chỉ gồm Cao đẳng, Đại học, Thạc sĩ hoặc Tiến sĩ.");
                var specializations = new List<int>();
                foreach (var subjectName in ws.Cell(row, 11).Text().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!subjects.TryGetValue(subjectName, out var sub))
                        Err(11, $"Môn \"{subjectName}\" chưa khai trong danh mục môn học. Ghi đúng tên môn, nhiều môn ngăn bằng dấu phẩy.");
                    else if (!sub.Active) Err(11, $"Môn \"{subjectName}\" đã ngừng hoạt động. Chọn môn còn hoạt động.");
                    else if (!specializations.Contains(sub.Id)) specializations.Add(sub.Id);
                }
                var graduatedFrom = ws.Cell(row, 12).Text();
                if (graduatedFrom.Length > 150) Err(12, "Nơi đào tạo tối đa 150 ký tự.");
                short? graduationYear = null;
                var yearText = ws.Cell(row, 13).Text();
                if (yearText.Length > 0)
                {
                    if (yearText.Length == 4 && short.TryParse(yearText, out var y) && y >= StaffService.MinGraduationYear && y <= clock.Today.Year)
                    {
                        if (dob != default && StaffService.GraduationYearAgeError(dob, y) is { } e) Err(13, e);
                        else graduationYear = y;
                    }
                    else Err(13, StaffService.GraduationYearMessage(clock.Today.Year));
                }
                DateOnly? hireDate = null;
                if (!ws.Cell(row, 14).IsEmpty())
                {
                    if (!ws.Cell(row, 14).TryReadDate(out var hd)) Err(14, "Ngày vào làm sai định dạng. Điền theo dạng dd/mm/yyyy.");
                    else if (hd > clock.Today) Err(14, "Ngày vào làm không được ở tương lai.");
                    else if (dob != default && StaffService.HireDateAgeError(dob, hd) is { } e) Err(14, e);
                    else hireDate = hd;
                }

                if (errors.Count == rowErrors)
                    valid.Add((row, name, dob, nationalId, gender, phone.Length > 0 ? phone : null, email, deptId, campusId, abbr,
                        qualification, specializations,
                        graduatedFrom.Length > 0 ? graduatedFrom : null, graduationYear, hireDate));
            }

            if (errors.Count > 0) return Rejected(errors, skipped);

            await using var tx = await db.Database.BeginTransactionAsync();
            foreach (var v in valid)
            {
                var person = new Person
                {
                    PersonType = "Staff", PersonCode = await PersonCodes.NextAsync(db, PersonCodes.Staff),
                    FullName = v.Name, DateOfBirth = v.Dob, NationalId = v.NationalId, Gender = v.Gender, PhoneNumber = v.Phone, Email = v.Email,
                    CreatedAt = clock.Now,
                };
                db.Person.Add(person);
                db.StaffProfile.Add(new StaffProfile
                {
                    Staff = person, PrimaryCampusId = v.CampusId, DepartmentId = v.DeptId, TeacherAbbr = v.Abbr, IsActive = true,
                    Qualification = v.Qualification,
                    StaffSpecialization = v.Specializations.Select(id => new StaffSpecialization { SubjectId = id }).ToList(),
                    GraduatedFrom = v.GraduatedFrom, GraduationYear = v.GraduationYear, HireDate = v.HireDate,
                });
                await db.SaveChangesAsync();   // mỗi người một lần lưu để mã hồ sơ tăng đúng thứ tự dòng
            }
            await tx.CommitAsync();
            return new StaffImportResult(true, valid.Count, skipped, [], 0);
        }
    }

    private static StaffImportResult Rejected(List<ImportError> errors, List<StaffImportSkipped> skipped) =>
        new(false, 0, skipped, errors.Take(ExcelHelpers.MaxReportedErrors).ToList(), errors.Count);
}
