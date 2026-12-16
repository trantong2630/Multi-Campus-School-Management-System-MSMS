using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;

namespace MSMS.Api.Modules.Sch.Services;

/// <summary>SCH-03: năm học, hai học kỳ, ngày nghỉ.</summary>
public sealed class CalendarService(MsmsDbContext db, CurrentUser user, IClock clock, AuditWriter audit, NotificationSender notifier)
{
    // ---- Năm học ----
    public async Task<List<AcademicYearDto>> ListYearsAsync()
    {
        var years = await db.AcademicYear.AsNoTracking().Include(y => y.Semester)
            .OrderByDescending(y => y.StartDate).ToListAsync();
        return years.Select(ToDto).ToList();
    }

    public async Task<AcademicYearDto> CreateYearAsync(AcademicYearRequest r)
    {
        var name = Guard.Required(r.Name, "Tên năm học", 20);
        if (r.EndDate <= r.StartDate) throw ApiException.BadRequest("Ngày kết thúc phải sau ngày bắt đầu năm học.");
        if (r.EndDate > r.StartDate.AddMonths(13)) throw ApiException.BadRequest("Năm học dài tối đa 13 tháng. Kiểm tra lại ngày bắt đầu và ngày kết thúc.");
        if (await db.AcademicYear.AnyAsync(y => y.Name == name))
            throw ApiException.BadRequest($"Năm học \"{name}\" đã có. Chọn tên khác.");
        await EnsureNoOverlapAsync(r.StartDate, r.EndDate, exceptYearId: null);

        var year = new AcademicYear { Name = name, StartDate = r.StartDate, EndDate = r.EndDate, IsCurrent = false };
        // Năm học đầu tiên tự thành hiện hành để các màn hình vận hành có năm mặc định.
        if (!await db.AcademicYear.AnyAsync()) year.IsCurrent = true;
        db.AcademicYear.Add(year);
        await db.SaveChangesAsync();
        return ToDto(year);
    }

