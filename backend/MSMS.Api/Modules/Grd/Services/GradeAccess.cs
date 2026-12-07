using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;

namespace MSMS.Api.Modules.Grd.Services;

/// <summary>Trạng thái khóa của một sổ điểm (BR-31).</summary>
public sealed record GradeLockState(string State, string? Message, DateOnly? UnlockedUntil, DateOnly From, DateOnly Until)
{
    public bool Editable => State is "Open" or "Unlocked";
}

/// <summary>
/// Phạm vi đọc, ghi điểm (BR-30, BR-31). Hiệu trưởng và nhân viên hành chính toàn trường, hiệu phó phân hiệu mình phụ trách,
/// giáo viên bộ môn sổ mình dạy theo thời khóa biểu đã phát hành của học kỳ, giáo viên chủ nhiệm cả lớp mình.
/// </summary>
public sealed class GradeAccess(MsmsDbContext db, CurrentUser user, ScopeResolver scope, IClock clock)
{
    public bool IsTeacher => user.AccountType == AccountTypes.Teacher;
    public bool IsPrincipal => user.AccountType == AccountTypes.Principal;
    public bool IsOfficeStaff => user.AccountType == AccountTypes.OfficeStaff;
    public bool IsVicePrincipal => user.AccountType == AccountTypes.VicePrincipal;
    public int PersonId => user.PersonId;

    /// <summary>Giáo viên dạy lớp × môn trong học kỳ theo phiên bản thời khóa biểu đã phát hành mới nhất (BR-14).</summary>
    public Task<bool> TeachesAsync(int classId, int subjectId, int semesterId) =>
        PublishedTimetable.LatestEntries(db, semesterId).AnyAsync(e => e.ClassId == classId && e.SubjectId == subjectId && e.TeacherId == user.PersonId);

    /// <summary>Giáo viên chủ nhiệm lớp tại một ngày (mặc định hôm nay; sau khi năm học kết thúc thì xét ngày cuối năm).</summary>
    public Task<bool> IsHomeroomAsync(int classId, DateOnly on) =>
        db.HomeroomAssignment.AnyAsync(h => h.ClassId == classId && h.StaffId == user.PersonId && h.StartDate <= on && (h.EndDate == null || h.EndDate >= on));

    /// <summary>Quản lý đọc được lớp: HT, NVHC toàn trường; HP phân hiệu mình phụ trách.</summary>
    public async Task<bool> ManagerSeesAsync(int campusId) => user.AccountType switch
    {
        AccountTypes.Principal or AccountTypes.OfficeStaff => true,
        AccountTypes.VicePrincipal => (await scope.LedCampusIdsAsync()).Contains(campusId),
        _ => false,
    };

    public async Task EnsureReadClassAsync(Class cls, DateOnly on)
    {
        if (await ManagerSeesAsync(cls.CampusId)) return;
        if (IsTeacher && await IsHomeroomAsync(cls.ClassId, on)) return;
        throw ApiException.Forbidden("Không có quyền xem kết quả của lớp này.");
    }

    /// <summary>Hiệu trưởng toàn trường, hiệu phó phân hiệu mình: chốt và mở lại tổng kết lớp.</summary>
    public async Task<bool> CanCloseAsync(int campusId) =>
        IsPrincipal || (IsVicePrincipal && (await scope.LedCampusIdsAsync()).Contains(campusId));

    /// <summary>
    /// Khóa sổ điểm (BR-31): năm học đã duyệt kết quả thì khóa hẳn; Hiệu trưởng mở lại sổ còn hạn thì nhập được; lớp đã chốt tổng kết
    /// học kỳ thì khóa; còn lại theo thời hạn nhập điểm của học kỳ (chưa đặt thì mặc định từ ngày đầu tới ngày cuối học kỳ).
    /// </summary>
    public async Task<GradeLockState> LockAsync(int classId, int subjectId, Semester semester, AcademicYear year)
    {
        var today = clock.Today;
        var from = semester.GradeEntryFrom ?? semester.StartDate;
        var until = semester.GradeEntryUntil ?? semester.EndDate;
        if (year.ResultsApprovedAt is not null)
            return new GradeLockState("YearApproved", $"Năm học {year.Name} đã duyệt kết quả nên sổ điểm đã khóa hẳn.", null, from, until);

        var unlock = await db.GradeUnlock.AsNoTracking()
            .Where(u => u.ClassId == classId && u.SubjectId == subjectId && u.SemesterId == semester.SemesterId && u.Until >= today)
            .Select(u => (DateOnly?)u.Until).FirstOrDefaultAsync();
        if (unlock is not null) return new GradeLockState("Unlocked", null, unlock, from, until);

        if (await db.ClassReview.AnyAsync(r => r.ClassId == classId && r.Term == semester.SemesterNo))
            return new GradeLockState("Closed",
                $"Lớp đã chốt tổng kết {semester.Name}. Cần sửa thì đề nghị Hiệu trưởng mở lại sổ hoặc mở lại tổng kết lớp.", null, from, until);

        if (today < from)
            return new GradeLockState("NotYet", $"Chưa tới thời hạn nhập điểm {semester.Name} (từ {from:dd/MM/yyyy}).", null, from, until);
        if (today > until)
            return new GradeLockState("Expired",
                $"Đã hết hạn nhập điểm {semester.Name} ({until:dd/MM/yyyy}). Cần sửa thì đề nghị Hiệu trưởng mở lại sổ.", null, from, until);
        return new GradeLockState("Open", null, null, from, until);
    }
}
