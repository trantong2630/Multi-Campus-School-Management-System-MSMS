using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Api.Modules.Sch.Services;
using static MSMS.Api.Data.DemoSeedData;

namespace MSMS.Api.Data;

/// <summary>
/// Năm học cũ 2025-2026 (phân hiệu chính, lớp 6B1 và 9B1, dữ liệu ở <see cref="DemoSeedData.PastPupils"/>): đủ thời khóa biểu, điểm danh,
/// điểm và rèn luyện cả năm; Hiệu trưởng đã duyệt kết quả năm học. Chưa nhập điểm kiểm tra lại, chưa đánh giá rèn luyện hè, chưa duyệt sau hè
/// và chưa kết chuyển, để demo trọn bước xét hè rồi kết chuyển sang năm học hiện hành. Kết quả năm tính bằng đúng công thức của hệ thống
/// (<see cref="GradingRules"/>) từ dữ liệu vừa tạo.
/// </summary>
public static partial class DemoSeeder
{
    private static readonly ClassPlan[] PastPlans =
    [
        new("6B1", "DUNGPK01", "PHUONGHT01", "TRANGPT01", "LONGVQ01", "THANHLV01"),
        new("9B1", "KIENTD01", "KHANHNA01", "TUANNM01", "LONGVQ01", "THANHLV01"),
    ];

    private static readonly Dictionary<string, (byte Grade, string Homeroom)> PastClasses = new()
    {
        ["6B1"] = (6, "LONGVQ01"), ["9B1"] = (9, "KHANHNA01"),
    };

    private static readonly (DateOnly Date, string Reason)[] PastHolidays =
    [
        (new(2026, 1, 1), "Tết Dương lịch"),
        (new(2026, 2, 16), "Tết Nguyên đán"), (new(2026, 2, 17), "Tết Nguyên đán"), (new(2026, 2, 18), "Tết Nguyên đán"),
        (new(2026, 2, 19), "Tết Nguyên đán"), (new(2026, 2, 20), "Tết Nguyên đán"),
        (new(2026, 4, 27), "Nghỉ bù Giỗ Tổ Hùng Vương"), (new(2026, 4, 30), "Ngày Giải phóng miền Nam"), (new(2026, 5, 1), "Quốc tế Lao động"),
    ];

    /// <summary>Em nghỉ ốm dài ngày bắt đầu nghỉ từ ngày này (học kỳ II), đủ số ngày ghi ở dữ liệu.</summary>
    private static readonly DateOnly LongSickFrom = new(2026, 2, 23);

