using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Text;
using MSMS.Api.Common.Time;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Iam.Services;

namespace MSMS.Api.Data;

/// <summary>
/// Seeder cho demo: tạo sẵn những người sẽ đăng nhập để thao tác trong kịch bản demo, phần còn lại thiết lập trên giao diện và import Excel.
/// Gồm School Admin admin123, Hiệu trưởng, 2 Hiệu phó, 4 giáo viên tổ Toán – Tin ở phân hiệu chính, 3 học sinh (6A1, 6A1, 9A1) cùng phụ huynh,
/// kèm phần nền mà hồ sơ của họ cần: 2 phân hiệu, 3 tổ chuyên môn, năm học 2026-2027 (hiện hành, 2 học kỳ), lớp 6A1 và 9A1, xếp lớp từ đầu năm.
/// Mọi tài khoản ở trạng thái Hoạt động với cùng mật khẩu <see cref="Password"/>. Chưa gán phụ trách, tổ trưởng hay chủ nhiệm: các việc đó làm trong demo.
/// Những người này không có trong các file Excel demo, nên import không bỏ qua ai trong số họ.
/// Chỉ chạy ở Development khi <c>Seed:Demo=true</c>, thay cho <see cref="DevSeeder"/>; chỉ chạy khi chưa có tài khoản nào.
/// </summary>
public static class DemoSeeder
{
    public const string Username = "admin123";
    public const string Password = "Msms123#";
    public const string FullName = "Quản trị demo";

    public const string MainCampus = "Phân Hiệu Chính_Lạc Sơn";
    public const string SecondCampus = "Phân Hiệu 2_Liên Vũ";

    private sealed record StaffDef(string Name, DateOnly Dob, string Gender, string Phone, string Email, string NationalId,
        string Campus, string AccountType, string Position, string? Abbr = null);

    private sealed record PupilDef(string Name, DateOnly Dob, string Gender, string Address, string Class, string NationalId,
        string ParentName, string Relationship, string ParentPhone);

    private static readonly StaffDef[] Staff =
    [
        new("Phạm Công Trung", new(1975, 11, 17), "Male", "0939986987", "hieutruong@msms-demo.vn", "025075000001", MainCampus, AccountTypes.Principal, "Hiệu trưởng"),
        new("Đinh Thùy Lan", new(1980, 2, 20), "Female", "0941707536", "hieupho1@msms-demo.vn", "025180000002", MainCampus, AccountTypes.VicePrincipal, "Phó hiệu trưởng"),
        new("Bùi Công Quang", new(1982, 7, 12), "Male", "0515188447", "hieupho2@msms-demo.vn", "025082000003", SecondCampus, AccountTypes.VicePrincipal, "Phó hiệu trưởng"),
        new("Trần Đức Kiên", new(1990, 3, 15), "Male", "0540557616", "kien241004@gmail.com", "025090000004", MainCampus, AccountTypes.Teacher, "Giáo viên", "KIENTD01"),
        new("Mai Gia Khoa", new(1997, 9, 23), "Male", "0716229486", "khoamg01@msms-demo.vn", "025097000012", MainCampus, AccountTypes.Teacher, "Giáo viên", "KHOAMG01"),
        new("Phạm Kim Dung", new(1997, 7, 16), "Female", "0546978809", "dungpk01@msms-demo.vn", "025197000005", MainCampus, AccountTypes.Teacher, "Giáo viên", "DUNGPK01"),
        new("Lê Mai Phương", new(1993, 2, 12), "Female", "0362701079", "phuonglm01@msms-demo.vn", "025193000010", MainCampus, AccountTypes.Teacher, "Giáo viên", "PHUONGLM01"),
    ];

