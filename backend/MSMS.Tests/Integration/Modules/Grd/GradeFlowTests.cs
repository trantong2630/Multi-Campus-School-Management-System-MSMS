using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Tests.Integration.Infrastructure;

namespace MSMS.Tests.Integration.Modules.Grd;

/// <summary>
/// Luồng điểm theo Thông tư 22 trên một năm học riêng: giáo viên dạy sổ nhập đủ ba loại điểm (gõ tay hoặc từ file Excel của sổ), chủ nhiệm xếp
/// rèn luyện, Hiệu trưởng duyệt khi đủ dữ liệu rồi nhập điểm kiểm tra lại. School Admin và nhân viên hành chính không có quyền điểm.
/// </summary>
[Collection("api")]
public partial class GradeFlowTests(ApiFactory f)
{
    private World w => f.World;
    private static int yearTick;

    private sealed record Ctx(int YearId, int Sem1, int Sem2, int ClassId, int SubjectId, Who Teacher, Who Homeroom, Who Good, Who Weak, int BaseYear);

    /// <summary>Năm học riêng (không đụng năm hiện hành), một lớp, một môn điểm có hai cột thường xuyên (chỉ nhập TX1), thời khóa biểu cả hai học kỳ.</summary>
    private async Task<Ctx> SetupAsync()
    {
        await w.EnsureAsync();
        f.Clock.Reset();
        var by = 2600 + Interlocked.Increment(ref yearTick) * 2 + int.Parse(World.Uniq()) % 100 * 4;
        var u = World.Uniq();
        var teacher = await w.NewStaffAsync("GV bộ môn " + u, AccountTypes.Teacher, w.CampusAId, null);
        var homeroom = await w.NewStaffAsync("GV chủ nhiệm " + u, AccountTypes.Teacher, w.CampusAId, null);
        var (yearId, sem1, sem2, classId, subjectId) = await f.WithDbAsync(async db =>
        {
            var year = new AcademicYear { Name = $"{by}-{by + 1}", StartDate = new DateOnly(by, 9, 5), EndDate = new DateOnly(by + 1, 5, 31), IsCurrent = false };
            db.AcademicYear.Add(year);
            await db.SaveChangesAsync();
            var s1 = new Semester { AcademicYearId = year.AcademicYearId, SemesterNo = 1, Name = "Học kỳ I", StartDate = year.StartDate, EndDate = new DateOnly(by + 1, 1, 15) };
            var s2 = new Semester { AcademicYearId = year.AcademicYearId, SemesterNo = 2, Name = "Học kỳ II", StartDate = new DateOnly(by + 1, 1, 16), EndDate = year.EndDate };
            db.Semester.AddRange(s1, s2);
            var dept = new SubjectDepartment { Name = "Tổ điểm " + u, IsActive = true };
            db.SubjectDepartment.Add(dept);
            await db.SaveChangesAsync();
            var subject = new Subject { DepartmentId = dept.DepartmentId, Name = "Môn điểm " + u, Abbreviation = "D" + u, IsActive = true, AssessmentType = "Score", RegularScoreCount = 2 };
            db.Subject.Add(subject);
            var cls = new Class { CampusId = w.CampusAId, AcademicYearId = year.AcademicYearId, Name = "GD" + u, GradeLevel = 7, IsActive = true, CreatedAt = f.Clock.Now };
            db.Class.Add(cls);
            await db.SaveChangesAsync();
            db.HomeroomAssignment.Add(new HomeroomAssignment { ClassId = cls.ClassId, StaffId = homeroom.PersonId, StartDate = year.StartDate, EndDate = year.EndDate, CreatedAt = f.Clock.Now });
            var slot = await db.PeriodSlot.Where(p => p.SessionOfDay == "Morning" && p.PeriodNo == 1).Select(p => p.PeriodSlotId).SingleAsync();
            foreach (var sem in new[] { s1, s2 })
            {
                var v = new TimetableVersion { CampusId = w.CampusAId, SemesterId = sem.SemesterId, Status = "Published", ImportedAt = f.Clock.Now, PublishedAt = f.Clock.Now };
                db.TimetableVersion.Add(v);
                await db.SaveChangesAsync();
                db.TimetableVersionClass.Add(new TimetableVersionClass { VersionId = v.VersionId, ClassId = cls.ClassId });
                db.TimetableEntry.Add(new TimetableEntry { VersionId = v.VersionId, ClassId = cls.ClassId, DayOfWeek = 2, PeriodSlotId = slot, SubjectId = subject.SubjectId, TeacherId = teacher.PersonId });
            }
            await db.SaveChangesAsync();
            return (year.AcademicYearId, s1.SemesterId, s2.SemesterId, cls.ClassId, subject.SubjectId);
        });
        var good = (await w.NewStudentAsync(classId, "An Giỏi " + u, new DateOnly(by, 9, 5))).Who;
        var weak = (await w.NewStudentAsync(classId, "Bình Yếu " + u, new DateOnly(by, 9, 5))).Who;
        return new Ctx(yearId, sem1, sem2, classId, subjectId, teacher, homeroom, good, weak, by);
    }

