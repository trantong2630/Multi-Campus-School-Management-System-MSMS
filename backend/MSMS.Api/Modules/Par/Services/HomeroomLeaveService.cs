using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Par.Dtos;

namespace MSMS.Api.Modules.Par.Services;

public sealed class HomeroomLeaveService(MsmsDbContext db, IClock clock, CurrentUser currentUser)
{
    public async Task<PagedResult<HomeroomLeaveItemDto>> GetHomeroomInboxAsync(int? classId, int page = 1, int pageSize = 10)
    {
        pageSize = Math.Clamp(pageSize, 1, 10);
        var today = clock.Today;
        var myHomeroomClasses = await db.HomeroomAssignment
            .AsNoTracking()
            .Where(EffectivePeriod.CurrentResponsibility<HomeroomAssignment>(today))
            .Where(ha => ha.StaffId == currentUser.PersonId)
            .Select(ha => ha.ClassId)
            .ToListAsync();

        if (classId.HasValue)
        {
            if (!myHomeroomClasses.Contains(classId.Value))
                throw ApiException.Forbidden("Bạn không phải là giáo viên chủ nhiệm hiện tại của lớp này.");

            myHomeroomClasses = [classId.Value];
        }

        if (myHomeroomClasses.Count == 0)
            return new PagedResult<HomeroomLeaveItemDto>([], 0);

        var result = await db.LeaveRequest
            .AsNoTracking()
            .Where(lr => myHomeroomClasses.Contains(lr.ClassId))
            .OrderByDescending(lr => lr.CreatedAt)
            .ThenByDescending(lr => lr.LeaveRequestId)
            .Select(lr => new { lr.SlotIds, Item = new HomeroomLeaveItemDto(
                lr.LeaveRequestId,
                lr.StudentId,
                lr.Student.Student.FullName,
                lr.Student.Student.PersonCode,
                lr.ClassId,
                lr.Class.Name,
                lr.ParentId,
                lr.Parent.FullName,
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
        return new PagedResult<HomeroomLeaveItemDto>(
            result.Items.Select(x => x.Item with { SlotIds = LeaveScope.Parse(x.SlotIds), ScopeLabel = LeaveScope.Label(x.SlotIds, slots) }).ToList(), result.Total);
    }

    public async Task ApproveAsync(int leaveRequestId)
    {
        var leaveRequest = await db.LeaveRequest.FindAsync(leaveRequestId)
            ?? throw ApiException.NotFound("Không tìm thấy đơn xin nghỉ.");

        if (leaveRequest.Status != "Pending")
            throw ApiException.BadRequest("Chỉ có thể duyệt đơn xin nghỉ ở trạng thái Chờ phê duyệt.");

        var today = clock.Today;
        var isHomeroom = await db.HomeroomAssignment
            .Where(EffectivePeriod.CurrentResponsibility<HomeroomAssignment>(today))
            .AnyAsync(ha => ha.ClassId == leaveRequest.ClassId && ha.StaffId == currentUser.PersonId);

        if (!isHomeroom)
            throw ApiException.Forbidden("Bạn không phải là giáo viên chủ nhiệm hiện tại của lớp này.");

        leaveRequest.Status = "Approved";
        leaveRequest.DecidedByPersonId = currentUser.PersonId;
        leaveRequest.DecidedAt = clock.Now;

        await db.SaveChangesAsync();
    }

    public async Task RejectAsync(int leaveRequestId, DecideLeaveRequestDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.DecisionNote))
            throw ApiException.BadRequest("Vui lòng nhập lý do từ chối đơn xin nghỉ.");
        var note = Guard.Required(dto.DecisionNote, "Lý do từ chối", 255);

        var leaveRequest = await db.LeaveRequest.FindAsync(leaveRequestId)
            ?? throw ApiException.NotFound("Không tìm thấy đơn xin nghỉ.");

        if (leaveRequest.Status != "Pending")
            throw ApiException.BadRequest("Chỉ có thể từ chối đơn xin nghỉ ở trạng thái Chờ phê duyệt.");

        var today = clock.Today;
        var isHomeroom = await db.HomeroomAssignment
            .Where(EffectivePeriod.CurrentResponsibility<HomeroomAssignment>(today))
            .AnyAsync(ha => ha.ClassId == leaveRequest.ClassId && ha.StaffId == currentUser.PersonId);

        if (!isHomeroom)
            throw ApiException.Forbidden("Bạn không phải là giáo viên chủ nhiệm hiện tại của lớp này.");

        leaveRequest.Status = "Rejected";
        leaveRequest.DecisionNote = note;
        leaveRequest.DecidedByPersonId = currentUser.PersonId;
        leaveRequest.DecidedAt = clock.Now;

        await db.SaveChangesAsync();
    }
}
