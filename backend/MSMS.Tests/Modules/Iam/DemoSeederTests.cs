using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Api.Modules.Iam.Dtos;
using MSMS.Api.Modules.Lrn.Services;
using MSMS.Api.Modules.Sch.Services;

namespace MSMS.Tests.Modules.Iam;

/// <summary>
/// Seeder demo: dựng sẵn trường THCS Lạc Sơn (danh mục nền, 30 cán bộ có bằng cấp, 45 học sinh đã xếp lớp, 18 học sinh chờ xếp lớp,
/// 61 phụ huynh, trách nhiệm), năm học hiện hành giữa học kỳ I và năm học cũ đã duyệt kết quả; mọi người có tài khoản
/// Hoạt động với cùng mật khẩu; chỉ chạy khi chưa có tài khoản nào.
/// </summary>
public class DemoSeederTests
{
    private static Task Run(AuthTestFixture f)
    {
        var n = 0;
        return DemoSeeder.RunAsync(f.Db, f.Clock, NullLogger.Instance, _ => Task.FromResult(++n));
    }

    [Fact]
    public async Task EmptyDatabase_GivesEveryoneAnActiveAccountWithTheSamePassword()
    {
        using var f = new AuthTestFixture();

        await Run(f);

        var accounts = await f.Db.Account.ToListAsync();
        Assert.Equal(179, accounts.Count);
        Assert.All(accounts, a => Assert.Equal(AccountStatuses.Active, a.Status));   // không bắt đổi mật khẩu
        Assert.All(accounts, a => Assert.NotEqual(DemoSeeder.Password, a.PasswordHash));   // lưu băm, không lưu mật khẩu
        Assert.Equal(1, accounts.Count(a => a.AccountType == AccountTypes.SchoolAdmin));
        Assert.Equal(1, accounts.Count(a => a.AccountType == AccountTypes.Principal));
        Assert.Equal(2, accounts.Count(a => a.AccountType == AccountTypes.VicePrincipal));
        Assert.Equal(1, accounts.Count(a => a.AccountType == AccountTypes.OfficeStaff));
        Assert.Equal(26, accounts.Count(a => a.AccountType == AccountTypes.Teacher));
        Assert.Equal(75, accounts.Count(a => a.AccountType == AccountTypes.Student));
        Assert.Equal(73, accounts.Count(a => a.AccountType == AccountTypes.Parent));

        foreach (var username in new[] { DemoSeeder.Username, accounts.First(a => a.AccountType == AccountTypes.Teacher).Username,
                     accounts.First(a => a.AccountType == AccountTypes.Parent).Username })
            Assert.NotNull(await f.Auth.LoginAsync(new LoginRequest(username, DemoSeeder.Password), "test-device"));
    }

