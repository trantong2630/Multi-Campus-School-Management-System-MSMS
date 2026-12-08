using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MSMS.Api.Common.Auth;
using MSMS.Api.Modules.Grd.Dtos;
using MSMS.Api.Modules.Grd.Services;

namespace MSMS.Api.Modules.Grd.Controllers;

/// <summary>
/// Màn Thời hạn nhập điểm (BR-31). Đọc: Hiệu trưởng, hiệu phó. Ghi: Hiệu trưởng.
/// Hạn chung của học kỳ đặt qua <c>PUT /api/sch/academic-years/{id}/semesters/{semesterId}/grade-window</c>.
/// </summary>
[ApiController, Route("api/grd/grade-windows"), Authorize(Policy = Policies.GradeWindowReader)]
public class GradeWindowController(GradeWindowService service) : ControllerBase
{
    [HttpGet]
    public Task<GradeWindowBoardDto> Board([FromQuery] int yearId) => service.BoardAsync(yearId);

    [HttpGet("gradebooks"), Authorize(Policy = Policies.GradeWindowManager)]
    public Task<List<GradeWindowClassDto>> Gradebooks([FromQuery] int semesterId) => service.GradebooksAsync(semesterId);

    [HttpPost("unlocks"), Authorize(Policy = Policies.GradeWindowManager)]
    public Task<GradeWindowBoardDto> Unlock(UnlockGradebookRequest r) => service.UnlockAsync(r);

    [HttpDelete("unlocks/{id:int}"), Authorize(Policy = Policies.GradeWindowManager)]
    public Task<GradeWindowBoardDto> Close(int id) => service.CloseUnlockAsync(id);
}
