using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Text;
using MSMS.Api.Common.Time;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Grd.Services;
using MSMS.Api.Modules.Iam.Services;
using MSMS.Api.Modules.Sch.Services;
using static MSMS.Api.Data.DemoSeedData;

namespace MSMS.Api.Data;

/// <summary>
/// Seeder cho demo: dựng sẵn trường THCS Lạc Sơn để demo các luồng chính, chỉ còn thời khóa biểu làm trên giao diện.
/// Gồm danh mục nền (thông tin trường, 2 phân hiệu, 4 tổ, 5 môn trong đó Giáo dục thể chất đánh giá bằng nhận xét, 10 khung giờ,
/// năm học 2026-2027 hiện hành và 2027-2028, 11 ngày nghỉ của năm hiện hành, 9 lớp), 30 cán bộ có bằng cấp (có một nhân viên văn phòng; giáo viên
/// có chuyên môn giảng dạy khớp môn được phân công), 45 học sinh đã xếp lớp,
/// 18 học sinh lớp 6 mới chờ xếp lớp có điểm khảo sát, 61 phụ huynh đã liên kết (dữ liệu ở <see cref="DemoSeedData"/>), tài khoản cho
/// mọi người và trách nhiệm (hiệu phó phụ trách phân hiệu, tổ trưởng, chủ nhiệm). Mọi tài khoản ở trạng thái Hoạt động với cùng mật khẩu <see cref="Password"/>.
/// Sau phần nền là năm học hiện hành đang giữa học kỳ I (DemoSeeder.CurrentYear.cs), bài tập về nhà (DemoSeeder.Homework.cs) và năm học cũ 2025-2026 đã duyệt kết quả, chờ xét hè và
/// kết chuyển (DemoSeeder.PastYear.cs). Mọi mốc ngày của dữ liệu năm hiện hành tính theo hôm nay lúc chạy seeder.
/// Chỉ chạy ở Development khi <c>Seed:Demo=true</c>, thay cho <see cref="DevSeeder"/>; chỉ chạy khi chưa có tài khoản nào.
/// </summary>
public static partial class DemoSeeder
{
    public const string Username = "admin123";
    public const string Password = "Msms123#";
    public const string FullName = "Quản trị demo";

    /// <summary>Tổ trưởng và chủ nhiệm theo viết tắt giáo viên.</summary>
    private static readonly (string Department, string Abbr)[] DepartmentHeads =
        [("Tổ Toán – Tin", "KHOAMG01"), ("Tổ Khoa học tự nhiên", "TUANNM01"), ("Tổ Ngữ văn", "KHANHNA01"), ("Tổ Thể dục – Nghệ thuật", "THANHLV01")];

    private static readonly (string Class, string Campus, byte Grade, string Homeroom)[] Classes =
    [
        ("6A1", MainCampus, 6, "KIENTD01"), ("6A2", MainCampus, 6, "PHUONGLM01"), ("7A1", MainCampus, 7, "HUYHA01"),
        ("8A1", MainCampus, 8, "HANHHB01"), ("9A1", MainCampus, 9, "DUNGPK01"),
        ("6A3", SecondCampus, 6, "KIENTD02"), ("7A2", SecondCampus, 7, "XUANHK01"), ("8A2", SecondCampus, 8, "DUYPG01"), ("9A2", SecondCampus, 9, "BINHTC01"),
    ];

