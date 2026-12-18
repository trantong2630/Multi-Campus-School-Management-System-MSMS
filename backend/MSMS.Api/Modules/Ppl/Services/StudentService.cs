using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Common.Text;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Att.Services;
using MSMS.Api.Modules.Ppl.Dtos;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Sch.Services;

namespace MSMS.Api.Modules.Ppl.Services;

/// <summary>PPL-02: danh bạ học sinh (4.3.12–4.3.15). Import chỉ tạo hồ sơ, sửa hồ sơ luôn làm ở đây (BR-10, BR-11).</summary>
public sealed class StudentService(MsmsDbContext db, IClock clock, CurrentUser user, ScopeResolver scope, EnrollmentService enrollments)
{
    public static readonly string[] Statuses = ["Studying", "Transferred", "Graduated"];

    /// <summary>Giá trị lọc, không phải trạng thái lưu trong hồ sơ: học sinh đang học chưa có lớp, chờ xếp lớp.</summary>
    public const string Waiting = "Waiting";

    /// <summary>
    /// 4.3.12: Hồ sơ học sinh, chỉ xem. SA và HT toàn trường, HP học sinh của phân hiệu phụ trách, chủ nhiệm học sinh của lớp mình.
    /// Ngoài phạm vi thì báo không tìm thấy, không lộ là hồ sơ có tồn tại.
    /// </summary>
    public async Task<StudentDetailDto> GetDetailAsync(int id)
    {
        var visible = await scope.FilterStudentProfileAsync(db.StudentProfile.AsNoTracking().Where(s => s.StudentId == id));
        var s = await visible.Select(x => new
        {
            x.StudentId, x.Student.PersonCode, x.Student.FullName, x.Student.DateOfBirth, x.Student.NationalId, x.Student.Gender,
            x.Student.PhoneNumber, x.Student.Address, x.Status, x.Note, x.AdmissionDate, x.LeftDate,
            x.PendingGradeLevel, PendingCampusName = x.PendingCampus == null ? null : x.PendingCampus.Name, x.EntranceScore,
        }).FirstOrDefaultAsync() ?? throw ApiException.NotFound("Không tìm thấy hồ sơ học sinh.");

        var today = clock.Today;
        var history = await db.Enrollment.AsNoTracking().Where(e => e.StudentId == id)
            .OrderByDescending(e => e.StartDate).ThenByDescending(e => e.EnrollmentId)
            .Select(e => new
            {
                e.EnrollmentId, YearName = e.Class.AcademicYear.Name, e.ClassId, ClassName = e.Class.Name, CampusName = e.Class.Campus.Name,
                e.StartDate, End = e.EndDate ?? e.Class.AcademicYear.EndDate, e.Reason,
            }).ToListAsync();
        var enrollmentRows = history.Select(e => new StudentEnrollmentDto(e.EnrollmentId, e.YearName, e.ClassId, e.ClassName, e.CampusName,
            e.StartDate, e.End, e.Reason, e.StartDate <= today && e.End >= today)).ToList();
        var current = enrollmentRows.FirstOrDefault(e => e.IsCurrent);

        var guardian = await db.ParentStudentLink.AsNoTracking().Where(l => l.StudentId == id && l.IsPrimary)
            .Select(l => new StudentGuardianDto(l.ParentId, l.Parent.PersonCode, l.Parent.FullName, l.Relationship, l.Parent.PhoneNumber, l.Parent.Email))
            .FirstOrDefaultAsync();


        return new StudentDetailDto(s.StudentId, s.PersonCode, s.FullName, s.DateOfBirth, s.NationalId, s.Gender, s.PhoneNumber, s.Address,
            s.Status, s.Note, s.AdmissionDate, s.LeftDate, current?.ClassId, current?.ClassName, current?.CampusName,
            guardian, enrollmentRows, s.PendingGradeLevel, s.PendingCampusName, s.EntranceScore);
    }

