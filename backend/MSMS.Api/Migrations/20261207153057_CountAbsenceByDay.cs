﻿using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MSMS.Api.Migrations
{
    /// <summary>
    /// Kết quả năm học đếm nghỉ theo ngày thay cho theo buổi (BR-33; TT22 tính mốc 45 theo 1 buổi/ngày): vắng mọi tiết đã điểm danh trong ngày
    /// tính 1, ngày có tiết cả sáng lẫn chiều mà chỉ vắng trọn một buổi tính 0,5. Kết quả đã duyệt được đếm lại từ điểm danh của năm học.
    /// </summary>
    public partial class CountAbsenceByDay : Migration
    {
        // Mỗi (kết quả năm, ngày, buổi): AllAbsent = 1 khi mọi tiết đã điểm danh của buổi đều Vắng.
        private const string Halves = """
            WITH h AS (
                SELECT yr.YearResultId, s.SessionDate, ps.SessionOfDay,
                       MIN(CASE WHEN ar.Status = N'Absent' THEN 1 ELSE 0 END) AS AllAbsent
                FROM YearResult yr
                JOIN AcademicYear y ON y.AcademicYearId = yr.AcademicYearId
                JOIN AttendanceRecord ar ON ar.PupilId = yr.PupilId
                JOIN TeachingSession s ON s.SessionId = ar.SessionId AND s.Status = N'Scheduled'
                                      AND s.SessionDate >= y.StartDate AND s.SessionDate <= y.EndDate
                JOIN PeriodSlot ps ON ps.PeriodSlotId = s.PeriodSlotId
                GROUP BY yr.YearResultId, s.SessionDate, ps.SessionOfDay)
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "AbsentDays",
                table: "YearResult",
                type: "decimal(4,1)",
                precision: 4,
                scale: 1,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.Sql(Halves + """
                , d AS (
                    SELECT YearResultId,
                           CASE WHEN MIN(AllAbsent) = 1 THEN 1.0 WHEN MAX(AllAbsent) = 1 THEN 0.5 ELSE 0 END AS Days
                    FROM h GROUP BY YearResultId, SessionDate)
                UPDATE yr SET AbsentDays = t.Days
                FROM YearResult yr JOIN (SELECT YearResultId, SUM(Days) AS Days FROM d GROUP BY YearResultId) t ON t.YearResultId = yr.YearResultId;
                """);

            migrationBuilder.DropColumn(
                name: "AbsentSessions",
                table: "YearResult");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AbsentSessions",
                table: "YearResult",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql(Halves + """
                UPDATE yr SET AbsentSessions = t.Sessions
                FROM YearResult yr JOIN (SELECT YearResultId, SUM(AllAbsent) AS Sessions FROM h GROUP BY YearResultId) t ON t.YearResultId = yr.YearResultId;
                """);

            migrationBuilder.DropColumn(
                name: "AbsentDays",
                table: "YearResult");
        }
    }
}
