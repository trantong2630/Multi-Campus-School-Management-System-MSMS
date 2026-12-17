using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Modules.Sch.Services;
using MSMS.Api.Modules.Scd.Dtos;
using MSMS.Api.Common.Text;

namespace MSMS.Api.Modules.Scd.Services;

/// <summary>Phần đọc của SCD-01: danh sách phiên bản, lưới phiên bản, lịch dạy theo ngày, lịch dạy của giáo viên.</summary>
public sealed class ScheduleQueryService(MsmsDbContext db, CurrentUser user, ScopeResolver scope, TimetablePublishService publish)
{
    /// <summary>Phân hiệu được xem lịch: Principal thấy tất cả, Vice Principal chỉ phân hiệu đang phụ trách.</summary>
    public async Task<List<CampusOptionDto>> MyCampusesAsync()
    {
        var query = db.Campus.AsNoTracking().Where(c => c.IsActive);
        if (user.AccountType == AccountTypes.VicePrincipal)
        {
            var led = await scope.LedCampusIdsAsync();
            query = query.Where(c => led.Contains(c.CampusId));
        }
        return (await query.Select(c => new { c.CampusId, c.Code, c.Name }).ToListAsync())
            .OrderBy(c => c.Code, NaturalComparer.Instance).Select(c => new CampusOptionDto(c.CampusId, c.Name)).ToList();
    }

    public async Task<List<TimetableVersionDto>> ListVersionsAsync(int campusId, int semesterId)
    {
        await scope.EnsureCanReadCampusAsync(campusId);
        return await db.TimetableVersion.AsNoTracking()
            .Where(v => v.CampusId == campusId && v.SemesterId == semesterId)
            .OrderByDescending(v => v.VersionId)
            .Select(v => new TimetableVersionDto(v.VersionId, v.CampusId, v.Campus.Name, v.SemesterId, v.Semester.Name,
                v.Semester.AcademicYear.Name, v.Status, v.SourceFileName, v.ImportedAt,
                v.ImportedByPerson == null ? null : v.ImportedByPerson.FullName, v.PublishedAt,
                v.DeletedSessionCount, v.CreatedSessionCount, v.TimetableEntry.Count))
            .ToListAsync();
    }

