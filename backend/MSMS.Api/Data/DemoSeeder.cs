using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Text;
using MSMS.Api.Common.Time;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Iam.Services;
using MSMS.Api.Modules.Sch.Services;
using static MSMS.Api.Data.DemoSeedData;

namespace MSMS.Api.Data;

/// <summary>
/// Seeder cho demo: dựng sẵn trường THCS Lạc Sơn để demo các luồng chính, chỉ còn thời khóa biểu làm trên giao diện.
/// Gồm danh mục nền (thông tin trường, 2 phân hiệu, 3 tổ, 4 môn, 10 khung giờ, năm học 2026-2027 hiện hành và 2027-2028, 2 ngày nghỉ, 9 lớp),
/// 27 cán bộ, 45 học sinh đã xếp lớp, 44 phụ huynh đã liên kết (dữ liệu ở <see cref="DemoSeedData"/>), tài khoản cho mọi người
/// và trách nhiệm (hiệu phó phụ trách phân hiệu, tổ trưởng, chủ nhiệm). Mọi tài khoản ở trạng thái Hoạt động với cùng mật khẩu <see cref="Password"/>.
/// Chỉ chạy ở Development khi <c>Seed:Demo=true</c>, thay cho <see cref="DevSeeder"/>; chỉ chạy khi chưa có tài khoản nào.
/// </summary>
public static class DemoSeeder
{
    public const string Username = "admin123";
    public const string Password = "Msms123#";
    public const string FullName = "Quản trị demo";

    /// <summary>Tổ trưởng và chủ nhiệm theo viết tắt giáo viên.</summary>
    private static readonly (string Department, string Abbr)[] DepartmentHeads =
        [("Tổ Toán – Tin", "KHOAMG01"), ("Tổ Khoa học tự nhiên", "TUANNM01"), ("Tổ Ngữ văn", "KHANHNA01")];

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
            Name = "THCS Lạc Sơn", Address = "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", PhoneNumber = "0974024744", Email = "THCSLacSon@gmail.com", UpdatedAt = now,
        });
        var campuses = new Dictionary<string, Campus>
        {
            [MainCampus] = new() { Code = "PH1", Name = MainCampus, Address = "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", PhoneNumber = "0987654321", IsActive = true, CreatedAt = now },
            [SecondCampus] = new() { Code = "PH2", Name = SecondCampus, Address = "Xóm Chiềng Trào, Xã Lạc Sơn, Tỉnh Phú Thọ", PhoneNumber = "0321456789", IsActive = true, CreatedAt = now },
        };
        db.Campus.AddRange(campuses.Values);

        var departments = new[] { "Tổ Toán – Tin", "Tổ Khoa học tự nhiên", "Tổ Ngữ văn" }
            .ToDictionary(n => n, n => new SubjectDepartment { Name = n, IsActive = true });
        db.SubjectDepartment.AddRange(departments.Values);
        foreach (var (name, abbr, dept) in new[]
                 {
                     ("Toán", "TOAN", "Tổ Toán – Tin"), ("Tin học", "TIN", "Tổ Toán – Tin"),
                     ("Khoa học tự nhiên", "KHTN", "Tổ Khoa học tự nhiên"), ("Ngữ văn", "VAN", "Tổ Ngữ văn"),
                 })
            db.Subject.Add(new Subject { Department = departments[dept], Name = name, Abbreviation = abbr, IsActive = true });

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
        db.Holiday.AddRange(
            new Holiday { AcademicYear = year, HolidayDate = new(2026, 12, 3), Reason = "Ngày nghỉ của trường", CreatedAt = now },
            new Holiday { AcademicYear = year, HolidayDate = new(2027, 1, 1), Reason = "Tết Dương lịch", CreatedAt = now });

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
        var assignedBy = principal?.PersonId;
        foreach (var (vice, campus) in vices)
            db.CampusLeadership.Add(new CampusLeadership
            {
                CampusId = campuses[campus].CampusId, StaffId = vice.PersonId, StartDate = yearStart, AssignedByPersonId = assignedBy, CreatedAt = now,
            });
        foreach (var (dept, abbr) in DepartmentHeads)
            db.DepartmentHead.Add(new DepartmentHead
            {
                DepartmentId = departments[dept].DepartmentId, StaffId = staffByAbbr[abbr].PersonId, StartDate = yearStart, AssignedByPersonId = assignedBy, CreatedAt = now,
            });
        foreach (var c in Classes)
            db.HomeroomAssignment.Add(new HomeroomAssignment
            {
                ClassId = classes[c.Class].ClassId, StaffId = staffByAbbr[c.Homeroom].PersonId, StartDate = yearStart, EndDate = year.EndDate,
                AssignedByPersonId = assignedBy, CreatedAt = now,
            });
        await db.SaveChangesAsync();
        logger.LogInformation("DemoSeeder: đã tạo {Count} tài khoản demo.", 1 + Staff.Length + Pupils.Length + parentsByPhone.Count);
    }

    private static AcademicYear NewYear(string name, DateOnly start, DateOnly end, DateOnly sem1End, DateOnly sem2Start, bool isCurrent)
    {
        var y = new AcademicYear { Name = name, StartDate = start, EndDate = end, IsCurrent = isCurrent };
        y.Semester.Add(new Semester { SemesterNo = 1, Name = "Học kỳ 1", StartDate = start, EndDate = sem1End });
        y.Semester.Add(new Semester { SemesterNo = 2, Name = "Học kỳ 2", StartDate = sem2Start, EndDate = end });
        return y;
    }

    // NEXT VALUE FOR không dùng được trong subquery nên không gọi thêm toán tử LINQ nào sau SqlQuery.
    private static async Task<int> DefaultNextPersonNumber(MsmsDbContext db) =>
        (await db.Database.SqlQuery<int>($"SELECT NEXT VALUE FOR dbo.seq_PersonCode AS Value").ToListAsync())[0];
}
