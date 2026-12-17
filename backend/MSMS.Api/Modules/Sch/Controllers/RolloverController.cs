using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MSMS.Api.Common.Auth;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Sch.Services;

namespace MSMS.Api.Modules.Sch.Controllers;

/// <summary>SCH-06: kết chuyển năm học theo kết quả năm học đã duyệt. Nhân viên hành chính thực hiện.</summary>
[ApiController, Route("api/sch/rollover")]
public class RolloverController(RolloverService service) : ControllerBase
{
    [HttpGet, Authorize(Policy = Policies.OfficeStaff)]
    public Task<List<RolloverRowDto>> Overview([FromQuery] int fromYearId, [FromQuery] int toYearId, [FromQuery] int? campusId)
        => service.OverviewAsync(fromYearId, toYearId, campusId);

    [HttpPost("classes"), Authorize(Policy = Policies.OfficeStaff)]
    public Task<RolloverCreateResult> CreateClasses(RolloverCreateRequest r) => service.CreateClassesAsync(r);

    [HttpGet("students"), Authorize(Policy = Policies.OfficeStaff)]
    public Task<List<RolloverStudentDto>> Students([FromQuery] int fromClassId, [FromQuery] int toYearId)
        => service.StudentsAsync(fromClassId, toYearId);

    [HttpPost("move"), Authorize(Policy = Policies.OfficeStaff)]
    public Task<RolloverMoveResult> Move(RolloverMoveRequest r) => service.MoveStudentsAsync(r);

    [HttpPost("undo"), Authorize(Policy = Policies.OfficeStaff)]
    public Task<int> Undo(RolloverUndoRequest r) => service.UndoAsync(r);
}