    /// <summary>
    /// Lưới của một phiên bản, chỉ gồm các lớp có trong phiên bản. Bản Nháp (người có quyền sửa) kèm ô xung đột, ô đã khác file import
    /// và danh sách xung đột để Vice Principal sửa ngay trên lưới (BR-12, BR-13).
    /// </summary>
    public async Task<VersionGridDto> GetVersionGridAsync(int versionId)
    {
        var version = await db.TimetableVersion.AsNoTracking().Include(v => v.Campus).Include(v => v.Semester)
            .FirstOrDefaultAsync(v => v.VersionId == versionId) ?? throw ApiException.NotFound("Không tìm thấy phiên bản thời khóa biểu.");
        await scope.EnsureCanReadCampusAsync(version.CampusId);

        var entries = await db.TimetableEntry.AsNoTracking().Where(e => e.VersionId == versionId)
            .Select(e => new
            {
                e.ClassId, e.DayOfWeek, e.PeriodSlotId, e.SubjectId, e.TeacherId,
                SubjectAbbr = e.Subject.Abbreviation, SubjectName = e.Subject.Name,
                TeacherAbbr = e.Teacher.TeacherAbbr, TeacherName = e.Teacher.Staff.FullName,
            }).ToListAsync();

        var classes = await db.TimetableVersionClass.AsNoTracking().Where(vc => vc.VersionId == versionId)
            .OrderBy(vc => vc.Class.GradeLevel).ThenBy(vc => vc.Class.Name)
            .Select(vc => new GridClassDto(vc.ClassId, vc.Class.Name)).ToListAsync();
        var slots = await db.PeriodSlot.AsNoTracking().Where(p => p.IsActive)
            .OrderBy(p => p.SessionOfDay == SessionOfDay.Morning ? 0 : 1).ThenBy(p => p.PeriodNo).ToListAsync();

        var isDraft = version.Status == "Draft";
        IReadOnlyList<TeacherConflictDto> conflicts = [];
        HashSet<(int ClassId, int Day, int SlotId)> conflictCells = [];
        if (isDraft && await scope.CanManageCampusAsync(version.CampusId))
            (conflicts, conflictCells) = await publish.DraftConflictsAsync(versionId);

        var snapshot = isDraft ? DraftSnapshot.Parse(version.ImportSnapshot) : null;
        var original = snapshot?.Select(x => (x.ClassId, x.DayOfWeek, x.PeriodSlotId, x.SubjectId, x.TeacherId)).ToHashSet();

        var byKey = entries.ToDictionary(e => (e.ClassId, (int)e.DayOfWeek, e.PeriodSlotId));
        var specializations = isDraft ? await Specializations.MapAsync(db) : new Dictionary<int, int[]>();
        var rows = new List<GridRowDto>();
        for (var day = 2; day <= 7; day++)
        {
            foreach (var slot in slots)
            {
                var cells = classes.Select(c =>
                {
                    if (!byKey.TryGetValue((c.ClassId, day, slot.PeriodSlotId), out var e)) return null;
                    var edited = original is not null && !original.Contains((e.ClassId, day, e.PeriodSlotId, e.SubjectId, e.TeacherId));
                    return new GridCellDto(e.SubjectId, e.SubjectAbbr, e.SubjectName, e.TeacherId, e.TeacherAbbr ?? "", e.TeacherName,
                        conflictCells.Contains((c.ClassId, day, slot.PeriodSlotId)), edited,
                        isDraft && Specializations.IsOff(specializations, e.TeacherId, e.SubjectId));
                }).ToList();
                rows.Add(new GridRowDto(day, slot.PeriodSlotId, slot.SessionOfDay, slot.PeriodNo, cells));
            }
        }
        return new VersionGridDto(versionId, version.Status, version.Campus.Name, version.Semester.Name, classes, rows, conflicts, snapshot is not null);
    }

    /// <summary>Lịch dạy một ngày của phân hiệu — đọc từ lịch dạy (TeachingSession), nguồn sự thật của thời khóa biểu hiện hành (BR-14).</summary>
    public async Task<DayScheduleDto> GetDayAsync(int campusId, DateOnly date)
    {
        await scope.EnsureCanReadCampusAsync(campusId);
        var year = await db.AcademicYear.AsNoTracking().Where(y => y.StartDate <= date && y.EndDate >= date).FirstOrDefaultAsync()
                   ?? await db.AcademicYear.AsNoTracking().FirstOrDefaultAsync(y => y.IsCurrent);

        var classes = year is null ? [] : await db.Class.AsNoTracking()
            .Where(c => c.CampusId == campusId && c.AcademicYearId == year.AcademicYearId && c.IsActive)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).Select(c => new GridClassDto(c.ClassId, c.Name)).ToListAsync();
        var slots = await db.PeriodSlot.AsNoTracking().Where(p => p.IsActive)
            .OrderBy(p => p.SessionOfDay == SessionOfDay.Morning ? 0 : 1).ThenBy(p => p.PeriodNo).ToListAsync();

        var yearId = year?.AcademicYearId;
        var holidays = await db.Holiday.AsNoTracking()
            .Where(h => h.AcademicYearId == yearId && h.HolidayDate == date && (h.CampusId == null || h.CampusId == campusId))
            .OrderBy(h => h.SessionOfDay == null ? 0 : 1)
            .Select(h => new { Reason = h.Reason ?? "Ngày nghỉ", h.SessionOfDay }).ToListAsync();
        var holiday = holidays.FirstOrDefault()?.Reason;
        // Nghỉ cả ngày (hoặc sáng và chiều đều nghỉ) thì buổi là null; chỉ nghỉ một buổi thì trả buổi đó.
        var fullDay = SchoolCalendarRules.HolidayDates(holidays.Select(h => (date, h.SessionOfDay))).Contains(date);
        var holidaySession = holidays.Count == 0 || fullDay ? null : holidays[0].SessionOfDay;