    /// <summary>Đặt thời hạn nhập của học kỳ quanh hôm nay (mở) hoặc đã qua (hết hạn); đồng hồ giữ nguyên để phiên đăng nhập còn hiệu lực.</summary>
    private Task Window(int semesterId, bool open) => f.WithDbAsync(async db =>
    {
        var s = await db.Semester.SingleAsync(x => x.SemesterId == semesterId);
        var today = f.Clock.Today;
        (s.GradeEntryFrom, s.GradeEntryUntil) = open ? (today.AddDays(-1), today.AddDays(1)) : (today.AddDays(-10), today.AddDays(-1));
        await db.SaveChangesAsync();
    });

    private static object Cells(Ctx c, int semesterId, decimal good, decimal weak) => new
    {
        classId = c.ClassId, subjectId = c.SubjectId, semesterId,
        cells = new[] { (c.Good, good), (c.Weak, weak) }.SelectMany(p => new[] { "Regular", "Midterm", "Final" }
            .Select(k => new { studentId = p.Item1.PersonId, kind = k, seq = 1, value = p.Item2, passed = (bool?)null })).ToArray(),
    };

    /// <summary>Thông báo một người đã nhận theo loại (tiêu đề, nội dung, loại tham chiếu), cũ trước.</summary>
    private Task<List<(string Title, string? Body, string? RefType)>> Notes(int personId, string type) => f.WithDbAsync(db =>
        db.Notification.Where(n => n.RecipientPersonId == personId && n.NotificationType == type).OrderBy(n => n.NotificationId)
            .Select(n => new ValueTuple<string, string?, string?>(n.Title, n.Body, n.RefEntityType)).ToListAsync());

    private async Task<int> SweepAsync()
    {
        using var scope = f.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<GradeNotifier>().SweepAsync();
    }

    private string Book(Ctx c, int semesterId) => $"/api/grd/gradebook?classId={c.ClassId}&subjectId={c.SubjectId}&semesterId={semesterId}";