    public async Task<PagedResult<StudentDto>> ListAsync(int? yearId, int? campusId, int? classId, string? status, string? search, int page, int pageSize, int? gradeLevel = null)
    {
        var today = clock.Today;
        if (status is not null && status != Waiting && !Statuses.Contains(status)) throw ApiException.BadRequest("Trạng thái học sinh không hợp lệ.");
        if (gradeLevel is < 6 or > 9) throw ApiException.BadRequest("Khối phải từ 6 đến 9.");

        var query = await scope.FilterStudentsAsync(db.StudentProfile.AsNoTracking());
        var waitingOnly = status == Waiting;
        query = query.Where(s => status == null || s.Status == (waitingOnly ? "Studying" : status));

        // Học sinh chờ xếp lớp chưa có lớp nên khớp theo phân hiệu, khối đang chờ; chỉ thuộc năm hiện hành và không thuộc lớp nào.
        var pendingFits = classId == null
            && (yearId == null || await db.AcademicYear.AnyAsync(y => y.AcademicYearId == yearId && y.IsCurrent));
        if (waitingOnly)
            query = query.Where(s => pendingFits && s.PendingGradeLevel != null
                && (campusId == null || s.PendingCampusId == campusId) && (gradeLevel == null || s.PendingGradeLevel == gradeLevel));

        // "Lớp đang học": ghi danh trong năm được chọn, hoặc ghi danh hiệu lực hôm nay (BR-09) nếu không chọn năm.
        Expression<Func<Enrollment, bool>> inScope = yearId != null ? e => e.Class.AcademicYearId == yearId : EnrollmentRules.ActiveAt(today);
        // Năm chưa kết thúc: học sinh đang học đã rời lớp thì không còn thuộc lớp đó (không hiện tên lớp, không lọt bộ lọc lớp)
        // nhưng vẫn nằm trong danh sách của năm, phân hiệu, khối để còn tìm và xếp lại. Năm đã qua và học sinh đã rời trường giữ lớp cuối.
        var yearOpen = yearId != null && await db.AcademicYear.AnyAsync(y => y.AcademicYearId == yearId && y.EndDate >= today);
        if (!waitingOnly && (yearId != null || campusId != null || classId != null || gradeLevel != null))
            query = query.Where(s => s.Enrollment.AsQueryable().Where(inScope).Any(e =>
                    (campusId == null || e.Class.CampusId == campusId)
                    && (classId == null || (e.ClassId == classId
                        && (!yearOpen || s.Status != "Studying" || (e.EndDate ?? e.Class.AcademicYear.EndDate) >= today)))
                    && (gradeLevel == null || e.Class.GradeLevel == gradeLevel))
                || (pendingFits && s.PendingGradeLevel != null
                    && (campusId == null || s.PendingCampusId == campusId) && (gradeLevel == null || s.PendingGradeLevel == gradeLevel)));

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
            query = query.Where(s => SearchCollation.Fold(s.Student.FullName)!.Contains(SearchCollation.Fold(term)!) || s.Student.PersonCode.Contains(term));

        return await query.OrderBy(s => s.Student.FullName).ThenBy(s => s.StudentId)
            .Select(s => new
            {
                s,
                Cur = s.Enrollment.AsQueryable().Where(inScope)
                    .OrderByDescending(e => e.StartDate).Select(e => new
                    {
                        e.ClassId, ClassName = e.Class.Name, e.Class.CampusId, CampusName = e.Class.Campus.Name,
                        Left = yearOpen && s.Status == "Studying" && (e.EndDate ?? e.Class.AcademicYear.EndDate) < today,
                    })
                    .FirstOrDefault(),
                Guardian = s.ParentStudentLink.Where(l => l.IsPrimary).Select(l => new { l.Parent.FullName, l.Parent.PhoneNumber }).FirstOrDefault(),
            })
            .Select(x => new StudentDto(x.s.StudentId, x.s.Student.PersonCode, x.s.Student.FullName, x.s.Student.DateOfBirth, x.s.Student.NationalId!,
                x.s.Student.Gender, x.s.Student.PhoneNumber, x.s.Student.Address, x.s.Status, x.s.Note,
                x.Cur == null ? null : x.Cur.CampusId, x.Cur == null ? null : x.Cur.CampusName,
                x.Cur == null || x.Cur.Left ? null : x.Cur.ClassId, x.Cur == null || x.Cur.Left ? null : x.Cur.ClassName,
                x.Guardian == null ? null : x.Guardian.FullName, x.Guardian == null ? null : x.Guardian.PhoneNumber,
                x.s.PendingGradeLevel, x.s.PendingCampusId, x.s.PendingCampus == null ? null : x.s.PendingCampus.Name, x.s.EntranceScore))
            .ToPagedAsync(page, pageSize);
    }