    public async Task UpdateYearAsync(int id, AcademicYearRequest r)
    {
        var year = await db.AcademicYear.Include(y => y.Semester).FirstOrDefaultAsync(y => y.AcademicYearId == id)
            ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        var name = Guard.Required(r.Name, "Tên năm học", 20);
        if (r.EndDate <= r.StartDate) throw ApiException.BadRequest("Ngày kết thúc phải sau ngày bắt đầu năm học.");
        if (r.EndDate > r.StartDate.AddMonths(13)) throw ApiException.BadRequest("Năm học dài tối đa 13 tháng. Kiểm tra lại ngày bắt đầu và ngày kết thúc.");
        if (await db.AcademicYear.AnyAsync(y => y.AcademicYearId != id && y.Name == name))
            throw ApiException.BadRequest($"Năm học \"{name}\" đã có. Chọn tên khác.");
        await EnsureNoOverlapAsync(r.StartDate, r.EndDate, exceptYearId: id);
        var strayHolidays = await db.Holiday.AsNoTracking()
            .Where(h => h.AcademicYearId == id && (h.HolidayDate < r.StartDate || h.HolidayDate > r.EndDate))
            .OrderBy(h => h.HolidayDate).Select(h => h.HolidayDate).ToListAsync();
        if (strayHolidays.Count > 0)
            throw ApiException.BadRequest(
                $"Có {strayHolidays.Count} ngày nghỉ đã khai nằm ngoài khoảng năm học mới (sớm nhất {strayHolidays[0]:dd/MM/yyyy}). Xóa các ngày nghỉ đó trước hoặc chọn khoảng rộng hơn.");
        foreach (var s in year.Semester)
        {
            if (s.StartDate < r.StartDate || s.EndDate > r.EndDate)
                throw ApiException.BadRequest($"{s.Name} đang nằm ngoài khoảng năm học mới. Sửa học kỳ trước hoặc chọn khoảng rộng hơn.");
        }
        // Bản chủ nhiệm kết thúc đúng ngày cuối năm học (đặt sẵn lúc gán, BR-09) đi theo ngày cuối năm mới; bản đã kết thúc sớm giữ nguyên.
        if (r.EndDate != year.EndDate)
        {
            var oldEnd = year.EndDate;
            var homerooms = await db.HomeroomAssignment.Where(h => h.Class.AcademicYearId == id && h.EndDate == oldEnd).ToListAsync();
            var late = homerooms.FirstOrDefault(h => h.StartDate > r.EndDate);
            if (late is not null)
                throw ApiException.BadRequest(
                    $"Có chủ nhiệm được hẹn bắt đầu ngày {late.StartDate:dd/MM/yyyy}, sau ngày kết thúc năm học mới. Hủy lịch hẹn đó trước hoặc chọn ngày kết thúc muộn hơn.");
            foreach (var h in homerooms) h.EndDate = r.EndDate;
        }
        // Dời ngày khai giảng của năm chưa bắt đầu: ghi danh đặt đúng ngày khai giảng cũ (hoặc rơi ra trước ngày mới) đi theo ngày mới,
        // nếu không thì danh sách lớp trống cho tới ngày cũ. Em được hẹn vào muộn hơn thì giữ nguyên.
        if (r.StartDate != year.StartDate && clock.Today < year.StartDate)
        {
            var oldStart = year.StartDate;
            var moving = await db.Enrollment.Where(e => e.Class.AcademicYearId == id && (e.StartDate == oldStart || e.StartDate < r.StartDate)).ToListAsync();
            if (moving.Any(e => e.EndDate < r.StartDate))
                throw ApiException.BadRequest(
                    "Có lịch chuyển lớp kết thúc trước ngày bắt đầu mới. Hủy lịch chuyển lớp đó ở màn Xếp lớp, hoặc chọn ngày bắt đầu sớm hơn.");
            foreach (var e in moving) e.StartDate = r.StartDate;
        }
        year.Name = name;
        year.StartDate = r.StartDate;
        year.EndDate = r.EndDate;
        await db.SaveChangesAsync();
    }

    /// <summary>Hai năm học không được chồng khoảng thời gian: ghi danh, lớp và thời khóa biểu đều gắn theo năm học.</summary>
    private async Task EnsureNoOverlapAsync(DateOnly start, DateOnly end, int? exceptYearId)
    {
        var clash = await db.AcademicYear.AsNoTracking()
            .Where(y => y.AcademicYearId != exceptYearId && y.StartDate <= end && start <= y.EndDate)
            .OrderBy(y => y.StartDate).FirstOrDefaultAsync();
        if (clash is not null)
            throw ApiException.BadRequest(
                $"Khoảng thời gian này chồng với năm học {clash.Name} ({clash.StartDate:dd/MM/yyyy} – {clash.EndDate:dd/MM/yyyy}). " +
                "Chọn ngày bắt đầu sau ngày kết thúc của năm học đó, hoặc sửa lại năm học kia trước.");
    }

