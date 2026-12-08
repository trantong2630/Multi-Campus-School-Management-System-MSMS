using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Iam.Services;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Sch.Services;
using static MSMS.Tests.Modules.Sch.SchTestSupport;

namespace MSMS.Tests.Modules.Sch;

/// <summary>SCH-06 (4.2.35–4.2.38): kết chuyển năm học — tạo lớp năm mới, kết chuyển cả lớp theo kết quả năm học đã duyệt (BR-09, BR-33).</summary>
public class RolloverTests
{
    private const int Campus1 = 1, Campus2 = 2, Year1 = 1, Year2 = 2;
    private const int C6A1 = 11, C7A1 = 12, C9A1 = 13, C6B1 = 14;
    private const int Left = 103, Graduated = 104;
    private static readonly DateOnly Year1End = D(2027, 5, 31), Year2Start = D(2027, 9, 5);

    // ---- Quy tắc gợi ý ----
    [Theory]
    [InlineData(6, 7)]
    [InlineData(8, 9)]
    public void NextGrade_IsOnePlus(byte grade, byte expected) => Assert.Equal(expected, RolloverRules.NextGrade(grade));

    [Fact]
    public void NextGrade_ForGrade9_HasNoSuggestion() => Assert.Null(RolloverRules.NextGrade(9));

    [Theory]
    [InlineData("6A1", 6, 7, "7A1")]
    [InlineData("Lớp 6B", 6, 7, "Lớp 7B")]
    [InlineData("8C", 8, 9, "9C")]
    [InlineData("6A6", 6, 7, "7A6")]            // chỉ thay lần đầu
    [InlineData("16A", 6, 7, "16A")]            // số 6 nằm trong số khác thì không đụng
    [InlineData("Chuyên Toán", 6, 7, "Chuyên Toán")]   // không có số khối thì giữ nguyên
    public void SuggestName_ReplacesTheStandaloneGradeDigit(string name, byte oldGrade, byte newGrade, string expected) =>
        Assert.Equal(expected, RolloverRules.SuggestName(name, oldGrade, newGrade));

    // ---- Dựng dữ liệu ----
    private static (MsmsDbContext Db, RolloverService Service) Create()
    {
        var db = NewDb();
        AddCampus(db, Campus1, "Phân hiệu 1");
        AddCampus(db, Campus2, "Phân hiệu 2");
        AddYear(db, Year1, "2026-2027", D(2026, 9, 5), Year1End, current: true);
        AddYear(db, Year2, "2027-2028", Year2Start, D(2028, 5, 31));
        AddClass(db, C6A1, Campus1, Year1, "6A1", 6);
        AddClass(db, C7A1, Campus1, Year1, "7A1", 7);
        AddClass(db, C9A1, Campus1, Year1, "9A1", 9);
        AddClass(db, C6B1, Campus2, Year1, "6B1", 6);

        foreach (var (id, status) in new[] { (101, "Studying"), (102, "Studying"), (Left, "Studying"), (Graduated, "Graduated"), (105, "Studying"), (106, "Studying") })
        {
            db.Person.Add(new Person { PersonId = id, PersonType = "Student", PersonCode = $"HS{id}", FullName = $"Học sinh {id}", CreatedAt = DateTime.UtcNow });
            db.StudentProfile.Add(new StudentProfile { StudentId = id, Status = status });
        }
        db.Enrollment.AddRange(
            Enroll(101, C6A1), Enroll(102, C6A1),
            Enroll(Left, C6A1, end: D(2026, 12, 31)),   // chuyển đi giữa năm
            Enroll(Graduated, C6A1),                    // trạng thái không còn học
            Enroll(105, C7A1), Enroll(106, C9A1));
        AddStaff(db, 50, "Giáo viên chủ nhiệm");
        db.HomeroomAssignment.Add(new HomeroomAssignment { ClassId = C6A1, StaffId = 50, StartDate = D(2026, 9, 5), CreatedAt = DateTime.UtcNow });
        db.SaveChanges();
        var clock = ClockAt(D(2027, 6, 10));
        var user = UserOf(AccountTypes.OfficeStaff);
        var enrollments = new EnrollmentService(db, clock, user, new ScopeResolver(db, user, clock), new AuditWriter(db, user, clock),
            new SessionService(db, clock, Options.Create(new JwtOptions())));
        return (db, new RolloverService(db, clock, enrollments));
    }

