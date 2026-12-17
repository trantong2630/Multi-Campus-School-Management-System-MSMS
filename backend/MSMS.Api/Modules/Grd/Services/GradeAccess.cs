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
/// Phạm vi đọc, ghi điểm (BR-30, BR-31). Hiệu trưởng toàn trường, hiệu phó phân hiệu mình phụ trách, giáo viên bộ môn sổ mình dạy theo
/// thời khóa biểu đã phát hành của học kỳ (điểm kiểm tra lại theo môn mình dạy trong năm), giáo viên chủ nhiệm cả lớp mình. School Admin và nhân viên hành chính không có quyền điểm.
/// </summary>
public sealed class GradeAccess(MsmsDbContext db, CurrentUser user, ScopeResolver scope, IClock clock)
{
    public bool IsTeacher => user.AccountType == AccountTypes.Teacher;
    public bool IsPrincipal => user.AccountType == AccountTypes.Principal;
    public bool IsVicePrincipal => user.AccountType == AccountTypes.VicePrincipal;
    public int PersonId => user.PersonId;

    /// <summary>Giáo viên dạy lớp × môn trong học kỳ theo phiên bản thời khóa biểu đã phát hành mới nhất (BR-14).</summary>
    public Task<bool> TeachesAsync(int classId, int subjectId, int semesterId) =>
        PublishedTimetable.LatestEntries(db, semesterId).AnyAsync(e => e.ClassId == classId && e.SubjectId == subjectId && e.TeacherId == user.PersonId);

    /// <summary>
    /// Lớp × môn mà giáo viên đang đăng nhập phụ trách trong cả năm học (nhập điểm kiểm tra lại trong hè, BR-33): là người dạy môn đó của lớp
    /// theo thời khóa biểu đã phát hành của học kỳ cuối cùng có xếp môn đó cho lớp (thường là học kỳ II). Không phụ thuộc lịch dạy trong hè.
    /// </summary>
    public async Task<HashSet<(int ClassId, int SubjectId)>> YearSubjectsAsync(IReadOnlyList<Semester> semesters, IReadOnlyCollection<int> classIds)
    {
        if (!IsTeacher || classIds.Count == 0) return [];
        var teachers = await GradeData.YearTeachersAsync(db, semesters, classIds);
        return teachers.Where(t => t.Value.Contains(user.PersonId)).Select(t => t.Key).ToHashSet();
    }

    /// <summary>
    /// Giáo viên chủ nhiệm lớp tại một ngày (hôm nay kẹp trong năm học: năm chưa bắt đầu thì ngày đầu năm, đã kết thúc thì ngày cuối năm). Xét hôm nay
    /// thì kết thúc hôm nay là đã mất quyền (BR-09, như mọi màn khác); xét ngày khác thì tra cứu theo ngày, để chủ nhiệm cũ còn xem lại được lớp của năm đã kết thúc.
    /// </summary>
    public Task<bool> IsHomeroomAsync(int classId, DateOnly on)
    {
        var today = clock.Today;
        return on == today
            ? db.HomeroomAssignment.Where(EffectivePeriod.CurrentResponsibility<HomeroomAssignment>(today)).AnyAsync(h => h.ClassId == classId && h.StaffId == user.PersonId)
            : db.HomeroomAssignment.AnyAsync(h => h.ClassId == classId && h.StaffId == user.PersonId && h.StartDate <= on && (h.EndDate == null || h.EndDate >= on));
    }

    /// <summary>Quản lý đọc được lớp: Hiệu trưởng toàn trường; hiệu phó phân hiệu mình phụ trách.</summary>
    public async Task<bool> ManagerSeesAsync(int campusId) => user.AccountType switch
    {
        AccountTypes.Principal => true,
        AccountTypes.VicePrincipal => (await scope.LedCampusIdsAsync()).Contains(campusId),
        _ => false,
    };

    public async Task EnsureReadClassAsync(Class cls, DateOnly on)
    {
        if (await ManagerSeesAsync(cls.CampusId)) return;
        if (IsTeacher && await IsHomeroomAsync(cls.ClassId, on)) return;
        throw ApiException.Forbidden("Không có quyền xem kết quả của lớp này.");
    }

    /// <summary>
    /// Khóa sổ điểm (BR-31): năm học đã duyệt kết quả thì khóa hẳn; Hiệu trưởng mở lại sổ còn hạn thì nhập được; còn lại theo thời hạn
    /// nhập điểm của học kỳ (chưa đặt thì mặc định từ ngày đầu tới ngày cuối học kỳ). Không có bước chốt tay: hết hạn là sổ tự khóa.
    /// </summary>
    public async Task<GradeLockState> LockAsync(int classId, int subjectId, Semester semester, AcademicYear year)
    {
        var window = WindowState(semester, year, "sổ điểm");
        if (window.State == "YearApproved") return window;
        var today = clock.Today;
        var unlock = await db.GradeUnlock.AsNoTracking()
            .Where(u => u.ClassId == classId && u.SubjectId == subjectId && u.SemesterId == semester.SemesterId && u.Until >= today)
            .Select(u => (DateOnly?)u.Until).FirstOrDefaultAsync();
        return unlock is not null ? window with { State = "Unlocked", Message = null, UnlockedUntil = unlock } : window;
    }

    /// <summary>
    /// Khóa đánh giá rèn luyện (BR-32): theo cùng thời hạn nhập điểm của học kỳ (cả năm theo học kỳ II) và khóa hẳn khi năm học đã duyệt.
    /// Cần sửa sau hạn thì Hiệu trưởng gia hạn nhập điểm của học kỳ.
    /// </summary>
    public GradeLockState ConductLock(Semester semester, AcademicYear year) => WindowState(semester, year, "rèn luyện");

    private GradeLockState WindowState(Semester semester, AcademicYear year, string what)
    {
        var today = clock.Today;
        var from = semester.GradeEntryFrom ?? semester.StartDate;
        var until = semester.GradeEntryUntil ?? semester.EndDate;
        if (year.ResultsApprovedAt is not null)
            return new GradeLockState("YearApproved", $"Năm học {year.Name} đã duyệt kết quả nên {what} đã khóa hẳn.", null, from, until);
        if (today < from)
            return new GradeLockState("NotYet", $"Chưa tới thời hạn nhập {semester.Name} (từ {from:dd/MM/yyyy}).", null, from, until);
        if (today > until)
            return new GradeLockState("Expired", $"Đã hết hạn nhập {semester.Name} ({until:dd/MM/yyyy}).", null, from, until);
        return new GradeLockState("Open", null, null, from, until);
    }
}
