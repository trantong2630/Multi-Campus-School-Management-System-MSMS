using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Par.Dtos;

namespace MSMS.Api.Modules.Par.Services;

public sealed class LeaveRequestService(MsmsDbContext db, IClock clock, CurrentUser currentUser)
{
    /// <summary>
    /// PAR-01: phụ huynh xin nghỉ cho con. Phạm vi như đơn nghỉ của giáo viên (LeaveScope, BR-19): cả ngày trong một khoảng ngày, hoặc buổi / tiết
    /// của một ngày, kèm lý do bắt buộc; chỉ từ hôm nay trở đi và không chồng với đơn Chờ duyệt hoặc Đã duyệt khác của học sinh.
    /// </summary>
    public async Task<LeaveRequest> SubmitAsync(CreateLeaveRequestDto dto)
    {
        var classId = await RequireEnrolledClassIdAsync(dto.StudentId);
        var slotIds = LeaveScope.Validate(dto.FromDate, dto.ToDate, dto.SlotIds, clock.Today, await LeaveScope.SlotsAsync(db));
        var reason = Guard.Required(dto.Reason, "Lý do", 500);

        var existing = await db.LeaveRequest.AsNoTracking()
            .Where(lr => lr.StudentId == dto.StudentId && (lr.Status == "Pending" || lr.Status == "Approved")
                         && lr.FromDate <= dto.ToDate && lr.ToDate >= dto.FromDate)
            .Select(lr => new { lr.FromDate, lr.ToDate, lr.SlotIds })
            .ToListAsync();
        if (existing.Any(e => LeaveScope.Overlaps(dto.FromDate, dto.ToDate, slotIds, e.FromDate, e.ToDate, e.SlotIds)))
            throw ApiException.BadRequest("Có xung đột với đơn xin nghỉ đã tồn tại của học sinh này.");

        var leaveRequest = new LeaveRequest
        {
            StudentId = dto.StudentId,
            ParentId = currentUser.PersonId,
            ClassId = classId,
            FromDate = dto.FromDate,
            ToDate = dto.ToDate,
            SlotIds = LeaveScope.Join(slotIds),
            Reason = reason,
            Status = "Pending",
            CreatedAt = clock.Now,
        };

        db.LeaveRequest.Add(leaveRequest);
        await db.SaveChangesAsync();

        return leaveRequest;
    }

    public async Task<PagedResult<ParentLeaveItemDto>> GetParentLeavesAsync(int studentId, int page = 1, int pageSize = 10)
    {
        pageSize = Math.Clamp(pageSize, 1, 10);

        // Kiểm tra quyền: phụ huynh chỉ xem được của con liên kết hợp lệ
        var link = await db.ParentStudentLink
            .FirstOrDefaultAsync(l => l.StudentId == studentId && l.ParentId == currentUser.PersonId);
        if (link is null)
            throw ApiException.Forbidden("Bạn không có quyền xem danh sách xin nghỉ của học sinh này.");

        var result = await db.LeaveRequest
            .AsNoTracking()
            .Where(lr => lr.StudentId == studentId)
            .OrderByDescending(lr => lr.CreatedAt)
            .ThenByDescending(lr => lr.LeaveRequestId)
            .Select(lr => new { lr.SlotIds, Item = new ParentLeaveItemDto(
                lr.LeaveRequestId,
                lr.StudentId,
                lr.Student.Student.FullName,
                lr.ClassId,
                lr.Class.Name,
                lr.FromDate,
                lr.ToDate,
                Array.Empty<int>(),
                "",
                lr.Reason,
                lr.Status,
                lr.CreatedAt,
                lr.DecidedByPersonId,
                lr.DecidedByPerson == null ? null : lr.DecidedByPerson.FullName,
                lr.DecidedAt,
                lr.DecisionNote) })
            .ToPagedAsync(page, pageSize);
        var slots = await LeaveScope.SlotsAsync(db);
        return new PagedResult<ParentLeaveItemDto>(
            result.Items.Select(x => x.Item with { SlotIds = LeaveScope.Parse(x.SlotIds), ScopeLabel = LeaveScope.Label(x.SlotIds, slots) }).ToList(), result.Total);
    }

    public async Task WithdrawAsync(int leaveRequestId)
    {
        var leaveRequest = await db.LeaveRequest.FindAsync(leaveRequestId)
            ?? throw ApiException.NotFound("Không tìm thấy đơn xin nghỉ.");

        // Kiểm tra quyền: phụ huynh chỉ rút được đơn của con
        var link = await db.ParentStudentLink
            .FirstOrDefaultAsync(l => l.StudentId == leaveRequest.StudentId && l.ParentId == currentUser.PersonId);
        if (link is null || leaveRequest.ParentId != currentUser.PersonId)
            throw ApiException.Forbidden("Bạn không có quyền rút đơn xin nghỉ này.");

        // Chỉ rút được khi đơn còn ở Pending
        if (leaveRequest.Status != "Pending")
            throw ApiException.BadRequest("Chỉ có thể rút đơn xin nghỉ ở trạng thái Chờ phê duyệt.");

        leaveRequest.Status = "Withdrawn";
        await db.SaveChangesAsync();
    }

    public async Task<IEnumerable<MyChildDto>> GetMyChildrenAsync()
    {
        return await db.ParentStudentLink
            .Where(l => l.ParentId == currentUser.PersonId)
            .Select(l => new MyChildDto(
                l.Student.StudentId,
                l.Student.Student.PersonCode,
                l.Student.Student.FullName,
                l.Student.Enrollment
                    .AsQueryable().Where(EnrollmentRules.ActiveAt(clock.Today))
                    .OrderByDescending(e => e.StartDate)
                    .Select(e => e.Class.Name)
                    .FirstOrDefault(),
                l.Student.Enrollment
                    .AsQueryable().Where(EnrollmentRules.ActiveAt(clock.Today))
                    .OrderByDescending(e => e.StartDate)
                    .Select(e => (int?)e.ClassId)
                    .FirstOrDefault()
            ))
            .ToListAsync();
    }

    /// <summary>Kiểm tra phụ huynh được liên kết với học sinh và học sinh có ghi danh mở; trả về lớp hiện tại.</summary>
    private async Task<int> RequireEnrolledClassIdAsync(int studentId)
    {
        var link = await db.ParentStudentLink
            .FirstOrDefaultAsync(l => l.StudentId == studentId && l.ParentId == currentUser.PersonId);
        if (link is null)
            throw ApiException.Forbidden("Bạn không có quyền tạo đơn xin nghỉ cho học sinh này.");

        var enrollment = await db.Enrollment.Where(EnrollmentRules.ActiveAt(clock.Today))
            .FirstOrDefaultAsync(e => e.StudentId == studentId);
        if (enrollment is null)
            throw ApiException.BadRequest("Học sinh hiện không thuộc lớp nào. Không thể tạo đơn xin nghỉ.");

        return enrollment.ClassId;
    }
}
