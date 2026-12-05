using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MSMS.Api.Migrations
{
    /// <summary>Ngày nghỉ theo buổi: null = cả ngày (mọi dòng cũ giữ nguyên nghĩa), Morning = nghỉ sáng, Afternoon = nghỉ chiều.</summary>
    public partial class AddHolidaySessionOfDay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SessionOfDay",
                table: "Holiday",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.Sql(
                "ALTER TABLE dbo.Holiday ADD CONSTRAINT CK_Holiday_SessionOfDay CHECK (SessionOfDay IS NULL OR SessionOfDay IN (N'Morning', N'Afternoon'))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE dbo.Holiday DROP CONSTRAINT CK_Holiday_SessionOfDay");

            migrationBuilder.DropColumn(
                name: "SessionOfDay",
                table: "Holiday");
        }
    }
}
