using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MSMS.Api.Migrations
{
    /// <inheritdoc />
    public partial class DropClassReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClassReview");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ClassReview",
                columns: table => new
                {
                    ClassReviewId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClassId = table.Column<int>(type: "int", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "datetime2(0)", precision: 0, nullable: false),
                    ClosedByPersonId = table.Column<int>(type: "int", nullable: false),
                    Term = table.Column<byte>(type: "tinyint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassReview", x => x.ClassReviewId);
                    table.CheckConstraint("CK_ClassReview_Term", "[Term] IN (1, 2)");
                    table.ForeignKey(
                        name: "FK_ClassReview_By",
                        column: x => x.ClosedByPersonId,
                        principalTable: "Person",
                        principalColumn: "PersonId");
                    table.ForeignKey(
                        name: "FK_ClassReview_Class",
                        column: x => x.ClassId,
                        principalTable: "Class",
                        principalColumn: "ClassId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClassReview_ClosedByPersonId",
                table: "ClassReview",
                column: "ClosedByPersonId");

            migrationBuilder.CreateIndex(
                name: "UQ_ClassReview",
                table: "ClassReview",
                columns: new[] { "ClassId", "Term" },
                unique: true);
        }
    }
}