    [Fact]
    public async Task GRD_01_Teacher_enters_all_three_kinds_others_only_read()
    {
        var c = await SetupAsync();
        var teacher = await f.LoginAsync(c.Teacher.Username);
        var homeroom = await f.LoginAsync(c.Homeroom.Username);
        var principal = await f.LoginAsync(w.Principal.Username);
        var office = await f.LoginAsync(w.Office.Username);
        var admin = await f.LoginAsync(w.SchoolAdmin.Username);
        try
        {
            await Window(c.Sem1, true);
            var saved = await teacher.PutAsync("/api/grd/gradebook", Cells(c, c.Sem1, 9m, 2m));
            Assert.Equal(200, saved.Status);
            var row = saved.Body!["rows"]!.AsArray().Single(r => r!["studentId"]!.GetValue<int>() == c.Good.PersonId)!;
            Assert.Equal(9m, row["average"]!.GetValue<decimal>());
            Assert.All(saved.Body!["columns"]!.AsArray(), col => Assert.True(col!["editable"]!.GetValue<bool>()));

            // Hiệu trưởng và chủ nhiệm xem được nhưng không cột nào nhập được.
            foreach (var reader in new[] { principal, homeroom })
            {
                var seen = await reader.GetAsync(Book(c, c.Sem1));
                Assert.Equal(200, seen.Status);
                Assert.All(seen.Body!["columns"]!.AsArray(), col => Assert.False(col!["editable"]!.GetValue<bool>()));
            }
            Assert.Equal(403, (await principal.PutAsync("/api/grd/gradebook", Cells(c, c.Sem1, 5m, 5m))).Status);

            // School Admin và nhân viên hành chính không vào được điểm.
            Assert.Equal(403, (await office.GetAsync(Book(c, c.Sem1))).Status);
            Assert.Equal(403, (await admin.GetAsync(Book(c, c.Sem1))).Status);
            Assert.Equal(403, (await office.GetAsync($"/api/grd/years/{c.YearId}/review")).Status);
        }
        finally { f.Clock.Reset(); }
    }

    [Fact]
    public async Task GRD_02_Excel_file_round_trip_reports_bad_rows_and_writes_nothing_until_saved()
    {
        var c = await SetupAsync();
        var teacher = await f.LoginAsync(c.Teacher.Username);
        try
        {
            await Window(c.Sem1, true);
            var (status, bytes, _) = await teacher.GetBytesAsync(Book(c, c.Sem1).Replace("gradebook?", "gradebook/excel?"));
            Assert.Equal(200, status);

            byte[] Fill(string weakTx)
            {
                using var wb = new XLWorkbook(new MemoryStream(bytes));
                var ws = wb.Worksheet("So_diem");
                var header = ws.Row(3).CellsUsed().ToDictionary(x => x.GetString(), x => x.Address.ColumnNumber);
                foreach (var r in ws.RowsUsed().Where(r => r.RowNumber() > 3))
                {
                    var weak = r.Cell(3).GetString().StartsWith("Bình Yếu");
                    r.Cell(header["TX1"]).Value = weak ? weakTx : "8";
                    r.Cell(header["Giữa kỳ"]).Value = 7.5;
                    r.Cell(header["Cuối kỳ"]).Value = "8,5";
                }
                using var ms = new MemoryStream();
                wb.SaveAs(ms);
                return ms.ToArray();
            }

            var url = $"/api/grd/gradebook/excel?classId={c.ClassId}&subjectId={c.SubjectId}&semesterId={c.Sem1}";
            var bad = await teacher.PostFileAsync(url, "file", Fill("11"), "so.xlsx");
            Assert.Equal(200, bad.Status);
            Assert.False(bad.Body!["accepted"]!.GetValue<bool>());
            Assert.Single(bad.Body!["errors"]!.AsArray());

            var ok = await teacher.PostFileAsync(url, "file", Fill("4"), "so.xlsx");
            Assert.True(ok.Body!["accepted"]!.GetValue<bool>());
            Assert.Equal(6, ok.Body!["cells"]!.AsArray().Count);
            Assert.Equal(0, await f.WithDbAsync(db => db.Score.CountAsync(s => s.SubjectId == c.SubjectId)));   // chưa ghi gì

            // Giáo viên soát rồi Lưu: lưu đúng các ô đã đọc.
            var save = await teacher.PutAsync("/api/grd/gradebook", new { classId = c.ClassId, subjectId = c.SubjectId, semesterId = c.Sem1, cells = ok.Body!["cells"] });
            Assert.Equal(200, save.Status);
            Assert.Equal(6, await f.WithDbAsync(db => db.Score.CountAsync(s => s.SubjectId == c.SubjectId)));

            // File cũ (chưa có điểm) chỉ điền một ô: ô trống được bỏ qua, không xóa điểm đã lưu.
            using (var wb = new XLWorkbook(new MemoryStream(bytes)))
            {
                var ws = wb.Worksheet("So_diem");
                ws.Cell(4, ws.Row(3).CellsUsed().Single(x => x.GetString() == "TX2").Address.ColumnNumber).Value = 9;
                using var ms = new MemoryStream();
                wb.SaveAs(ms);
                var partial = await teacher.PostFileAsync(url, "file", ms.ToArray(), "so.xlsx");
                Assert.True(partial.Body!["accepted"]!.GetValue<bool>());
                var only = Assert.Single(partial.Body!["cells"]!.AsArray())!;
                Assert.Equal("Regular", only["kind"]!.GetValue<string>());
                Assert.Equal(2, only["seq"]!.GetValue<int>());
            }

            // Hiệu trưởng tải được bản xuất nhưng không đọc file vào sổ.
            var principal = await f.LoginAsync(w.Principal.Username);
            Assert.Equal(200, (await principal.GetBytesAsync(Book(c, c.Sem1).Replace("gradebook?", "gradebook/excel?"))).Status);
            Assert.Equal(403, (await principal.PostFileAsync(url, "file", Fill("4"), "so.xlsx")).Status);
        }
        finally { f.Clock.Reset(); }
    }