    /// <summary>
    /// Tiếp nhận hồ sơ (nhân viên hành chính, hiệu trưởng, hiệu phó trong phân hiệu mình). Chọn lớp thì ghi danh luôn;
    /// không chọn lớp thì học sinh vào danh sách chờ xếp lớp của khối và phân hiệu đã khai (SCH-05).
    /// </summary>
    public async Task<StudentDto> CreateAsync(StudentRequest r)
    {
        var v = await ValidateAsync(null, r);
        int? classCampus = null;
        if (r.ClassId is { } cid)
            classCampus = await db.Class.AsNoTracking().Where(c => c.ClassId == cid).Select(c => (int?)c.CampusId).FirstOrDefaultAsync()
                ?? throw ApiException.BadRequest("Không tìm thấy lớp. Chọn lại lớp từ danh sách.");
        (byte Grade, int CampusId)? pending = r.ClassId is null ? await ValidatePendingAsync(r.PendingGradeLevel, r.PendingCampusId) : null;
        await scope.EnsureCanManagePupilsAsync(classCampus ?? pending!.Value.CampusId);

        await using var tx = await db.Database.BeginTransactionAsync();
        var person = new Person
        {
            PersonType = "Student", PersonCode = await PersonCodes.NextAsync(db, PersonCodes.Student),
            FullName = v.FullName, DateOfBirth = r.DateOfBirth, NationalId = v.NationalId, Gender = v.Gender, PhoneNumber = v.Phone, Address = v.Address,
            CreatedAt = clock.Now,
        };
        db.Person.Add(person);
        db.StudentProfile.Add(new StudentProfile
        {
            Student = person, Status = "Studying", AdmissionDate = clock.Today, Note = v.Note, EntranceScore = v.EntranceScore,
            PendingGradeLevel = pending?.Grade, PendingCampusId = pending?.CampusId,
        });
        await db.SaveChangesAsync();

        // Chọn lớp ngay khi tạo: ghi danh từ hôm nay, hoặc từ ngày đầu năm học nếu năm học chưa bắt đầu.
        // Dùng chung quy tắc ghi danh của SCH-05 (lớp còn hoạt động, ngày nằm trong năm học); lỗi thì hồ sơ cũng không được tạo.
        if (r.ClassId is { } classId)
        {
            var yearStart = await db.Class.AsNoTracking().Where(c => c.ClassId == classId).Select(c => (DateOnly?)c.AcademicYear.StartDate).FirstOrDefaultAsync()
                ?? throw ApiException.BadRequest("Không tìm thấy lớp. Chọn lại lớp từ danh sách.");
            var start = clock.Today > yearStart ? clock.Today : yearStart;
            await enrollments.EnrollAsync(classId, new EnrollRequest(person.PersonId, start));
        }
        await tx.CommitAsync();
        return await GetAsync(person.PersonId);
    }

    public async Task<StudentDto> UpdateAsync(int id, StudentRequest r)
    {
        var visible = await scope.FilterStudentsAsync(db.StudentProfile.Where(s => s.StudentId == id));
        var student = await visible.Include(s => s.Student).FirstOrDefaultAsync()
            ?? throw ApiException.NotFound("Không tìm thấy hồ sơ học sinh.");
        var v = await ValidateAsync(id, r);

        // Học sinh đang chờ xếp lớp thì sửa được khối và phân hiệu chờ; đã có lớp thì giữ nguyên (đổi lớp làm ở Xếp lớp).
        if (student.PendingGradeLevel is not null)
        {
            var pending = await ValidatePendingAsync(r.PendingGradeLevel, r.PendingCampusId);
            await scope.EnsureCanManagePupilsAsync(student.PendingCampusId ?? pending.CampusId);
            await scope.EnsureCanManagePupilsAsync(pending.CampusId);
            student.PendingGradeLevel = pending.Grade;
            student.PendingCampusId = pending.CampusId;
        }
        else
        {
            var campus = await db.Enrollment.AsNoTracking().Where(e => e.StudentId == id).OrderByDescending(e => e.StartDate)
                .Select(e => (int?)e.Class.CampusId).FirstOrDefaultAsync();
            if (campus is { } c) await scope.EnsureCanManagePupilsAsync(c);
            else await scope.EnsureCanManagePupilsAsync(0);
        }

        student.Student.FullName = v.FullName;
        student.Student.DateOfBirth = r.DateOfBirth;
        student.Student.Gender = v.Gender;
        student.Student.PhoneNumber = v.Phone;
        student.Student.Address = v.Address;
        student.Student.UpdatedAt = clock.Now;
        student.Note = v.Note;
        student.EntranceScore = v.EntranceScore;
        await db.SaveChangesAsync();
        return await GetAsync(id);
    }