        var sessions = await db.TeachingSession.AsNoTracking()
            .Where(s => s.Class.CampusId == campusId && s.SessionDate == date)
            .Select(s => new
            {
                s.SessionId, s.ClassId, s.PeriodSlotId, s.StartTime, s.EndTime, s.Status, s.Source, s.SubjectId,
                SubjectName = s.Subject.Name, SubjectAbbr = s.Subject.Abbreviation,
                TeacherName = s.Teacher == null ? null : s.Teacher.Staff.FullName, TeacherAbbr = s.Teacher == null ? null : s.Teacher.TeacherAbbr,
            }).ToListAsync();

        // Ngày đã qua phải hiện giờ đã dạy, không phải giờ hiện tại của khung.
        var times = sessions.GroupBy(x => x.PeriodSlotId).ToDictionary(g => g.Key, g => (g.First().StartTime, g.First().EndTime));
        var rows = slots.Select(slot => new DaySlotRow(slot.PeriodSlotId, slot.SessionOfDay, slot.PeriodNo,
            times.TryGetValue(slot.PeriodSlotId, out var t) ? t.StartTime : slot.StartTime,
            times.ContainsKey(slot.PeriodSlotId) ? times[slot.PeriodSlotId].EndTime : slot.EndTime,
            classes.Select(c =>
            {
                // Một khung có thể có tiết Đã hủy kèm tiết khác: ưu tiên tiết còn hiệu lực.
                var s = sessions.Where(x => x.ClassId == c.ClassId && x.PeriodSlotId == slot.PeriodSlotId)
                    .OrderBy(x => x.Status == "Cancelled" ? 1 : 0).FirstOrDefault();
                return s is null ? null : new SessionCellDto(s.SessionId, s.SubjectId, s.SubjectName, s.SubjectAbbr, s.TeacherName, s.TeacherAbbr, s.Status, s.Source);
            }).ToList())).ToList();