    [Fact]
    public async Task EmptyDatabase_SeedsTheGroundworkPlacementsLinksAndResponsibilities()
    {
        using var f = new AuthTestFixture();

        await Run(f);

        Assert.Equal(1, await f.Db.SchoolProfile.CountAsync());
        Assert.Equal(2, await f.Db.Campus.CountAsync());
        Assert.Equal(4, await f.Db.SubjectDepartment.CountAsync());
        Assert.Equal(["GDTC", "KHTN", "TIN", "TOAN", "VAN"], await f.Db.Subject.OrderBy(s => s.Abbreviation).Select(s => s.Abbreviation).ToListAsync());
        Assert.Equal("GDTC", (await f.Db.Subject.SingleAsync(s => s.AssessmentType == Grading.Comment)).Abbreviation);
        Assert.Equal(10, await f.Db.PeriodSlot.CountAsync());
        Assert.Equal("2026-2027", (await f.Db.AcademicYear.SingleAsync(y => y.IsCurrent)).Name);
        Assert.Equal(["2025-2026", "2026-2027", "2027-2028"], await f.Db.AcademicYear.OrderBy(y => y.StartDate).Select(y => y.Name).ToListAsync());
        Assert.Equal(6, await f.Db.Semester.CountAsync());
        Assert.Equal(9, await f.Db.Class.CountAsync(c => c.AcademicYear.IsCurrent));
        Assert.Equal(30, await f.Db.StaffProfile.CountAsync());
        Assert.Equal(30, await f.Db.StaffProfile.CountAsync(s => s.Qualification != null && s.HireDate != null));
        // Giáo viên nào cũng có chuyên môn; Hiệu trưởng, hiệu phó và nhân viên văn phòng không dạy nên không có
        Assert.Equal(26, await f.Db.StaffProfile.CountAsync(s => s.TeacherAbbr != null && s.StaffSpecialization.Any()));
        Assert.False(await f.Db.StaffProfile.AnyAsync(s => s.TeacherAbbr == null && s.StaffSpecialization.Any()));
        Assert.Equal(["TIN", "TOAN"], await f.Db.StaffSpecialization.Where(x => x.Staff.TeacherAbbr == "HUNGDH01")
            .Select(x => x.Subject.Abbreviation).OrderBy(a => a).ToListAsync());
        Assert.Equal(45, await f.Db.Enrollment.CountAsync(e => e.Class.AcademicYear.IsCurrent));
        Assert.Equal(75, await f.Db.ParentStudentLink.CountAsync());
        // 18 em lớp 6 mới chờ xếp lớp (12 phân hiệu chính, 6 phân hiệu 2), đều có điểm khảo sát và chưa có lớp
        var waiting = await f.Db.StudentProfile.Where(s => s.PendingGradeLevel == 6).ToListAsync();
        Assert.Equal(18, waiting.Count);
        Assert.All(waiting, s => Assert.InRange(s.EntranceScore!.Value, 0m, PlacementRules.MaxEntranceScore));
        Assert.Equal([6, 12], waiting.GroupBy(s => s.PendingCampusId).Select(g => g.Count()).Order());
        Assert.False(await f.Db.Enrollment.AnyAsync(e => e.StudentId == waiting[0].StudentId));
        // phụ huynh Đặng Anh Hậu (cùng số điện thoại) là một người, liên kết hai con
        var hau = await f.Db.Person.SingleAsync(p => p.FullName == "Đặng Anh Hậu");
        Assert.Equal(2, await f.Db.ParentStudentLink.CountAsync(l => l.ParentId == hau.PersonId));
        // phụ huynh Dương Hữu Bình có con lớp 8A1 và con lớp 6 mới chờ xếp lớp
        var binh = await f.Db.Person.SingleAsync(p => p.FullName == "Dương Hữu Bình");
        Assert.Equal(2, await f.Db.ParentStudentLink.CountAsync(l => l.ParentId == binh.PersonId));
        Assert.Equal(2, await f.Db.CampusLeadership.CountAsync());
        Assert.Equal(4, await f.Db.DepartmentHead.CountAsync());
        Assert.Equal(9, await f.Db.HomeroomAssignment.CountAsync(h => h.Class.AcademicYear.IsCurrent));
    }

