using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Text;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Iam.Services;
using MSMS.Api.Modules.Ppl.Dtos;

namespace MSMS.Api.Modules.Ppl.Services;

public static class Genders
{
    public static readonly string[] All = ["Male", "Female", "Other"];

    /// <summary>Nhãn trong file Excel (Nam / Nữ / Khác) hoặc giá trị lưu trong DB.</summary>
    public static string? Parse(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        null or "" => null,
        "nam" or "male" => "Male",
        "nữ" or "nu" or "female" => "Female",
        "khác" or "khac" or "other" => "Other",
        _ => "?",
    };
}

/// <summary>PPL-01: danh bạ cán bộ. Import chỉ tạo hồ sơ, sửa hồ sơ luôn làm ở đây (BR-11).</summary>
public sealed class StaffService(MsmsDbContext db, IClock clock, CurrentUser user, ScopeResolver scope, AccountService accounts)
{
    /// <summary>
    /// 4.3.2: Hồ sơ cán bộ, chỉ xem, cùng phạm vi danh bạ (School Admin, Hiệu trưởng toàn trường; Hiệu phó theo phân hiệu chính của cán bộ).
    /// Phần giảng dạy cho cả ba vai trò quản lý; Hiệu phó chỉ thấy lớp của phân hiệu mình phụ trách.
    /// </summary>
    public async Task<StaffDetailDto> GetDetailAsync(int id)
    {
        var visible = await scope.FilterStaffAsync(db.StaffProfile.AsNoTracking().Where(s => s.StaffId == id));
        if (!await visible.AnyAsync()) throw ApiException.NotFound("Không tìm thấy hồ sơ cán bộ.");

        var profile = await GetAsync(id);
        var extra = await db.StaffProfile.AsNoTracking().Where(s => s.StaffId == id)
            .Select(s => new { s.Staff.Address, s.HireDate }).FirstAsync();
        var today = clock.Today;
        bool Current(DateOnly start, DateOnly? end) => start <= today && (end == null || end > today);

        var campus = await db.CampusLeadership.AsNoTracking().Where(x => x.StaffId == id)
            .Select(x => new { Name = x.Campus.Name, x.StartDate, x.EndDate }).ToListAsync();
        var dept = await db.DepartmentHead.AsNoTracking().Where(x => x.StaffId == id)
            .Select(x => new { Name = x.Department.Name, x.StartDate, x.EndDate }).ToListAsync();
        var homeroom = await db.HomeroomAssignment.AsNoTracking().Where(x => x.StaffId == id)
            .Select(x => new { Name = x.Class.Name, Group = x.Class.Campus.Name + " · " + x.Class.AcademicYear.Name, x.StartDate, x.EndDate }).ToListAsync();
        var responsibilities = campus.Select(x => new StaffResponsibilityDto(ResponsibilityKinds.Campus, x.Name, null, x.StartDate, x.EndDate, Current(x.StartDate, x.EndDate)))
            .Concat(dept.Select(x => new StaffResponsibilityDto(ResponsibilityKinds.Department, x.Name, null, x.StartDate, x.EndDate, Current(x.StartDate, x.EndDate))))
            .Concat(homeroom.Select(x => new StaffResponsibilityDto(ResponsibilityKinds.Homeroom, x.Name, x.Group, x.StartDate, x.EndDate, Current(x.StartDate, x.EndDate))))
            .OrderByDescending(r => r.IsCurrent).ThenByDescending(r => r.StartDate).ToList();

        return new StaffDetailDto(profile, extra.Address, extra.HireDate, responsibilities, await TeachingAsync(id));
    }