    /// <param name="nextPersonNumber">Số kế tiếp của dãy mã hồ sơ; mặc định lấy từ dbo.seq_PersonCode (chỉ có trên SQL Server).</param>
    public static async Task RunAsync(MsmsDbContext db, IClock clock, ILogger logger, Func<MsmsDbContext, Task<int>>? nextPersonNumber = null)
    {
        if (await db.Account.AnyAsync())
        {
            logger.LogInformation("DemoSeeder: đã có tài khoản nên không tạo dữ liệu demo.");
            return;
        }
        var next = nextPersonNumber ?? DefaultNextPersonNumber;
        var now = clock.Now;

        // ---- Danh mục nền ----
        db.SchoolProfile.Add(new SchoolProfile
        {
            SchoolProfileId = SchoolProfileService.ProfileId, Name = "THCS Lạc Sơn", Address = "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ",
            PhoneNumber = "0974024744", Email = "THCSLacSon@gmail.com", Website = "https://msms.io.vn", UpdatedAt = now,
        });
        var campuses = new Dictionary<string, Campus>
        {
            [MainCampus] = new() { Code = "PH1", Name = MainCampus, Address = "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", PhoneNumber = "0987654321", IsActive = true, CreatedAt = now },
            [SecondCampus] = new() { Code = "PH2", Name = SecondCampus, Address = "Xóm Chiềng Trào, Xã Lạc Sơn, Tỉnh Phú Thọ", PhoneNumber = "0321456789", IsActive = true, CreatedAt = now },
        };
        db.Campus.AddRange(campuses.Values);

        var departments = new[] { "Tổ Toán – Tin", "Tổ Khoa học tự nhiên", "Tổ Ngữ văn", "Tổ Thể dục – Nghệ thuật" }
            .ToDictionary(n => n, n => new SubjectDepartment { Name = n, IsActive = true });
        db.SubjectDepartment.AddRange(departments.Values);
        // Số lần đánh giá thường xuyên theo số tiết cả năm (TT22): trên 70 tiết 4 lần, trên 35 tới 70 tiết 3 lần, tới 35 tiết 2 lần.
        var subjects = new Dictionary<string, Subject>();
        foreach (var (name, abbr, dept, type, regular) in new[]
                 {
                     ("Toán", "TOAN", "Tổ Toán – Tin", Grading.Score, 4), ("Tin học", "TIN", "Tổ Toán – Tin", Grading.Score, 2),
                     ("Khoa học tự nhiên", "KHTN", "Tổ Khoa học tự nhiên", Grading.Score, 4), ("Ngữ văn", "VAN", "Tổ Ngữ văn", Grading.Score, 4),
                     ("Giáo dục thể chất", "GDTC", "Tổ Thể dục – Nghệ thuật", Grading.Comment, 3),
                 })
            db.Subject.Add(subjects[abbr] = new Subject
            {
                Department = departments[dept], Name = name, Abbreviation = abbr, IsActive = true, AssessmentType = type, RegularScoreCount = (byte)regular,
            });

        foreach (var (session, no, start, end) in new (string, byte, string, string)[]
                 {
                     (SessionOfDay.Morning, 1, "07:00", "07:45"), (SessionOfDay.Morning, 2, "07:50", "08:35"), (SessionOfDay.Morning, 3, "08:55", "09:40"),
                     (SessionOfDay.Morning, 4, "09:45", "10:30"), (SessionOfDay.Morning, 5, "10:35", "11:20"),
                     (SessionOfDay.Afternoon, 1, "13:30", "14:15"), (SessionOfDay.Afternoon, 2, "14:20", "15:05"), (SessionOfDay.Afternoon, 3, "15:20", "16:05"),
                     (SessionOfDay.Afternoon, 4, "16:10", "16:55"), (SessionOfDay.Afternoon, 5, "17:00", "17:45"),
                 })
            db.PeriodSlot.Add(new PeriodSlot { SessionOfDay = session, PeriodNo = no, StartTime = TimeOnly.Parse(start), EndTime = TimeOnly.Parse(end), IsActive = true });

        var yearStart = new DateOnly(2026, 9, 5);
        var year = NewYear("2026-2027", yearStart, new(2027, 5, 31), new(2027, 1, 15), new(2027, 1, 18), isCurrent: true);
        db.AcademicYear.AddRange(year, NewYear("2027-2028", new(2027, 9, 5), new(2028, 5, 31), new(2028, 1, 15), new(2028, 1, 18), isCurrent: false));
        foreach (var (date, reason) in new (DateOnly, string)[]
                 {
                     (new(2026, 12, 3), "Ngày nghỉ của trường"), (new(2027, 1, 1), "Tết Dương lịch"),
                     (new(2027, 4, 16), "Giỗ Tổ Hùng Vương"), (new(2027, 4, 30), "Ngày Giải phóng miền Nam"),
                 }.Concat(TetDays.Select(d => (d, "Tết Nguyên đán"))))
            db.Holiday.Add(new Holiday { AcademicYear = year, HolidayDate = date, Reason = reason, CreatedAt = now });

        var classes = Classes.ToDictionary(c => c.Class, c => new Class
        {
            Campus = campuses[c.Campus], AcademicYear = year, Name = c.Class, GradeLevel = c.Grade, IsActive = true, CreatedAt = now,
        });
        db.Class.AddRange(classes.Values);
        await db.SaveChangesAsync();

        // ---- Người dùng: mọi người đều có tài khoản, cùng một mật khẩu nên chỉ băm một lần ----
        string? passwordHash = null;
        async Task<Person> AddPersonAsync(string type, string prefix, string fullName, string accountType, string? username = null)
        {
            var code = $"{prefix}{await next(db)}";
            var person = new Person { PersonType = type, PersonCode = code, FullName = fullName, CreatedAt = now };
            var account = new Account
            {
                Person = person, Username = username ?? UsernameGenerator.Build(fullName, code), AccountType = accountType,
                Status = AccountStatuses.Active, CreatedAt = now, PasswordHash = "",
            };
            account.PasswordHash = passwordHash ??= AuthService.HashPassword(account, Password);
            db.Person.Add(person);
            db.Account.Add(account);
            return person;
        }

        await AddPersonAsync("Staff", PersonCodes.Staff, FullName, AccountTypes.SchoolAdmin, Username);

        var staffByAbbr = new Dictionary<string, Person>();
        Person? principal = null;
        var vices = new List<(Person Person, string Campus)>();
        foreach (var s in Staff)
        {
            var person = await AddPersonAsync("Staff", PersonCodes.Staff, s.Name, s.AccountType);
            (person.DateOfBirth, person.Gender, person.PhoneNumber, person.Email, person.NationalId) = (s.Dob, s.Gender, s.Phone, s.Email, s.NationalId);
            db.StaffProfile.Add(new StaffProfile
            {
                Staff = person, PrimaryCampusId = campuses[s.Campus].CampusId, IsActive = true, Position = s.Position, TeacherAbbr = s.Abbr,
                DepartmentId = s.Department is null ? null : departments[s.Department].DepartmentId,
                Qualification = s.Degree.Qualification, GraduatedFrom = s.Degree.GraduatedFrom,
                GraduationYear = s.Degree.GraduationYear, HireDate = s.Degree.HireDate,
                StaffSpecialization = s.Degree.Subjects.Select(abbr => new StaffSpecialization { Subject = subjects[abbr] }).ToList(),
            });
            if (s.Abbr is not null) staffByAbbr[s.Abbr] = person;
            if (s.AccountType == AccountTypes.Principal) principal = person;
            if (s.AccountType == AccountTypes.VicePrincipal) vices.Add((person, s.Campus));
        }

        var parentsByPhone = new Dictionary<string, Person>();
        var links = new List<(Person Parent, Person Pupil, PupilDef Def)>();
        foreach (var p in Pupils)
        {
            var pupil = await AddPersonAsync("Student", PersonCodes.Student, p.Name, AccountTypes.Student);
            (pupil.DateOfBirth, pupil.Gender, pupil.Address, pupil.NationalId) = (p.Dob, p.Gender, p.Address, p.NationalId);
            db.StudentProfile.Add(new StudentProfile { Student = pupil, Status = "Studying", AdmissionDate = yearStart });
            if (!parentsByPhone.TryGetValue(p.ParentPhone, out var parent))
            {
                parent = await AddPersonAsync("Parent", PersonCodes.Parent, p.ParentName, AccountTypes.Parent);
                parent.PhoneNumber = p.ParentPhone;
                parentsByPhone[p.ParentPhone] = parent;
            }
            links.Add((parent, pupil, p));
        }

        // Học sinh lớp 6 mới chưa có lớp: vào danh sách chờ xếp lớp của phân hiệu (khối 6), hiệu phó chia lớp trên giao diện.
        var waiting = new List<(Person Parent, Person Pupil, string Relationship)>();
        foreach (var p in NewPupils)
        {
            var pupil = await AddPersonAsync("Student", PersonCodes.Student, p.Name, AccountTypes.Student);
            (pupil.DateOfBirth, pupil.Gender, pupil.Address, pupil.NationalId) = (p.Dob, p.Gender, p.Address, p.NationalId);
            db.StudentProfile.Add(new StudentProfile
            {
                Student = pupil, Status = "Studying", AdmissionDate = clock.Today, EntranceScore = p.EntranceScore,
                PendingGradeLevel = 6, PendingCampusId = campuses[p.Campus].CampusId,
            });
            if (!parentsByPhone.TryGetValue(p.ParentPhone, out var parent))
            {
                parent = await AddPersonAsync("Parent", PersonCodes.Parent, p.ParentName, AccountTypes.Parent);
                parent.PhoneNumber = p.ParentPhone;
                parentsByPhone[p.ParentPhone] = parent;
            }
            waiting.Add((parent, pupil, p.Relationship));
        }
        await db.SaveChangesAsync();

        // ---- Xếp lớp, liên kết phụ huynh, trách nhiệm ----
        foreach (var (parent, pupil, p) in links)
        {
            db.Enrollment.Add(new Enrollment { StudentId = pupil.PersonId, ClassId = classes[p.Class].ClassId, StartDate = yearStart, CreatedAt = now });
            db.ParentStudentLink.Add(new ParentStudentLink
            {
                ParentId = parent.PersonId, StudentId = pupil.PersonId, Relationship = p.Relationship, IsPrimary = true, CreatedAt = now,
            });
        }
        foreach (var (parent, pupil, relationship) in waiting)
            db.ParentStudentLink.Add(new ParentStudentLink
            {
                ParentId = parent.PersonId, StudentId = pupil.PersonId, Relationship = relationship, IsPrimary = true, CreatedAt = now,
            });
        var assignedBy = principal?.PersonId;
        // Hiệu phó và tổ trưởng giữ trách nhiệm từ năm học cũ 2025-2026 để xem và xét duyệt được cả năm đó.
        foreach (var (vice, campus) in vices)
            db.CampusLeadership.Add(new CampusLeadership
            {
                CampusId = campuses[campus].CampusId, StaffId = vice.PersonId, StartDate = PastYearStart, AssignedByPersonId = assignedBy, CreatedAt = now,
            });
        foreach (var (dept, abbr) in DepartmentHeads)
            db.DepartmentHead.Add(new DepartmentHead
            {
                DepartmentId = departments[dept].DepartmentId, StaffId = staffByAbbr[abbr].PersonId, StartDate = PastYearStart, AssignedByPersonId = assignedBy, CreatedAt = now,
            });
        foreach (var c in Classes)
            db.HomeroomAssignment.Add(new HomeroomAssignment
            {
                ClassId = classes[c.Class].ClassId, StaffId = staffByAbbr[c.Homeroom].PersonId, StartDate = yearStart, EndDate = year.EndDate,
                AssignedByPersonId = assignedBy, CreatedAt = now,
            });
        await db.SaveChangesAsync();

        var ctx = new Ctx
        {
            Db = db, Now = now, Today = clock.Today, Campuses = campuses, Subjects = subjects, Teachers = staffByAbbr,
            Principal = principal!, Vices = vices.ToDictionary(v => v.Campus, v => v.Person), Year = year, Classes = classes,
            Homerooms = Classes.ToDictionary(c => c.Class, c => staffByAbbr[c.Homeroom]),
            Pupils = links.ToDictionary(l => l.Pupil.FullName, l => l.Pupil), ParentOf = links.ToDictionary(l => l.Pupil.PersonId, l => l.Parent.PersonId),
            AddPerson = AddPersonAsync, ParentsByPhone = parentsByPhone,
            Slots = (await db.PeriodSlot.ToListAsync()).ToDictionary(p => new SlotKey(p.SessionOfDay, p.PeriodNo)),
        };
        await SeedCurrentYearAsync(ctx);
        await SeedHomeworkAsync(ctx);
        await SeedPastYearAsync(ctx);
        logger.LogInformation("DemoSeeder: đã tạo {Count} tài khoản demo.", 1 + Staff.Length + Pupils.Length + NewPupils.Length + PastPupils.Length + parentsByPhone.Count);
    }

