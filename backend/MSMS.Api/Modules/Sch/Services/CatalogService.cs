using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;

namespace MSMS.Api.Modules.Sch.Services;

/// <summary>SCH-02: tổ chuyên môn và môn học (kèm viết tắt môn dùng trong file thời khóa biểu).</summary>
public sealed class CatalogService(MsmsDbContext db, IClock clock)
{
    // ---- Tổ chuyên môn ----
    public async Task<List<DepartmentDto>> ListDepartmentsAsync() =>
        await db.SubjectDepartment.AsNoTracking().OrderBy(d => d.Name)
            .Select(d => new DepartmentDto(d.DepartmentId, d.Name, d.Description, d.IsActive, d.Subject.Count(s => s.IsActive)))
            .ToListAsync();

    public async Task<DepartmentDto> CreateDepartmentAsync(DepartmentRequest r)
    {
        var name = Guard.Required(r.Name, "Tên tổ chuyên môn", 150);
        if (await db.SubjectDepartment.AnyAsync(d => d.Name == name))
            throw ApiException.BadRequest($"Tổ chuyên môn \"{name}\" đã có. Chọn tên khác.");
        var dept = new SubjectDepartment { Name = name, Description = Guard.Optional(r.Description, "Mô tả", 255), IsActive = true };
        db.SubjectDepartment.Add(dept);
        await db.SaveChangesAsync();
        return new DepartmentDto(dept.DepartmentId, dept.Name, dept.Description, true, 0);
    }

    public async Task UpdateDepartmentAsync(int id, DepartmentRequest r)
    {
        var dept = await db.SubjectDepartment.FindAsync(id) ?? throw ApiException.NotFound("Không tìm thấy tổ chuyên môn.");
        var name = Guard.Required(r.Name, "Tên tổ chuyên môn", 150);
        if (await db.SubjectDepartment.AnyAsync(d => d.DepartmentId != id && d.Name == name))
            throw ApiException.BadRequest($"Tổ chuyên môn \"{name}\" đã có. Chọn tên khác.");
        dept.Name = name;
        dept.Description = Guard.Optional(r.Description, "Mô tả", 255);
        await db.SaveChangesAsync();
    }

    public async Task SetDepartmentActiveAsync(int id, bool isActive)
    {
        var dept = await db.SubjectDepartment.FindAsync(id) ?? throw ApiException.NotFound("Không tìm thấy tổ chuyên môn.");
        if (!isActive)
        {
            var today = clock.Today;
            var subjects = await db.Subject.CountAsync(s => s.DepartmentId == id && s.IsActive);
            if (subjects > 0)
                throw ApiException.BadRequest($"Tổ còn {subjects} môn đang hoạt động. Ngừng hoạt động các môn đó trước.");
            if (await db.DepartmentHead.Where(EffectivePeriod.CurrentResponsibility<DepartmentHead>(today)).AnyAsync(h => h.DepartmentId == id))
                throw ApiException.BadRequest("Tổ đang có tổ trưởng. Kết thúc trách nhiệm tổ trưởng trước.");
        }
        dept.IsActive = isActive;
        await db.SaveChangesAsync();
    }

    // ---- Môn học ----
    public async Task<List<SubjectDto>> ListSubjectsAsync(int? departmentId) =>
        await db.Subject.AsNoTracking()
            .Where(s => departmentId == null || s.DepartmentId == departmentId)
            .OrderBy(s => s.Department.Name).ThenBy(s => s.Name)
            .Select(s => new SubjectDto(s.SubjectId, s.DepartmentId, s.Department.Name, s.Name, s.Abbreviation, s.IsActive, s.AssessmentType, s.RegularScoreCount))
            .ToListAsync();

    public async Task<SubjectDto> CreateSubjectAsync(SubjectRequest r)
    {
        var (name, abbr) = await ValidateSubjectAsync(null, r);
        var (type, count) = ValidateAssessment(r);
        var subject = new Subject { DepartmentId = r.DepartmentId, Name = name, Abbreviation = abbr, IsActive = true, AssessmentType = type, RegularScoreCount = count };
        db.Subject.Add(subject);
        await db.SaveChangesAsync();
        var deptName = await db.SubjectDepartment.Where(d => d.DepartmentId == r.DepartmentId).Select(d => d.Name).FirstAsync();
        return new SubjectDto(subject.SubjectId, subject.DepartmentId, deptName, subject.Name, subject.Abbreviation, true, type, count);
    }