    private static readonly PupilDef[] Pupils =
    [
        new("Đặng Khánh Quỳnh", new(2015, 12, 5), "Female", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A1", "025315000029", "Đặng Anh Hậu", "Bố", "0537555597"),
        new("Trần Văn Thắng", new(2015, 8, 8), "Male", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A1", "025215000028", "Trần Ngọc Oanh", "Mẹ", "0889821046"),
        new("Hồ Đức Khánh", new(2012, 8, 25), "Male", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A1", "025212000063", "Hồ Thùy Linh", "Mẹ", "0834999248"),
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

        // ---- Nền mà hồ sơ của người seed cần ----
        var campuses = new Dictionary<string, Campus>
        {
            [MainCampus] = new() { Code = "PH1", Name = MainCampus, Address = "Phố Hữu Nghị", PhoneNumber = "0987654321", IsActive = true, CreatedAt = now },
            [SecondCampus] = new() { Code = "PH2", Name = SecondCampus, Address = "Xóm Chiềng Trào", PhoneNumber = "0321456789", IsActive = true, CreatedAt = now },
        };
        db.Campus.AddRange(campuses.Values);
        var mathDept = new SubjectDepartment { Name = "Tổ Toán – Tin", IsActive = true };
        db.SubjectDepartment.AddRange(mathDept,
            new SubjectDepartment { Name = "Tổ Khoa học tự nhiên", IsActive = true },
            new SubjectDepartment { Name = "Tổ Ngữ văn", IsActive = true });

        var yearStart = new DateOnly(2026, 9, 5);
        var year = new AcademicYear { Name = "2026-2027", StartDate = yearStart, EndDate = new(2027, 5, 31), IsCurrent = true };
        year.Semester.Add(new Semester { SemesterNo = 1, Name = "Học kỳ 1", StartDate = yearStart, EndDate = new(2027, 1, 15) });
        year.Semester.Add(new Semester { SemesterNo = 2, Name = "Học kỳ 2", StartDate = new(2027, 1, 18), EndDate = new(2027, 5, 31) });
        db.AcademicYear.Add(year);

        var classes = new Dictionary<string, Class>
        {
            ["6A1"] = new() { Campus = campuses[MainCampus], AcademicYear = year, Name = "6A1", GradeLevel = 6, IsActive = true, CreatedAt = now },
            ["9A1"] = new() { Campus = campuses[MainCampus], AcademicYear = year, Name = "9A1", GradeLevel = 9, IsActive = true, CreatedAt = now },
        };
        db.Class.AddRange(classes.Values);
        await db.SaveChangesAsync();

        // ---- Người dùng ----
        async Task<Person> AddPersonAsync(string type, string prefix, string fullName, string accountType, string? username = null)
        {
            var code = $"{prefix}{await next(db)}";
            var person = new Person { PersonType = type, PersonCode = code, FullName = fullName, CreatedAt = now };
            var account = new Account
            {
                Person = person, Username = username ?? UsernameGenerator.Build(fullName, code), AccountType = accountType,
                Status = AccountStatuses.Active, CreatedAt = now, PasswordHash = "",
            };
            account.PasswordHash = AuthService.HashPassword(account, Password);
            db.Person.Add(person);
            db.Account.Add(account);
            return person;
        }

        await AddPersonAsync("Staff", PersonCodes.Staff, FullName, AccountTypes.SchoolAdmin, Username);

        foreach (var s in Staff)
        {
            var person = await AddPersonAsync("Staff", PersonCodes.Staff, s.Name, s.AccountType);
            (person.DateOfBirth, person.Gender, person.PhoneNumber, person.Email, person.NationalId) = (s.Dob, s.Gender, s.Phone, s.Email, s.NationalId);
            db.StaffProfile.Add(new StaffProfile
            {
                Staff = person, PrimaryCampusId = campuses[s.Campus].CampusId, IsActive = true, Position = s.Position, TeacherAbbr = s.Abbr,
                DepartmentId = s.Abbr is null ? null : mathDept.DepartmentId,
            });
        }

        var links = new List<(Person Parent, Person Pupil, PupilDef Def)>();
        foreach (var p in Pupils)
        {
            var pupil = await AddPersonAsync("Student", PersonCodes.Student, p.Name, AccountTypes.Student);
            (pupil.DateOfBirth, pupil.Gender, pupil.Address, pupil.NationalId) = (p.Dob, p.Gender, p.Address, p.NationalId);
            db.StudentProfile.Add(new StudentProfile { Student = pupil, Status = "Studying", AdmissionDate = yearStart });
            var parent = await AddPersonAsync("Parent", PersonCodes.Parent, p.ParentName, AccountTypes.Parent);
            parent.PhoneNumber = p.ParentPhone;
            links.Add((parent, pupil, p));
        }
        await db.SaveChangesAsync();

        foreach (var (parent, pupil, p) in links)
        {
            db.Enrollment.Add(new Enrollment { StudentId = pupil.PersonId, ClassId = classes[p.Class].ClassId, StartDate = yearStart, CreatedAt = now });
            db.ParentStudentLink.Add(new ParentStudentLink
            {
                ParentId = parent.PersonId, StudentId = pupil.PersonId, Relationship = p.Relationship, IsPrimary = true, CreatedAt = now,
            });
        }
        await db.SaveChangesAsync();
        logger.LogInformation("DemoSeeder: đã tạo {Count} tài khoản demo.", 1 + Staff.Length + Pupils.Length * 2);
    }

    // NEXT VALUE FOR không dùng được trong subquery nên không gọi thêm toán tử LINQ nào sau SqlQuery.
    private static async Task<int> DefaultNextPersonNumber(MsmsDbContext db) =>
        (await db.Database.SqlQuery<int>($"SELECT NEXT VALUE FOR dbo.seq_PersonCode AS Value").ToListAsync())[0];
}