    private async Task<List<StaffTeachingDto>> TeachingAsync(int staffId)
    {
        var today = clock.Today;
        var semesterId = await db.Semester.AsNoTracking()
            .Where(s => s.AcademicYear.IsCurrent && s.StartDate <= today && s.EndDate >= today)
            .Select(s => (int?)s.SemesterId).FirstOrDefaultAsync();
        if (semesterId is null) return [];

        var entries = PublishedTimetable.LatestEntries(db, semesterId.Value).Where(e => e.TeacherId == staffId);
        if (user.AccountType == AccountTypes.VicePrincipal)
        {
            var campuses = await scope.LedCampusIdsAsync();
            entries = entries.Where(e => campuses.Contains(e.Class.CampusId));
        }
        var rows = await entries.GroupBy(e => new { e.ClassId, ClassName = e.Class.Name, CampusName = e.Class.Campus.Name, e.SubjectId, SubjectName = e.Subject.Name })
            .Select(g => new { g.Key.ClassId, g.Key.ClassName, g.Key.CampusName, g.Key.SubjectId, g.Key.SubjectName, Periods = g.Count() }).ToListAsync();
        return rows.OrderBy(r => r.ClassName).ThenBy(r => r.SubjectName)
            .Select(r => new StaffTeachingDto(r.ClassId, r.ClassName, r.CampusName, r.SubjectId, r.SubjectName, r.Periods)).ToList();
    }

    public async Task<PagedResult<StaffDto>> ListAsync(int? campusId, int? departmentId, string? accountType, bool? hasAbbr,
        string? search, bool includeInactive, int page, int pageSize)
    {
        var query = (await scope.FilterStaffAsync(db.StaffProfile.AsNoTracking()))
            .Where(s => includeInactive || s.IsActive)
            .Where(s => campusId == null || s.PrimaryCampusId == campusId)
            .Where(s => departmentId == null || s.DepartmentId == departmentId)
            .Where(s => accountType == null || (s.Staff.Account != null && s.Staff.Account.AccountType == accountType))
            .Where(s => hasAbbr == null || (hasAbbr == true ? s.TeacherAbbr != null : s.TeacherAbbr == null));

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            // Không phân biệt dấu và hoa thường: "kien" khớp "Kiên". Viết tắt giáo viên khớp một phần, ví dụ "kientd" ra KIENTD01, KIENTD02.
            query = query.Where(s => SearchCollation.Fold(s.Staff.FullName)!.Contains(SearchCollation.Fold(term)!)
                                     || s.Staff.PersonCode.Contains(term)
                                     || (s.TeacherAbbr != null && s.TeacherAbbr.Contains(term)));
        }

