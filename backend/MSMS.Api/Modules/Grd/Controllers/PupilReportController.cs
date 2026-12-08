using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MSMS.Api.Common.Auth;
using MSMS.Api.Modules.Grd.Dtos;
using MSMS.Api.Modules.Grd.Services;

namespace MSMS.Api.Modules.Grd.Controllers;

/// <summary>GRD-05: học sinh xem kết quả học tập của mình, phụ huynh xem của con đã liên kết (BR-35). Chỉ đọc.</summary>
[ApiController, Route("api/grd/pupil-report"), Authorize(Policy = Policies.StudentOrParent)]
public class PupilReportController(PupilReportService report) : ControllerBase
{
    /// <summary>Kết quả một năm học; không truyền yearId thì lấy năm hiện tại. Phụ huynh truyền studentId của con; học sinh bỏ qua.</summary>
    [HttpGet]
    public Task<PupilReportDto> Get([FromQuery] int? studentId, [FromQuery] int? yearId) => report.GetAsync(studentId, yearId);
}
