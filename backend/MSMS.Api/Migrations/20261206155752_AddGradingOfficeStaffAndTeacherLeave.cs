using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MSMS.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddGradingOfficeStaffAndTeacherLeave : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Session_ProposedTeacher",
                table: "TeachingSession");

            migrationBuilder.DropIndex(
                name: "IX_TeachingSession_ProposedTeacherId",
                table: "TeachingSession");

            migrationBuilder.DropColumn(
                name: "ProposedAction",
                table: "TeachingSession");

            migrationBuilder.DropColumn(
                name: "ProposedTeacherId",
                table: "TeachingSession");

            migrationBuilder.RenameColumn(
                name: "SubmittedAt",
                table: "TeacherAbsence",
                newName: "DecidedAt");

            migrationBuilder.RenameColumn(
                name: "ReturnReason",
                table: "TeacherAbsence",
                newName: "RejectReason");

            migrationBuilder.AddColumn<int>(
                name: "DecidedByPersonId",
                table: "TeacherAbsence",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "TeacherAbsence",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Approved");

            migrationBuilder.AddColumn<string>(
                name: "AssessmentType",
                table: "Subject",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Score");

            migrationBuilder.AddColumn<byte>(
                name: "RegularScoreCount",
                table: "Subject",
                type: "tinyint",
                nullable: false,
                defaultValue: (byte)4);

            // Vắng cũ do Phó hiệu trưởng khai báo coi như đơn đã duyệt; lý do trả về cũ không còn ý nghĩa.
            migrationBuilder.Sql("UPDATE [TeacherAbsence] SET [RejectReason] = NULL, [DecidedAt] = [CreatedAt];");

            // Môn chỉ nhận xét theo Thông tư 22: Giáo dục thể chất, Nghệ thuật (Âm nhạc, Mỹ thuật), HĐTN-HN, Nội dung giáo dục địa phương.
            migrationBuilder.Sql(
                "UPDATE [Subject] SET [AssessmentType] = N'Comment' WHERE [Name] LIKE N'%thể chất%' OR [Name] LIKE N'%Thể dục%' " +
                "OR [Name] LIKE N'%Âm nhạc%' OR [Name] LIKE N'%Mỹ thuật%' OR [Name] LIKE N'%Nghệ thuật%' " +
                "OR [Name] LIKE N'%trải nghiệm%' OR [Name] LIKE N'%địa phương%';");

            migrationBuilder.AddColumn<string>(
                name: "Qualification",
                table: "StaffProfile",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Specialization",
                table: "StaffProfile",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "GradeEntryFrom",
                table: "Semester",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "GradeEntryUntil",
                table: "Semester",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "EntranceScore",
                table: "PupilProfile",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PendingCampusId",
                table: "PupilProfile",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<byte>(
                name: "PendingGradeLevel",
                table: "PupilProfile",
                type: "tinyint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResultsApprovedAt",
                table: "AcademicYear",
                type: "datetime2(0)",
                precision: 0,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResultsApprovedByPersonId",
                table: "AcademicYear",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SummerApprovedAt",
                table: "AcademicYear",
                type: "datetime2(0)",
                precision: 0,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SummerApprovedByPersonId",
                table: "AcademicYear",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ClassReview",
                columns: table => new
                {
                    ClassReviewId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClassId = table.Column<int>(type: "int", nullable: false),
                    Term = table.Column<byte>(type: "tinyint", nullable: false),
                    ClosedByPersonId = table.Column<int>(type: "int", nullable: false),
                    ClosedAt = table.Column<DateTime>(type: "datetime2(0)", precision: 0, nullable: false)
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

            migrationBuilder.CreateTable(
                name: "ConductResult",
                columns: table => new
                {
                    ConductResultId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PupilId = table.Column<int>(type: "int", nullable: false),
                    AcademicYearId = table.Column<int>(type: "int", nullable: false),
                    Term = table.Column<byte>(type: "tinyint", nullable: false),
                    ClassId = table.Column<int>(type: "int", nullable: false),
                    Level = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Comment = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UpdatedByPersonId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(0)", precision: 0, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConductResult", x => x.ConductResultId);
                    table.CheckConstraint("CK_ConductResult_Level", "[Level] IS NULL OR [Level] IN (N'Good', N'Fair', N'Pass', N'Fail')");
                    table.CheckConstraint("CK_ConductResult_Term", "[Term] IN (1, 2, 3)");
                    table.ForeignKey(
                        name: "FK_ConductResult_By",
                        column: x => x.UpdatedByPersonId,
                        principalTable: "Person",
                        principalColumn: "PersonId");
                    table.ForeignKey(
                        name: "FK_ConductResult_Class",
                        column: x => x.ClassId,
                        principalTable: "Class",
                        principalColumn: "ClassId");
                    table.ForeignKey(
                        name: "FK_ConductResult_Pupil",
                        column: x => x.PupilId,
                        principalTable: "PupilProfile",
                        principalColumn: "PupilId");
                    table.ForeignKey(
                        name: "FK_ConductResult_Year",
                        column: x => x.AcademicYearId,
                        principalTable: "AcademicYear",
                        principalColumn: "AcademicYearId");
                });

            migrationBuilder.CreateTable(
                name: "GradeUnlock",
                columns: table => new
                {
                    GradeUnlockId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClassId = table.Column<int>(type: "int", nullable: false),
                    SubjectId = table.Column<int>(type: "int", nullable: false),
                    SemesterId = table.Column<int>(type: "int", nullable: false),
                    Until = table.Column<DateOnly>(type: "date", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    UnlockedByPersonId = table.Column<int>(type: "int", nullable: false),
                    UnlockedAt = table.Column<DateTime>(type: "datetime2(0)", precision: 0, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradeUnlock", x => x.GradeUnlockId);
                    table.ForeignKey(
                        name: "FK_GradeUnlock_By",
                        column: x => x.UnlockedByPersonId,
                        principalTable: "Person",
                        principalColumn: "PersonId");
                    table.ForeignKey(
                        name: "FK_GradeUnlock_Class",
                        column: x => x.ClassId,
                        principalTable: "Class",
                        principalColumn: "ClassId");
                    table.ForeignKey(
                        name: "FK_GradeUnlock_Semester",
                        column: x => x.SemesterId,
                        principalTable: "Semester",
                        principalColumn: "SemesterId");
                    table.ForeignKey(
                        name: "FK_GradeUnlock_Subject",
                        column: x => x.SubjectId,
                        principalTable: "Subject",
                        principalColumn: "SubjectId");
                });

            migrationBuilder.CreateTable(
                name: "RetestScore",
                columns: table => new
                {
                    RetestScoreId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PupilId = table.Column<int>(type: "int", nullable: false),
                    AcademicYearId = table.Column<int>(type: "int", nullable: false),
                    SubjectId = table.Column<int>(type: "int", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(3,1)", precision: 3, scale: 1, nullable: true),
                    Passed = table.Column<bool>(type: "bit", nullable: true),
                    UpdatedByPersonId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(0)", precision: 0, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RetestScore", x => x.RetestScoreId);
                    table.CheckConstraint("CK_RetestScore_Value", "([Value] IS NULL AND [Passed] IS NOT NULL) OR ([Passed] IS NULL AND [Value] BETWEEN 0 AND 10)");
                    table.ForeignKey(
                        name: "FK_RetestScore_By",
                        column: x => x.UpdatedByPersonId,
                        principalTable: "Person",
                        principalColumn: "PersonId");
                    table.ForeignKey(
                        name: "FK_RetestScore_Pupil",
                        column: x => x.PupilId,
                        principalTable: "PupilProfile",
                        principalColumn: "PupilId");
                    table.ForeignKey(
                        name: "FK_RetestScore_Subject",
                        column: x => x.SubjectId,
                        principalTable: "Subject",
                        principalColumn: "SubjectId");
                    table.ForeignKey(
                        name: "FK_RetestScore_Year",
                        column: x => x.AcademicYearId,
                        principalTable: "AcademicYear",
                        principalColumn: "AcademicYearId");
                });

            migrationBuilder.CreateTable(
                name: "Score",
                columns: table => new
                {
                    ScoreId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PupilId = table.Column<int>(type: "int", nullable: false),
                    SubjectId = table.Column<int>(type: "int", nullable: false),
                    SemesterId = table.Column<int>(type: "int", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Seq = table.Column<byte>(type: "tinyint", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(3,1)", precision: 3, scale: 1, nullable: true),
                    Passed = table.Column<bool>(type: "bit", nullable: true),
                    UpdatedByPersonId = table.Column<int>(type: "int", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(0)", precision: 0, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Score", x => x.ScoreId);
                    table.CheckConstraint("CK_Score_Kind", "[Kind] IN (N'Regular', N'Midterm', N'Final')");
                    table.CheckConstraint("CK_Score_Seq", "[Seq] BETWEEN 1 AND 4 AND ([Kind] = N'Regular' OR [Seq] = 1)");
                    table.CheckConstraint("CK_Score_Value", "([Value] IS NULL AND [Passed] IS NOT NULL) OR ([Passed] IS NULL AND [Value] BETWEEN 0 AND 10)");
                    table.ForeignKey(
                        name: "FK_Score_Pupil",
                        column: x => x.PupilId,
                        principalTable: "PupilProfile",
                        principalColumn: "PupilId");
                    table.ForeignKey(
                        name: "FK_Score_Semester",
                        column: x => x.SemesterId,
                        principalTable: "Semester",
                        principalColumn: "SemesterId");
                    table.ForeignKey(
                        name: "FK_Score_Subject",
                        column: x => x.SubjectId,
                        principalTable: "Subject",
                        principalColumn: "SubjectId");
                    table.ForeignKey(
                        name: "FK_Score_UpdatedBy",
                        column: x => x.UpdatedByPersonId,
                        principalTable: "Person",
                        principalColumn: "PersonId");
                });

            migrationBuilder.CreateTable(
                name: "YearResult",
                columns: table => new
                {
                    YearResultId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PupilId = table.Column<int>(type: "int", nullable: false),
                    AcademicYearId = table.Column<int>(type: "int", nullable: false),
                    ClassId = table.Column<int>(type: "int", nullable: false),
                    AcademicLevel = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    Conduct = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    AbsentSessions = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(15)", maxLength: 15, nullable: true),
                    NeedsRetest = table.Column<bool>(type: "bit", nullable: false),
                    NeedsSummerTraining = table.Column<bool>(type: "bit", nullable: false),
                    SummerPassed = table.Column<bool>(type: "bit", nullable: true),
                    RetestAcademicLevel = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    Outcome = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(0)", precision: 0, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_YearResult", x => x.YearResultId);
                    table.CheckConstraint("CK_YearResult_Levels", "[AcademicLevel] IN (N'Good', N'Fair', N'Pass', N'Fail') AND [Conduct] IN (N'Good', N'Fair', N'Pass', N'Fail')");
                    table.CheckConstraint("CK_YearResult_Outcome", "[Outcome] IS NULL OR [Outcome] IN (N'Promoted', N'Retained', N'Graduated')");
                    table.CheckConstraint("CK_YearResult_Title", "[Title] IS NULL OR [Title] IN (N'Outstanding', N'Excellent')");
                    table.ForeignKey(
                        name: "FK_YearResult_Class",
                        column: x => x.ClassId,
                        principalTable: "Class",
                        principalColumn: "ClassId");
                    table.ForeignKey(
                        name: "FK_YearResult_Pupil",
                        column: x => x.PupilId,
                        principalTable: "PupilProfile",
                        principalColumn: "PupilId");
                    table.ForeignKey(
                        name: "FK_YearResult_Year",
                        column: x => x.AcademicYearId,
                        principalTable: "AcademicYear",
                        principalColumn: "AcademicYearId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_TeacherAbsence_DecidedByPersonId",
                table: "TeacherAbsence",
                column: "DecidedByPersonId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_TeacherAbsence_Status",
                table: "TeacherAbsence",
                sql: "[Status] IN (N'Requested', N'Approved', N'Rejected', N'Withdrawn')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Subject_AssessmentType",
                table: "Subject",
                sql: "[AssessmentType] IN (N'Score', N'Comment')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Subject_RegularScoreCount",
                table: "Subject",
                sql: "[RegularScoreCount] BETWEEN 2 AND 4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StaffProfile_Qualification",
                table: "StaffProfile",
                sql: "[Qualification] IS NULL OR [Qualification] IN (N'College', N'Bachelor', N'Master', N'Doctor')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Semester_GradeEntry",
                table: "Semester",
                sql: "[GradeEntryFrom] IS NULL OR [GradeEntryUntil] IS NULL OR [GradeEntryFrom] <= [GradeEntryUntil]");

            migrationBuilder.CreateIndex(
                name: "IX_PupilProfile_PendingCampusId",
                table: "PupilProfile",
                column: "PendingCampusId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PupilProfile_PendingGradeLevel",
                table: "PupilProfile",
                sql: "[PendingGradeLevel] IS NULL OR [PendingGradeLevel] BETWEEN 6 AND 9");

            migrationBuilder.CreateIndex(
                name: "IX_AcademicYear_ResultsApprovedByPersonId",
                table: "AcademicYear",
                column: "ResultsApprovedByPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademicYear_SummerApprovedByPersonId",
                table: "AcademicYear",
                column: "SummerApprovedByPersonId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassReview_ClosedByPersonId",
                table: "ClassReview",
                column: "ClosedByPersonId");

            migrationBuilder.CreateIndex(
                name: "UQ_ClassReview",
                table: "ClassReview",
                columns: new[] { "ClassId", "Term" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConductResult_AcademicYearId",
                table: "ConductResult",
                column: "AcademicYearId");

            migrationBuilder.CreateIndex(
                name: "IX_ConductResult_Class",
                table: "ConductResult",
                columns: new[] { "ClassId", "Term" });

            migrationBuilder.CreateIndex(
                name: "IX_ConductResult_UpdatedByPersonId",
                table: "ConductResult",
                column: "UpdatedByPersonId");

            migrationBuilder.CreateIndex(
                name: "UQ_ConductResult",
                table: "ConductResult",
                columns: new[] { "PupilId", "AcademicYearId", "Term" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GradeUnlock_SemesterId",
                table: "GradeUnlock",
                column: "SemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeUnlock_SubjectId",
                table: "GradeUnlock",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeUnlock_UnlockedByPersonId",
                table: "GradeUnlock",
                column: "UnlockedByPersonId");

            migrationBuilder.CreateIndex(
                name: "UQ_GradeUnlock",
                table: "GradeUnlock",
                columns: new[] { "ClassId", "SubjectId", "SemesterId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RetestScore_AcademicYearId",
                table: "RetestScore",
                column: "AcademicYearId");

            migrationBuilder.CreateIndex(
                name: "IX_RetestScore_SubjectId",
                table: "RetestScore",
                column: "SubjectId");

            migrationBuilder.CreateIndex(
                name: "IX_RetestScore_UpdatedByPersonId",
                table: "RetestScore",
                column: "UpdatedByPersonId");

            migrationBuilder.CreateIndex(
                name: "UQ_RetestScore",
                table: "RetestScore",
                columns: new[] { "PupilId", "AcademicYearId", "SubjectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Score_SemesterId",
                table: "Score",
                column: "SemesterId");

            migrationBuilder.CreateIndex(
                name: "IX_Score_SubjectSemester",
                table: "Score",
                columns: new[] { "SubjectId", "SemesterId" });

            migrationBuilder.CreateIndex(
                name: "IX_Score_UpdatedByPersonId",
                table: "Score",
                column: "UpdatedByPersonId");

            migrationBuilder.CreateIndex(
                name: "UQ_Score",
                table: "Score",
                columns: new[] { "PupilId", "SubjectId", "SemesterId", "Kind", "Seq" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_YearResult_AcademicYearId",
                table: "YearResult",
                column: "AcademicYearId");

            migrationBuilder.CreateIndex(
                name: "IX_YearResult_Class",
                table: "YearResult",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "UQ_YearResult",
                table: "YearResult",
                columns: new[] { "PupilId", "AcademicYearId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AcademicYear_ResultsApprovedBy",
                table: "AcademicYear",
                column: "ResultsApprovedByPersonId",
                principalTable: "Person",
                principalColumn: "PersonId");

            migrationBuilder.AddForeignKey(
                name: "FK_AcademicYear_SummerApprovedBy",
                table: "AcademicYear",
                column: "SummerApprovedByPersonId",
                principalTable: "Person",
                principalColumn: "PersonId");

            migrationBuilder.AddForeignKey(
                name: "FK_PupilProfile_PendingCampus",
                table: "PupilProfile",
                column: "PendingCampusId",
                principalTable: "Campus",
                principalColumn: "CampusId");

            migrationBuilder.AddForeignKey(
                name: "FK_TeacherAbsence_DecidedBy",
                table: "TeacherAbsence",
                column: "DecidedByPersonId",
                principalTable: "Person",
                principalColumn: "PersonId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AcademicYear_ResultsApprovedBy",
                table: "AcademicYear");

            migrationBuilder.DropForeignKey(
                name: "FK_AcademicYear_SummerApprovedBy",
                table: "AcademicYear");

            migrationBuilder.DropForeignKey(
                name: "FK_PupilProfile_PendingCampus",
                table: "PupilProfile");

            migrationBuilder.DropForeignKey(
                name: "FK_TeacherAbsence_DecidedBy",
                table: "TeacherAbsence");

            migrationBuilder.DropTable(
                name: "ClassReview");

            migrationBuilder.DropTable(
                name: "ConductResult");

            migrationBuilder.DropTable(
                name: "GradeUnlock");

            migrationBuilder.DropTable(
                name: "RetestScore");

            migrationBuilder.DropTable(
                name: "Score");

            migrationBuilder.DropTable(
                name: "YearResult");

            migrationBuilder.DropIndex(
                name: "IX_TeacherAbsence_DecidedByPersonId",
                table: "TeacherAbsence");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TeacherAbsence_Status",
                table: "TeacherAbsence");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Subject_AssessmentType",
                table: "Subject");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Subject_RegularScoreCount",
                table: "Subject");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StaffProfile_Qualification",
                table: "StaffProfile");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Semester_GradeEntry",
                table: "Semester");

            migrationBuilder.DropIndex(
                name: "IX_PupilProfile_PendingCampusId",
                table: "PupilProfile");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PupilProfile_PendingGradeLevel",
                table: "PupilProfile");

            migrationBuilder.DropIndex(
                name: "IX_AcademicYear_ResultsApprovedByPersonId",
                table: "AcademicYear");

            migrationBuilder.DropIndex(
                name: "IX_AcademicYear_SummerApprovedByPersonId",
                table: "AcademicYear");

            migrationBuilder.DropColumn(
                name: "DecidedByPersonId",
                table: "TeacherAbsence");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "TeacherAbsence");

            migrationBuilder.DropColumn(
                name: "AssessmentType",
                table: "Subject");

            migrationBuilder.DropColumn(
                name: "RegularScoreCount",
                table: "Subject");

            migrationBuilder.DropColumn(
                name: "Qualification",
                table: "StaffProfile");

            migrationBuilder.DropColumn(
                name: "Specialization",
                table: "StaffProfile");

            migrationBuilder.DropColumn(
                name: "GradeEntryFrom",
                table: "Semester");

            migrationBuilder.DropColumn(
                name: "GradeEntryUntil",
                table: "Semester");

            migrationBuilder.DropColumn(
                name: "EntranceScore",
                table: "PupilProfile");

            migrationBuilder.DropColumn(
                name: "PendingCampusId",
                table: "PupilProfile");

            migrationBuilder.DropColumn(
                name: "PendingGradeLevel",
                table: "PupilProfile");

            migrationBuilder.DropColumn(
                name: "ResultsApprovedAt",
                table: "AcademicYear");

            migrationBuilder.DropColumn(
                name: "ResultsApprovedByPersonId",
                table: "AcademicYear");

            migrationBuilder.DropColumn(
                name: "SummerApprovedAt",
                table: "AcademicYear");

            migrationBuilder.DropColumn(
                name: "SummerApprovedByPersonId",
                table: "AcademicYear");

            migrationBuilder.RenameColumn(
                name: "RejectReason",
                table: "TeacherAbsence",
                newName: "ReturnReason");

            migrationBuilder.RenameColumn(
                name: "DecidedAt",
                table: "TeacherAbsence",
                newName: "SubmittedAt");

            migrationBuilder.AddColumn<string>(
                name: "ProposedAction",
                table: "TeachingSession",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProposedTeacherId",
                table: "TeachingSession",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_TeachingSession_ProposedTeacherId",
                table: "TeachingSession",
                column: "ProposedTeacherId");

            migrationBuilder.AddForeignKey(
                name: "FK_Session_ProposedTeacher",
                table: "TeachingSession",
                column: "ProposedTeacherId",
                principalTable: "StaffProfile",
                principalColumn: "StaffId");
        }
    }
}