    /// <summary>
    /// 4.3.19–4.3.20: học sinh rời trường (chuyển trường hoặc tốt nghiệp). Đóng ghi danh đang mở, đổi trạng thái hồ sơ và khóa tài khoản
    /// trong cùng một transaction (BR-05); một em không hợp lệ thì không em nào bị đổi. Tốt nghiệp chỉ dành cho học sinh khối cuối cấp.
    /// </summary>
    public async Task LeaveAsync(StudentLeaveRequest r)
    {
        if (r.Reason is not (EnrollmentCloseReasons.SchoolTransfer or EnrollmentCloseReasons.Graduated))
            throw ApiException.BadRequest("Lý do chỉ gồm chuyển trường hoặc tốt nghiệp.");
        var ids = r.StudentIds?.Distinct().ToList() ?? [];
        if (ids.Count == 0) throw ApiException.BadRequest("Chọn ít nhất một học sinh.");

        if (r.Reason == EnrollmentCloseReasons.SchoolTransfer)
        {
            await TransferOutAsync(ids);
            return;
        }

        var today = clock.Today;
        var open = await db.Enrollment.AsNoTracking().Where(EnrollmentRules.ActiveAt(today))
            .Where(e => ids.Contains(e.StudentId) && e.Student.Status == "Studying")
            .Select(e => new { e.EnrollmentId, e.StudentId, StudentName = e.Student.Student.FullName, ClassName = e.Class.Name, e.Class.GradeLevel, e.Class.CampusId })
            .ToListAsync();
        foreach (var campusId in open.Select(o => o.CampusId).Distinct()) await scope.EnsureCanManagePupilsAsync(campusId);

        var missing = ids.Except(open.Select(o => o.StudentId)).ToList();
        if (missing.Count > 0)
        {
            var names = await db.Person.Where(p => missing.Contains(p.PersonId)).Select(p => p.FullName).Take(3).ToListAsync();
            throw ApiException.BadRequest($"{string.Join(", ", names)}: không còn học hoặc chưa thuộc lớp nào. Tải lại danh sách rồi chọn lại.");
        }

        var notFinal = open.FirstOrDefault(o => RolloverRules.NextGrade(o.GradeLevel) is not null);
        if (notFinal is not null)
            throw ApiException.BadRequest($"{notFinal.StudentName} đang học lớp {notFinal.ClassName}, chưa phải khối cuối cấp nên không cho tốt nghiệp được.");

        await enrollments.CloseManyAsync(new CloseManyRequest(open.Select(o => o.EnrollmentId).ToList(), r.Reason));
    }

    /// <summary>Chuyển trường không đòi phải đang có lớp. Phạm vi xét theo phân hiệu của lớp còn mở, rồi phân hiệu chờ, rồi lớp gần nhất.</summary>
    private async Task TransferOutAsync(List<int> ids)
    {
        var today = clock.Today;
        var students = await db.StudentProfile.Include(s => s.Student).Where(s => ids.Contains(s.StudentId) && s.Status == "Studying").ToListAsync();
        var missing = ids.Except(students.Select(s => s.StudentId)).ToList();
        if (missing.Count > 0)
        {
            var names = await db.Person.Where(p => missing.Contains(p.PersonId)).Select(p => p.FullName).Take(3).ToListAsync();
            throw ApiException.BadRequest($"{string.Join(", ", names)}: không còn học. Tải lại danh sách rồi chọn lại.");
        }

        var enrollmentRows = await db.Enrollment.AsNoTracking().Where(e => ids.Contains(e.StudentId))
            .Select(e => new { e.StudentId, e.StartDate, e.Class.CampusId, Open = (e.EndDate ?? e.Class.AcademicYear.EndDate) >= today })
            .ToListAsync();
        var campusIds = students.SelectMany(s =>
        {
            var own = enrollmentRows.Where(e => e.StudentId == s.StudentId).OrderByDescending(e => e.StartDate).ToList();
            var open = own.Where(e => e.Open).Select(e => e.CampusId).ToList();
            if (open.Count > 0) return open;
            var fallback = s.PendingCampusId ?? own.Select(e => (int?)e.CampusId).FirstOrDefault() ?? 0;
            return [fallback];
        }).Distinct().ToList();
        foreach (var campusId in campusIds) await scope.EnsureCanManagePupilsAsync(campusId);

        await enrollments.TransferOutAsync(students);
    }