    private static AcademicYear NewYear(string name, DateOnly start, DateOnly end, DateOnly sem1End, DateOnly sem2Start, bool isCurrent)
    {
        var y = new AcademicYear { Name = name, StartDate = start, EndDate = end, IsCurrent = isCurrent };
        y.Semester.Add(new Semester { SemesterNo = 1, Name = "Học kỳ 1", StartDate = start, EndDate = sem1End });
        y.Semester.Add(new Semester { SemesterNo = 2, Name = "Học kỳ 2", StartDate = sem2Start, EndDate = end });
        return y;
    }

    // ================================================================ Dùng chung cho năm học hiện hành và năm học cũ

    private static readonly DateOnly PastYearStart = new(2025, 9, 5);

    /// <summary>Nghỉ Tết Nguyên đán 2027 một đợt 10 ngày, từ 26 Tết tới mùng 8 (Chủ nhật không khai).</summary>
    private static readonly DateOnly[] TetDays = Enumerable.Range(0, 11).Select(i => new DateOnly(2027, 2, 3).AddDays(i))
        .Where(d => d.DayOfWeek != DayOfWeek.Sunday).ToArray();

    /// <summary>Năm hiện hành học hai buổi, thứ Hai tới thứ Sáu: sáng tiết 1–3, chiều tiết 1–4, mỗi lớp 35 tiết mỗi tuần.</summary>
    private static readonly (string Subject, int PerWeek)[] WeeklyLessons = [("TOAN", 9), ("VAN", 9), ("KHTN", 10), ("TIN", 3), ("GDTC", 4)];
    private static readonly SlotKey[] CurrentPeriods =
    [
        new(SessionOfDay.Morning, 1), new(SessionOfDay.Morning, 2), new(SessionOfDay.Morning, 3),
        new(SessionOfDay.Afternoon, 1), new(SessionOfDay.Afternoon, 2), new(SessionOfDay.Afternoon, 3), new(SessionOfDay.Afternoon, 4),
    ];

