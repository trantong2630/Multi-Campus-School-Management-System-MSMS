using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Modules.Grd.Dtos;
using MSMS.Api.Modules.Grd.Services;

namespace MSMS.Api.Modules.Grd.Controllers;

/// <summary>
/// GRD: điểm và đánh giá theo Thông tư 22 (BR-30 – BR-33). Tầng 1 mở cho Hiệu trưởng, hiệu phó, nhân viên hành chính, giáo viên;
/// service kiểm phạm vi (giáo viên bộ môn theo thời khóa biểu, chủ nhiệm theo lớp, hiệu phó theo phân hiệu) và ai được ghi cột nào.
/// </summary>
[ApiController, Route("api/grd"), Authorize(Policy = Policies.GradeReader)]
public class GradesController(GradebookService gradebook, ClassSummaryService summary, YearResultService results, GradeExcelService excel) : ControllerBase
{
    // ---- Sổ điểm
    [HttpGet("gradebooks")]
    public Task<List<GradebookOptionDto>> Gradebooks([FromQuery] int semesterId) => gradebook.OptionsAsync(semesterId);

    [HttpGet("gradebook")]
    public Task<GradebookDto> Gradebook([FromQuery] int classId, [FromQuery] int subjectId, [FromQuery] int semesterId) =>
        gradebook.GetAsync(classId, subjectId, semesterId);

    [HttpPut("gradebook")]
    public Task<GradebookDto> SaveGradebook(GradebookSaveRequest r) => gradebook.SaveAsync(r);

    [HttpPost("gradebook/unlock"), Authorize(Policy = Policies.Principal)]
    public Task<GradebookDto> Unlock(UnlockGradebookRequest r) => gradebook.UnlockAsync(r);

    // ---- Tổng kết lớp
    [HttpGet("classes")]
    public Task<List<ClassProgressDto>> Classes([FromQuery] int yearId) => summary.ProgressAsync(yearId);

    [HttpGet("classes/{classId:int}/summary")]
    public Task<ClassSummaryDto> Summary(int classId, [FromQuery] byte term) => summary.GetAsync(classId, term);

    [HttpPut("classes/{classId:int}/conduct"), Authorize(Policy = Policies.Teacher)]
    public Task<ClassSummaryDto> SaveConduct(int classId, SaveConductRequest r) => summary.SaveConductAsync(classId, r);

    [HttpPost("classes/{classId:int}/close")]
    public Task<ClassSummaryDto> Close(int classId, [FromQuery] byte term) => summary.CloseAsync(classId, term);

    [HttpPost("classes/{classId:int}/reopen")]
    public Task<ClassSummaryDto> Reopen(int classId, [FromQuery] byte term) => summary.ReopenAsync(classId, term);

    // ---- Kết quả năm học, xét hè
    [HttpGet("years/{yearId:int}/status")]
    public Task<YearStatusDto> Status(int yearId) => results.StatusAsync(yearId);

    [HttpGet("years/{yearId:int}/results")]
    public Task<List<YearResultRowDto>> Results(int yearId, [FromQuery] int? classId, [FromQuery] string? filter) =>
        results.ListAsync(yearId, classId, filter);

    [HttpPost("years/{yearId:int}/approve"), Authorize(Policy = Policies.Principal)]
    public Task<YearStatusDto> Approve(int yearId) => results.ApproveAsync(yearId);

    [HttpPost("years/{yearId:int}/cancel-approval"), Authorize(Policy = Policies.Principal)]
    public Task<YearStatusDto> CancelApproval(int yearId) => results.CancelAsync(yearId);

    [HttpPut("years/{yearId:int}/retest"), Authorize(Policy = Policies.OfficeStaff)]
    public Task<YearResultRowDto> SaveRetest(int yearId, SaveRetestRequest r) => results.SaveRetestAsync(yearId, r);

    [HttpPut("years/{yearId:int}/summer-conduct")]
    public Task<YearResultRowDto> SaveSummerConduct(int yearId, SaveSummerConductRequest r) => results.SaveSummerConductAsync(yearId, r);

    [HttpPost("years/{yearId:int}/approve-summer"), Authorize(Policy = Policies.Principal)]
    public Task<YearStatusDto> ApproveSummer(int yearId) => results.ApproveSummerAsync(yearId);

    [HttpGet("years/{yearId:int}/export")]
    public Task<FileContentResult> Export(int yearId, [FromQuery] byte term, [FromQuery] int? campusId) => excel.ExportAsync(yearId, term, campusId);

    // ---- Điểm cuối kỳ từ file (nhân viên hành chính)
    [HttpGet("final-scores/template"), Authorize(Policy = Policies.OfficeStaff)]
    public Task<FileContentResult> FinalTemplate([FromQuery] int semesterId, [FromQuery] byte gradeLevel, [FromQuery] int subjectId) =>
        excel.FinalTemplateAsync(semesterId, gradeLevel, subjectId);

    [HttpPost("final-scores/import"), Authorize(Policy = Policies.OfficeStaff), RequestSizeLimit(10_000_000)]
    public async Task<FinalScoreImportResult> ImportFinal(IFormFile file)
    {
        if (file is null || file.Length == 0) throw ApiException.BadRequest("Chưa chọn file. Chọn file .xlsx rồi tải lên.");
        await using var stream = file.OpenReadStream();
        return await excel.ImportFinalAsync(stream);
    }

    // ---- Kết quả trên hồ sơ học sinh (cán bộ xem được hồ sơ)
    [HttpGet("students/{studentId:int}/results"), Authorize(Policy = Policies.Staff)]
    public Task<List<StudentYearResultDto>> StudentResults(int studentId) => results.StudentResultsAsync(studentId);
}
