using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Modules.Grd.Dtos;
using MSMS.Api.Modules.Grd.Services;

namespace MSMS.Api.Modules.Grd.Controllers;

/// <summary>
/// GRD: điểm và đánh giá theo Thông tư 22 (BR-30 – BR-33). Tầng 1 mở cho Hiệu trưởng, hiệu phó, giáo viên (School Admin và nhân viên hành chính
/// không có quyền điểm); service kiểm phạm vi (giáo viên bộ môn theo thời khóa biểu, chủ nhiệm theo lớp, hiệu phó theo phân hiệu) và ai được ghi gì.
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

    /// <summary>File Excel của sổ: mẫu nhập cho giáo viên dạy sổ, bản xuất cho người chỉ xem.</summary>
    [HttpGet("gradebook/excel")]
    public Task<FileContentResult> GradebookFile([FromQuery] int classId, [FromQuery] int subjectId, [FromQuery] int semesterId) =>
        excel.GradebookFileAsync(classId, subjectId, semesterId);

    /// <summary>Đọc file Excel của sổ, trả các ô thay đổi để điền vào bảng; chưa lưu.</summary>
    [HttpPost("gradebook/excel"), Authorize(Policy = Policies.Teacher), RequestSizeLimit(10_000_000)]
    public async Task<GradebookImportDto> ReadGradebookFile([FromQuery] int classId, [FromQuery] int subjectId, [FromQuery] int semesterId, IFormFile file)
    {
        if (file is null || file.Length == 0) throw ApiException.BadRequest("Chưa chọn file. Chọn file .xlsx rồi tải lên.");
        await using var stream = file.OpenReadStream();
        return await excel.ReadGradebookFileAsync(classId, subjectId, semesterId, stream);
    }

    // ---- Rèn luyện và Kết quả học tập
    [HttpGet("classes")]
    public Task<List<ClassOptionDto>> Classes([FromQuery] int yearId) => summary.ClassesAsync(yearId);

    [HttpGet("classes/{classId:int}/summary")]
    public Task<ClassSummaryDto> Summary(int classId, [FromQuery] byte term) => summary.GetAsync(classId, term);

    [HttpGet("classes/{classId:int}/conduct")]
    public Task<ConductSheetDto> Conduct(int classId, [FromQuery] byte term) => summary.ConductAsync(classId, term);

    [HttpPut("classes/{classId:int}/conduct"), Authorize(Policy = Policies.Teacher)]
    public Task<ConductSheetDto> SaveConduct(int classId, SaveConductRequest r) => summary.SaveConductAsync(classId, r);

    [HttpGet("years/{yearId:int}/export")]
    public Task<FileContentResult> Export(int yearId, [FromQuery] byte term, [FromQuery] int? campusId) => excel.ExportAsync(yearId, term, campusId);

    // ---- Xét duyệt cuối năm
    [HttpGet("years/{yearId:int}/review")]
    public Task<YearReviewDto> Review(int yearId) => results.ReviewAsync(yearId);

    [HttpPost("years/{yearId:int}/approve"), Authorize(Policy = Policies.Principal)]
    public Task<YearReviewDto> Approve(int yearId) => results.ApproveAsync(yearId);

    [HttpPost("years/{yearId:int}/cancel-approval"), Authorize(Policy = Policies.Principal)]
    public Task<YearReviewDto> CancelApproval(int yearId) => results.CancelAsync(yearId);

    [HttpPut("years/{yearId:int}/retest"), Authorize(Policy = Policies.PrincipalOrTeacher)]
    public Task<YearResultRowDto> SaveRetest(int yearId, SaveRetestRequest r) => results.SaveRetestAsync(yearId, r);

    [HttpPut("years/{yearId:int}/summer-conduct"), Authorize(Policy = Policies.PrincipalOrTeacher)]
    public Task<YearResultRowDto> SaveSummerConduct(int yearId, SaveSummerConductRequest r) => results.SaveSummerConductAsync(yearId, r);

    [HttpPost("years/{yearId:int}/approve-summer"), Authorize(Policy = Policies.Principal)]
    public Task<YearReviewDto> ApproveSummer(int yearId) => results.ApproveSummerAsync(yearId);

    // ---- Kết quả trên hồ sơ học sinh
    [HttpGet("students/{studentId:int}/results")]
    public Task<List<StudentYearResultDto>> StudentResults(int studentId) => results.StudentResultsAsync(studentId);
}