    [Fact]
    public async Task CurrentYear_HasAPublishedFirstTermTimetableAttendanceUpToYesterdayAndPartialMarks()
    {
        using var f = new AuthTestFixture();
        await Run(f);
        var today = f.Clock.Today;
        var year = await f.Db.AcademicYear.SingleAsync(y => y.IsCurrent);
        var sem1 = await f.Db.Semester.SingleAsync(s => s.AcademicYearId == year.AcademicYearId && s.SemesterNo == 1);
        var sem2 = await f.Db.Semester.SingleAsync(s => s.AcademicYearId == year.AcademicYearId && s.SemesterNo == 2);

        // học kỳ I: mỗi phân hiệu một phiên bản đã phát hành, mỗi lớp 35 tiết mỗi tuần (sáng 3, chiều 4), không giáo viên nào trùng giờ;
        // thứ Ba của chủ nhiệm 6A1 chỉ có sáng tiết 1–2 và chiều tiết 1–2 Toán 6A1; học kỳ II để demo import
        Assert.Equal(2, await f.Db.TimetableVersion.CountAsync(v => v.SemesterId == sem1.SemesterId && v.Status == "Published"));
        Assert.False(await f.Db.TimetableVersion.AnyAsync(v => v.SemesterId == sem2.SemesterId));
        var entries = await f.Db.TimetableEntry.Where(e => e.Version.SemesterId == sem1.SemesterId).ToListAsync();
        Assert.All(entries.GroupBy(e => e.ClassId), g => Assert.Equal(35, g.Count()));
        Assert.Equal(entries.Count, entries.Select(e => (e.TeacherId, e.DayOfWeek, e.PeriodSlotId)).Distinct().Count());
        var homerooms = await f.Db.HomeroomAssignment.Where(h => h.Class.AcademicYearId == year.AcademicYearId).ToListAsync();
        Assert.All(homerooms, h => Assert.Contains(entries, e => e.ClassId == h.ClassId && e.TeacherId == h.StaffId));   // chủ nhiệm dạy lớp mình
        var a1 = await f.Db.Class.SingleAsync(c => c.AcademicYearId == year.AcademicYearId && c.Name == "6A1");
        var a1Homeroom = homerooms.Single(h => h.ClassId == a1.ClassId).StaffId;
        var tuesday = await f.Db.TimetableEntry.Where(e => e.Version.SemesterId == sem1.SemesterId && e.TeacherId == a1Homeroom && e.DayOfWeek == 3)
            .OrderByDescending(e => e.PeriodSlot.SessionOfDay).ThenBy(e => e.PeriodSlot.PeriodNo)
            .Select(e => $"{e.PeriodSlot.SessionOfDay} {e.PeriodSlot.PeriodNo} {e.Class.Name} {e.Subject.Abbreviation}").ToListAsync();
        Assert.Equal(["Morning 1 6A1 TOAN", "Morning 2 6A1 TOAN", "Afternoon 1 6A1 TOAN", "Afternoon 2 6A1 TOAN"], tuesday);

        // điểm danh đủ mọi tiết đã qua, chưa có tiết nào từ hôm nay
        var sessions = await f.Db.TeachingSession.Where(s => s.Class.AcademicYearId == year.AcademicYearId).Include(s => s.AttendanceRecord).ToListAsync();
        Assert.Contains(sessions, s => s.SessionDate == sem1.EndDate.AddDays(-1) || s.SessionDate > today);
        Assert.All(sessions.Where(s => s.SessionDate < today && s.Status == "Scheduled"), s => Assert.Equal(5, s.AttendanceRecord.Count));
        Assert.All(sessions.Where(s => s.SessionDate >= today), s => Assert.Empty(s.AttendanceRecord));
        Assert.DoesNotContain(sessions, s => s.SessionDate == new DateOnly(2027, 1, 1));   // ngày nghỉ không có tiết

        // điểm: 7 lớp có đủ thường xuyên và giữa kỳ, chưa có cuối kỳ; 6A1 và 6A3 để trống
        var scores = await f.Db.Score.Where(s => s.SemesterId == sem1.SemesterId).Include(s => s.Student).ToListAsync();
        Assert.DoesNotContain(scores, s => s.Kind == Grading.Final);
        var graded = await f.Db.Enrollment.Where(e => e.Class.AcademicYearId == year.AcademicYearId && !DemoSeeder.UngradedClasses.Contains(e.Class.Name))
            .Select(e => e.StudentId).ToListAsync();
        Assert.Equal(35, graded.Count);
        Assert.Equal(graded.Order(), scores.Select(s => s.StudentId).Distinct().Order());
        Assert.Equal(35 * (4 + 2 + 4 + 4 + 3 + 5), scores.Count);   // thường xuyên Toán, Tin, KHTN, Văn, GDTC + 5 môn giữa kỳ
        Assert.All(scores.Where(s => s.Value != null), s => Assert.InRange(s.Value!.Value, 0m, 10m));

        // không có đơn nghỉ nào (người demo tự gửi), nên mọi tiết vẫn theo thời khóa biểu
        Assert.False(await f.Db.LeaveRequest.AnyAsync());
        Assert.False(await f.Db.TeacherAbsence.AnyAsync());
        Assert.All(sessions, s => { Assert.Equal("Scheduled", s.Status); Assert.Null(s.TeacherAbsenceId); });

        // nghỉ Tết một đợt liền 10 ngày (không khai Chủ nhật)
        var tet = await f.Db.Holiday.Where(h => h.AcademicYearId == year.AcademicYearId && h.Reason == "Tết Nguyên đán").Select(h => h.HolidayDate).OrderBy(d => d).ToListAsync();
        Assert.Equal(10, tet.Count);
        Assert.Equal((new DateOnly(2027, 2, 3), new DateOnly(2027, 2, 13)), (tet[0], tet[^1]));
    }

