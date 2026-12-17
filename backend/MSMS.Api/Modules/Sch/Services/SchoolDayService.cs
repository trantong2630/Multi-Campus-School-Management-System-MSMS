using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;

namespace MSMS.Api.Modules.Sch.Services;

/// <summary>
/// SCH-03 (4.2.20): trả lời "ngày D có phải ngày dạy của phân hiệu P không". Chỉ đọc dữ liệu học kỳ và ngày nghỉ rồi giao cho
/// <see cref="SchoolCalendarRules"/>. Module khác (SCD sinh tiết, thêm tiết bù, khai ngày nghỉ) gọi service này,
/// không tự query học kỳ hay ngày nghỉ.
/// </summary>
public sealed class SchoolDayService(MsmsDbContext db)
{
    /// <summary>
    /// Trạng thái một ngày của phân hiệu. Có <paramref name="sessionOfDay"/> thì xét đúng buổi đó: ngày nghỉ buổi sáng vẫn là ngày học
    /// với buổi chiều. Không có buổi thì chỉ ngày nghỉ trọn ngày mới tính là ngày nghỉ.
    /// </summary>
    public async Task<SchoolDayStatus> StatusAsync(int campusId, DateOnly date, string? sessionOfDay = null)
    {
        var (semesters, holidays) = await LoadAsync(campusId, date, date);
        return SchoolCalendarRules.Classify(date, semesters, SchoolCalendarRules.HolidayDates(holidays, sessionOfDay));
    }

    public async Task<bool> IsSchoolDayAsync(int campusId, DateOnly date) =>
        await StatusAsync(campusId, date) == SchoolDayStatus.SchoolDay;

    /// <summary>Các ngày dạy của phân hiệu trong [from, to], theo thứ tự tăng dần.</summary>
    public async Task<List<DateOnly>> SchoolDaysAsync(int campusId, DateOnly from, DateOnly to)
    {
        if (from > to) return [];
        var (semesters, holidays) = await LoadAsync(campusId, from, to);
        return SchoolCalendarRules.SchoolDays(from, to, semesters, SchoolCalendarRules.HolidayDates(holidays)).ToList();
    }

    private async Task<(List<(DateOnly Start, DateOnly End)> Semesters, List<(DateOnly Date, string? SessionOfDay)> Holidays)> LoadAsync(
        int campusId, DateOnly from, DateOnly to)
    {
        if (!await db.Campus.AnyAsync(c => c.CampusId == campusId))
            throw ApiException.NotFound("Không tìm thấy phân hiệu.");

        var semesters = (await db.Semester.AsNoTracking()
                .Where(s => s.StartDate <= to && s.EndDate >= from)
                .Select(s => new { s.StartDate, s.EndDate }).ToListAsync())
            .Select(s => (s.StartDate, s.EndDate)).ToList();
        var holidays = (await db.Holiday.AsNoTracking()
                .Where(h => (h.CampusId == null || h.CampusId == campusId) && h.HolidayDate >= from && h.HolidayDate <= to)
                .Select(h => new { h.HolidayDate, h.SessionOfDay }).ToListAsync())
            .Select(h => (h.HolidayDate, h.SessionOfDay)).ToList();
        return (semesters, holidays);
    }
}