    /// <summary>Năm học cũ chỉ học buổi sáng tiết 1–3, mỗi lớp 15 tiết mỗi tuần.</summary>
    private static readonly (string Subject, int PerWeek)[] PastWeeklyLessons = [("TOAN", 4), ("VAN", 4), ("KHTN", 4), ("TIN", 1), ("GDTC", 2)];
    private static readonly SlotKey[] PastPeriods = [new(SessionOfDay.Morning, 1), new(SessionOfDay.Morning, 2), new(SessionOfDay.Morning, 3)];

    private static readonly int[] TeachingDays = [2, 3, 4, 5, 6];

    /// <summary>Một tiết trong ngày: buổi và số tiết của buổi.</summary>
    private sealed record SlotKey(string Session, int No);

    /// <summary>Những gì phần nền đã tạo, để phần năm hiện hành và năm cũ dùng lại.</summary>
    private sealed class Ctx
    {
        public required MsmsDbContext Db { get; init; }
        public required DateTime Now { get; init; }
        public required DateOnly Today { get; init; }
        public required Dictionary<string, Campus> Campuses { get; init; }
        /// <summary>Theo viết tắt môn.</summary>
        public required Dictionary<string, Subject> Subjects { get; init; }
        /// <summary>Theo viết tắt giáo viên.</summary>
        public required Dictionary<string, Person> Teachers { get; init; }
        public required Person Principal { get; init; }
        /// <summary>Hiệu phó theo tên phân hiệu.</summary>
        public required Dictionary<string, Person> Vices { get; init; }
        public required AcademicYear Year { get; init; }
        public required Dictionary<string, Class> Classes { get; init; }
        public required Dictionary<string, Person> Homerooms { get; init; }
        /// <summary>Học sinh đã xếp lớp năm hiện hành, theo họ tên.</summary>
        public required Dictionary<string, Person> Pupils { get; init; }
        /// <summary>Học sinh → phụ huynh đại diện.</summary>
        public required Dictionary<int, int> ParentOf { get; init; }
        public required Func<string, string, string, string, string?, Task<Person>> AddPerson { get; init; }
        public required Dictionary<string, Person> ParentsByPhone { get; init; }
        /// <summary>Khung giờ theo buổi và số tiết.</summary>
        public required Dictionary<SlotKey, PeriodSlot> Slots { get; init; }
    }