    /// <summary>Đúng một năm học hiện hành tại một thời điểm (BR-08).</summary>
    public async Task SetCurrentYearAsync(int id)
    {
        var years = await db.AcademicYear.ToListAsync();
        if (years.All(y => y.AcademicYearId != id)) throw ApiException.NotFound("Không tìm thấy năm học.");
        // Năm đang diễn ra và đã có tiết học thì chưa đổi được: các màn hình vận hành lọc theo năm hiện hành nên sẽ mất lớp, mất học sinh.
        // Đặt nhầm một năm trống hoặc năm đã kết thúc thì vẫn đổi lại được.
        var current = years.FirstOrDefault(y => y.IsCurrent);
        if (current is not null && current.AcademicYearId != id && clock.Today <= current.EndDate
            && await db.TeachingSession.AnyAsync(s => s.Class.AcademicYearId == current.AcademicYearId))
            throw ApiException.BadRequest(
                $"Năm học {current.Name} đang diễn ra nên chưa đổi năm học hiện hành được. Đổi sau ngày {current.EndDate:dd/MM/yyyy}.");
        foreach (var y in years) y.IsCurrent = y.AcademicYearId == id;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Xóa năm học nhập nhầm. Chỉ xóa được khi chưa có lớp, ngày nghỉ hay thời khóa biểu nào gắn vào; hai học kỳ đã khai xóa theo.
    /// Năm học đã có dữ liệu tham chiếu thì giữ nguyên, không có cách ngừng hoạt động nên phải xử lý dữ liệu đó trước (BR-07).
    /// </summary>
    public async Task DeleteYearAsync(int id)
    {
        var year = await db.AcademicYear.Include(y => y.Semester).FirstOrDefaultAsync(y => y.AcademicYearId == id)
            ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        if (year.IsCurrent && await db.AcademicYear.AnyAsync(y => y.AcademicYearId != id))
            throw ApiException.BadRequest($"{year.Name} đang là năm học hiện hành. Đặt năm học khác làm hiện hành trước rồi mới xóa.");

        var semesterIds = year.Semester.Select(s => s.SemesterId).ToList();
        var classes = await db.Class.CountAsync(c => c.AcademicYearId == id);
        var holidays = await db.Holiday.CountAsync(h => h.AcademicYearId == id);
        var timetables = await db.TimetableVersion.CountAsync(v => semesterIds.Contains(v.SemesterId));
        if (classes + holidays + timetables > 0)
        {
            var used = new List<string>();
            if (classes > 0) used.Add($"{classes} lớp");
            if (holidays > 0) used.Add($"{holidays} ngày nghỉ");
            if (timetables > 0) used.Add($"{timetables} bản thời khóa biểu");
            throw ApiException.BadRequest(
                $"Năm học {year.Name} đã có {string.Join(", ", used)} nên không xóa được. Nếu chỉ nhập sai ngày hoặc tên thì dùng Sửa năm học.");
        }

        db.Semester.RemoveRange(year.Semester);
        db.AcademicYear.Remove(year);
        await db.SaveChangesAsync();
    }

    // ---- Học kỳ ----
    /// <summary>Mỗi năm đúng hai học kỳ, nằm trong năm học, không chồng nhau, kỳ 1 trước kỳ 2 (BR-08).</summary>
    public async Task<AcademicYearDto> ConfigureSemestersAsync(int yearId, SemestersRequest r)
    {
        var year = await db.AcademicYear.Include(y => y.Semester).FirstOrDefaultAsync(y => y.AcademicYearId == yearId)
            ?? throw ApiException.NotFound("Không tìm thấy năm học.");

        foreach (var (no, range) in new[] { (1, r.Semester1), (2, r.Semester2) })
        {
            if (range.EndDate <= range.StartDate)
                throw ApiException.BadRequest($"Học kỳ {no}: ngày kết thúc phải sau ngày bắt đầu.");
            var latestEnd = SemesterRules.LatestEnd(no, year.EndDate);   // mốc muộn nhất nằm ở một chỗ duy nhất (SemesterRules)
            if (range.EndDate > latestEnd && range.EndDate <= year.EndDate)
                throw ApiException.BadRequest($"Học kỳ {no} phải kết thúc muộn nhất ngày {latestEnd:dd/MM/yyyy}. Chọn ngày kết thúc sớm hơn.");
            if (range.StartDate < year.StartDate || range.EndDate > year.EndDate)
                throw ApiException.BadRequest(
                    $"Học kỳ {no} phải nằm trong năm học {year.Name} ({year.StartDate:dd/MM/yyyy} – {year.EndDate:dd/MM/yyyy}).");
        }
        if (r.Semester1.EndDate >= r.Semester2.StartDate)
            throw ApiException.BadRequest("Học kỳ 1 phải kết thúc trước ngày bắt đầu học kỳ 2, hai học kỳ không được chồng nhau.");

        // Khoảng ngày mới không được bỏ tiết học của học kỳ ra ngoài: điểm danh vẫn gắn với tiết và hạn nhập điểm mặc định theo ngày học kỳ.
        foreach (var (no, range) in new[] { (1, r.Semester1), (2, r.Semester2) })
        {
            var old = year.Semester.FirstOrDefault(s => s.SemesterNo == no);
            if (old is null) continue;
            var lost = await db.TeachingSession.CountAsync(s => s.Class.AcademicYearId == yearId && s.Status != "Cancelled"
                && s.SessionDate >= old.StartDate && s.SessionDate <= old.EndDate
                && (s.SessionDate < range.StartDate || s.SessionDate > range.EndDate));
            if (lost > 0)
                throw ApiException.BadRequest(
                    $"Học kỳ {no}: còn {lost} tiết học nằm ngoài khoảng ngày mới. Chọn khoảng ngày bao trùm các tiết đó.");
        }

        Upsert(year, 1, r.Semester1);
        Upsert(year, 2, r.Semester2);
        await db.SaveChangesAsync();
        return ToDto(year);
    }

    private void Upsert(AcademicYear year, byte no, SemesterRange range)
    {
        var sem = year.Semester.FirstOrDefault(s => s.SemesterNo == no);
        if (sem is null)
        {
            sem = new Semester { AcademicYearId = year.AcademicYearId, SemesterNo = no, Name = $"Học kỳ {no}" };
            year.Semester.Add(sem);
        }
        sem.StartDate = range.StartDate;
        sem.EndDate = range.EndDate;
    }

    // ---- Ngày nghỉ ----
    public async Task<List<HolidayDto>> ListHolidaysAsync(int? yearId, int? campusId) =>
        await db.Holiday.AsNoTracking()
            .Where(h => (yearId == null || h.AcademicYearId == yearId)
                        && (campusId == null || h.CampusId == campusId || h.CampusId == null))
            .OrderBy(h => h.HolidayDate)
            .Select(h => new HolidayDto(h.HolidayId, h.AcademicYearId, h.CampusId, h.Campus == null ? null : h.Campus.Name,
                h.HolidayDate, h.Reason, 0, h.SessionOfDay))
            .ToListAsync();

    /// <summary>Buổi nghỉ gửi lên: trống = cả ngày (null), hoặc Morning / Afternoon như khung giờ tiết.</summary>
    private static string? NormalizeSession(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim() switch
    {
        SessionOfDay.Morning => SessionOfDay.Morning,
        SessionOfDay.Afternoon => SessionOfDay.Afternoon,
        _ => throw ApiException.BadRequest("Buổi nghỉ phải là Cả ngày, Sáng hoặc Chiều."),
    };

    /// <summary>"buổi sáng" / "buổi chiều" để ghi vào thông báo; cả ngày thì null.</summary>
    private static string? SessionText(string? session) => session is null ? null : $"buổi {SessionOfDay.Label(session).ToLowerInvariant()}";

    public async Task<HolidayDto> CreateHolidayAsync(HolidayRequest r)
    {
        var session = NormalizeSession(r.SessionOfDay);
        var year = await db.AcademicYear.FindAsync(r.AcademicYearId) ?? throw ApiException.BadRequest("Chọn năm học cho ngày nghỉ.");
        if (r.HolidayDate < year.StartDate || r.HolidayDate > year.EndDate)
            throw ApiException.BadRequest($"Ngày nghỉ phải nằm trong năm học {year.Name}.");
        string? campusName = null;
        if (r.CampusId is { } cid)
        {
            var campus = await db.Campus.FindAsync(cid) ?? throw ApiException.BadRequest("Phân hiệu không tồn tại.");
            campusName = campus.Name;
        }
        if (await db.Holiday.AnyAsync(h => h.AcademicYearId == r.AcademicYearId && h.HolidayDate == r.HolidayDate && h.CampusId == r.CampusId))
            throw ApiException.BadRequest("Ngày này đã khai là ngày nghỉ cho phạm vi đã chọn.");

        var holiday = new Holiday
        {
            AcademicYearId = r.AcademicYearId, CampusId = r.CampusId, HolidayDate = r.HolidayDate,
            Reason = Guard.Optional(r.Reason, "Lý do", 255), SessionOfDay = session,
            CreatedByPersonId = user.PersonId, CreatedAt = clock.Now,
        };
        db.Holiday.Add(holiday);
        // Khai ngày nghỉ hủy luôn các tiết chưa khóa trong ngày (hoặc trong buổi) đó, cùng một lần lưu với ngày nghỉ (BR-08).
        var cancelled = await CancelSessionsOnAsync(holiday.CampusId, [holiday.HolidayDate], holiday.Reason, session);
        await db.SaveChangesAsync();
        return new HolidayDto(holiday.HolidayId, holiday.AcademicYearId, holiday.CampusId, campusName, holiday.HolidayDate, holiday.Reason, cancelled, session);
    }

    /// <summary>Một đợt nghỉ dài nhất bao nhiêu ngày lịch (nghỉ Tết thường 7–10 ngày).</summary>
    public const int MaxHolidayRangeDays = 31;

    /// <summary>Xóa một lần tối đa bao nhiêu ngày. Lớn hơn MaxHolidayRangeDays vì danh sách gộp các đợt liền nhau cùng lý do thành một dòng.</summary>
    public const int MaxHolidayDeleteBatch = 366;

    /// <summary>
    /// Khai một đợt nghỉ từ ngày đến ngày (nghỉ Tết, nghỉ lễ dài). Mỗi ngày vẫn lưu một dòng Holiday nên mọi nơi đọc ngày nghỉ giữ nguyên.
    /// Bỏ qua Chủ nhật và ngày đã khai cho cùng phạm vi. Có thể chỉ nghỉ một buổi (sáng hoặc chiều): chỉ tiết của buổi đó bị hủy.
    /// Ngày đã khai nghỉ một buổi mà nay khai buổi còn lại hoặc cả ngày thì thành nghỉ cả ngày (mỗi ngày, mỗi phạm vi vẫn một dòng).
    /// Hủy tiết và lưu trong một lần SaveChanges: lưu hết hoặc không lưu gì (BR-08).
    /// </summary>
    public async Task<HolidayRangeResultDto> CreateHolidayRangeAsync(HolidayRangeRequest r)
    {
        var session = NormalizeSession(r.SessionOfDay);
        if (r.EndDate < r.StartDate) throw ApiException.BadRequest("Ngày kết thúc phải bằng hoặc sau ngày bắt đầu.");
        var year = await db.AcademicYear.FindAsync(r.AcademicYearId) ?? throw ApiException.BadRequest("Chọn năm học cho ngày nghỉ.");
        if (r.StartDate < year.StartDate || r.EndDate > year.EndDate)
            throw ApiException.BadRequest($"Ngày nghỉ phải nằm trong năm học {year.Name}.");
        var days = r.EndDate.DayNumber - r.StartDate.DayNumber + 1;
        if (days > MaxHolidayRangeDays)
            throw ApiException.BadRequest($"Một đợt nghỉ dài tối đa {MaxHolidayRangeDays} ngày. Chia thành nhiều đợt.");
        if (r.CampusId is { } cid && await db.Campus.FindAsync(cid) is null) throw ApiException.BadRequest("Phân hiệu không tồn tại.");
        var reason = Guard.Optional(r.Reason, "Lý do", 255);

        var existing = await db.Holiday
            .Where(h => h.AcademicYearId == r.AcademicYearId && h.CampusId == r.CampusId && h.HolidayDate >= r.StartDate && h.HolidayDate <= r.EndDate)
            .ToDictionaryAsync(h => h.HolidayDate);
        var all = Enumerable.Range(0, days).Select(r.StartDate.AddDays).ToList();
        var sundays = all.Count(d => !SchoolCalendarRules.IsTeachingWeekday(d));
        var dates = all.Where(d => SchoolCalendarRules.IsTeachingWeekday(d) && !existing.ContainsKey(d)).ToList();
        // Đã nghỉ sáng mà khai thêm chiều (hoặc cả ngày) thì nâng dòng cũ thành nghỉ cả ngày; trùng buổi hoặc đã nghỉ cả ngày thì bỏ qua.
        var extended = existing.Values.Where(h => h.SessionOfDay is not null && h.SessionOfDay != session).ToList();
        if (dates.Count == 0 && extended.Count == 0)
            throw ApiException.BadRequest(days == 1 && existing.Count == 1
                ? "Ngày này đã khai là ngày nghỉ cho phạm vi đã chọn."
                : "Các ngày đã chọn đều là Chủ nhật hoặc đã khai là ngày nghỉ cho phạm vi đã chọn.");

        foreach (var d in dates)
            db.Holiday.Add(new Holiday
            {
                AcademicYearId = r.AcademicYearId, CampusId = r.CampusId, HolidayDate = d, Reason = reason, SessionOfDay = session,
                CreatedByPersonId = user.PersonId, CreatedAt = clock.Now,
            });
        foreach (var h in extended) h.SessionOfDay = null;
        // Ngày được nâng lên cả ngày chỉ còn tiết của buổi vừa khai (buổi cũ đã hủy từ lần trước) nên hủy theo đúng buổi vừa khai.
        var cancelled = await CancelSessionsOnAsync(r.CampusId, [.. dates, .. extended.Select(h => h.HolidayDate)], reason, session);
        await db.SaveChangesAsync();
        return new HolidayRangeResultDto(dates.Count, existing.Count - extended.Count, sundays, cancelled, extended.Count);
    }

    /// <summary>Số tiết sẽ bị hủy nếu khai ngày nghỉ (hoặc đợt nghỉ tới <paramref name="endDate"/>), để màn hình cảnh báo trước khi lưu.</summary>
    public async Task<HolidayImpactDto> HolidayImpactAsync(int? campusId, DateOnly date, DateOnly? endDate = null, string? sessionOfDay = null)
    {
        var session = NormalizeSession(sessionOfDay);
        var to = endDate is { } e && e > date ? e : date;
        if (to.DayNumber - date.DayNumber + 1 > MaxHolidayRangeDays)
            throw ApiException.BadRequest($"Một đợt nghỉ dài tối đa {MaxHolidayRangeDays} ngày. Chia thành nhiều đợt.");
        return new(await UnlockedSessionsOn(campusId, date, to, session).CountAsync());
    }

    /// <summary>
    /// Tiết Đã xếp lịch hoặc Chờ xử lý trong khoảng ngày, chưa bị khóa (mục 6.2: chưa kết thúc, chưa có điểm danh), thuộc cả trường hoặc một phân hiệu;
    /// có <paramref name="session"/> thì chỉ tiết của buổi đó.
    /// </summary>
    private IQueryable<TeachingSession> UnlockedSessionsOn(int? campusId, DateOnly from, DateOnly to, string? session = null) =>
        db.TeachingSession
            .Where(s => s.SessionDate >= from && s.SessionDate <= to && (campusId == null || s.Class.CampusId == campusId))
            .Where(s => session == null || s.PeriodSlot.SessionOfDay == session)
            .Where(s => s.Status == "Scheduled" || s.Status == "Pending")
            .Where(SessionLockRules.NotEnded(clock))
            .Where(s => !s.AttendanceRecord.Any());

    /// <summary>
    /// Hủy các tiết chưa khóa rơi vào các ngày nghỉ vừa khai (nguồn Chỉnh tay), báo giáo viên và học sinh của lớp một lần cho cả đợt, ghi một bản Audit.
    /// Chỉ thêm vào context, người gọi lưu cùng ngày nghỉ. Tiết đã khóa không bị đụng tới.
    /// </summary>
    private async Task<int> CancelSessionsOnAsync(int? campusId, IReadOnlyList<DateOnly> dates, string? reason, string? sessionOfDay = null)
    {
        var first = dates.Min();
        var last = dates.Max();
        var sessions = (await UnlockedSessionsOn(campusId, first, last, sessionOfDay).ToListAsync())
            .Where(s => dates.Contains(s.SessionDate)).ToList();
        if (sessions.Count == 0) return 0;

        var half = SessionText(sessionOfDay);
        var kind = half is null ? "Ngày nghỉ" : $"Nghỉ {half}";
        var why = string.IsNullOrWhiteSpace(reason) ? kind : $"{kind}: {reason}";
        foreach (var s in sessions)
        {
            s.Status = "Cancelled";
            s.Source = "Manual";
            s.UpdatedByPersonId = user.PersonId;
            s.UpdatedAt = clock.Now;
            s.ChangeNote = why.Length > 255 ? why[..255] : why;
        }

        var title = "Tiết đã hủy vì ngày nghỉ";
        var note = string.IsNullOrWhiteSpace(reason) ? "" : $" ({reason})";
        string Body(int n) => (first == last, half) switch
        {
            (true, null) => $"{first:dd/MM/yyyy} là ngày nghỉ{note}; {n} tiết trong ngày đã hủy.",
            (true, _) => $"{first:dd/MM/yyyy} nghỉ {half}{note}; {n} tiết {half} đã hủy.",
            (false, null) => $"Từ {first:dd/MM/yyyy} đến {last:dd/MM/yyyy} là đợt nghỉ{note}; {n} tiết trong đợt đã hủy.",
            _ => $"Từ {first:dd/MM/yyyy} đến {last:dd/MM/yyyy} nghỉ {half}{note}; {n} tiết {half} trong đợt đã hủy.",
        };
        foreach (var byClass in sessions.GroupBy(s => s.ClassId))
        {
            var studentIds = await db.Enrollment.AsNoTracking()
                .Where(e => e.ClassId == byClass.Key && e.StartDate <= last && (e.EndDate == null || e.EndDate >= first))
                .Select(e => e.StudentId).Distinct().ToListAsync();
            notifier.Add(studentIds, NotificationTypes.ScheduleChanged, title, Body(byClass.Count()), "TeachingSession", byClass.First().SessionId);
        }
        foreach (var byTeacher in sessions.Where(s => s.TeacherId != null).GroupBy(s => s.TeacherId!.Value))
            notifier.Add([byTeacher.Key], NotificationTypes.ScheduleChanged, title, Body(byTeacher.Count()), "TeachingSession", byTeacher.First().SessionId);

        if (first == last)
            audit.AddLong(AuditCategories.ScheduleAdjust, AuditActions.CancelSessionsForHoliday, sessions.Select(s => s.SessionId),
                ("Ngày", first), ("Buổi", half ?? "cả ngày"), ("Số tiết hủy", sessions.Count), ("Phân hiệu", campusId));
        else
            audit.AddLong(AuditCategories.ScheduleAdjust, AuditActions.CancelSessionsForHoliday, sessions.Select(s => s.SessionId),
                ("Từ ngày", first), ("Đến ngày", last), ("Buổi", half ?? "cả ngày"), ("Số tiết hủy", sessions.Count), ("Phân hiệu", campusId));
        return sessions.Count;
    }

    /// <summary>Xóa ngày nghỉ KHÔNG khôi phục tiết đã bị hủy trước đó; muốn dạy lại thì thêm tiết bù (BR-15).</summary>
    public async Task DeleteHolidayAsync(int id)
    {
        var holiday = await db.Holiday.FindAsync(id) ?? throw ApiException.NotFound("Không tìm thấy ngày nghỉ.");
        db.Holiday.Remove(holiday);
        await db.SaveChangesAsync();
    }

    /// <summary>Xóa cả một đợt nghỉ trong một lần lưu: thiếu một ngày nào (đã bị người khác xóa) thì không xóa gì. Không khôi phục tiết (BR-15).</summary>
    public async Task<int> DeleteHolidaysAsync(IReadOnlyCollection<int> ids)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0) throw ApiException.BadRequest("Chọn ít nhất một ngày nghỉ để xóa.");
        if (wanted.Count > MaxHolidayDeleteBatch) throw ApiException.BadRequest($"Mỗi lần xóa tối đa {MaxHolidayDeleteBatch} ngày nghỉ.");
        var holidays = await db.Holiday.Where(h => wanted.Contains(h.HolidayId)).ToListAsync();
        if (holidays.Count != wanted.Count)
            throw ApiException.NotFound("Một số ngày nghỉ không còn. Tải lại danh sách rồi thử lại.");
        db.Holiday.RemoveRange(holidays);
        await db.SaveChangesAsync();
        return holidays.Count;
    }