    private static async Task SeedPastYearAsync(Ctx c)
    {
        var db = c.Db;
        var approvedAt = new DateTime(2026, 6, 5, 9, 0, 0);
        var year = NewYear("2025-2026", PastYearStart, new(2026, 5, 31), new(2026, 1, 15), new(2026, 1, 18), isCurrent: false);
        year.ResultsApprovedAt = approvedAt;
        year.ResultsApprovedByPersonId = c.Principal.PersonId;
        db.AcademicYear.Add(year);
        db.Holiday.AddRange(PastHolidays.Select(h => new Holiday { AcademicYear = year, HolidayDate = h.Date, Reason = h.Reason, CreatedAt = c.Now }));
        var campus = c.Campuses[MainCampus];
        var classes = PastClasses.ToDictionary(x => x.Key, x => new Class
        {
            CampusId = campus.CampusId, AcademicYear = year, Name = x.Key, GradeLevel = x.Value.Grade, IsActive = true, CreatedAt = c.Now,
        });
        db.Class.AddRange(classes.Values);
        await db.SaveChangesAsync();

        foreach (var (name, (_, homeroom)) in PastClasses)
            db.HomeroomAssignment.Add(new HomeroomAssignment
            {
                ClassId = classes[name].ClassId, StaffId = c.Teachers[homeroom].PersonId, StartDate = year.StartDate, EndDate = year.EndDate,
                AssignedByPersonId = c.Principal.PersonId, CreatedAt = c.Now,
            });

        // ---- Học sinh, phụ huynh, ghi danh ----
        var pupils = new List<(PastPupilDef Def, Person Pupil, Person Parent)>();
        foreach (var p in PastPupils)
        {
            var pupil = await c.AddPerson("Student", PersonCodes.Student, p.Name, AccountTypes.Student, null);
            (pupil.DateOfBirth, pupil.Gender, pupil.Address, pupil.NationalId) = (p.Dob, p.Gender, p.Address, p.NationalId);
            var grade = PastClasses[p.Class].Grade;
            db.StudentProfile.Add(new StudentProfile { Student = pupil, Status = "Studying", AdmissionDate = year.StartDate.AddYears(6 - grade) });
            if (!c.ParentsByPhone.TryGetValue(p.ParentPhone, out var parent))
            {
                parent = await c.AddPerson("Parent", PersonCodes.Parent, p.ParentName, AccountTypes.Parent, null);
                parent.PhoneNumber = p.ParentPhone;
                c.ParentsByPhone[p.ParentPhone] = parent;
            }
            pupils.Add((p, pupil, parent));
        }
        await db.SaveChangesAsync();
        foreach (var (p, pupil, parent) in pupils)
        {
            db.Enrollment.Add(new Enrollment { StudentId = pupil.PersonId, ClassId = classes[p.Class].ClassId, StartDate = year.StartDate, CreatedAt = c.Now });
            db.ParentStudentLink.Add(new ParentStudentLink
            {
                ParentId = parent.PersonId, StudentId = pupil.PersonId, Relationship = p.Relationship, IsPrimary = true, CreatedAt = c.Now,
            });
        }

        // ---- Thời khóa biểu cả hai học kỳ (cùng một lưới), phát hành trước mỗi học kỳ ----
        var semesters = year.Semester.OrderBy(s => s.SemesterNo).ToList();
        var holidays = PastHolidays.Select(h => h.Date).ToHashSet();
        var grid = BuildGrid(PastPlans);
        var sessions = semesters.SelectMany(s => Publish(c, campus, s, grid, classes, holidays, c.Vices[MainCampus],
            s.StartDate.AddDays(-4).ToDateTime(new TimeOnly(9, 0)), $"TKB_{campus.Code}_HK{s.SemesterNo}_{year.Name}.xlsx")).ToList();
        await db.SaveChangesAsync();

        // ---- Điểm danh: em nghỉ ốm dài ngày nghỉ liền từ LongSickFrom, các em khác nghỉ lác đác vài ngày ----
        var days = sessions.Select(s => s.SessionDate).Distinct().Order().ToList();
        var absent = new HashSet<(int StudentId, DateOnly Date)>();
        for (var i = 0; i < pupils.Count; i++)
        {
            var (p, pupil, parent) = pupils[i];
            if (p.AbsentDays > Grading.MaxAbsentDays)
            {
                var sick = days.Where(d => d >= LongSickFrom).Take(p.AbsentDays).ToList();
                absent.UnionWith(sick.Select(d => (pupil.PersonId, d)));
                db.LeaveRequest.Add(new LeaveRequest
                {
                    StudentId = pupil.PersonId, ParentId = parent.PersonId, ClassId = classes[p.Class].ClassId, FromDate = sick[0], ToDate = sick[^1],
                    Reason = "Cháu bị ốm phải điều trị dài ngày tại bệnh viện, gia đình xin cho cháu nghỉ học.", Status = "Approved",
                    CreatedAt = sick[0].AddDays(-1).ToDateTime(new TimeOnly(19, 0)), DecidedByPersonId = c.Teachers[PastClasses[p.Class].Homeroom].PersonId,
                    DecidedAt = sick[0].AddDays(-1).ToDateTime(new TimeOnly(20, 0)),
                });
            }
            else
                for (var j = 0; j < p.AbsentDays; j++) absent.Add((pupil.PersonId, days[(i * 17 + j * 53 + 11) % days.Count]));
        }
        var roster = pupils.GroupBy(x => x.Def.Class).ToDictionary(g => g.Key, g => g.Select(x => x.Pupil.PersonId).ToList());
        var rng = new Random(20250905);
        var periods = new List<(int StudentId, DateOnly Date, bool Absent)>();
        foreach (var s in sessions.OrderBy(s => s.SessionDate).ThenBy(s => s.PeriodSlot.PeriodNo))
            TakeAttendance(c, s, roster[s.Class.Name], id =>
            {
                var gone = absent.Contains((id, s.SessionDate));
                periods.Add((id, s.SessionDate, gone));
                return gone ? AttendanceStatuses.Absent : rng.Next(100) < 2 ? AttendanceStatuses.Late : AttendanceStatuses.Present;
            });

        // ---- Điểm cả năm: học kỳ I thấp hơn mức cả năm 0,2, học kỳ II cao hơn 0,1, nên ĐTBmcn = (HK I + 2 × HK II) / 3 đúng bằng mức đó ----
        var gradeSubjects = WeeklyLessons.Select(w => c.Subjects[w.Subject]).ToList();
        var results = new List<YearResult>();
        foreach (var (p, pupil, _) in pupils)
        {
            var plan = PastPlans.Single(x => x.Class == p.Class);
            var cls = classes[p.Class];
            var outcomes = new List<SubjectOutcome>();
            foreach (var subject in gradeSubjects)
            {
                var target = subject.Abbreviation switch { "TOAN" => p.Toan, "VAN" => p.Van, "KHTN" => p.Khtn, "TIN" => p.Tin, _ => 0m };
                var teacher = c.Teachers[plan.TeacherOf(subject.Abbreviation)].PersonId;
                var first = AddMarks(c, pupil.PersonId, subject, semesters[0], target - 0.2m, true, true, teacher, new DateTime(2026, 1, 10, 20, 0, 0));
                var second = AddMarks(c, pupil.PersonId, subject, semesters[1], target + 0.1m, true, true, teacher, new DateTime(2026, 5, 25, 20, 0, 0));
                outcomes.Add(GradeData.YearOutcome(ToGradeSubject(subject), true, true, first, second));
            }

            var homeroom = c.Teachers[PastClasses[p.Class].Homeroom].PersonId;
            for (byte term = 1; term <= Grading.YearTerm; term++)
                db.ConductResult.Add(new ConductResult
                {
                    StudentId = pupil.PersonId, AcademicYearId = year.AcademicYearId, Term = term, ClassId = cls.ClassId, Level = p.Conduct[term - 1],
                    Comment = term == Grading.YearTerm ? p.Comment : TermComment(p.Conduct[term - 1]),
                    UpdatedByPersonId = homeroom, UpdatedAt = (term == 1 ? semesters[0].EndDate : semesters[1].EndDate).ToDateTime(new TimeOnly(17, 0)),
                });

            // Đúng các bước Hiệu trưởng duyệt kết quả năm học (YearResultService.ApproveAsync).
            var academic = GradingRules.AcademicLevel(outcomes)!;
            var conduct = p.Conduct[2];
            var days45 = GradingRules.AbsentDays(periods.Where(x => x.StudentId == pupil.PersonId).Select(x => (x.Date, SessionOfDay.Morning, x.Absent)));
            var (retest, summer, outcome) = GradingRules.YearDecision(academic, conduct, days45, cls.GradeLevel == RolloverRules.MaxGrade);
            results.Add(new YearResult
            {
                StudentId = pupil.PersonId, AcademicYearId = year.AcademicYearId, ClassId = cls.ClassId, AcademicLevel = academic, Conduct = conduct,
                AbsentDays = days45, Title = GradingRules.Title(academic, conduct, outcomes), NeedsRetest = retest, NeedsSummerTraining = summer,
                Outcome = outcome, CreatedAt = approvedAt,
            });
        }
        db.YearResult.AddRange(results);
        await db.SaveChangesAsync();
    }

    private static string TermComment(string level) => level switch
    {
        Grading.Good => "Ngoan, lễ phép, chấp hành tốt nội quy.",
        Grading.Fair => "Chấp hành nội quy, cần chủ động hơn trong học tập.",
        Grading.Pass => "Đôi lúc chưa tập trung, cần cố gắng hơn.",
        _ => "Nhiều lần vi phạm nội quy, cần rèn luyện thêm.",
    };
}