    /// <summary>Phân công một lớp: viết tắt giáo viên dạy từng môn.</summary>
    private sealed record ClassPlan(string Class, string Toan, string Van, string Khtn, string Tin, string Gdtc)
    {
        public string TeacherOf(string subject) => subject switch { "TOAN" => Toan, "VAN" => Van, "KHTN" => Khtn, "TIN" => Tin, _ => Gdtc };
    }

    /// <summary>Một ô của thời khóa biểu: lớp, thứ (2 = thứ Hai), tiết, môn và giáo viên.</summary>
    private sealed record Cell(string Class, int Day, SlotKey Period, string Subject, string Teacher);

    /// <summary>
    /// Xếp thời khóa biểu cho các lớp: mỗi ô một môn, đủ số tiết mỗi tuần, giáo viên không trùng giờ, mỗi ngày một môn tối đa 2 tiết (môn ít tiết
    /// tối đa 1 tiết). Ô cố định <paramref name="pinned"/> giữ nguyên, kể cả khi vượt giới hạn mỗi ngày, và là toàn bộ tiết của giáo viên đó trong ngày đó. Tìm kiếm quay lui, ưu tiên giáo viên còn
    /// nhiều tiết chưa xếp; không ngẫu nhiên nên lần nào chạy cũng ra cùng một lưới.
    /// </summary>
    private static List<Cell> BuildGrid(IReadOnlyList<ClassPlan> plans, (string Subject, int PerWeek)[] lessons, SlotKey[] periods,
        IReadOnlyCollection<Cell>? pinned = null)
    {
        var cells = (from d in TeachingDays from p in periods from c in plans select (Plan: c, Day: d, Period: p)).ToList();
        var left = plans.ToDictionary(p => p.Class, _ => lessons.ToDictionary(w => w.Subject, w => w.PerWeek));
        var load = plans.SelectMany(p => lessons.Select(w => (Teacher: p.TeacherOf(w.Subject), w.PerWeek)))
            .GroupBy(x => x.Teacher).ToDictionary(g => g.Key, g => g.Sum(x => x.PerWeek));
        var busy = new HashSet<(string Teacher, int Day, SlotKey Period)>();
        var perDay = new Dictionary<(string Class, int Day, string Subject), int>();
        var result = new Cell[cells.Count];
        var subjects = lessons.Select(w => w.Subject).ToList();

        foreach (var pin in pinned ?? [])
        {
            var i = cells.FindIndex(x => x.Plan.Class == pin.Class && x.Day == pin.Day && x.Period == pin.Period);
            result[i] = pin;
            left[pin.Class][pin.Subject]--; load[pin.Teacher]--; busy.Add((pin.Teacher, pin.Day, pin.Period));
            perDay[(pin.Class, pin.Day, pin.Subject)] = perDay.GetValueOrDefault((pin.Class, pin.Day, pin.Subject)) + 1;
        }
        foreach (var (teacher, day) in (pinned ?? []).Select(p => (p.Teacher, p.Day)).Distinct())
            foreach (var period in periods) busy.Add((teacher, day, period));

        bool Place(int i)
        {
            if (i == cells.Count) return true;
            if (result[i] is not null) return Place(i + 1);
            var (plan, day, period) = cells[i];
            var shift = i % subjects.Count;
            var order = subjects.Skip(shift).Concat(subjects.Take(shift))
                .OrderByDescending(s => load[plan.TeacherOf(s)]).ThenByDescending(s => left[plan.Class][s]).ToList();
            foreach (var subject in order)
            {
                var teacher = plan.TeacherOf(subject);
                var key = (plan.Class, day, subject);
                var cap = lessons.First(w => w.Subject == subject).PerWeek >= 4 ? 2 : 1;
                if (left[plan.Class][subject] == 0 || busy.Contains((teacher, day, period)) || perDay.GetValueOrDefault(key) >= cap) continue;
                left[plan.Class][subject]--; load[teacher]--; busy.Add((teacher, day, period)); perDay[key] = perDay.GetValueOrDefault(key) + 1;
                result[i] = new Cell(plan.Class, day, period, subject, teacher);
                if (Place(i + 1)) return true;
                left[plan.Class][subject]++; load[teacher]++; busy.Remove((teacher, day, period)); perDay[key]--;
            }
            return false;
        }

        if (!Place(0)) throw new InvalidOperationException("DemoSeeder: không xếp được thời khóa biểu demo.");
        return [.. result];
    }