    /// <summary>Đổi viết tắt chỉ ảnh hưởng các lần import sau, không sửa dữ liệu đã có.</summary>
    public async Task UpdateSubjectAsync(int id, SubjectRequest r)
    {
        var subject = await db.Subject.FindAsync(id) ?? throw ApiException.NotFound("Không tìm thấy môn học.");
        var (name, abbr) = await ValidateSubjectAsync(id, r);
        var (type, count) = ValidateAssessment(r);
        // Cách đánh giá và số cột đã có điểm thì không đổi ngược được, tránh điểm đã nhập mất nghĩa (BR-30).
        if (type != subject.AssessmentType && await db.Score.AnyAsync(s => s.SubjectId == id))
            throw ApiException.BadRequest($"Môn {subject.Name} đã có điểm nên không đổi cách đánh giá được.");
        if (count < subject.RegularScoreCount && await db.Score.AnyAsync(s => s.SubjectId == id && s.Kind == Grading.Regular && s.Seq > count))
            throw ApiException.BadRequest($"Môn {subject.Name} đã có điểm ở cột thường xuyên thứ {count + 1} trở đi nên không giảm số cột được.");
        // Gợi ý dạy thay và sổ điểm của tổ tính theo tổ của môn, đơn nghỉ tính theo tổ của giáo viên: chuyển tổ giữa năm làm hai bên lệch nhau.
        if (r.DepartmentId != subject.DepartmentId)
        {
            var today = clock.Today;
            if (await db.TeachingSession.AnyAsync(s => s.SubjectId == id && s.Class.AcademicYear.EndDate >= today))
                throw ApiException.BadRequest(
                    $"Môn {subject.Name} đang được dạy trong năm học chưa kết thúc nên chưa chuyển tổ được. Chuyển tổ sau khi năm học kết thúc.");
        }
        subject.DepartmentId = r.DepartmentId;
        subject.Name = name;
        subject.Abbreviation = abbr;
        subject.AssessmentType = type;
        subject.RegularScoreCount = count;
        await db.SaveChangesAsync();
    }

    public async Task SetSubjectActiveAsync(int id, bool isActive)
    {
        var subject = await db.Subject.FindAsync(id) ?? throw ApiException.NotFound("Không tìm thấy môn học.");
        // BR-07: môn đang hoạt động phải thuộc một tổ đang hoạt động.
        if (isActive && !await db.SubjectDepartment.AnyAsync(d => d.DepartmentId == subject.DepartmentId && d.IsActive))
            throw ApiException.BadRequest("Tổ chuyên môn của môn này đã ngừng hoạt động. Bật lại tổ trước, hoặc chuyển môn sang tổ khác rồi bật lại môn.");
        // Môn còn tiết chưa dạy (Đã xếp lịch hoặc Chờ xử lý, chưa kết thúc) thì chưa ngừng được: tiết vẫn chạy nhưng không dạy bù, không giao bài,
        // không import lại thời khóa biểu cho môn đó được nữa.
        if (!isActive && subject.IsActive)
        {
            var upcoming = await db.TeachingSession.AsNoTracking()
                .Where(SessionLockRules.NotEnded(clock))
                .Where(s => s.SubjectId == id && (s.Status == "Scheduled" || s.Status == "Pending"))
                .Select(s => s.Class.Name).ToListAsync();
            if (upcoming.Count > 0)
                throw ApiException.BadRequest($"Môn {subject.Name} còn {upcoming.Count} tiết chưa dạy ở lớp {string.Join(", ", upcoming.Distinct().Order())}. "
                                              + "Sửa thời khóa biểu rồi Phát hành lại, hoặc nhờ hiệu phó hủy các tiết đó, trước khi ngừng môn.");
        }
        subject.IsActive = isActive;
        await db.SaveChangesAsync();
    }

    /// <summary>Cách đánh giá mặc định là chấm điểm, 4 cột thường xuyên; số cột 2–4 theo số tiết/năm của môn (BR-30).</summary>
    private static (string Type, byte Count) ValidateAssessment(SubjectRequest r)
    {
        var type = r.AssessmentType ?? Grading.Score;
        if (type is not (Grading.Score or Grading.Comment)) throw ApiException.BadRequest("Cách đánh giá chỉ gồm chấm điểm hoặc nhận xét.");
        var count = r.RegularScoreCount ?? 4;
        if (count is < 2 or > 4) throw ApiException.BadRequest("Số cột đánh giá thường xuyên mỗi học kỳ từ 2 đến 4.");
        return (type, count);
    }

    private async Task<(string Name, string Abbr)> ValidateSubjectAsync(int? selfId, SubjectRequest r)
    {
        var name = Guard.Required(r.Name, "Tên môn học", 150);
        var abbr = Guard.Abbreviation(r.Abbreviation, "Viết tắt môn");
        var dept = await db.SubjectDepartment.FindAsync(r.DepartmentId)
            ?? throw ApiException.BadRequest("Chọn tổ chuyên môn cho môn học.");
        if (!dept.IsActive) throw ApiException.BadRequest("Tổ chuyên môn đã ngừng hoạt động. Chọn tổ khác.");
        if (await db.Subject.AnyAsync(s => s.SubjectId != selfId && s.Name == name))
            throw ApiException.BadRequest($"Môn học \"{name}\" đã có. Chọn tên khác.");
        if (await db.Subject.AnyAsync(s => s.SubjectId != selfId && s.Abbreviation == abbr))
            throw ApiException.BadRequest($"Viết tắt \"{abbr}\" đã được môn khác dùng. Viết tắt môn phải duy nhất toàn trường.");
        return (name, abbr);
    }
}
