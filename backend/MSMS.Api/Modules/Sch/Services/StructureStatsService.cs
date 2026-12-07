using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Scd.Services;

namespace MSMS.Api.Modules.Sch.Services;

/// <summary>
/// Thống kê cấu trúc hiển thị ngay trên màn Cơ cấu nhà trường (phân hiệu, tổ và môn, lớp). Dashboard chỉ giữ số liệu vận hành.
/// School Admin và Principal xem toàn trường (BR-01). Vice Principal thấy danh sách mọi phân hiệu nhưng chỉ có số liệu
/// của phân hiệu mình phụ trách. Tổ và môn là danh mục chung toàn trường nên ai xem được màn cũng thấy đủ.
/// </summary>
public sealed class StructureStatsService(MsmsDbContext db, CurrentUser user, ScopeResolver scope, IClock clock,
    SubjectResponsibilityService responsibility)
{
    public async Task<List<CampusStatDto>> CampusesAsync()
    {
        var today = clock.Today;
        var campuses = db.Campus.AsNoTracking();

        var classes = await (await scope.FilterClassesAsync(db.Class.AsNoTracking()))
            .Where(c => c.IsActive && c.AcademicYear.IsCurrent)
            .Select(c => new { c.CampusId, Students = c.Enrollment.AsQueryable().Count(EnrollmentRules.ActiveAsOf(today)) })
            .ToListAsync();
        var staff = await (await scope.FilterStaffAsync(db.StaffProfile.AsNoTracking()))
            .Where(s => s.IsActive).GroupBy(s => s.PrimaryCampusId)
            .Select(g => new { CampusId = g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.CampusId, g => g.Count);
        var leaders = (await db.CampusLeadership.AsNoTracking()
                .Where(EffectivePeriod.CurrentResponsibility<CampusLeadership>(today))
                .Where(l => l.Staff.Staff.Account != null && l.Staff.Staff.Account.AccountType == AccountTypes.VicePrincipal)
                .Select(l => new { l.CampusId, l.Staff.Staff.FullName }).ToListAsync())
            .GroupBy(l => l.CampusId).ToDictionary(g => g.Key, g => g.Select(x => x.FullName).Order().ToList());

        // Phân hiệu ngoài phạm vi của Hiệu phó trả số liệu null, không trả 0 cho khỏi hiểu nhầm là phân hiệu trống.
        var led = scope.SeesWholeSchool ? null : await scope.LedCampusIdsAsync();
        return (await campuses.Select(c => c.CampusId).ToListAsync()).Select(id =>
        {
            var leaderNames = leaders.GetValueOrDefault(id) ?? [];
            if (led is not null && !led.Contains(id)) return new CampusStatDto(id, null, null, null, leaderNames);
            var own = classes.Where(c => c.CampusId == id).ToList();
            return new CampusStatDto(id, own.Count, own.Sum(c => c.Students), staff.GetValueOrDefault(id), leaderNames);
        }).ToList();
    }

    public async Task<CatalogStatsDto> CatalogAsync()
    {
        var today = clock.Today;
        var departments = await db.SubjectDepartment.AsNoTracking()
            .Select(d => new
            {
                d.DepartmentId,
                Head = d.DepartmentHead.AsQueryable().Where(EffectivePeriod.CurrentResponsibility<DepartmentHead>(today))
                    .Select(h => h.Staff.Staff.FullName).FirstOrDefault(),
                Teachers = d.StaffProfile.Count(s => s.IsActive),
            }).ToListAsync();

        // Phụ trách chuyên môn suy từ thời khóa biểu đã phát hành (SCD-04), không đọc lại bảng thời khóa biểu ở đây.
        var teaching = await responsibility.ListAsync(null, null);
        var cells = teaching.Teachers.SelectMany(t => t.Items.Select(i => (t.TeacherId, i.SubjectId, i.ClassId))).ToList();
        var subjects = cells.GroupBy(c => c.SubjectId)
            .Select(g => new SubjectStatDto(g.Key, g.Select(c => c.TeacherId).Distinct().Count(), g.Select(c => c.ClassId).Distinct().Count()))
            .ToList();

        int? withoutDepartment = user.AccountType == AccountTypes.SchoolAdmin
            ? await db.StaffProfile.AsNoTracking().CountAsync(s => s.IsActive && s.DepartmentId == null
                && s.Staff.Account != null && s.Staff.Account.AccountType == AccountTypes.Teacher)
            : null;

        return new CatalogStatsDto(teaching.SemesterName,
            departments.Select(d => new DepartmentStatDto(d.DepartmentId, d.Head, d.Teachers)).ToList(), subjects, withoutDepartment);
    }

    public async Task<ClassStatsDto> ClassesAsync()
    {
        // Hiệu phó (người xếp lớp) thấy số học sinh chờ xếp lớp ở phân hiệu mình phụ trách.
        if (user.AccountType != AccountTypes.VicePrincipal) return new ClassStatsDto(null);
        var campuses = await scope.LedCampusIdsAsync();
        var today = clock.Today;
        var count = await db.StudentProfile.AsNoTracking()
            .Where(s => s.PendingCampusId != null && campuses.Contains(s.PendingCampusId.Value))
            .CountAsync(s => s.Status == "Studying" && !s.Enrollment.AsQueryable().Any(EnrollmentRules.ActiveAsOf(today)));
        return new ClassStatsDto(count);
    }
}