    /// <summary>
    /// Một phiên bản thời khóa biểu đã phát hành cho các lớp (cùng phân hiệu) trong học kỳ, như khi import rồi phát hành từ đầu học kỳ:
    /// mỗi ô sinh tiết cho mọi ngày học của học kỳ (bỏ Chủ nhật và ngày nghỉ). Trả các tiết vừa tạo, chưa lưu.
    /// </summary>
    private static List<TeachingSession> Publish(Ctx c, Campus campus, Semester semester, IEnumerable<Cell> grid, IReadOnlyDictionary<string, Class> classes,
        ISet<DateOnly> holidays, Person by, DateTime at, string fileName)
    {
        var version = new TimetableVersion
        {
            CampusId = campus.CampusId, Semester = semester, Status = "Published", SourceFileName = fileName, ImportedByPersonId = by.PersonId,
            ImportedAt = at.AddMinutes(-20), PublishedByPersonId = by.PersonId, PublishedAt = at, DeletedSessionCount = 0,
        };
        var list = grid.ToList();
        foreach (var name in list.Select(x => x.Class).Distinct()) version.TimetableVersionClass.Add(new TimetableVersionClass { Class = classes[name] });
        var days = SchoolCalendarRules.SchoolDays(semester.StartDate, semester.EndDate, [(semester.StartDate, semester.EndDate)], holidays).ToList();
        var sessions = new List<TeachingSession>();
        foreach (var cell in list)
        {
            var (cls, slot, subject, teacher) = (classes[cell.Class], c.Slots[cell.Period], c.Subjects[cell.Subject], c.Teachers[cell.Teacher]);
            version.TimetableEntry.Add(new TimetableEntry
            {
                Class = cls, DayOfWeek = (byte)cell.Day, PeriodSlot = slot, Subject = subject, TeacherId = teacher.PersonId,
            });
            var weekday = SchoolCalendarRules.ToDayOfWeek(cell.Day);
            sessions.AddRange(days.Where(d => d.DayOfWeek == weekday).Select(d => new TeachingSession
            {
                Class = cls, Subject = subject, TeacherId = teacher.PersonId, SessionDate = d, PeriodSlot = slot, Status = "Scheduled", Source = "Generated",
                Version = version, CreatedByPersonId = by.PersonId, CreatedAt = at,
            }));
        }
        version.CreatedSessionCount = sessions.Count;
        c.Db.TimetableVersion.Add(version);
        c.Db.TeachingSession.AddRange(sessions);
        return sessions;
    }

