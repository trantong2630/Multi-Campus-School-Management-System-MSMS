using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MSMS.Api.Migrations
{
    /// <summary>
    /// Đơn xin nghỉ của học sinh dùng cùng phạm vi với đơn nghỉ của giáo viên (LeaveScope): bỏ cột buổi, SlotIds chuyển từ số tiết trong buổi
    /// sang mã khung giờ. Đơn nghỉ một buổi thành danh sách mọi tiết đang dùng của buổi đó; đơn theo buổi hoặc theo tiết trải nhiều ngày tách
    /// thành từng ngày (cùng trạng thái, người duyệt, thời điểm) vì phạm vi mới chỉ cho chọn tiết trong một ngày. Đơn cả ngày giữ nguyên.
    /// </summary>
    public partial class UnifyLeaveScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tiết lẻ: số tiết trong buổi -> mã khung giờ của buổi đó.
            migrationBuilder.Sql("""
                UPDATE lr SET SlotIds = (
                    SELECT STRING_AGG(CAST(ps.PeriodSlotId AS nvarchar(10)), ',') WITHIN GROUP (ORDER BY ps.PeriodSlotId)
                    FROM STRING_SPLIT(lr.SlotIds, ',') s
                    JOIN PeriodSlot ps ON ps.SessionOfDay = lr.SessionOfDay AND ps.PeriodNo = TRY_CAST(s.value AS tinyint))
                FROM LeaveRequest lr
                WHERE lr.SlotIds IS NOT NULL AND lr.SessionOfDay IN (N'Morning', N'Afternoon');
                """);

            // Nghỉ một buổi: mọi tiết đang dùng của buổi đó.
            migrationBuilder.Sql("""
                UPDATE lr SET SlotIds = (
                    SELECT STRING_AGG(CAST(ps.PeriodSlotId AS nvarchar(10)), ',') WITHIN GROUP (ORDER BY ps.PeriodSlotId)
                    FROM PeriodSlot ps WHERE ps.SessionOfDay = lr.SessionOfDay AND ps.IsActive = 1)
                FROM LeaveRequest lr
                WHERE lr.SlotIds IS NULL AND lr.SessionOfDay IN (N'Morning', N'Afternoon');
                """);

            // Đơn theo tiết trải nhiều ngày: tách thành từng ngày.
            migrationBuilder.Sql("""
                WITH n AS (SELECT TOP (1000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i FROM sys.all_objects a CROSS JOIN sys.all_objects b)
                INSERT INTO LeaveRequest (PupilId, ParentId, ClassId, FromDate, ToDate, SessionOfDay, SlotIds, Reason, Status, CreatedAt,
                                          DecidedByPersonId, DecidedAt, DecisionNote)
                SELECT lr.PupilId, lr.ParentId, lr.ClassId, DATEADD(day, n.i, lr.FromDate), DATEADD(day, n.i, lr.FromDate), lr.SessionOfDay,
                       lr.SlotIds, lr.Reason, lr.Status, lr.CreatedAt, lr.DecidedByPersonId, lr.DecidedAt, lr.DecisionNote
                FROM LeaveRequest lr JOIN n ON n.i <= DATEDIFF(day, lr.FromDate, lr.ToDate)
                WHERE lr.SlotIds IS NOT NULL AND lr.ToDate > lr.FromDate;

                UPDATE LeaveRequest SET ToDate = FromDate WHERE SlotIds IS NOT NULL AND ToDate > FromDate;
                """);

            migrationBuilder.DropColumn(
                name: "SessionOfDay",
                table: "LeaveRequest");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SessionOfDay",
                table: "LeaveRequest",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "AllDay");

            // Quay lại: mã khung giờ -> buổi + số tiết (đơn đã tách theo ngày giữ nguyên từng ngày).
            migrationBuilder.Sql("""
                UPDATE lr SET SessionOfDay = x.S, SlotIds = x.Nos
                FROM LeaveRequest lr
                CROSS APPLY (
                    SELECT MIN(ps.SessionOfDay) AS S,
                           STRING_AGG(CAST(ps.PeriodNo AS nvarchar(3)), ',') WITHIN GROUP (ORDER BY ps.PeriodNo) AS Nos
                    FROM STRING_SPLIT(lr.SlotIds, ',') s JOIN PeriodSlot ps ON ps.PeriodSlotId = TRY_CAST(s.value AS int)) x
                WHERE lr.SlotIds IS NOT NULL AND x.S IS NOT NULL;
                """);
        }
    }
}
