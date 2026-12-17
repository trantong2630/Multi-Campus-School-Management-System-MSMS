using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;

namespace MSMS.Api.Modules.Sch.Services;

/// <summary>SCH-05: lớp theo phân hiệu và năm học. Ghi danh học sinh làm cùng danh bạ học sinh (PPL-02).</summary>
public sealed class ClassService(MsmsDbContext db, IClock clock)
{
    public async Task<List<ClassDto>> ListAsync(int? campusId, int? yearId, bool includeInactive)
        => await ListAsync(db.Class.AsNoTracking(), campusId, yearId, includeInactive);

    /// <summary>Danh sách lớp trong phạm vi của người gọi (BR-01, tầng 2): lọc theo ScopeResolver trước khi trả sĩ số và chủ nhiệm.</summary>
    public async Task<List<ClassDto>> ListVisibleAsync(int? campusId, int? yearId, bool includeInactive,
        ScopeResolver scope)
    {
        var query = await scope.FilterClassesAsync(db.Class.AsNoTracking());
        return await ListAsync(query, campusId, yearId, includeInactive);
    }

    private async Task<List<ClassDto>> ListAsync(IQueryable<Class> query, int? campusId, int? yearId, bool includeInactive)
    {
        var today = clock.Today;
        query = query
            .Where(c => (campusId == null || c.CampusId == campusId)
                        && (yearId == null || c.AcademicYearId == yearId)
                        && (includeInactive || c.IsActive));

        return await query
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).ThenBy(c => c.Campus.Name)
            .Select(c => new ClassDto(c.ClassId, c.CampusId, c.Campus.Name, c.AcademicYearId, c.AcademicYear.Name,
                c.Name, c.GradeLevel, c.IsActive,
                c.Enrollment.AsQueryable().Count(EnrollmentRules.ActiveAsOf(today)),
                c.HomeroomAssignment
                    .Where(h => h.StartDate <= today && (h.EndDate == null || h.EndDate > today))   // kết thúc hôm nay là hết chủ nhiệm (BR-09)
                    .Select(h => h.Staff.Staff.FullName).FirstOrDefault()))
            .ToListAsync();
    }

    public async Task<ClassDto> CreateAsync(ClassRequest r)
    {
        var name = Guard.Required(r.Name, "Tên lớp", 50);
        EnsureGrade(r.GradeLevel);
        var campus = await db.Campus.FindAsync(r.CampusId) ?? throw ApiException.BadRequest("Chọn phân hiệu cho lớp.");
        if (!campus.IsActive) throw ApiException.BadRequest("Phân hiệu đã ngừng hoạt động. Chọn phân hiệu khác.");
        var year = await db.AcademicYear.FindAsync(r.AcademicYearId) ?? throw ApiException.BadRequest("Chọn năm học cho lớp.");
        if (year.EndDate < clock.Today) throw ApiException.BadRequest($"Năm học {year.Name} đã kết thúc. Chọn năm khác.");
        if (await db.Class.AnyAsync(c => c.CampusId == r.CampusId && c.AcademicYearId == r.AcademicYearId && c.Name == name))
            throw ApiException.BadRequest($"Lớp \"{name}\" đã có ở {campus.Name}, năm học {year.Name}. Tên lớp phải duy nhất trong phạm vi đó.");

        var cls = new Class
        {
            CampusId = r.CampusId, AcademicYearId = r.AcademicYearId, Name = name, GradeLevel = r.GradeLevel,
            IsActive = true, CreatedAt = clock.Now,
        };
        db.Class.Add(cls);
        await db.SaveChangesAsync();
        return new ClassDto(cls.ClassId, campus.CampusId, campus.Name, year.AcademicYearId, year.Name, name, cls.GradeLevel, true, 0, null);
    }

    public async Task UpdateAsync(int id, ClassUpdateRequest r)
    {
        var cls = await db.Class.FindAsync(id) ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        var name = Guard.Required(r.Name, "Tên lớp", 50);
        EnsureGrade(r.GradeLevel);
        if (await db.Class.AnyAsync(c => c.ClassId != id && c.CampusId == cls.CampusId && c.AcademicYearId == cls.AcademicYearId && c.Name == name))
            throw ApiException.BadRequest($"Lớp \"{name}\" đã có trong cùng phân hiệu và năm học. Chọn tên khác.");
        if (r.GradeLevel != cls.GradeLevel) await EnsureGradeChangeableAsync(cls);
        cls.Name = name;
        cls.GradeLevel = r.GradeLevel;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Đổi khối chỉ để sửa lớp khai nhầm (BR-07): lớp chỉ có học sinh thì đổi được vì khối của học sinh tính theo lớp. Lớp đã có tiết học, bài tập,
    /// điểm, rèn luyện, kết quả năm học hoặc năm học đã kết thúc thì không, vì kết chuyển, chuyển lớp cùng khối và câu hỏi theo khối đã dựa vào khối cũ.
    /// </summary>
    private async Task EnsureGradeChangeableAsync(Class cls)
    {
        var id = cls.ClassId;
        var yearEnd = await db.AcademicYear.Where(y => y.AcademicYearId == cls.AcademicYearId).Select(y => y.EndDate).FirstAsync();
        string? used = null;
        if (yearEnd < clock.Today) used = "thuộc năm học đã kết thúc";
        else if (await db.TeachingSession.AnyAsync(s => s.ClassId == id)) used = "đã có tiết học";
        else if (await db.Assignment.AnyAsync(a => a.ClassId == id)) used = "đã có bài tập";
        else if (await db.ConductResult.AnyAsync(c => c.ClassId == id) || await db.YearResult.AnyAsync(y => y.ClassId == id)
                 || await db.Score.AnyAsync(sc => sc.Semester.AcademicYearId == cls.AcademicYearId
                     && db.Enrollment.Any(e => e.ClassId == id && e.StudentId == sc.StudentId)))
            used = "đã có điểm hoặc rèn luyện";
        if (used is not null)
            throw ApiException.BadRequest($"Lớp {cls.Name} {used} nên không đổi khối được. Tạo lớp mới đúng khối rồi xếp lại học sinh.");
    }

    public async Task SetActiveAsync(int id, bool isActive)
    {
        var cls = await db.Class.FindAsync(id) ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        if (!isActive)
        {
            var today = clock.Today;
            var open = await db.Enrollment.Where(EnrollmentRules.OpenOrUpcoming(today)).CountAsync(e => e.ClassId == id);
            if (open > 0)
                throw ApiException.BadRequest($"Lớp còn {open} học sinh đang học hoặc sắp vào lớp. Chuyển lớp hoặc cho rời lớp trước.");

            // Lớp ngừng hoạt động không được để lại tiết sắp tới (chiếm lịch giáo viên) hay chủ nhiệm (chặn giáo viên nhận lớp khác cùng năm).
            var todo = new List<string>();
            var sessions = await db.TeachingSession.Where(SessionLockRules.NotEnded(clock))
                .CountAsync(s => s.ClassId == id && (s.Status == "Scheduled" || s.Status == "Pending"));
            if (sessions > 0)
                todo.Add($"{sessions} tiết chưa diễn ra (hiệu phó phân hiệu hủy ở Thời khóa biểu › Điều chỉnh lịch dạy)");
            var homeroom = await db.HomeroomAssignment.Where(h => h.ClassId == id && (h.EndDate == null || h.EndDate > today))
                .OrderBy(h => h.StartDate).Select(h => new { h.Staff.Staff.FullName, h.StartDate }).FirstOrDefaultAsync();
            if (homeroom is not null)
                todo.Add(homeroom.StartDate > today
                    ? $"lịch hẹn chủ nhiệm của {homeroom.FullName} (hủy lịch hẹn ở Hồ sơ › Trách nhiệm)"
                    : $"chủ nhiệm {homeroom.FullName} (kết thúc trách nhiệm ở Hồ sơ › Trách nhiệm)");
            if (todo.Count > 0)
                throw ApiException.BadRequest($"Lớp còn {string.Join("; ", todo)}. Dọn xong rồi ngừng hoạt động lớp.");
        }
        else if (!await db.Campus.AnyAsync(c => c.CampusId == cls.CampusId && c.IsActive))
            throw ApiException.BadRequest("Phân hiệu của lớp đã ngừng hoạt động. Bật lại phân hiệu trước.");
        cls.IsActive = isActive;
        await db.SaveChangesAsync();
    }

    private static void EnsureGrade(byte grade)
    {
        if (grade is < 6 or > 9) throw ApiException.BadRequest("Khối chỉ từ 6 đến 9.");
    }
}