    [Fact]
    public async Task PastYear_IsApprovedWithEveryOutcomeAndMatchesTheGradingRules()
    {
        using var f = new AuthTestFixture();
        await Run(f);
        var year = await f.Db.AcademicYear.Include(y => y.Semester).SingleAsync(y => y.Name == "2025-2026");
        Assert.NotNull(year.ResultsApprovedAt);
        Assert.Null(year.SummerApprovedAt);

        var results = await f.Db.YearResult.Where(r => r.AcademicYearId == year.AcademicYearId).Include(r => r.Student).ThenInclude(s => s.Student)
            .ToDictionaryAsync(r => r.Student.Student.FullName);
        Assert.Equal(12, results.Count);
        void Is(string name, string? title, bool retest, bool summer, string? outcome)
        {
            var r = results[name];
            Assert.Equal((title, retest, summer, outcome), (r.Title, r.NeedsRetest, r.NeedsSummerTraining, r.Outcome));
        }
        Is("Nguyễn Hải Đăng", Grading.Outstanding, false, false, Grading.Promoted);
        Is("Trần Mai Anh", Grading.Excellent, false, false, Grading.Promoted);
        Is("Lê Văn Hùng", null, false, false, Grading.Promoted);
        Is("Phạm Minh Châu", null, true, false, null);
        Is("Hoàng Đức Long", null, false, true, null);
        Is("Vũ Hồng Nhung", null, false, false, Grading.Retained);
        Is("Đỗ Minh Quân", Grading.Excellent, false, false, Grading.Graduated);
        Is("Bùi Thanh Hà", null, false, false, Grading.Graduated);
        Is("Ngô Văn Toàn", null, false, false, Grading.Graduated);
        Is("Lý Thu Hằng", null, false, false, Grading.Graduated);
        Is("Trịnh Văn Khải", null, true, false, null);
        Is("Đặng Thị Yến", null, true, true, null);
        Assert.True(results["Vũ Hồng Nhung"].AbsentDays > Grading.MaxAbsentDays);

        // kết quả đã chụp khớp đúng cách hệ thống tự tính lại từ điểm, rèn luyện và điểm danh (như màn Kết quả học tập)
        var summaries = new ClassSummaryService(f.Db, f.Clock, null!, new GradeData(f.Db));
        var semesters = year.Semester.OrderBy(s => s.SemesterNo).ToList();
        foreach (var cls in await f.Db.Class.Where(c => c.AcademicYearId == year.AcademicYearId).ToListAsync())
        {
            var computed = await summaries.ComputeAsync(cls, year, semesters, Grading.YearTerm);
            Assert.Equal(6, computed.Rows.Count);
            Assert.Equal(5, computed.Subjects.Count);
            foreach (var row in computed.Rows)
            {
                var saved = results[row.Pupil.FullName];
                Assert.Equal((saved.AcademicLevel, saved.Conduct, saved.AbsentDays, saved.Title), (row.AcademicLevel!, row.Conduct!, row.AbsentDays, row.Title));
            }
        }
        // chưa kết chuyển: chưa em nào có lớp năm hiện hành
        var ids = results.Values.Select(r => r.StudentId).ToList();
        Assert.False(await f.Db.Enrollment.AnyAsync(e => ids.Contains(e.StudentId) && e.Class.AcademicYear.IsCurrent));
    }

    [Fact]
    public async Task EmptyDatabase_StoresTheSchoolProfileWhereTheScreenReadsIt()
    {
        using var f = new AuthTestFixture();

        await Run(f);

        var profile = await f.Db.SchoolProfile.SingleAsync();
        Assert.Equal(SchoolProfileService.ProfileId, profile.SchoolProfileId);   // màn thông tin trường chỉ đọc bản ghi Id này
        Assert.Equal("THCS Lạc Sơn", profile.Name);
        Assert.Equal("https://msms.io.vn", profile.Website);
    }

