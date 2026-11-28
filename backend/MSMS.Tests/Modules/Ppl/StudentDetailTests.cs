using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;

namespace MSMS.Tests.Modules.Ppl;

/// <summary>Hồ sơ học sinh, chỉ xem (PPL-02, 4.3.12): phạm vi theo vai trò và lịch sử lớp.</summary>
public class StudentDetailTests
{
    private static readonly DateOnly YearStart = new(2026, 9, 5);

    private static async Task NotFound(Func<Task> act)
    {
        var ex = await Assert.ThrowsAsync<ApiException>(act);
        Assert.Equal(404, ex.StatusCode);
    }

    /// <summary>Một tiết của lớp vào ngày cho trước, kèm bản ghi điểm danh của học sinh nếu có.</summary>
    [Fact(DisplayName = "PPL | Hồ sơ học sinh | School Admin | thấy đủ hồ sơ, phụ huynh đại diện và lớp hiện tại")]
    public async Task Admin_SeesProfile()
    {
        using var e = new PplEnv();
        var d = await e.Students.GetDetailAsync(PplEnv.StudentA);
        Assert.Equal("Học sinh A", d.FullName);
        Assert.Equal("6A", d.ClassName);
        Assert.Equal("Phân hiệu 1", d.CampusName);
        Assert.Equal(YearStart, d.AdmissionDate);
        Assert.NotNull(d.Guardian);
        Assert.Equal("Phụ huynh A", d.Guardian!.FullName);
        Assert.Equal("Mẹ", d.Guardian.Relationship);
        var only = Assert.Single(d.Enrollments);
        Assert.True(only.IsCurrent);
        Assert.Equal("2026-2027", only.AcademicYearName);
        Assert.Equal(new DateOnly(2027, 5, 31), only.EndDate);
    }

    [Fact(DisplayName = "PPL | Hồ sơ học sinh | Đã tốt nghiệp, chưa xếp lớp | không có lớp hiện tại, lịch sử lớp rỗng")]
    public async Task Graduated_NoClass()
    {
        using var e = new PplEnv();
        var d = await e.Students.GetDetailAsync(PplEnv.StudentGraduated);
        Assert.Equal("Graduated", d.Status);
        Assert.Null(d.ClassName);
        Assert.Empty(d.Enrollments);
        Assert.Null(d.Guardian);
    }

    [Fact(DisplayName = "PPL | Hồ sơ học sinh | Mã không tồn tại | báo không tìm thấy")]
    public async Task Missing_NotFound()
    {
        using var e = new PplEnv();
        await NotFound(() => e.Students.GetDetailAsync(9999));
    }

    [Fact(DisplayName = "PPL | Hồ sơ học sinh | Hiệu trưởng | xem được học sinh toàn trường")]
    public async Task Principal_SeesAll()
    {
        using var e = new PplEnv(AccountTypes.Principal, PplEnv.PrincipalId);
        Assert.Equal("9A", (await e.Students.GetDetailAsync(PplEnv.StudentGrade9)).ClassName);
    }

    [Fact(DisplayName = "PPL | Hồ sơ học sinh | Hiệu phó | chỉ xem được khi đang phụ trách phân hiệu của học sinh")]
    public async Task VicePrincipal_ByCampus()
    {
        // Phạm vi được tính một lần mỗi request, nên mỗi trường hợp dùng một môi trường riêng.
        using (var none = new PplEnv(AccountTypes.VicePrincipal, PplEnv.ViceP))
            await NotFound(() => none.Students.GetDetailAsync(PplEnv.StudentA));

        using var e = new PplEnv(AccountTypes.VicePrincipal, PplEnv.ViceP);
        e.Seed("campus", PplEnv.Campus1, PplEnv.ViceP, YearStart);
        Assert.Equal("Học sinh A", (await e.Students.GetDetailAsync(PplEnv.StudentA)).FullName);
    }

    [Fact(DisplayName = "PPL | Hồ sơ học sinh | Chủ nhiệm | xem được học sinh lớp mình, không xem được lớp khác")]
    public async Task Homeroom_OwnClassOnly()
    {
        using var e = new PplEnv(AccountTypes.Teacher, PplEnv.Teacher);
        e.Seed("homeroom", PplEnv.Class6A, PplEnv.Teacher, YearStart);
        Assert.Equal("Học sinh A", (await e.Students.GetDetailAsync(PplEnv.StudentA)).FullName);
        await NotFound(() => e.Students.GetDetailAsync(PplEnv.StudentGrade9));
        await NotFound(() => e.Students.GetDetailAsync(PplEnv.StudentNoClass));
    }

    [Fact(DisplayName = "PPL | Hồ sơ học sinh | Giáo viên không chủ nhiệm, chủ nhiệm đã kết thúc | không xem được")]
    public async Task Teacher_WithoutHomeroom_Denied()
    {
        using (var none = new PplEnv(AccountTypes.Teacher, PplEnv.Teacher))
            await NotFound(() => none.Students.GetDetailAsync(PplEnv.StudentA));

        using var e = new PplEnv(AccountTypes.Teacher, PplEnv.Teacher);
        e.Seed("homeroom", PplEnv.Class6A, PplEnv.Teacher, YearStart, PplEnv.Today.AddDays(-1));
        await NotFound(() => e.Students.GetDetailAsync(PplEnv.StudentA));
    }

    [Fact(DisplayName = "PPL | Hồ sơ học sinh | Lịch sử lớp | mới nhất lên đầu, ghi danh đã đóng có lý do; chủ nhiệm lớp cũ vẫn mở được hồ sơ")]
    public async Task History_NewestFirst()
    {
        using var e = new PplEnv();
        e.Db.Enrollment.AddRange(
            new Enrollment { StudentId = PplEnv.StudentNoClass, ClassId = PplEnv.Class6A, StartDate = YearStart, EndDate = new(2026, 10, 1), Reason = EnrollmentCloseReasons.ClassTransfer, CreatedAt = e.Clock.Now },
            new Enrollment { StudentId = PplEnv.StudentNoClass, ClassId = PplEnv.Class9A, StartDate = new(2026, 10, 2), CreatedAt = e.Clock.Now });
        e.Db.SaveChanges();

        var d = await e.Students.GetDetailAsync(PplEnv.StudentNoClass);
        Assert.Equal("9A", d.ClassName);
        Assert.Collection(d.Enrollments,
            x => { Assert.Equal("9A", x.ClassName); Assert.True(x.IsCurrent); Assert.Null(x.Reason); },
            x => { Assert.Equal("6A", x.ClassName); Assert.False(x.IsCurrent); Assert.Equal(EnrollmentCloseReasons.ClassTransfer, x.Reason); });

        using var t = new PplEnv(AccountTypes.Teacher, PplEnv.Teacher);
        t.Seed("homeroom", PplEnv.Class6A, PplEnv.Teacher, YearStart);
        t.Db.Enrollment.Add(new Enrollment { StudentId = PplEnv.StudentNoClass, ClassId = PplEnv.Class6A, StartDate = YearStart, EndDate = new(2026, 10, 1), Reason = EnrollmentCloseReasons.ClassTransfer, CreatedAt = t.Clock.Now });
        t.Db.SaveChanges();
        Assert.Single((await t.Students.GetDetailAsync(PplEnv.StudentNoClass)).Enrollments);
    }
}