    /// <summary>Hiệu trưởng đã duyệt kết quả năm học 1 với kết quả cuối năm cho từng học sinh (lớp lấy theo ghi danh cuối năm).</summary>
    private static void Approve(MsmsDbContext db, params (int Student, string? Outcome)[] results)
    {
        foreach (var (student, outcome) in results)
        {
            var classId = db.Enrollment.Where(e => e.StudentId == student).Select(e => e.ClassId).First();
            db.YearResult.Add(new YearResult
            {
                StudentId = student, AcademicYearId = Year1, ClassId = classId, AcademicLevel = Grading.Pass, Conduct = Grading.Good,
                NeedsRetest = outcome is null, Outcome = outcome, CreatedAt = DateTime.UtcNow,
            });
        }
        db.AcademicYear.Find(Year1)!.ResultsApprovedAt = DateTime.UtcNow;
        db.SaveChanges();
    }

    private static Enrollment Enroll(int student, int classId, DateOnly? end = null) =>
        new() { StudentId = student, ClassId = classId, StartDate = D(2026, 9, 5), EndDate = end, CreatedAt = DateTime.UtcNow };

    private static RolloverClassItem Item(int source, string name, byte grade) => new(source, name, grade);

    // ---- 4.2.35 Gợi ý ----
    [Fact]
    public async Task Overview_SuggestsTheNextGradeName_AndNothingForGrade9()
    {
        var (_, svc) = Create();

        var rows = await svc.OverviewAsync(Year1, Year2, null);

        Assert.Equal(["6A1", "6B1", "7A1", "9A1"], rows.Select(r => r.SourceName));   // theo khối rồi tên, rồi phân hiệu
        var r6 = rows.Single(r => r.SourceName == "6A1");
        Assert.Equal("7A1", r6.SuggestedName);
        Assert.Equal((byte)7, r6.SuggestedGrade);
        Assert.Null(rows.Single(r => r.SourceName == "9A1").SuggestedGrade);   // khối 9 hoàn thành chương trình, không có lớp kế tiếp
        Assert.All(rows, r => Assert.Null(r.Target));
    }

    [Fact]
    public async Task Overview_CountsOnlyStudentsStillStudyingOnTheLastDayOfTheOldYear()
    {
        var (_, svc) = Create();

        var rows = await svc.OverviewAsync(Year1, Year2, null);

        Assert.Equal(2, rows.Single(r => r.SourceName == "6A1").StudentCount);   // 101, 102; bỏ em đã chuyển đi và em đã tốt nghiệp
        Assert.Equal(1, rows.Single(r => r.SourceName == "7A1").StudentCount);
    }

    [Fact]
    public async Task Overview_FiltersByCampus()
    {
        var (_, svc) = Create();
        Assert.Equal(["6B1"], (await svc.OverviewAsync(Year1, Year2, Campus2)).Select(r => r.SourceName));
    }

