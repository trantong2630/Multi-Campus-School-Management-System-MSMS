using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MSMS.Api.Common.Auth;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Sch.Services;

namespace MSMS.Api.Modules.Sch.Controllers;

/// <summary>
/// SCH-05: danh sách lớp và xếp lớp. Xếp lớp, chuyển lớp, rời lớp do hiệu phó phân hiệu làm (service chặn phân hiệu khác);
/// học sinh mới chưa có lớp nằm ở danh sách chờ xếp lớp theo khối và phân hiệu.
/// </summary>
[ApiController, Route("api/sch")]
public class EnrollmentsController(EnrollmentService service) : ControllerBase
{
    [HttpGet("classes/{classId:int}/roster"), Authorize(Policy = Policies.Staff)]
    public Task<RosterDto> Roster(int classId, [FromQuery] DateOnly? date) => service.GetRosterAsync(classId, date);

    [HttpGet("enrollments/candidates"), Authorize(Policy = Policies.ClassPlacementManager)]
    public Task<List<StudentCandidateDto>> Candidates([FromQuery] int yearId, [FromQuery] string? search, [FromQuery] int? limit,
        [FromQuery] byte? gradeLevel, [FromQuery] int? campusId, [FromQuery] DateOnly? date)
        => service.FindCandidatesAsync(yearId, search, limit ?? 30, gradeLevel, campusId, date);

    [HttpGet("enrollments/waiting-counts"), Authorize(Policy = Policies.ClassPlacementManager)]
    public Task<List<WaitingCountDto>> WaitingCounts([FromQuery] int yearId) => service.WaitingCountsAsync(yearId);

    [HttpGet("enrollments/placement-board"), Authorize(Policy = Policies.ClassPlacementManager)]
    public Task<PlacementBoardDto> Board([FromQuery] int yearId, [FromQuery] int campusId, [FromQuery] byte gradeLevel)
        => service.BoardAsync(yearId, campusId, gradeLevel);

    [HttpPost("enrollments/auto-plan"), Authorize(Policy = Policies.ClassPlacementManager)]
    public Task<List<PlacementClassDto>> AutoPlan(AutoPlacementRequest r) => service.AutoPlanAsync(r);

    [HttpPost("enrollments/apply-plan"), Authorize(Policy = Policies.ClassPlacementManager)]
    public Task<int> ApplyPlan(PlacementApplyRequest r) => service.ApplyPlacementAsync(r);

    [HttpPost("classes/{classId:int}/enrollments/bulk"), Authorize(Policy = Policies.ClassPlacementManager)]
    public async Task<IActionResult> EnrollMany(int classId, EnrollManyRequest r) { await service.EnrollManyAsync(classId, r); return NoContent(); }

    [HttpPost("enrollments/transfer-bulk"), Authorize(Policy = Policies.ClassPlacementManager)]
    public async Task<IActionResult> TransferMany(TransferManyRequest r) { await service.TransferManyAsync(r); return NoContent(); }

    [HttpPost("enrollments/close-bulk"), Authorize(Policy = Policies.ClassPlacementManager)]
    public async Task<IActionResult> CloseMany(CloseManyRequest r) { await service.CloseManyAsync(r); return NoContent(); }

    [HttpPost("classes/{classId:int}/enrollments"), Authorize(Policy = Policies.ClassPlacementManager)]
    public async Task<IActionResult> Enroll(int classId, EnrollRequest r) { await service.EnrollAsync(classId, r); return NoContent(); }

    [HttpPost("enrollments/{id:int}/transfer"), Authorize(Policy = Policies.ClassPlacementManager)]
    public async Task<IActionResult> Transfer(int id, TransferRequest r) { await service.TransferAsync(id, r); return NoContent(); }

    [HttpPost("enrollments/{id:int}/close"), Authorize(Policy = Policies.ClassPlacementManager)]
    public async Task<IActionResult> Close(int id, CloseEnrollmentRequest r) { await service.CloseAsync(id, r); return NoContent(); }
}
