using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MSMS.Api.Migrations
{
    /// <inheritdoc />
    public partial class TeachingSessionTimes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Thêm cột cho phép trống, chép giờ khung hiện tại sang các tiết đã có, rồi mới bắt buộc có giá trị.
            migrationBuilder.AddColumn<TimeOnly>(name: "StartTime", table: "TeachingSession", type: "time(0)", precision: 0, nullable: true);
            migrationBuilder.AddColumn<TimeOnly>(name: "EndTime", table: "TeachingSession", type: "time(0)", precision: 0, nullable: true);

            migrationBuilder.Sql(
                "UPDATE t SET StartTime = p.StartTime, EndTime = p.EndTime FROM TeachingSession t JOIN PeriodSlot p ON p.PeriodSlotId = t.PeriodSlotId;");

            migrationBuilder.AlterColumn<TimeOnly>(name: "StartTime", table: "TeachingSession", type: "time(0)", precision: 0, nullable: false,
                oldClrType: typeof(TimeOnly), oldType: "time(0)", oldPrecision: 0, oldNullable: true);
            migrationBuilder.AlterColumn<TimeOnly>(name: "EndTime", table: "TeachingSession", type: "time(0)", precision: 0, nullable: false,
                oldClrType: typeof(TimeOnly), oldType: "time(0)", oldPrecision: 0, oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EndTime",
                table: "TeachingSession");

            migrationBuilder.DropColumn(
                name: "StartTime",
                table: "TeachingSession");
        }
    }
}