    private static AcademicYearDto ToDto(AcademicYear y) => new(
        y.AcademicYearId, y.Name, y.StartDate, y.EndDate, y.IsCurrent,
        y.Semester.OrderBy(s => s.SemesterNo)
            .Select(s => new SemesterDto(s.SemesterId, s.SemesterNo, s.Name, s.StartDate, s.EndDate, s.GradeEntryFrom, s.GradeEntryUntil)).ToList(),
        SemesterRules.LatestEnd(1, y.EndDate), SemesterRules.LatestEnd(2, y.EndDate), y.ResultsApprovedAt);

    /// <summary>
    /// Thời hạn nhập điểm của một học kỳ (BR-31), Hiệu trưởng đặt ở màn Thời hạn nhập điểm.
    /// Ngoài thời hạn thì sổ điểm khóa; Hiệu trưởng mở lại từng sổ khi cần. Để trống cả hai ngày là theo đúng ngày đầu, ngày cuối học kỳ.
    /// </summary>
    public async Task<AcademicYearDto> SetGradeWindowAsync(int yearId, int semesterId, GradeWindowRequest r)
    {
        var semester = await db.Semester.Include(s => s.AcademicYear).FirstOrDefaultAsync(s => s.SemesterId == semesterId && s.AcademicYearId == yearId)
            ?? throw ApiException.NotFound("Không tìm thấy học kỳ.");
        if (semester.AcademicYear.ResultsApprovedAt is not null)
            throw ApiException.BadRequest($"Năm học {semester.AcademicYear.Name} đã duyệt kết quả nên không đổi thời hạn nhập điểm được.");
        if ((r.From is null) != (r.Until is null)) throw ApiException.BadRequest("Nhập đủ ngày bắt đầu và ngày kết thúc, hoặc để trống cả hai.");
        if (r.From is { } from && r.Until is { } until)
        {
            if (until < from) throw ApiException.BadRequest("Ngày kết thúc nhập điểm phải từ ngày bắt đầu trở đi.");
            if (from < semester.StartDate) throw ApiException.BadRequest($"Thời hạn nhập điểm bắt đầu từ ngày đầu {semester.Name} ({semester.StartDate:dd/MM/yyyy}) trở đi.");
            var latest = semester.EndDate.AddDays(30);
            if (until > latest) throw ApiException.BadRequest($"Thời hạn nhập điểm kết thúc muộn nhất 30 ngày sau ngày cuối {semester.Name} ({latest:dd/MM/yyyy}).");
        }
        semester.GradeEntryFrom = r.From;
        semester.GradeEntryUntil = r.Until;
        await db.SaveChangesAsync();
        var year = await db.AcademicYear.AsNoTracking().Include(y => y.Semester).FirstAsync(y => y.AcademicYearId == yearId);
        return ToDto(year);
    }
}