    [Fact]
    public async Task EmptyDatabase_SeedsAQuestionBankAndGradedHomework()
    {
        using var f = new AuthTestFixture();

        await Run(f);

        // Ngân hàng câu hỏi: mọi câu Sẵn dùng, có độ khó, bộ lựa chọn hợp lệ; đủ bốn mức độ
        var questions = await f.Db.Question.Include(q => q.QuestionOption).ToListAsync();
        Assert.True(questions.Count >= 40);
        Assert.All(questions, q =>
        {
            Assert.Equal(QuestionStatuses.Ready, q.Status);
            Assert.True(Difficulties.IsValid(q.Difficulty));
            Assert.Null(QuizRules.CheckOptions(q.QuestionOption.OrderBy(o => o.OptionLabel).Select(o => new OptionInput(o.OptionLabel, o.Content, o.IsCorrect)).ToList()));
        });
        Assert.Equal(Difficulties.All.Order(), questions.Select(q => q.Difficulty!).Distinct().Order());

        var assignments = await f.Db.Assignment.Include(a => a.Class).Include(a => a.AssignmentQuestion).ThenInclude(x => x.Question)
            .Include(a => a.AssignmentRecipient).ToListAsync();
        Assert.True(assignments.Count >= 8);
        Assert.Equal(2, assignments.Select(a => a.Class.CampusId).Distinct().Count());
        var entries = await f.Db.TimetableEntry.Select(e => new { e.ClassId, e.SubjectId, e.TeacherId }).ToListAsync();
        foreach (var a in assignments)
        {
            Assert.Equal(QuizRules.TotalPoints, a.AssignmentQuestion.Sum(x => x.Points));
            Assert.All(a.AssignmentQuestion, x => Assert.Equal(a.Class.GradeLevel, x.Question.GradeLevel));
            Assert.All(a.AssignmentQuestion, x => Assert.Equal(a.SubjectId, x.Question.SubjectId));
            // người giao bài là giáo viên dạy môn đó ở lớp theo thời khóa biểu, nên thấy bài trong danh sách của mình
            Assert.Contains(entries, e => e.ClassId == a.ClassId && e.SubjectId == a.SubjectId && e.TeacherId == a.AssignedByPersonId);
            Assert.Equal(5, a.AssignmentRecipient.Count);
        }

        // Bài nộp: trong thời gian mở bài, chấm đúng quy tắc (chọn đúng và đủ mới được điểm), điểm bằng tổng điểm câu đúng
        var submissions = await f.Db.Submission.Include(s => s.Assignment)
            .Include(s => s.SubmissionAnswer).ThenInclude(x => x.SubmissionAnswerOption)
            .Include(s => s.SubmissionAnswer).ThenInclude(x => x.AssignmentQuestion).ThenInclude(x => x.Question).ThenInclude(q => q.QuestionOption)
            .ToListAsync();
        Assert.NotEmpty(submissions);
        foreach (var s in submissions)
        {
            Assert.InRange(s.SubmittedAt!.Value, s.Assignment.OpenAt, s.Assignment.DueAt);
            Assert.True(s.StartedAt < s.SubmittedAt);
            Assert.Equal(s.Assignment.AssignmentQuestion.Count, s.SubmissionAnswer.Count);
            var earned = 0m;
            foreach (var ans in s.SubmissionAnswer)
            {
                var correct = ans.AssignmentQuestion.Question.QuestionOption.Where(o => o.IsCorrect).Select(o => o.OptionId).ToList();
                var expected = QuizRules.IsAnswerCorrect(ans.SubmissionAnswerOption.Select(o => o.OptionId).ToList(), correct);
                Assert.Equal(expected, ans.IsCorrect);
                if (expected) earned += ans.AssignmentQuestion.Points;
            }
            Assert.Equal(QuizRules.ScoreOutOfTen(earned, QuizRules.TotalPoints), s.Score);
            Assert.Equal((short)s.SubmissionAnswer.Count(x => x.IsCorrect == true), s.CorrectCount);
        }
        Assert.Contains(assignments, a => a.AssignmentRecipient.Count > submissions.Count(s => s.AssignmentId == a.AssignmentId) && a.DueAt < f.Clock.Now);

        // Bài Toán 8A1 đang mở, em Mai Xuân Đạt chưa làm để demo làm bài
        var dat = await f.Db.Person.SingleAsync(p => p.FullName == "Mai Xuân Đạt" && p.PersonType == "Student");
        var open = assignments.Single(a => a.DueAt > f.Clock.Now);
        Assert.Equal("8A1", open.Class.Name);
        Assert.True(open.OpenAt < f.Clock.Now);
        Assert.Contains(open.AssignmentRecipient, r => r.StudentId == dat.PersonId);
        Assert.DoesNotContain(submissions, s => s.AssignmentId == open.AssignmentId && s.StudentId == dat.PersonId);
    }

    [Fact]
    public async Task ExistingAccount_DoesNothing()
    {
        using var f = new AuthTestFixture();
        await f.AddAccountAsync(AccountTypes.Teacher);

        await Run(f);

        Assert.Equal(1, await f.Db.Account.CountAsync());
        Assert.False(await f.Db.Account.AnyAsync(a => a.Username == DemoSeeder.Username));
    }

    [Fact]
    public async Task RunTwice_DoesNotSeedTwice()
    {
        using var f = new AuthTestFixture();

        await Run(f);
        await Run(f);

        Assert.Equal(179, await f.Db.Account.CountAsync());
    }
}