        return await query.OrderBy(s => s.Staff.FullName)
            .Select(s => new StaffDto(s.StaffId, s.Staff.PersonCode, s.Staff.FullName, s.Staff.DateOfBirth, s.Staff.NationalId, s.Staff.Gender,
                s.Staff.PhoneNumber, s.Staff.Email, s.PrimaryCampusId, s.PrimaryCampus.Name, s.DepartmentId,
                s.Department == null ? null : s.Department.Name, s.TeacherAbbr, s.Position, s.IsActive,
                s.Staff.Account == null ? null : s.Staff.Account.AccountId,
                s.Staff.Account == null ? null : s.Staff.Account.AccountType,
                s.Staff.Account == null ? null : s.Staff.Account.Status,
                s.Qualification, s.StaffSpecialization.OrderBy(x => x.Subject.Name).Select(x => new SpecializationDto(x.SubjectId, x.Subject.Name)).ToList(),
                s.GraduatedFrom, s.GraduationYear, s.HireDate))
            .ToPagedAsync(page, pageSize);
    }

    public async Task<StaffDto> GetAsync(int id) =>
        (await ListByIdAsync(id)) ?? throw ApiException.NotFound("Không tìm thấy hồ sơ cán bộ.");

    public async Task<StaffDto> CreateAsync(StaffRequest r)
    {
        var v = await ValidateAsync(null, r);
        await using var tx = await db.Database.BeginTransactionAsync();
        var person = new Person
        {
            PersonType = "Staff", PersonCode = await PersonCodes.NextAsync(db, PersonCodes.Staff),
            FullName = v.FullName, DateOfBirth = r.DateOfBirth, NationalId = v.NationalId, Gender = v.Gender, PhoneNumber = v.Phone, Email = v.Email,
            CreatedAt = clock.Now,
        };
        db.Person.Add(person);
        db.StaffProfile.Add(new StaffProfile
        {
            Staff = person, PrimaryCampusId = r.PrimaryCampusId, DepartmentId = r.DepartmentId, TeacherAbbr = v.Abbr,
            Position = Guard.Optional(r.Position, "Chức danh", 100), IsActive = true,
            Qualification = v.Qualification, GraduatedFrom = v.GraduatedFrom, GraduationYear = v.GraduationYear,
            HireDate = r.HireDate,
            StaffSpecialization = v.Specializations.Select(id => new StaffSpecialization { SubjectId = id }).ToList(),
        });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return await GetAsync(person.PersonId);
    }

    public async Task<StaffDto> UpdateAsync(int id, StaffRequest r)
    {
        var staff = await db.StaffProfile.Include(s => s.Staff).Include(s => s.StaffSpecialization).FirstOrDefaultAsync(s => s.StaffId == id)
            ?? throw ApiException.NotFound("Không tìm thấy hồ sơ cán bộ.");
        var v = await ValidateAsync(id, r);
        if (r.DepartmentId != staff.DepartmentId) await EnsureNotHeadingDepartmentAsync(id);
        if (staff.TeacherAbbr is not null && v.Abbr is null) await EnsureAbbrUnusedAsync(id);

        staff.Staff.FullName = v.FullName;
        staff.Staff.DateOfBirth = r.DateOfBirth;
        staff.Staff.Gender = v.Gender;
        staff.Staff.PhoneNumber = v.Phone;
        staff.Staff.Email = v.Email;
        staff.Staff.UpdatedAt = clock.Now;
        staff.PrimaryCampusId = r.PrimaryCampusId;
        staff.DepartmentId = r.DepartmentId;
        staff.TeacherAbbr = v.Abbr;
        staff.Position = Guard.Optional(r.Position, "Chức danh", 100);
        staff.Qualification = v.Qualification;
        foreach (var gone in staff.StaffSpecialization.Where(x => !v.Specializations.Contains(x.SubjectId)).ToList())
            staff.StaffSpecialization.Remove(gone);
        foreach (var added in v.Specializations.Where(id => staff.StaffSpecialization.All(x => x.SubjectId != id)).ToList())
            staff.StaffSpecialization.Add(new StaffSpecialization { SubjectId = added });
        staff.GraduatedFrom = v.GraduatedFrom;
        staff.GraduationYear = v.GraduationYear;
        staff.HireDate = r.HireDate;
        await db.SaveChangesAsync();
        return await GetAsync(id);
    }

    /// <summary>Tổ trưởng (kể cả lịch hẹn) phải thuộc tổ mình phụ trách: Hiệu trưởng kết thúc trách nhiệm đó rồi mới đổi tổ được.</summary>
    private async Task EnsureNotHeadingDepartmentAsync(int staffId)
    {
        var today = clock.Today;
        var headed = await db.DepartmentHead.Where(h => h.StaffId == staffId && (h.EndDate == null || h.EndDate > today))
            .Select(h => h.Department.Name).FirstOrDefaultAsync();
        if (headed is not null)
            throw ApiException.BadRequest($"Đang là tổ trưởng {headed}. Đề nghị Hiệu trưởng kết thúc trách nhiệm đó trước khi đổi tổ.");
    }

    /// <summary>File thời khóa biểu ghi giáo viên bằng viết tắt, bỏ đi khi còn lịch dạy thì file tải về không nạp lại được (BR-12).</summary>
    private async Task EnsureAbbrUnusedAsync(int staffId)
    {
        var today = clock.Today;
        if (await db.TimetableEntry.AnyAsync(e => e.TeacherId == staffId && e.Version.Semester.EndDate >= today
                                                   && (e.Version.Status == "Draft" || e.Version.Status == "Published"))
            || await db.TeachingSession.Where(SessionLockRules.NotEnded(clock))
                .AnyAsync(s => s.TeacherId == staffId && (s.Status == "Scheduled" || s.Status == "Pending")))
            throw ApiException.BadRequest("Giáo viên đang có trong thời khóa biểu nên không bỏ viết tắt được. Đổi sang viết tắt khác thì vẫn được.");
    }

    public async Task SetActiveAsync(int id, bool isActive)
    {
        var staff = await db.StaffProfile.FindAsync(id) ?? throw ApiException.NotFound("Không tìm thấy hồ sơ cán bộ.");
        // Ngừng hồ sơ kéo theo khóa tài khoản: cùng thành công hoặc cùng không.
        await using var tx = !isActive && db.Database.IsRelational() ? await db.Database.BeginTransactionAsync() : null;
        if (!isActive)
        {
            // Trường luôn phải còn người duyệt đơn nghỉ giáo viên và kết quả năm: bàn giao chức vụ trước rồi mới ngừng được hồ sơ.
            if (await db.Account.AnyAsync(a => a.PersonId == id && a.AccountType == AccountTypes.Principal && a.Status != AccountStatuses.Locked))
                throw ApiException.BadRequest(
                    "Đây là Hiệu trưởng đang tại chức. Bàn giao trước: khóa tài khoản này ở Quản trị › Tài khoản, tạo tài khoản cho Hiệu trưởng mới, rồi mới ngừng hồ sơ.");
            var today = clock.Today;
            var duties = new List<string>();
            if (await db.CampusLeadership.Where(EffectivePeriod.CurrentResponsibility<CampusLeadership>(today)).AnyAsync(x => x.StaffId == id))
                duties.Add("phụ trách phân hiệu");
            if (await db.DepartmentHead.Where(EffectivePeriod.CurrentResponsibility<DepartmentHead>(today)).AnyAsync(x => x.StaffId == id))
                duties.Add("tổ trưởng");
            if (await db.HomeroomAssignment.Where(EffectivePeriod.CurrentResponsibility<HomeroomAssignment>(today)).AnyAsync(x => x.StaffId == id))
                duties.Add("chủ nhiệm");
            if (duties.Count > 0)
                throw ApiException.BadRequest($"Cán bộ đang giữ: {string.Join(", ", duties)}. Chuyển giao hoặc kết thúc các trách nhiệm đó trước.");

            var sessions = await db.TeachingSession.Where(SessionLockRules.NotEnded(clock)).CountAsync(s => s.TeacherId == id && s.Status == "Scheduled");
            if (sessions > 0)
                throw ApiException.BadRequest($"Cán bộ còn {sessions} tiết Đã xếp lịch chưa kết thúc. Đổi giáo viên hoặc hủy các tiết đó trước.");

            // Lịch hẹn chưa bắt đầu hủy luôn: người đã nghỉ không được nhận trách nhiệm khi tới ngày (BR-09).
            await ResponsibilityService.UpcomingDutiesAsync(db, id, today, cancel: true);
            await accounts.LockForInactiveStaffAsync(id);
        }
        if (staff.IsActive != isActive) await accounts.RecordStaffActiveAsync(id, isActive);
        staff.IsActive = isActive;
        await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync();
    }

    private Task<StaffDto?> ListByIdAsync(int id) =>
        db.StaffProfile.AsNoTracking().Where(s => s.StaffId == id)
            .Select(s => new StaffDto(s.StaffId, s.Staff.PersonCode, s.Staff.FullName, s.Staff.DateOfBirth, s.Staff.NationalId, s.Staff.Gender,
                s.Staff.PhoneNumber, s.Staff.Email, s.PrimaryCampusId, s.PrimaryCampus.Name, s.DepartmentId,
                s.Department == null ? null : s.Department.Name, s.TeacherAbbr, s.Position, s.IsActive,
                s.Staff.Account == null ? null : s.Staff.Account.AccountId,
                s.Staff.Account == null ? null : s.Staff.Account.AccountType,
                s.Staff.Account == null ? null : s.Staff.Account.Status,
                s.Qualification, s.StaffSpecialization.OrderBy(x => x.Subject.Name).Select(x => new SpecializationDto(x.SubjectId, x.Subject.Name)).ToList(),
                s.GraduatedFrom, s.GraduationYear, s.HireDate))
            .FirstOrDefaultAsync();

    private record Validated(string FullName, string? NationalId, string? Gender, string? Phone, string? Email, string? Abbr,
        IReadOnlyList<int> Specializations, string? Qualification = null, string? GraduatedFrom = null, short? GraduationYear = null);

    public const int MinGraduationYear = 1950;
    public static string GraduationYearMessage(int thisYear) => $"Năm tốt nghiệp phải là năm 4 chữ số, từ {MinGraduationYear} tới {thisYear}.";

    /// <summary>
    /// Năm tốt nghiệp và ngày vào làm phải từ khi cán bộ đủ <see cref="Guard.StaffMinAge"/> tuổi. Không bắt tốt nghiệp trước ngày vào làm vì bằng
    /// ghi ở hồ sơ là bằng cao nhất, có thể học khi đã đi làm (ví dụ thạc sĩ).
    /// </summary>
    public static string? GraduationYearAgeError(DateOnly dob, short? year) =>
        year is { } y && y < dob.Year + Guard.StaffMinAge
            ? $"Năm tốt nghiệp phải từ năm cán bộ đủ {Guard.StaffMinAge} tuổi ({dob.Year + Guard.StaffMinAge}) trở đi. Kiểm tra lại năm tốt nghiệp hoặc ngày sinh."
            : null;

    public static string? HireDateAgeError(DateOnly dob, DateOnly? hire) =>
        hire is { } h && h < dob.AddYears(Guard.StaffMinAge)
            ? $"Ngày vào làm phải từ khi cán bộ đủ {Guard.StaffMinAge} tuổi ({dob.AddYears(Guard.StaffMinAge):dd/MM/yyyy}) trở đi. Kiểm tra lại ngày vào làm hoặc ngày sinh."
            : null;

    /// <summary>Bằng cấp: Cao đẳng, Đại học, Thạc sĩ, Tiến sĩ (lưu mã tiếng Anh). Nhận cả nhãn tiếng Việt trong file Excel.</summary>
    public static string? ParseQualification(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        null or "" => null,
        "college" or "cao đẳng" or "cao dang" => "College",
        "bachelor" or "đại học" or "dai hoc" or "cử nhân" or "cu nhan" => "Bachelor",
        "master" or "thạc sĩ" or "thac si" => "Master",
        "doctor" or "tiến sĩ" or "tien si" => "Doctor",
        _ => "?",
    };

    private async Task<Validated> ValidateAsync(int? selfId, StaffRequest r)
    {
        var name = Guard.Required(r.FullName, "Họ và tên", 150);
        if (r.DateOfBirth is not { } dob) throw ApiException.BadRequest("Ngày sinh không được để trống.");
        if (dob > clock.Today) throw ApiException.BadRequest("Ngày sinh không được ở tương lai.");
        if (!Guard.StaffAgeOk(dob, clock.Today)) throw ApiException.BadRequest(Guard.StaffAgeMessage);

        var gender = Genders.Parse(r.Gender);
        if (gender == "?") throw ApiException.BadRequest("Giới tính chỉ gồm Nam, Nữ hoặc Khác.");

        var email = Guard.Optional(r.Email, "Email", 150);
        if (email is not null && !Guard.IsEmail(email)) throw ApiException.BadRequest("Email chưa đúng định dạng. Kiểm tra lại địa chỉ email.");
        await StaffEmailRules.EnsureUniqueAsync(db, email, selfId);

        var campus = await db.Campus.FindAsync(r.PrimaryCampusId) ?? throw ApiException.BadRequest("Chọn phân hiệu chính cho cán bộ.");
        if (!campus.IsActive) throw ApiException.BadRequest("Phân hiệu chính đã ngừng hoạt động. Chọn phân hiệu khác.");
        if (r.DepartmentId is { } did)
        {
            var dept = await db.SubjectDepartment.AsNoTracking().FirstOrDefaultAsync(d => d.DepartmentId == did)
                       ?? throw ApiException.BadRequest("Tổ chuyên môn không tồn tại.");
            // Tổ ngừng hoạt động không chọn được cho tổ mới; cán bộ đang thuộc tổ đó vẫn sửa được các trường khác mà không phải đổi tổ.
            var keepsCurrent = selfId is not null && await db.StaffProfile.AnyAsync(s => s.StaffId == selfId && s.DepartmentId == did);
            if (!dept.IsActive && !keepsCurrent)
                throw ApiException.BadRequest("Tổ chuyên môn đã ngừng hoạt động. Chọn tổ còn hoạt động.");
        }

        string? abbr = null;
        if (!string.IsNullOrWhiteSpace(r.TeacherAbbr))
        {
            abbr = Guard.Abbreviation(r.TeacherAbbr, "Viết tắt giáo viên");
            if (await db.StaffProfile.AnyAsync(s => s.StaffId != selfId && s.TeacherAbbr == abbr))
                throw ApiException.BadRequest($"Viết tắt \"{abbr}\" đã được cán bộ khác dùng. Viết tắt giáo viên phải duy nhất toàn trường.");
        }

        // Số định danh chỉ nhập khi tạo; sửa hồ sơ không đổi được (BR-10).
        string? nationalId = null;
        if (selfId is null)
        {
            nationalId = Guard.NationalId(r.NationalId);
            var owner = await db.Person.Where(p => p.NationalId == nationalId).Select(p => new { p.PersonCode, p.FullName }).FirstOrDefaultAsync();
            if (owner is not null)
                throw ApiException.BadRequest($"Số định danh {nationalId} đã thuộc hồ sơ {owner.PersonCode} ({owner.FullName}). Mở hồ sơ đó để sửa thay vì tạo mới.");
        }

        var qualification = ParseQualification(r.Qualification);
        if (qualification == "?") throw ApiException.BadRequest("Bằng cấp chỉ gồm Cao đẳng, Đại học, Thạc sĩ, Tiến sĩ.");
        if (r.HireDate > clock.Today) throw ApiException.BadRequest("Ngày vào làm không được ở tương lai.");
        if (r.GraduationYear is { } year && (year < MinGraduationYear || year > clock.Today.Year))
            throw ApiException.BadRequest(GraduationYearMessage(clock.Today.Year));
        if ((GraduationYearAgeError(dob, r.GraduationYear) ?? HireDateAgeError(dob, r.HireDate)) is { } ageError)
            throw ApiException.BadRequest(ageError);

        return new Validated(name, nationalId, gender, Guard.MobilePhone(r.PhoneNumber), email, abbr,
            await ValidateSpecializationsAsync(selfId, r.SpecializationSubjectIds),
            qualification, Guard.Optional(r.GraduatedFrom, "Nơi đào tạo", 150), r.GraduationYear);
    }

    /// <summary>
    /// Chuyên môn giảng dạy: các môn phải có trong danh mục. Môn đã ngừng hoạt động không chọn mới được; cán bộ đang có môn đó vẫn sửa được
    /// các trường khác mà không phải bỏ môn.
    /// </summary>
    private async Task<List<int>> ValidateSpecializationsAsync(int? selfId, IReadOnlyList<int>? subjectIds)
    {
        var wanted = (subjectIds ?? []).Distinct().ToList();
        if (wanted.Count == 0) return wanted;
        var subjects = await db.Subject.AsNoTracking().Where(s => wanted.Contains(s.SubjectId))
            .Select(s => new { s.SubjectId, s.Name, s.IsActive }).ToListAsync();
        if (subjects.Count != wanted.Count)
            throw ApiException.BadRequest("Có môn trong chuyên môn giảng dạy không còn trong danh mục môn học. Tải lại trang rồi chọn lại.");
        var current = selfId is null ? [] : await db.StaffSpecialization.Where(x => x.StaffId == selfId).Select(x => x.SubjectId).ToListAsync();
        if (subjects.FirstOrDefault(s => !s.IsActive && !current.Contains(s.SubjectId)) is { } stopped)
            throw ApiException.BadRequest($"Môn \"{stopped.Name}\" đã ngừng hoạt động. Chọn môn còn hoạt động.");
        return wanted;
    }
}
