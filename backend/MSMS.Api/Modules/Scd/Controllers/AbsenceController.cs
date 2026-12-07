using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MSMS.Api.Common.Auth;
using MSMS.Api.Modules.Scd.Dtos;
using MSMS.Api.Modules.Scd.Services;

namespace MSMS.Api.Modules.Scd.Controllers;

/// <summary>
/// SCD-03: đơn nghỉ của giáo viên và tiết Chờ xử lý (BR-16). Giáo viên gửi và rút đơn của mình (`mine`); Hiệu trưởng duyệt hoặc từ chối (`requests`);
/// tổ trưởng xử lý từng tiết của giáo viên tổ mình (`department`, service kiểm trách nhiệm tổ trưởng nên tầng 1 chỉ cần loại Teacher);
/// Hiệu trưởng, hiệu phó đọc theo phân hiệu, hiệu phó xử lý tiết Chờ xử lý không có tổ trưởng lo.
/// </summary>
[ApiController, Route("api/scd/absences")]
public class AbsenceController(TeacherAbsenceService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = Policies.TimetableReader)]
    public Task<List<AbsenceDto>> List([FromQuery] int campusId) => service.ListAsync(campusId);

    [HttpGet("{id:int}/sessions"), Authorize(Policy = Policies.TimetableReader)]
    public Task<List<AbsenceSessionDto>> Sessions(int id, [FromQuery] int campusId) => service.SessionsAsync(id, campusId);

    [HttpGet("pending"), Authorize(Policy = Policies.TimetableReader)]
    public Task<List<PendingSessionDto>> Pending([FromQuery] int campusId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] int? classId) =>
        service.ListPendingAsync(campusId, from, to, classId);

    [HttpGet("pending/{id:long}/suggestions"), Authorize(Policy = Policies.TimetableManager)]
    public Task<List<TeacherAvailabilityDto>> Suggestions(long id) => service.SuggestionsAsync(id);

    [HttpPost("pending/{id:long}/resolve"), Authorize(Policy = Policies.TimetableManager)]
    public Task<AdjustResultDto> Resolve(long id, ResolvePendingRequest request) => service.ResolveAsync(id, request);

    // ---- Giáo viên: đơn nghỉ của mình
    [HttpGet("mine"), Authorize(Policy = Policies.Teacher)]
    public Task<List<AbsenceDto>> Mine() => service.ListMineAsync();

    [HttpPost("mine"), Authorize(Policy = Policies.Teacher)]
    public Task<AbsenceStateDto> Submit(SubmitLeaveRequest request) => service.SubmitAsync(request);

    [HttpPost("mine/{id:int}/withdraw"), Authorize(Policy = Policies.Teacher)]
    public Task<AbsenceStateDto> Withdraw(int id) => service.WithdrawAsync(id);

    [HttpGet("requests/{id:int}/sessions"), Authorize(Policy = Policies.PrincipalOrTeacher)]
    public Task<List<AbsenceSessionDto>> RequestSessions(int id) => service.SessionsOfRequestAsync(id);

    // ---- Hiệu trưởng duyệt
    [HttpGet("requests"), Authorize(Policy = Policies.Principal)]
    public Task<List<AbsenceDto>> Requests() => service.ListRequestsAsync();

    [HttpPost("requests/{id:int}/approve"), Authorize(Policy = Policies.Principal)]
    public Task<AbsenceStateDto> Approve(int id) => service.ApproveAsync(id);

    [HttpPost("requests/{id:int}/reject"), Authorize(Policy = Policies.Principal)]
    public Task<AbsenceStateDto> Reject(int id, RejectLeaveRequest request) => service.RejectAsync(id, request);

    // ---- Tổ trưởng
    [HttpGet("department/teachers"), Authorize(Policy = Policies.Teacher)]
    public Task<List<TeacherOptionDto>> DepartmentTeachers() => service.DepartmentTeachersAsync();

    [HttpGet("department"), Authorize(Policy = Policies.Teacher)]
    public Task<List<AbsenceDto>> DepartmentList() => service.ListForDepartmentAsync();

    [HttpGet("department/{id:int}/sessions"), Authorize(Policy = Policies.Teacher)]
    public Task<List<AbsenceSessionDto>> DepartmentSessions(int id) => service.SessionsForDepartmentAsync(id);

    [HttpGet("department/pending"), Authorize(Policy = Policies.Teacher)]
    public Task<List<PendingSessionDto>> DepartmentPending() => service.ListPendingForDepartmentAsync();

    [HttpGet("department/pending/{id:long}/suggestions"), Authorize(Policy = Policies.Teacher)]
    public Task<List<TeacherAvailabilityDto>> DepartmentSuggestions(long id) => service.DepartmentSuggestionsAsync(id);

    [HttpPost("department/pending/{id:long}/resolve"), Authorize(Policy = Policies.Teacher)]
    public Task<AdjustResultDto> DepartmentResolve(long id, ResolvePendingRequest request) => service.ResolveForDepartmentAsync(id, request);
}