    [Fact]
    public async Task GRD_03_Conduct_by_homeroom_preview_approve_then_subject_teacher_enters_retest()
    {
        var c = await SetupAsync();
        var teacher = await f.LoginAsync(c.Teacher.Username);
        var homeroom = await f.LoginAsync(c.Homeroom.Username);
        var principal = await f.LoginAsync(w.Principal.Username);
        object Conduct(int term, string? weakLevel) => new
        {
            term,
            items = new[] { new { studentId = c.Good.PersonId, level = (string?)"Good", comment = (string?)"Chăm ngoan" }, new { studentId = c.Weak.PersonId, level = weakLevel, comment = (string?)null } },
        };
        try
        {
            await Window(c.Sem1, true);
            Assert.Equal(200, (await teacher.PutAsync("/api/grd/gradebook", Cells(c, c.Sem1, 9m, 2m))).Status);
            var twice = new { term = 1, items = new[] { new { studentId = c.Good.PersonId, level = "Good" }, new { studentId = c.Good.PersonId, level = "Fair" } } };
            Assert.Equal(400, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", twice)).Status);   // một học sinh gửi hai lần: báo lỗi, không vỡ máy chủ
            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(1, "Pass"))).Status);
            Assert.Equal(403, (await teacher.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(1, "Pass"))).Status);   // không phải chủ nhiệm

            // Hết hạn học kỳ I: rèn luyện học kỳ I khóa.
            await Window(c.Sem1, false);
            await Window(c.Sem2, true);
            Assert.Equal(400, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(1, "Good"))).Status);
            Assert.Equal(200, (await teacher.PutAsync("/api/grd/gradebook", Cells(c, c.Sem2, 9m, 2m))).Status);
            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(2, "Pass"))).Status);
            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(3, null))).Status);

            // Dự kiến: còn một em chưa có rèn luyện cả năm nên chưa duyệt được.
            var review = await principal.GetAsync($"/api/grd/years/{c.YearId}/review");
            Assert.Equal(200, review.Status);
            Assert.Equal(1, review.Body!["status"]!["incomplete"]!.GetValue<int>());
            Assert.False(review.Body!["status"]!["canApprove"]!.GetValue<bool>());
            Assert.Equal(400, (await principal.PostAsync($"/api/grd/years/{c.YearId}/approve")).Status);

            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(3, "Pass"))).Status);
            review = await principal.GetAsync($"/api/grd/years/{c.YearId}/review");
            var st = review.Body!["status"]!;
            Assert.True(st["canApprove"]!.GetValue<bool>());
            Assert.Equal(1, st["promoted"]!.GetValue<int>());
            Assert.Equal(1, st["needsRetest"]!.GetValue<int>());
            Assert.Equal(1, st["outstanding"]!.GetValue<int>());

            // Chủ nhiệm thấy lớp mình, cùng số liệu dự kiến.
            var hrView = await homeroom.GetAsync($"/api/grd/years/{c.YearId}/review");
            Assert.Equal(2, hrView.Body!["rows"]!.AsArray().Count);
            Assert.Empty((await teacher.GetAsync($"/api/grd/years/{c.YearId}/review")).Body!["rows"]!.AsArray());   // chưa duyệt: GV bộ môn chưa có gì để nhập

            var approved = await principal.PostAsync($"/api/grd/years/{c.YearId}/approve");
            Assert.Equal(200, approved.Status);
            Assert.Equal("YearApproved", (await teacher.GetAsync(Book(c, c.Sem2))).Body!["lockState"]!.GetValue<string>());
            Assert.Equal(400, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(3, "Good"))).Status);

            // Giáo viên đã dạy môn trong năm thấy đúng em phải kiểm tra lại môn mình và nhập được; chủ nhiệm không dạy môn này thì không.
            var tView = (await teacher.GetAsync($"/api/grd/years/{c.YearId}/review")).Body!["rows"]!.AsArray();
            var tRow = Assert.Single(tView)!;
            Assert.Equal(c.Weak.PersonId, tRow["studentId"]!.GetValue<int>());
            Assert.True(tRow["retestSubjects"]![0]!["canEdit"]!.GetValue<bool>());
            var hrRow = (await homeroom.GetAsync($"/api/grd/years/{c.YearId}/review")).Body!["rows"]!.AsArray().Single(r => r!["studentId"]!.GetValue<int>() == c.Weak.PersonId)!;
            Assert.False(hrRow["retestSubjects"]![0]!["canEdit"]!.GetValue<bool>());

            object Retest(decimal v) => new { studentId = c.Weak.PersonId, items = new[] { new { subjectId = c.SubjectId, value = (decimal?)v, passed = (bool?)null } } };
            var early = await principal.PostAsync($"/api/grd/years/{c.YearId}/approve-summer");   // chưa nhập điểm kiểm tra lại: chưa duyệt được
            Assert.Equal(400, early.Status);
            Assert.Contains("Còn thiếu điểm kiểm tra lại", early.Body!["message"]!.GetValue<string>());
            Assert.Equal(403, (await homeroom.PutAsync($"/api/grd/years/{c.YearId}/retest", Retest(7m))).Status);
            var saved = await teacher.PutAsync($"/api/grd/years/{c.YearId}/retest", Retest(4m));
            Assert.Equal(200, saved.Status);
            Assert.Equal(4m, saved.Body!["retestSubjects"]![0]!["value"]!.GetValue<decimal>());
            Assert.Equal(200, (await principal.PutAsync($"/api/grd/years/{c.YearId}/retest", Retest(6m))).Status);   // Hiệu trưởng nhập thay

            // Duyệt sau hè: em yếu lên lớp; sau đó không ai sửa được điểm kiểm tra lại.
            var summer = await principal.PostAsync($"/api/grd/years/{c.YearId}/approve-summer");
            Assert.Equal(200, summer.Status);
            var weakRow = summer.Body!["rows"]!.AsArray().Single(r => r!["studentId"]!.GetValue<int>() == c.Weak.PersonId)!;
            Assert.Equal("Promoted", weakRow["outcome"]!.GetValue<string>());
            Assert.False(weakRow["retestSubjects"]![0]!["canEdit"]!.GetValue<bool>());
            Assert.Equal(400, (await teacher.PutAsync($"/api/grd/years/{c.YearId}/retest", Retest(8m))).Status);
        }
        finally { f.Clock.Reset(); }
    }

    [Fact]
    public async Task GRD_05_Pupil_and_parent_see_scores_at_once_levels_after_lock_and_year_result_after_approval()
    {
        var c = await SetupAsync();
        var teacher = await f.LoginAsync(c.Teacher.Username);
        var homeroom = await f.LoginAsync(c.Homeroom.Username);
        var principal = await f.LoginAsync(w.Principal.Username);
        var parentWho = await w.NewAccountAsync("PH xem điểm " + World.Uniq(), "Parent", "Parent", "Active");
        await f.WithDbAsync(async db =>
        {
            db.ParentStudentLink.Add(new ParentStudentLink { ParentId = parentWho.PersonId, StudentId = c.Weak.PersonId, Relationship = "Mẹ", IsPrimary = true, CreatedAt = f.Clock.Now });
            await db.SaveChangesAsync();
        });
        var pupil = await f.LoginAsync(c.Weak.Username);
        var parent = await f.LoginAsync(parentWho.Username);
        object Conduct(int term) => new
        {
            term,
            items = new[] { new { studentId = c.Good.PersonId, level = "Good", comment = (string?)null }, new { studentId = c.Weak.PersonId, level = "Pass", comment = (string?)"Cần cố gắng" } },
        };
        string Report(int? studentId = null) => $"/api/grd/pupil-report?yearId={c.YearId}" + (studentId is int id ? $"&studentId={id}" : "");
        try
        {
            await Window(c.Sem1, true);
            Assert.Equal(200, (await teacher.PutAsync("/api/grd/gradebook", Cells(c, c.Sem1, 9m, 2m))).Status);
            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(1))).Status);

            // Học kỳ đang mở: điểm hiện ngay, mức học tập và rèn luyện chưa hiện.
            var open = await pupil.GetAsync(Report());
            Assert.Equal(200, open.Status);
            var term1 = open.Body!["terms"]![0]!;
            Assert.False(term1["closed"]!.GetValue<bool>());
            Assert.Null(term1["academicLevel"]);
            Assert.Null(term1["conduct"]);
            var subject = term1["subjects"]![0]!;
            Assert.Equal(2, subject["regular"]!.AsArray().Count);   // môn có hai cột thường xuyên, mới nhập TX1
            Assert.Equal(2m, subject["regular"]![0]!["value"]!.GetValue<decimal>());
            Assert.Null(subject["regular"]![1]);
            Assert.Equal(2m, subject["average"]!.GetValue<decimal>());

            // Phụ huynh xem đúng con mình, cùng nội dung; con người khác thì bị chặn; giáo viên không gọi được.
            var seen = await parent.GetAsync(Report(c.Weak.PersonId));
            Assert.Equal(200, seen.Status);
            Assert.Equal(c.Weak.PersonId, seen.Body!["studentId"]!.GetValue<int>());
            Assert.Equal(403, (await parent.GetAsync(Report(c.Good.PersonId))).Status);
            Assert.Equal(400, (await parent.GetAsync(Report())).Status);
            Assert.Equal(403, (await teacher.GetAsync(Report(c.Weak.PersonId))).Status);
            Assert.Equal(c.Weak.PersonId, (await pupil.GetAsync(Report(c.Good.PersonId))).Body!["studentId"]!.GetValue<int>());   // học sinh luôn chỉ xem của mình

            // Hết hạn học kỳ I: mức học tập, rèn luyện và nhận xét hiện.
            await Window(c.Sem1, false);
            term1 = (await pupil.GetAsync(Report())).Body!["terms"]![0]!;
            Assert.True(term1["closed"]!.GetValue<bool>());
            Assert.Equal("Fail", term1["academicLevel"]!.GetValue<string>());
            Assert.Equal("Pass", term1["conduct"]!.GetValue<string>());
            Assert.Equal("Cần cố gắng", term1["conductComment"]!.GetValue<string>());

            await Window(c.Sem2, true);
            Assert.Equal(200, (await teacher.PutAsync("/api/grd/gradebook", Cells(c, c.Sem2, 9m, 2m))).Status);
            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(2))).Status);
            Assert.Equal(200, (await homeroom.PutAsync($"/api/grd/classes/{c.ClassId}/conduct", Conduct(3))).Status);

            // Chưa duyệt: cả năm có điểm trung bình môn nhưng chưa có mức, quyết định.
            var year = (await pupil.GetAsync(Report())).Body!["year"]!;
            Assert.False(year["approved"]!.GetValue<bool>());
            Assert.Null(year["outcome"]);
            Assert.Null(year["academicLevel"]);
            Assert.Equal(2m, year["subjects"]![0]!["average"]!.GetValue<decimal>());

            Assert.Equal(200, (await principal.PostAsync($"/api/grd/years/{c.YearId}/approve")).Status);

            // Duyệt năm: em và phụ huynh nhận kết quả (kèm môn phải kiểm tra lại), giáo viên đã dạy môn nhận việc nhập điểm kiểm tra lại.
            var pupilNote = Assert.Single(await Notes(c.Weak.PersonId, NotificationTypes.YearResultsReady));
            Assert.Contains("Phải kiểm tra lại Môn điểm", pupilNote.Body);
            var parentNote = Assert.Single(await Notes(parentWho.PersonId, NotificationTypes.YearResultsReady));
            Assert.StartsWith(c.Weak.FullName + ":", parentNote.Body);
            Assert.Contains("Lên lớp", Assert.Single(await Notes(c.Good.PersonId, NotificationTypes.YearResultsReady)).Body);
            var retestNote = Assert.Single(await Notes(c.Teacher.PersonId, NotificationTypes.RetestEntryNeeded));
            Assert.Contains("(1 em)", retestNote.Body);
            Assert.Empty(await Notes(c.Homeroom.PersonId, NotificationTypes.RetestEntryNeeded));
            var noteId = await f.WithDbAsync(db => db.Notification.Where(n => n.RecipientPersonId == parentWho.PersonId && n.NotificationType == NotificationTypes.YearResultsReady)
                .Select(n => n.NotificationId).SingleAsync());
            var opened = await parent.PostAsync($"/api/com/notifications/{noteId}/open");
            Assert.Equal("/grd/my-results", opened.Body!["targetRoute"]!.GetValue<string>());

            year = (await parent.GetAsync(Report(c.Weak.PersonId))).Body!["year"]!;
            Assert.True(year["approved"]!.GetValue<bool>());
            Assert.Equal("Fail", year["academicLevel"]!.GetValue<string>());
            Assert.True(year["needsRetest"]!.GetValue<bool>());
            Assert.Null(year["outcome"]);   // còn chờ xét hè
            Assert.True(year["subjects"]![0]!["needsRetest"]!.GetValue<bool>());

            Assert.Equal(200, (await teacher.PutAsync($"/api/grd/years/{c.YearId}/retest",
                new { studentId = c.Weak.PersonId, items = new[] { new { subjectId = c.SubjectId, value = (decimal?)6m, passed = (bool?)null } } })).Status);
            Assert.Equal(200, (await principal.PostAsync($"/api/grd/years/{c.YearId}/approve-summer")).Status);
            year = (await pupil.GetAsync(Report())).Body!["year"]!;
            Assert.Equal("Promoted", year["outcome"]!.GetValue<string>());
            Assert.Equal("Kết quả: Lên lớp.", Assert.Single(await Notes(c.Weak.PersonId, NotificationTypes.SummerResultsReady)).Body);
            Assert.Single(await Notes(parentWho.PersonId, NotificationTypes.SummerResultsReady));
            Assert.Empty(await Notes(c.Good.PersonId, NotificationTypes.SummerResultsReady));   // em không xét hè không nhận
            Assert.Equal(6m, year["subjects"]![0]!["retestValue"]!.GetValue<decimal>());
        }
        finally { f.Clock.Reset(); }
    }

    [Fact]
    public async Task GRD_06_Deadline_reminder_for_missing_books_and_conduct_then_term_results_once_each()
    {
        var c = await SetupAsync();
        var teacher = await f.LoginAsync(c.Teacher.Username);
        var homeroom = await f.LoginAsync(c.Homeroom.Username);
        var parentWho = await w.NewAccountAsync("PH nhắc điểm " + World.Uniq(), "Parent", "Parent", "Active");
        await f.WithDbAsync(async db =>
        {
            db.ParentStudentLink.Add(new ParentStudentLink { ParentId = parentWho.PersonId, StudentId = c.Good.PersonId, Relationship = "Bố", IsPrimary = true, CreatedAt = f.Clock.Now });
            await db.SaveChangesAsync();
        });
        try
        {
            // Hạn học kỳ I còn hai ngày, sổ mới có TX1 cho cả lớp nhưng chưa có giữa kỳ, cuối kỳ; chưa ai được xếp rèn luyện.
            await f.WithDbAsync(async db =>
            {
                var s = await db.Semester.SingleAsync(x => x.SemesterId == c.Sem1);
                (s.GradeEntryFrom, s.GradeEntryUntil) = (f.Clock.Today.AddDays(-5), f.Clock.Today.AddDays(2));
                await db.SaveChangesAsync();
            });
            Assert.Equal(200, (await teacher.PutAsync("/api/grd/gradebook", new
            {
                classId = c.ClassId, subjectId = c.SubjectId, semesterId = c.Sem1,
                cells = new[] { c.Good, c.Weak }.Select(p => new { studentId = p.PersonId, kind = "Regular", seq = 1, value = 8m, passed = (bool?)null }).ToArray(),
            })).Status);

            await SweepAsync();
            var book = Assert.Single(await Notes(c.Teacher.PersonId, NotificationTypes.GradeDeadlineSoon));
            Assert.Equal("Gradebook", book.RefType);
            Assert.Contains("Môn điểm", book.Body);
            var conduct = Assert.Single(await Notes(c.Homeroom.PersonId, NotificationTypes.GradeDeadlineSoon));
            Assert.Equal("Conduct", conduct.RefType);
            Assert.Contains("còn 2 em", conduct.Body);
            Assert.Empty(await Notes(c.Good.PersonId, NotificationTypes.TermResultsReady));   // học kỳ còn mở

            // Quét lại không gửi trùng.
            await SweepAsync();
            Assert.Single(await Notes(c.Teacher.PersonId, NotificationTypes.GradeDeadlineSoon));
            Assert.Single(await Notes(c.Homeroom.PersonId, NotificationTypes.GradeDeadlineSoon));

            // Hết hạn: học sinh và phụ huynh được báo đã có kết quả học kỳ, một lần.
            await Window(c.Sem1, false);
            await SweepAsync();
            await SweepAsync();
            Assert.Single(await Notes(c.Good.PersonId, NotificationTypes.TermResultsReady));
            Assert.Single(await Notes(c.Weak.PersonId, NotificationTypes.TermResultsReady));
            Assert.Single(await Notes(parentWho.PersonId, NotificationTypes.TermResultsReady));
            Assert.Empty(await Notes(c.Teacher.PersonId, NotificationTypes.TermResultsReady));

            var noteId = await f.WithDbAsync(db => db.Notification.Where(n => n.RecipientPersonId == c.Homeroom.PersonId && n.NotificationType == NotificationTypes.GradeDeadlineSoon)
                .Select(n => n.NotificationId).SingleAsync());
            Assert.Equal("/grd/conduct", (await homeroom.PostAsync($"/api/com/notifications/{noteId}/open")).Body!["targetRoute"]!.GetValue<string>());
        }
        finally { f.Clock.Reset(); }
    }
}