    /// <summary>
    /// Điểm một môn trong một học kỳ quanh mức <paramref name="target"/>. Các cột thường xuyên lệch lên xuống đều nhau, giữa kỳ và cuối kỳ
    /// bằng mức đó, nên khi đủ cột thì ĐTBmhk đúng bằng <paramref name="target"/>. Môn nhận xét ghi Đạt, trừ cột thường xuyên
    /// <paramref name="failRegular"/> (nếu có) ghi Chưa đạt. Trả các ô điểm vừa thêm.
    /// </summary>
    private static List<ScoreCell> AddMarks(Ctx c, int studentId, Subject subject, Semester semester, decimal target, bool midterm, bool final,
        int teacherId, DateTime at, int? failRegular = null)
    {
        var cells = new List<ScoreCell>();
        void Add(string kind, byte seq, decimal? value, bool? passed)
        {
            cells.Add(new ScoreCell(kind, seq, value, passed));
            c.Db.Score.Add(new Score
            {
                StudentId = studentId, SubjectId = subject.SubjectId, SemesterId = semester.SemesterId, Kind = kind, Seq = seq, Value = value, Passed = passed,
                UpdatedByPersonId = teacherId, UpdatedAt = at,
            });
        }
        if (subject.AssessmentType == Grading.Comment)
        {
            for (byte i = 1; i <= subject.RegularScoreCount; i++) Add(Grading.Regular, i, null, i != failRegular);
            if (midterm) Add(Grading.Midterm, 1, null, true);
            if (final) Add(Grading.Final, 1, null, true);
            return cells;
        }
        var spread = Math.Min(0.5m, Math.Min(10 - target, target));
        for (byte i = 1; i <= subject.RegularScoreCount; i++) Add(Grading.Regular, i, target + (i % 2 == 1 ? spread : -spread), null);
        if (midterm) Add(Grading.Midterm, 1, target, null);
        if (final) Add(Grading.Final, 1, target, null);
        return cells;
    }

    /// <summary>Điểm danh một tiết cho cả lớp: <paramref name="status"/> trả trạng thái từng em; giáo viên của tiết ghi lúc đầu tiết.</summary>
    private static void TakeAttendance(Ctx c, TeachingSession s, IEnumerable<int> roster, Func<int, string> status)
    {
        var at = s.SessionDate.ToDateTime(s.PeriodSlot.StartTime).AddMinutes(3);
        foreach (var id in roster)
            c.Db.AttendanceRecord.Add(new AttendanceRecord
            {
                Session = s, StudentId = id, Status = status(id), RecordedByPersonId = s.TeacherId!.Value, RecordedAt = at,
            });
    }

    private static GradeSubject ToGradeSubject(Subject s) => new(s.SubjectId, s.Name, s.Abbreviation, s.AssessmentType, s.RegularScoreCount);

    // NEXT VALUE FOR không dùng được trong subquery nên không gọi thêm toán tử LINQ nào sau SqlQuery.
    private static async Task<int> DefaultNextPersonNumber(MsmsDbContext db) =>
        (await db.Database.SqlQuery<int>($"SELECT NEXT VALUE FOR dbo.seq_PersonCode AS Value").ToListAsync())[0];
}