        return new DayScheduleDto(date, holiday, holiday is not null, classes, rows, holidaySession);
    }

    /// <summary>Giáo viên xem lịch dạy của mình: gồm tiết bù và tiết dạy thay; tiết Chờ xử lý và Đã hủy hiện rõ trạng thái, kể cả tiết bị bỏ trống do chính mình khai vắng. Tiết đã có người dạy thay thì không còn hiện.</summary>
    public async Task<List<MySessionDto>> GetMineAsync(DateOnly from, DateOnly to)
    {
        if (to < from) throw ApiException.BadRequest("Ngày kết thúc phải sau ngày bắt đầu.");
        if (to.DayNumber - from.DayNumber > 62) throw ApiException.BadRequest("Chỉ xem tối đa 62 ngày mỗi lần. Chọn khoảng ngắn hơn.");
        return await db.TeachingSession.AsNoTracking()
            // Tiết còn giáo viên là tiết của mình; tiết bị bỏ trống vì mình khai vắng (Chờ xử lý hoặc Đã hủy) vẫn hiện để biết số phận của tiết.
            .Where(s => (s.TeacherId == user.PersonId || (s.TeacherId == null && s.TeacherAbsence != null && s.TeacherAbsence.TeacherId == user.PersonId))
                        && s.SessionDate >= from && s.SessionDate <= to)
            .OrderBy(s => s.SessionDate).ThenBy(s => s.StartTime)
            .Select(s => new MySessionDto(s.SessionId, s.SessionDate, s.PeriodSlotId, s.PeriodSlot.SessionOfDay, s.PeriodSlot.PeriodNo,
                s.StartTime, s.EndTime, s.Class.Name, s.Class.Campus.Name, s.SubjectId, s.Subject.Name, s.Subject.Abbreviation, s.Status, s.Source))
            .ToListAsync();
    }

    /// <summary>Lớp đang hoạt động của phân hiệu trong năm học hiện hành, dùng cho bộ chọn lớp ở màn xem lịch.</summary>
    public async Task<List<GridClassDto>> ListClassesAsync(int campusId)
    {
        await scope.EnsureCanReadCampusAsync(campusId);
        var year = await db.AcademicYear.AsNoTracking().FirstOrDefaultAsync(y => y.IsCurrent);
        if (year is null) return [];
        return await db.Class.AsNoTracking()
            .Where(c => c.CampusId == campusId && c.AcademicYearId == year.AcademicYearId && c.IsActive)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).Select(c => new GridClassDto(c.ClassId, c.Name)).ToListAsync();
    }

    /// <summary>Giáo viên đang hoạt động có phân hiệu chính là phân hiệu này.</summary>
    public async Task<List<TeacherOptionDto>> ListTeachersAsync(int campusId)
    {
        await scope.EnsureCanReadCampusAsync(campusId);
        return await db.StaffProfile.AsNoTracking()
            .Where(t => t.PrimaryCampusId == campusId && t.IsActive && t.TeacherAbbr != null)
            .OrderBy(t => t.Staff.FullName).Select(t => new TeacherOptionDto(t.StaffId, t.Staff.FullName, t.TeacherAbbr)).ToListAsync();
    }

    /// <summary>Lịch dạy của một lớp trong khoảng ngày.</summary>
    public async Task<List<ViewSessionDto>> GetClassSessionsAsync(int classId, DateOnly from, DateOnly to)
    {
        CheckRange(from, to);
        var campusId = await db.Class.AsNoTracking().Where(c => c.ClassId == classId).Select(c => (int?)c.CampusId).FirstOrDefaultAsync()
                       ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        await scope.EnsureCanReadCampusAsync(campusId);
        return await ProjectSessions(db.TeachingSession.AsNoTracking().Where(s => s.ClassId == classId && s.SessionDate >= from && s.SessionDate <= to));
    }

    /// <summary>Lịch dạy của một giáo viên trong khoảng ngày; chỉ gồm các tiết ở phân hiệu người gọi đọc được.</summary>
    public async Task<List<ViewSessionDto>> GetTeacherSessionsAsync(int teacherId, DateOnly from, DateOnly to)
    {
        CheckRange(from, to);
        var query = db.TeachingSession.AsNoTracking().Where(s => s.TeacherId == teacherId && s.SessionDate >= from && s.SessionDate <= to);
        if (user.AccountType == AccountTypes.VicePrincipal)
        {
            var led = await scope.LedCampusIdsAsync();
            query = query.Where(s => led.Contains(s.Class.CampusId));
        }
        return await ProjectSessions(query);
    }

    /// <summary>
    /// Tổ trưởng xem lịch dạy của một giáo viên thuộc tổ mình (theo tổ ghi trong hồ sơ), gồm tiết ở mọi phân hiệu, chỉ đọc.
    /// Cùng phạm vi giáo viên với khai báo vắng (BR-09, BR-16).
    /// </summary>
    public async Task<List<ViewSessionDto>> GetDepartmentTeacherSessionsAsync(int teacherId, DateOnly from, DateOnly to)
    {
        CheckRange(from, to);
        var departments = await scope.HeadDepartmentIdsAsync();
        if (departments.Count == 0) throw ApiException.Forbidden("Chỉ tổ trưởng đang giữ trách nhiệm mới xem được lịch dạy của giáo viên trong tổ.");
        if (!await db.StaffProfile.AnyAsync(t => t.StaffId == teacherId && t.DepartmentId != null && departments.Contains(t.DepartmentId.Value)))
            throw ApiException.Forbidden("Giáo viên này không thuộc tổ bạn đang làm tổ trưởng.");
        return await ProjectSessions(db.TeachingSession.AsNoTracking()
            .Where(s => s.TeacherId == teacherId && s.SessionDate >= from && s.SessionDate <= to));
    }

    /// <summary>Học sinh xem lịch học của mình: các tiết của lớp em có ghi danh hiệu lực vào ngày của tiết (BR-17).</summary>
    public async Task<List<ViewSessionDto>> GetStudentSessionsAsync(DateOnly from, DateOnly to)
    {
        CheckRange(from, to);
        return await ProjectSessions(EnrolledSessions(user.PersonId, from, to));
    }

    /// <summary>Phụ huynh xem lịch học của con được liên kết; con không thuộc phụ huynh này thì bị từ chối.</summary>
    public async Task<List<ViewSessionDto>> GetChildSessionsAsync(int studentId, DateOnly from, DateOnly to)
    {
        CheckRange(from, to);
        if (!await db.ParentStudentLink.AnyAsync(l => l.ParentId == user.PersonId && l.StudentId == studentId))
            throw ApiException.Forbidden("Học sinh này không được liên kết với tài khoản của bạn.");
        return await ProjectSessions(EnrolledSessions(studentId, from, to));
    }

    /// <summary>Lớp của học sinh tại một ngày; học sinh chưa có ghi danh hiệu lực tại ngày đó thì lấy ghi danh gần nhất. Không có ghi danh thì trả null.</summary>
    public async Task<StudentClassDto?> GetStudentClassAsync(int studentId, DateOnly date)
    {
        var rows = db.Enrollment.AsNoTracking().Where(e => e.StudentId == studentId);
        var current = await rows.Where(e => e.StartDate <= date && (e.EndDate == null || e.EndDate >= date))
                          .OrderByDescending(e => e.StartDate).FirstOrDefaultAsync()
                      ?? await rows.OrderByDescending(e => e.StartDate).FirstOrDefaultAsync();
        if (current is null) return null;
        return await db.Class.AsNoTracking().Where(c => c.ClassId == current.ClassId)
            .Select(c => new StudentClassDto(c.Name, c.Campus.Name)).FirstOrDefaultAsync();
    }

    public Task<StudentClassDto?> GetMyClassAsync(DateOnly date) => GetStudentClassAsync(user.PersonId, date);

    public async Task<StudentClassDto?> GetChildClassAsync(int studentId, DateOnly date)
    {
        if (!await db.ParentStudentLink.AnyAsync(l => l.ParentId == user.PersonId && l.StudentId == studentId))
            throw ApiException.Forbidden("Học sinh này không được liên kết với tài khoản của bạn.");
        return await GetStudentClassAsync(studentId, date);
    }

    private IQueryable<Data.Entities.TeachingSession> EnrolledSessions(int studentId, DateOnly from, DateOnly to) =>
        db.TeachingSession.AsNoTracking().Where(s => s.SessionDate >= from && s.SessionDate <= to
            && s.Class.Enrollment.Any(e => e.StudentId == studentId && e.StartDate <= s.SessionDate && (e.EndDate == null || e.EndDate >= s.SessionDate)));

    private static void CheckRange(DateOnly from, DateOnly to)
    {
        if (to < from) throw ApiException.BadRequest("Ngày kết thúc phải sau ngày bắt đầu.");
        if (to.DayNumber - from.DayNumber > 62) throw ApiException.BadRequest("Chỉ xem tối đa 62 ngày mỗi lần. Chọn khoảng ngắn hơn.");
    }

    private static Task<List<ViewSessionDto>> ProjectSessions(IQueryable<Data.Entities.TeachingSession> query) =>
        query.OrderBy(s => s.SessionDate).ThenBy(s => s.StartTime).ThenBy(s => s.Class.Name)
            .Select(s => new ViewSessionDto(s.SessionId, s.SessionDate, s.PeriodSlotId, s.PeriodSlot.SessionOfDay, s.PeriodSlot.PeriodNo,
                s.StartTime, s.EndTime, s.Class.Name, s.Class.Campus.Name, s.SubjectId, s.Subject.Name, s.Subject.Abbreviation,
                s.Teacher == null ? null : s.Teacher.Staff.FullName, s.Status, s.Source))
            .ToListAsync();
}
