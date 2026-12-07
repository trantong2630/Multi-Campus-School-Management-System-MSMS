using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Sch.Services;

namespace MSMS.Api.Modules.Sch.Controllers;

[ApiController, Route("api/sch")]
public class CalendarController(CalendarService service) : ControllerBase
{
    [HttpGet("academic-years"), Authorize(Policy = Policies.StaffOrFamily)]
    public Task<List<AcademicYearDto>> ListYears() => service.ListYearsAsync();

    [HttpPost("academic-years"), Authorize(Policy = Policies.SchoolAdmin)]
    public Task<AcademicYearDto> CreateYear(AcademicYearRequest r) => service.CreateYearAsync(r);

    [HttpPut("academic-years/{id:int}"), Authorize(Policy = Policies.SchoolAdmin)]
    public async Task<IActionResult> UpdateYear(int id, AcademicYearRequest r) { await service.UpdateYearAsync(id, r); return NoContent(); }

    [HttpPut("academic-years/{id:int}/current"), Authorize(Policy = Policies.SchoolAdmin)]
    public async Task<IActionResult> SetCurrent(int id) { await service.SetCurrentYearAsync(id); return NoContent(); }

    [HttpPut("academic-years/{id:int}/semesters"), Authorize(Policy = Policies.SchoolAdmin)]
    public Task<AcademicYearDto> ConfigureSemesters(int id, SemestersRequest r) => service.ConfigureSemestersAsync(id, r);

    // BR-31: thời hạn nhập điểm từng học kỳ (School Admin, nhân viên hành chính).
    [HttpPut("academic-years/{id:int}/semesters/{semesterId:int}/grade-window"), Authorize(Policy = Policies.AcademicCalendarManager)]
    public Task<AcademicYearDto> SetGradeWindow(int id, int semesterId, GradeWindowRequest r) => service.SetGradeWindowAsync(id, semesterId, r);

    [HttpDelete("academic-years/{id:int}"), Authorize(Policy = Policies.SchoolAdmin)]
    public async Task<IActionResult> DeleteYear(int id) { await service.DeleteYearAsync(id); return NoContent(); }

    [HttpGet("holidays"), Authorize(Policy = Policies.StaffOrFamily)]
    public Task<List<HolidayDto>> ListHolidays([FromQuery] int? yearId, [FromQuery] int? campusId) => service.ListHolidaysAsync(yearId, campusId);

    [HttpGet("holidays/impact"), Authorize(Policy = Policies.SchoolAdmin)]
    public Task<HolidayImpactDto> HolidayImpact([FromQuery] int? campusId, [FromQuery] DateOnly? date, [FromQuery] DateOnly? endDate, [FromQuery] string? sessionOfDay)
        => service.HolidayImpactAsync(campusId, date ?? throw ApiException.BadRequest("Chọn ngày cần xem trước."), endDate, sessionOfDay);

    [HttpPost("holidays"), Authorize(Policy = Policies.SchoolAdmin)]
    public Task<HolidayDto> CreateHoliday(HolidayRequest r) => service.CreateHolidayAsync(r);

    // Khai một đợt nghỉ (từ ngày đến ngày), bỏ qua Chủ nhật và ngày đã khai.
    [HttpPost("holidays/range"), Authorize(Policy = Policies.SchoolAdmin)]
    public Task<HolidayRangeResultDto> CreateHolidayRange(HolidayRangeRequest r) => service.CreateHolidayRangeAsync(r);

    // Xóa cả một đợt nghỉ (nhiều ngày) trong một lần lưu.
    [HttpPost("holidays/delete"), Authorize(Policy = Policies.SchoolAdmin)]
    public async Task<IActionResult> DeleteHolidays(HolidayDeleteRequest r) { await service.DeleteHolidaysAsync(r.HolidayIds ?? []); return NoContent(); }

    [HttpDelete("holidays/{id:int}"), Authorize(Policy = Policies.SchoolAdmin)]
    public async Task<IActionResult> DeleteHoliday(int id) { await service.DeleteHolidayAsync(id); return NoContent(); }
}
