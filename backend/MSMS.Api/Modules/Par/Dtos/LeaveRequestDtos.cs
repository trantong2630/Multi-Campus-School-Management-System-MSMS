namespace MSMS.Api.Modules.Par.Dtos;

/// <summary>
/// Phụ huynh xin nghỉ cho con (PAR-01), cùng phạm vi với đơn nghỉ của giáo viên (LeaveScope): SlotIds trống = nghỉ cả ngày trong khoảng ngày;
/// có thì là mã khung giờ của một ngày (nghỉ buổi sáng = mọi tiết buổi sáng).
/// </summary>
public record CreateLeaveRequestDto(int StudentId, DateOnly FromDate, DateOnly ToDate, IReadOnlyList<int>? SlotIds, string? Reason);

public record ParentLeaveItemDto(
    int LeaveRequestId,
    int StudentId,
    string StudentName,
    int ClassId,
    string ClassName,
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<int> SlotIds,
    string ScopeLabel,
    string? Reason,
    string Status,
    DateTime CreatedAt,
    int? DecidedByPersonId,
    string? DecidedByPersonName,
    DateTime? DecidedAt,
    string? DecisionNote);

public record DecideLeaveRequestDto(string? DecisionNote);

public record HomeroomLeaveItemDto(
    int LeaveRequestId,
    int StudentId,
    string StudentName,
    string StudentCode,
    int ClassId,
    string ClassName,
    int ParentId,
    string ParentName,
    DateOnly FromDate,
    DateOnly ToDate,
    IReadOnlyList<int> SlotIds,
    string ScopeLabel,
    string? Reason,
    string Status,
    DateTime CreatedAt,
    int? DecidedByPersonId,
    string? DecidedByPersonName,
    DateTime? DecidedAt,
    string? DecisionNote);

public record MyChildDto(int StudentId, string StudentCode, string FullName, string? ClassName, int? ClassId);