    [Fact]
    public async Task Overview_TargetClass_IsFoundByCopyLink_OrByMatchingNameAndGradeInTheSameCampus()
    {
        var (db, svc) = Create();
        await svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "7A1", 7)]));   // có liên kết lớp gốc
        AddClass(db, 31, Campus1, Year2, "8A1", 8);                                                        // tạo tay, không liên kết

        var rows = await svc.OverviewAsync(Year1, Year2, null);

        Assert.Equal("7A1", rows.Single(r => r.SourceName == "6A1").Target!.Name);
        Assert.Equal("8A1", rows.Single(r => r.SourceName == "7A1").Target!.Name);   // gợi ý 8A1, cùng phân hiệu, cùng khối 8
        Assert.Null(rows.Single(r => r.SourceName == "6B1").Target);
    }

    [Fact]
    public async Task Overview_Grade9_HasNoTargetClassBecauseTheyGraduate()
    {
        var (db, svc) = Create();
        AddClass(db, 32, Campus1, Year2, "9A1", 9);

        Assert.Null((await svc.OverviewAsync(Year1, Year2, null)).Single(r => r.SourceName == "9A1").Target);
    }

    [Fact]
    public async Task Overview_NewYearMustComeAfterTheOldYear()
    {
        var (_, svc) = Create();
        await Assert.ThrowsAsync<ApiException>(() => svc.OverviewAsync(Year2, Year1, null));
        await Assert.ThrowsAsync<ApiException>(() => svc.OverviewAsync(Year1, Year1, null));
    }

    // ---- 4.2.36 Tạo lớp ----
    [Fact]
    public async Task CreateClasses_MakesActiveClassesInTheNewYear_WithSourceLinkAndNothingElseCopied()
    {
        var (db, svc) = Create();

        var result = await svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "7A1", 7), Item(C6B1, "7B1", 7)]));

        Assert.Equal(2, result.Created);
        var created = await db.Class.Where(c => c.AcademicYearId == Year2).OrderBy(c => c.Name).ToListAsync();
        Assert.Equal(["7A1", "7B1"], created.Select(c => c.Name));
        Assert.All(created, c => Assert.True(c.IsActive));
        Assert.Equal([Campus1, Campus2], created.Select(c => c.CampusId));
        Assert.Equal([C6A1, C6B1], created.Select(c => c.CopiedFromClassId!.Value));
        // không mang theo trách nhiệm, thời khóa biểu hay học sinh của lớp cũ
        Assert.Equal(1, await db.HomeroomAssignment.CountAsync());
        Assert.Empty(db.TimetableEntry);
        Assert.Empty(db.TeachingSession);
        Assert.Equal(6, await db.Enrollment.CountAsync());
    }

    [Fact]
    public async Task CreateClasses_AllowsTheSameNameInAnotherCampus()
    {
        var (_, svc) = Create();
        var result = await svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "7A1", 7), Item(C6B1, "7A1", 7)]));
        Assert.Equal(2, result.Created);
    }

    [Fact]
    public async Task CreateClasses_DuplicateNameInTheListOrInTheNewYear_RejectsEverything()
    {
        var (db, svc) = Create();
        AddClass(db, 33, Campus1, Year2, "8A1", 8);

        await Assert.ThrowsAsync<ApiException>(() => svc.CreateClassesAsync(
            new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "7A1", 7), Item(C7A1, "7A1", 7)])));   // trùng trong danh sách
        await Assert.ThrowsAsync<ApiException>(() => svc.CreateClassesAsync(
            new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "7A1", 7), Item(C7A1, " 8a1 ", 8)])));   // trùng lớp đã có (không phân biệt hoa thường)

        Assert.Equal(1, await db.Class.CountAsync(c => c.AcademicYearId == Year2));   // không tạo lớp nào, kể cả lớp hợp lệ đứng trước
    }

    [Fact]
    public async Task CreateClasses_RunningTwice_DoesNotCreateASecondClassForTheSameSource()
    {
        var (db, svc) = Create();
        await svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "7A1", 7)]));

        var ex = await Assert.ThrowsAsync<ApiException>(() => svc.CreateClassesAsync(
            new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "7A9", 7)])));

        Assert.Contains("đã có lớp tương ứng", ex.Message);
        Assert.Equal(1, await db.Class.CountAsync(c => c.AcademicYearId == Year2));
    }

    [Fact]
    public async Task CreateClasses_InvalidInput_IsRejected()
    {
        var (_, svc) = Create();

        await Assert.ThrowsAsync<ApiException>(() => svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [])));                          // rỗng
        await Assert.ThrowsAsync<ApiException>(() => svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(C9A1, "10A1", 10)])));    // khối 10
        await Assert.ThrowsAsync<ApiException>(() => svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "  ", 7)])));       // thiếu tên
        await Assert.ThrowsAsync<ApiException>(() => svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(9999, "7A1", 7)])));      // lớp gốc không có
        await Assert.ThrowsAsync<ApiException>(() => svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "7A1", 7), Item(C6A1, "7A2", 7)])));   // một lớp gốc hai lần
    }

    [Fact]
    public async Task CreateClasses_ForSourcesOfAnotherYear_IsRejected()
    {
        var (db, svc) = Create();
        AddClass(db, 34, Campus1, Year2, "7Z", 7);   // lớp thuộc chính năm đích
        await Assert.ThrowsAsync<ApiException>(() => svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(34, "8Z", 8)])));
    }

    // ---- 4.2.37 Chuyển nguyên lớp ----
    private static async Task<(MsmsDbContext Db, RolloverService Svc, int TargetOf6A1)> WithTarget()
    {
        var (db, svc) = Create();
        var created = await svc.CreateClassesAsync(new RolloverCreateRequest(Year1, Year2, [Item(C6A1, "7A1", 7)]));
        return (db, svc, created.Classes.Single().ClassId);
    }

    // ---- 4.2.37 Kết chuyển theo kết quả năm học ----
    private const int N7A1 = 41, N6A1 = 42;

    private static void NewYearClasses(MsmsDbContext db)
    {
        AddClass(db, N7A1, Campus1, Year2, "7A1", 7);
        AddClass(db, N6A1, Campus1, Year2, "6A1", 6);
    }

    [Fact]
    public async Task Move_BeforeThePrincipalApprovesTheResults_IsRejected()
    {
        var (db, svc) = Create();
        NewYearClasses(db);

        var ex = await Assert.ThrowsAsync<ApiException>(() => svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, N7A1)])));

        Assert.Contains("duyệt kết quả", ex.Message);
        Assert.Empty(db.Enrollment.Where(e => e.ClassId == N7A1));
    }

    [Fact]
    public async Task Move_PromotedGoToTheNextGrade_RetainedWaitForPlacement_OldYearUntouched()
    {
        var (db, svc) = Create();
        NewYearClasses(db);
        Approve(db, (101, Grading.Promoted), (102, Grading.Retained));

        var result = await svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, N7A1)]));

        Assert.Equal((1, 1, 0), (result.Promoted, result.Retained, result.Graduated));
        var moved = await db.Enrollment.SingleAsync(e => e.ClassId == N7A1);
        Assert.Equal((101, Year2Start), (moved.StudentId, moved.StartDate));
        var stay = await db.StudentProfile.FindAsync(102);
        Assert.Equal(((byte?)6, (int?)Campus1), (stay!.PendingGradeLevel, stay.PendingCampusId));
        Assert.Equal(4, await db.Enrollment.CountAsync(e => e.ClassId == C6A1 && e.EndDate == null || e.ClassId == C6A1 && e.StudentId == Left));
    }

    [Fact]
    public async Task Move_AStudentWithoutAFinalOutcome_BlocksTheWholeRequest()
    {
        var (db, svc) = Create();
        NewYearClasses(db);
        Approve(db, (101, Grading.Promoted), (102, null));   // còn chờ xét hè

        var ex = await Assert.ThrowsAsync<ApiException>(() => svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, N7A1)])));

        Assert.Contains("Học sinh 102", ex.Message);
        Assert.Empty(db.Enrollment.Where(e => e.ClassId == N7A1));
    }

    [Fact]
    public async Task Move_TargetMustBeTheNextGradeOfTheNewYear()
    {
        var (db, svc) = Create();
        NewYearClasses(db);
        Approve(db, (101, Grading.Promoted), (102, Grading.Promoted));

        await Assert.ThrowsAsync<ApiException>(() => svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, N6A1)])));   // cùng khối
        await Assert.ThrowsAsync<ApiException>(() => svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, null)])));   // thiếu lớp đích
        await Assert.ThrowsAsync<ApiException>(() => svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, C7A1)])));   // lớp năm cũ
        Assert.Empty(db.Enrollment.Where(e => e.ClassId == N6A1));
    }

    [Fact]
    public async Task Move_Grade9_CompletedStudentsGraduate_WithoutATargetClass()
    {
        var (db, svc) = Create();
        Approve(db, (106, Grading.Graduated));

        var result = await svc.MoveStudentsAsync(new([new RolloverMovePair(C9A1, null)]));

        Assert.Equal(1, result.Graduated);
        Assert.Equal("Graduated", (await db.StudentProfile.FindAsync(106))!.Status);
    }

    [Fact]
    public async Task Move_AClassAlreadyRolledOver_IsRefused_AndNothingChanges()
    {
        var (db, svc) = Create();
        NewYearClasses(db);
        Approve(db, (101, Grading.Promoted), (102, Grading.Retained));
        await svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, N7A1)]));
        // Hiệu phó đã xếp em ở lại vào lớp năm mới: em hết chờ xếp lớp.
        var stay = (await db.StudentProfile.FindAsync(102))!;
        (stay.PendingGradeLevel, stay.PendingCampusId) = (null, null);
        db.Enrollment.Add(new Enrollment { StudentId = 102, ClassId = N7A1, StartDate = Year2Start, CreatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<ApiException>(() => svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, N7A1)])));

        Assert.Contains("đã kết chuyển", ex.Message);
        Assert.Null((await db.StudentProfile.FindAsync(102))!.PendingGradeLevel);
        Assert.Equal(2, await db.Enrollment.CountAsync(e => e.ClassId == N7A1));
    }

    [Fact]
    public async Task Overview_CountsOutcomes_AndMarksAClassDone()
    {
        var (db, svc) = Create();
        NewYearClasses(db);
        Approve(db, (101, Grading.Promoted), (102, Grading.Retained));

        var before = (await svc.OverviewAsync(Year1, Year2, null)).Single(r => r.SourceName == "6A1");
        await svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, N7A1)]));
        var after = (await svc.OverviewAsync(Year1, Year2, null)).Single(r => r.SourceName == "6A1");

        Assert.Equal((1, 1, 0, false), (before.Promoted, before.Retained, before.Undecided, before.Done));
        Assert.Equal(N7A1, before.Target!.ClassId);   // 6A1 → 7A1 cùng phân hiệu
        Assert.True(after.Done);
    }

    [Fact]
    public async Task Students_ShowTheOutcomeAndTheNewClass()
    {
        var (db, svc) = Create();
        NewYearClasses(db);
        Approve(db, (101, Grading.Promoted), (102, Grading.Retained));
        await svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, N7A1)]));

        var list = await svc.StudentsAsync(C6A1, Year2);

        Assert.Equal(["Học sinh 101", "Học sinh 102"], list.Select(s => s.FullName));
        Assert.Equal(("7A1", Grading.Promoted), (list[0].NewClassName, list[0].Outcome));
        Assert.True(list[1].Waiting);
    }

    [Fact]
    public async Task Undo_RemovesTheNewEnrollments_AndTheWaitingList_BeforeTheNewYearStarts()
    {
        var (db, svc) = Create();
        NewYearClasses(db);
        Approve(db, (101, Grading.Promoted), (102, Grading.Retained));
        await svc.MoveStudentsAsync(new([new RolloverMovePair(C6A1, N7A1)]));

        Assert.Equal(2, await svc.UndoAsync(new RolloverUndoRequest(C6A1, Year2)));

        Assert.Empty(db.Enrollment.Where(e => e.ClassId == N7A1));
        Assert.Null((await db.StudentProfile.FindAsync(102))!.PendingGradeLevel);
    }
}