    private async Task<StudentDto> GetAsync(int id)
    {
        var today = clock.Today;
        var s = await db.StudentProfile.AsNoTracking().Include(x => x.Student).FirstOrDefaultAsync(x => x.StudentId == id)
            ?? throw ApiException.NotFound("Không tìm thấy hồ sơ học sinh.");
        var cur = await db.Enrollment.AsNoTracking()
            .Where(EnrollmentRules.ActiveAt(today)).Where(e => e.StudentId == id)
            .OrderByDescending(e => e.StartDate)
            .Select(e => new { e.ClassId, ClassName = e.Class.Name, e.Class.CampusId, CampusName = e.Class.Campus.Name }).FirstOrDefaultAsync();
        var g = await db.ParentStudentLink.AsNoTracking().Where(l => l.StudentId == id && l.IsPrimary)
            .Select(l => new { l.Parent.FullName, l.Parent.PhoneNumber }).FirstOrDefaultAsync();
        var pendingCampus = s.PendingCampusId is { } pc ? await db.Campus.AsNoTracking().Where(c => c.CampusId == pc).Select(c => c.Name).FirstOrDefaultAsync() : null;
        return new StudentDto(s.StudentId, s.Student.PersonCode, s.Student.FullName, s.Student.DateOfBirth, s.Student.NationalId!, s.Student.Gender,
            s.Student.PhoneNumber, s.Student.Address, s.Status, s.Note, cur?.CampusId, cur?.CampusName, cur?.ClassId, cur?.ClassName, g?.FullName, g?.PhoneNumber,
            s.PendingGradeLevel, s.PendingCampusId, pendingCampus, s.EntranceScore);
    }

    /// <summary>Khối 6–9 và phân hiệu còn hoạt động, dùng khi học sinh vào danh sách chờ xếp lớp.</summary>
    private async Task<(byte Grade, int CampusId)> ValidatePendingAsync(byte? grade, int? campusId)
    {
        if (grade is not (>= 6 and <= 9)) throw ApiException.BadRequest("Chưa chọn lớp thì phải chọn khối (6–9) để vào danh sách chờ xếp lớp.");
        if (campusId is not { } cid) throw ApiException.BadRequest("Chưa chọn lớp thì phải chọn phân hiệu sẽ xếp lớp.");
        if (!await db.Campus.AnyAsync(c => c.CampusId == cid && c.IsActive)) throw ApiException.BadRequest("Phân hiệu không tồn tại hoặc đã ngừng hoạt động.");
        return (grade.Value, cid);
    }

    private record Validated(string FullName, string? NationalId, string? Gender, string? Phone, string? Address, string? Note, decimal? EntranceScore);

    private async Task<Validated> ValidateAsync(int? selfId, StudentRequest r)
    {
        var name = Guard.Required(r.FullName, "Họ và tên", 150);
        if (r.DateOfBirth is not { } dob) throw ApiException.BadRequest("Ngày sinh không được để trống.");
        if (dob > clock.Today) throw ApiException.BadRequest("Ngày sinh không được ở tương lai.");
        if (!Guard.StudentAgeOk(dob, clock.Today)) throw ApiException.BadRequest(Guard.StudentAgeMessage);

        var gender = Genders.Parse(r.Gender);
        if (gender == "?") throw ApiException.BadRequest("Giới tính chỉ gồm Nam, Nữ hoặc Khác.");

        // Số định danh chỉ nhập khi tạo, duy nhất toàn trường; sửa hồ sơ không đổi được (BR-10).
        string? nationalId = null;
        if (selfId is null)
        {
            nationalId = Guard.NationalId(r.NationalId);
            var owner = await db.Person.Where(p => p.NationalId == nationalId).Select(p => new { p.PersonCode, p.FullName }).FirstOrDefaultAsync();
            if (owner is not null)
                throw ApiException.BadRequest($"Số định danh {nationalId} đã thuộc hồ sơ {owner.PersonCode} ({owner.FullName}). Mở hồ sơ đó để sửa thay vì tạo mới.");
        }

        if (r.EntranceScore is < 0 or > PlacementRules.MaxEntranceScore)
            throw ApiException.BadRequest($"Điểm khảo sát đầu vào phải từ 0 đến {PlacementRules.MaxEntranceScore:0} (tổng ba môn Toán, Tiếng Việt, Tiếng Anh).");

        return new Validated(name, nationalId, gender, Guard.MobilePhone(r.PhoneNumber),
            Guard.Optional(r.Address, "Địa chỉ", 255), Guard.Optional(r.Note, "Ghi chú", 255), r.EntranceScore);
    }
}
