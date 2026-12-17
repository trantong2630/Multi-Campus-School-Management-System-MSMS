using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MSMS.Api.Migrations
{
    /// <inheritdoc />
    public partial class StaffSpecializationTable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StaffSpecialization",
                columns: table => new
                {
                    StaffId = table.Column<int>(type: "int", nullable: false),
                    SubjectId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StaffSpecialization", x => new { x.StaffId, x.SubjectId });
                    table.ForeignKey(
                        name: "FK_StaffSpecialization_Staff",
                        column: x => x.StaffId,
                        principalTable: "StaffProfile",
                        principalColumn: "StaffId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_StaffSpecialization_Subject",
                        column: x => x.SubjectId,
                        principalTable: "Subject",
                        principalColumn: "SubjectId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StaffSpecialization_SubjectId",
                table: "StaffSpecialization",
                column: "SubjectId");

            // Chuyển chuyên môn đang ghi bằng chữ sang bảng mới: phần nào trùng tên một môn trong danh mục thì giữ, phần còn lại (ví dụ tên ngành) bỏ.
            migrationBuilder.Sql("""
                INSERT INTO StaffSpecialization (StaffId, SubjectId)
                SELECT DISTINCT sp.StaffId, s.SubjectId
                FROM StaffProfile sp
                CROSS APPLY STRING_SPLIT(sp.Specialization, ',') part
                JOIN Subject s ON s.Name = LTRIM(RTRIM(part.value))
                WHERE sp.Specialization IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "Specialization",
                table: "StaffProfile");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Specialization",
                table: "StaffProfile",
                type: "nvarchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE sp SET Specialization = LEFT(x.Names, 150)
                FROM StaffProfile sp
                JOIN (SELECT ss.StaffId, STRING_AGG(s.Name, N', ') WITHIN GROUP (ORDER BY s.Name) AS Names
                      FROM StaffSpecialization ss JOIN Subject s ON s.SubjectId = ss.SubjectId
                      GROUP BY ss.StaffId) x ON x.StaffId = sp.StaffId;
                """);

            migrationBuilder.DropTable(
                name: "StaffSpecialization");
        }
    }
}
