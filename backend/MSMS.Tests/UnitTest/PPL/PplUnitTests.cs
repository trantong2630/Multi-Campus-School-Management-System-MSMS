using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Ppl.Dtos;
using MSMS.Api.Modules.Ppl.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet PPL. Clock cố định 10/11/2026 09:00 (hàm bổ sung 23/11/2026 09:00).
namespace MSMS.Tests.UnitTest.PPL;

internal static class Ppl
{
    public const string Admin = "Caller = admin123 (Quản trị demo, School Admin)";
    public const string Office = "Caller = hoantcb100029 (Nguyễn Thị Hòa, Office Staff)";
    public const string Sql = " / Run on a temporary SQL Server copy (person code comes from the SQL Server sequence seq_PersonCode)";

    /// <param name="sql">true: ca tạo hồ sơ thành công, cần sequence sinh mã hồ sơ của SQL Server.</param>
    public static async Task<UtEnv> EnvAsync(DateTime now, int caller = Ut.Admin, bool sql = false)
    {
        var env = sql ? await UtEnv.CreateSqlServerAsync(now) : await UtEnv.CreateAsync(now);
        env.As(caller);
        return env;
    }

    public static async Task<int> AuditCountAsync(UtEnv env, string action)
    {
        await using var db = env.NewDb();
        return await db.AuditLog.CountAsync(l => l.Action == action);
    }
}

[Trait("Module", "PPL")]
[Trait("Function", "StaffService.CreateAsync")]
public class F01_StaffService_CreateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = Ppl.Admin + "; campus PH1 active; abbreviation KIENTD01 and national ID 025090000004 already used";
    private static readonly DateOnly Dob = new(1990, 3, 15);

    private static StaffRequest Request(DateOnly? dob = null, bool noDob = false, string nationalId = "001090012345", string abbr = "NVA",
        string gender = "Nam", string email = "nva@example.com", int campus = Ut.PH1, string? qualification = null, short? graduationYear = null,
        DateOnly? hireDate = null) =>
        new("Nguyễn Văn A", noDob ? null : dob ?? Dob, nationalId, gender, null, email, campus, Ut.DeptToanTin, abbr, null,
            qualification, null, null, graduationYear, hireDate);

    private async Task Creates(StaffRequest r, string input)
    {
        E.Case(Pre + Ppl.Sql, input, "Staff created: new PersonCode, IsActive = true, Gender = Male");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov10, sql: true);
        var dto = await E.ReturnsAsync(() => env.Get<StaffService>().CreateAsync(r));
        Assert.StartsWith("CB", dto.PersonCode);
        Assert.True(dto.IsActive);
        Assert.Equal("Male", dto.Gender);
    }

    private async Task Fails(StaffRequest r, string input, string expected)
    {
        E.Case(Pre, input, $"400 \"{expected}\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov10);
        await E.ThrowsAsync(400, expected, () => env.Get<StaffService>().CreateAsync(r));
    }

    [UtSqlFact("UTC001", N, "Hồ sơ cán bộ hợp lệ → tạo, sinh mã CB, Gender = Male")]
    public Task UTC001() => Creates(Request(), "dateOfBirth = 15/03/1990, nationalId = \"001090012345\", abbr = \"NVA\", gender = \"Nam\", email = \"nva@example.com\", campus = PH1");

    [UtFact("UTC002", A, "Thiếu ngày sinh → 400")]
    public Task UTC002() => Fails(Request(noDob: true), "dateOfBirth = null", "Ngày sinh không được để trống.");

    [UtFact("UTC003", A, "Ngày sinh ở tương lai → 400")]
    public Task UTC003() => Fails(Request(new DateOnly(2026, 11, 11)), "dateOfBirth = tomorrow (11/11/2026)", "Ngày sinh không được ở tương lai.");

    [UtSqlFact("UTC004", B, "Đúng 18 tuổi (10/11/2008) → tạo")]
    public Task UTC004() => Creates(Request(new DateOnly(2008, 11, 10)), "dateOfBirth = exactly 18 years ago (10/11/2008)");

    [UtFact("UTC005", B, "17 tuổi (11/11/2008) → 400")]
    public Task UTC005() => Fails(Request(new DateOnly(2008, 11, 11)), "dateOfBirth = 17 years old (11/11/2008)", "Cán bộ phải từ 18 đến 75 tuổi...");

    [UtFact("UTC006", B, "Số định danh 11 chữ số → 400")]
    public Task UTC006() => Fails(Request(nationalId: "00109001234"), "nationalId = \"00109001234\" (11 digits)", "Số định danh cá nhân phải gồm đúng 12 chữ số.");

    [UtFact("UTC007", A, "Số định danh đã dùng → 400")]
    public Task UTC007() => Fails(Request(nationalId: "025090000004"), "nationalId = 025090000004 (used, kientdcb100005)", "Số định danh ... đã thuộc hồ sơ ...");

    [UtFact("UTC008", A, "Viết tắt KIENTD01 đã dùng → 400")]
    public Task UTC008() => Fails(Request(abbr: "KIENTD01"), "teacherAbbr = \"KIENTD01\" (used)", "Viết tắt \"KIENTD01\" đã được cán bộ khác dùng...");

    [UtFact("UTC009", A, "Giới tính X → 400")]
    public Task UTC009() => Fails(Request(gender: "X"), "gender = \"X\"", "Giới tính chỉ gồm Nam, Nữ hoặc Khác.");

    [UtFact("UTC010", A, "Email sai định dạng → 400")]
    public Task UTC010() => Fails(Request(email: "abc@x"), "email = \"abc@x\"", "Email chưa đúng định dạng...");

    [UtFact("UTC011", A, "Phân hiệu chính không tồn tại → 400")]
    public Task UTC011() => Fails(Request(campus: 999), "primaryCampusId = 999 (not existing)", "Chọn phân hiệu chính cho cán bộ.");

    [UtSqlFact("UTC012", N, "Đủ bằng cấp, năm tốt nghiệp, ngày vào làm → tạo, lưu đủ các trường")]
    public async Task UTC012()
    {
        var r = Request(qualification: "Thạc sĩ", graduationYear: 2015, hireDate: new DateOnly(2013, 9, 1));
        E.Case(Pre + Ppl.Sql, "qualification = \"Thạc sĩ\", graduationYear = 2015, hireDate = 01/09/2013 (born 15/03/1990)",
            "Staff created; Qualification = Master, GraduationYear = 2015, HireDate = 01/09/2013");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov10, sql: true);
        var dto = await E.ReturnsAsync(() => env.Get<StaffService>().CreateAsync(r));
        await using var db = env.NewDb();
        var s = await db.StaffProfile.FirstAsync(x => x.StaffId == dto.StaffId);
        E.Actual($"Qualification = {s.Qualification}, GraduationYear = {s.GraduationYear}, HireDate = {s.HireDate}");
        Assert.Equal("Master", s.Qualification);
        Assert.Equal((short)2015, s.GraduationYear);
        Assert.Equal(new DateOnly(2013, 9, 1), s.HireDate);
    }

    [UtFact("UTC013", A, "Bằng cấp \"Trung cấp\" → 400")]
    public Task UTC013() => Fails(Request(qualification: "Trung cấp"), "qualification = \"Trung cấp\"", "Bằng cấp chỉ gồm Cao đẳng, Đại học, Thạc sĩ, Tiến sĩ.");

    [UtFact("UTC014", A, "Ngày vào làm ở tương lai → 400")]
    public Task UTC014() => Fails(Request(hireDate: new DateOnly(2026, 11, 11)), "hireDate = tomorrow (11/11/2026)", "Ngày vào làm không được ở tương lai.");

    [UtFact("UTC015", B, "Năm tốt nghiệp 1949 → 400")]
    public Task UTC015() => Fails(Request(graduationYear: 1949), "graduationYear = 1949", "Năm tốt nghiệp phải là năm 4 chữ số, từ 1950 tới 2026.");

    [UtFact("UTC016", B, "Năm tốt nghiệp 2027 (năm sau) → 400")]
    public Task UTC016() => Fails(Request(graduationYear: 2027), "graduationYear = 2027", "Năm tốt nghiệp phải là năm 4 chữ số, từ 1950 tới 2026.");

    [UtFact("UTC017", B, "Năm tốt nghiệp 2007, trước năm đủ 18 tuổi (2008) → 400")]
    public Task UTC017() => Fails(Request(graduationYear: 2007), "graduationYear = 2007 (born 15/03/1990, turns 18 in 2008)",
        "Năm tốt nghiệp phải từ năm cán bộ đủ 18 tuổi (2008) trở đi. Kiểm tra lại năm tốt nghiệp hoặc ngày sinh.");

    [UtFact("UTC018", B, "Ngày vào làm 14/03/2008, trước ngày đủ 18 tuổi → 400")]
    public Task UTC018() => Fails(Request(hireDate: new DateOnly(2008, 3, 14)), "hireDate = 14/03/2008 (turns 18 on 15/03/2008)",
        "Ngày vào làm phải từ khi cán bộ đủ 18 tuổi (15/03/2008) trở đi. Kiểm tra lại ngày vào làm hoặc ngày sinh.");

    [UtFact("UTC019", A, "Email đã thuộc cán bộ khác → 400")]
    public Task UTC019() => Fails(Request(email: "khoamg01@msms-demo.vn"), "email = \"khoamg01@msms-demo.vn\" (used by khoamgcb100006)",
        "Email này đã được cán bộ khác dùng. Mỗi cán bộ dùng một email riêng.");
}

[Trait("Module", "PPL")]
[Trait("Function", "GuardianService.CreateAsync")]
public class F02_GuardianService_CreateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = Ppl.Admin + "; parent quangmmph100068 (Mai Minh Quang) has phone 0938178057";

    private async Task Creates(string phone, string stored)
    {
        E.Case(Pre + Ppl.Sql, $"phoneNumber = \"{phone}\", email = \"me@example.com\", gender = \"Nữ\"",
            "Parent created, PersonCode generated, phone stored without spaces");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov10, sql: true);
        var dto = await E.ReturnsAsync(() => env.Get<GuardianService>().CreateAsync(new GuardianRequest("Trần Thị Bình", phone, "me@example.com", null, "Nữ")));
        Assert.StartsWith("PH", dto.PersonCode);
        Assert.Equal(stored, dto.PhoneNumber);
    }

    private async Task Fails(string? phone, string email, string gender, string expected)
    {
        E.Case(Pre, $"phoneNumber = {UtEvidence.Format(phone)}, email = \"{email}\", gender = \"{gender}\"", $"400 \"{expected}\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov10);
        await E.ThrowsAsync(400, expected, () => env.Get<GuardianService>().CreateAsync(new GuardianRequest("Trần Thị Bình", phone, email, null, gender)));
    }

    [UtSqlFact("UTC020", N, "SĐT mới hợp lệ → tạo phụ huynh")]
    public Task UTC020() => Creates("0912000111", "0912000111");

    [UtSqlFact("UTC021", B, "SĐT có khoảng trắng → lưu không khoảng trắng")]
    public Task UTC021() => Creates("0912 000 222", "0912000222");

    [UtFact("UTC022", A, "SĐT trống → 400")]
    public Task UTC022() => Fails("", "me@example.com", "Nữ", "Số điện thoại không được để trống. Đây là khóa nhận diện phụ huynh.");

    [UtFact("UTC023", A, "SĐT sai đầu số → 400")]
    public Task UTC023() => Fails("0123456789", "me@example.com", "Nữ", "Số điện thoại di động phải gồm đúng 10 chữ số...");

    [UtFact("UTC024", A, "SĐT 0938178057 đã thuộc phụ huynh khác → 400")]
    public Task UTC024() => Fails("0938178057", "me@example.com", "Nữ", "Số điện thoại 0938178057 đã thuộc phụ huynh ...");

    [UtFact("UTC025", A, "Email sai định dạng → 400")]
    public Task UTC025() => Fails("0912000111", "abc@x", "Nữ", "Email chưa đúng định dạng...");

    [UtFact("UTC026", A, "Giới tính X → 400")]
    public Task UTC026() => Fails("0912000111", "me@example.com", "X", "Giới tính chỉ gồm Nam, Nữ hoặc Khác.");
}

[Trait("Module", "PPL")]
[Trait("Function", "StaffService.UpdateAsync")]
public class F03_StaffService_UpdateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = Ppl.Admin + " / Staff phuonghtcb100025 (Hồ Thanh Phương) exists, abbr PHUONGHT01";

    private static StaffRequest Request(DateOnly? dob = null, string abbr = "PHUONGHT01", string email = "phuong.ht@example.com",
        string gender = "Nữ", string? phone = null, int campus = Ut.PH1, string? qualification = null, short? graduationYear = null) =>
        new("Hồ Thanh Phương", dob ?? new DateOnly(1985, 1, 9), "025178000024", gender, phone, email, campus, Ut.DeptVan, abbr, null,
            qualification, null, null, graduationYear);

    private async Task Updates(StaffRequest r, string input)
    {
        E.Case(Pre, $"staffId = 25 (phuonghtcb100025) / request = {input}", "Profile updated, returns StaffDto with new values");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        var dto = await E.ReturnsAsync(() => env.Get<StaffService>().UpdateAsync(Ut.PhuongHt, r));
        Assert.Equal(r.Email, dto.Email);
        Assert.Equal(r.DateOfBirth, dto.DateOfBirth);
        Assert.Equal(r.TeacherAbbr, dto.TeacherAbbr);
    }

    private async Task Fails(StaffRequest r, string input, string expected, int id = Ut.PhuongHt, int status = 400, string pre = Pre)
    {
        E.Case(pre, $"staffId = {id} / request = {input}", $"{status} \"{expected}\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await E.ThrowsAsync(status, expected, () => env.Get<StaffService>().UpdateAsync(id, r));
    }

    [UtFact("UTC027", N, "Cập nhật hợp lệ → trả StaffDto mới")]
    public Task UTC027() => Updates(Request(), "fullName \"Hồ Thanh Phương\", email \"phuong.ht@example.com\", abbr \"PHUONGHT01\"");

    [UtFact("UTC028", A, "Cán bộ không tồn tại → 404")]
    public Task UTC028() => Fails(Request(), "fullName \"Hồ Thanh Phương\"", "Không tìm thấy hồ sơ cán bộ.", 999999, 404, Ppl.Admin);

    [UtFact("UTC029", A, "Ngày sinh tương lai → 400")]
    public Task UTC029() => Fails(Request(new DateOnly(2027, 1, 1)), "date of birth 01/01/2027 (future)", "Ngày sinh không được ở tương lai.");

    [UtFact("UTC030", B, "17 tuổi (24/11/2008) → 400")]
    public Task UTC030() => Fails(Request(new DateOnly(2008, 11, 24)), "date of birth 24/11/2008 (17 years old)", "Cán bộ phải từ 18 đến 75 tuổi tính đến hôm nay...");

    [UtFact("UTC031", B, "Đúng 18 tuổi (23/11/2008) → cập nhật")]
    public Task UTC031() => Updates(Request(new DateOnly(2008, 11, 23)), "date of birth 23/11/2008 (exactly 18)");

    [UtFact("UTC032", A, "Viết tắt KIENTD01 của người khác → 400")]
    public Task UTC032() => Fails(Request(abbr: "KIENTD01"), "abbr \"KIENTD01\" (used by kientdcb100005)", "Viết tắt \"KIENTD01\" đã được cán bộ khác dùng...");

    [UtFact("UTC033", A, "Email \"bvs@\" → 400")]
    public Task UTC033() => Fails(Request(email: "bvs@"), "e-mail \"bvs@\"", "Email chưa đúng định dạng...");

    [UtFact("UTC034", A, "Giới tính X → 400")]
    public Task UTC034() => Fails(Request(gender: "X"), "gender \"X\"", "Giới tính chỉ gồm Nam, Nữ hoặc Khác.");

    [UtFact("UTC035", A, "SĐT 12345 → 400")]
    public Task UTC035() => Fails(Request(phone: "12345"), "phone \"12345\"", "Số điện thoại di động phải gồm đúng 10 chữ số...");

    [UtFact("UTC036", A, "Phân hiệu chính 999 → 400")]
    public Task UTC036() => Fails(Request(campus: 999), "primary campus 999", "Chọn phân hiệu chính cho cán bộ.");

    [UtFact("UTC037", N, "Cập nhật bằng cấp \"Đại học\", năm tốt nghiệp 2005 → lưu Bachelor, 2005")]
    public async Task UTC037()
    {
        E.Case(Pre, "staffId = 25 (phuonghtcb100025) / qualification \"Đại học\", graduationYear 2005 (born 09/01/1985)",
            "Profile updated; Qualification = Bachelor, GraduationYear = 2005");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await E.ReturnsAsync(() => env.Get<StaffService>().UpdateAsync(Ut.PhuongHt, Request(qualification: "Đại học", graduationYear: 2005)));
        await using var db = env.NewDb();
        var s = await db.StaffProfile.FirstAsync(x => x.StaffId == Ut.PhuongHt);
        E.Actual($"Qualification = {s.Qualification}, GraduationYear = {s.GraduationYear}");
        Assert.Equal("Bachelor", s.Qualification);
        Assert.Equal((short)2005, s.GraduationYear);
    }

    [UtFact("UTC038", A, "Bằng cấp \"PhD\" → 400")]
    public Task UTC038() => Fails(Request(qualification: "PhD"), "qualification \"PhD\"", "Bằng cấp chỉ gồm Cao đẳng, Đại học, Thạc sĩ, Tiến sĩ.");

    [UtFact("UTC039", A, "Email trùng cán bộ khác → 400")]
    public Task UTC039() => Fails(Request(email: "kien241004@gmail.com"), "e-mail \"kien241004@gmail.com\" (used by kientdcb100005)",
        "Email này đã được cán bộ khác dùng. Mỗi cán bộ dùng một email riêng.");

    [UtFact("UTC040", N, "Giữ nguyên email của chính mình → cập nhật được")]
    public Task UTC040() => Updates(Request(email: "phuonght01@msms-demo.vn"), "e-mail \"phuonght01@msms-demo.vn\" (own current e-mail)");
}

[Trait("Module", "PPL")]
[Trait("Function", "StaffService.SetActiveAsync")]
public class F04_StaffService_SetActiveAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(UtEnv.Nov23);

    private async Task<bool> ActiveAsync(UtEnv env, int id)
    {
        await using var db = env.NewDb();
        return (await db.StaffProfile.FirstAsync(s => s.StaffId == id)).IsActive;
    }

    private async Task Sets(UtEnv env, int id, bool isActive)
    {
        await E.SucceedsAsync(() => env.Get<StaffService>().SetActiveAsync(id, isActive));
        var now = await ActiveAsync(env, id);
        E.Actual("IsActive", now);
        Assert.Equal(isActive, now);
    }

    private async Task Fails(UtEnv env, int id, string expected, int status = 400) =>
        await E.ThrowsAsync(status, expected, () => env.Get<StaffService>().SetActiveAsync(id, false));

    [UtFact("UTC041", N, "Cán bộ không có trách nhiệm, không có tiết → ngừng hoạt động")]
    public async Task UTC041()
    {
        E.Case(Ppl.Admin + " / tuannmcb100018 (Ngô Minh Tuấn): no responsibility, no Scheduled lesson not ended (test data)",
            "staffId = 18, isActive = false", "IsActive = false");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await env.ArrangeAsync(async db =>
        {
            db.DepartmentHead.Remove(await db.DepartmentHead.FirstAsync(x => x.Id == Ut.HeadTuanKhtn));
            db.ClearLessons(Ut.Tuan, Today, Ut.YearEnd);   // (test data): không còn tiết Đã xếp lịch chưa kết thúc
        });
        await Sets(env, Ut.Tuan, false);
    }

    [UtFact("UTC042", N, "Cán bộ đang ngừng → kích hoạt lại")]
    public async Task UTC042()
    {
        E.Case(Ppl.Admin + " / tuannmcb100018 (Ngô Minh Tuấn) profile inactive", "staffId = 18, isActive = true", "IsActive = true");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await env.ArrangeAsync(async db => (await db.StaffProfile.FirstAsync(s => s.StaffId == Ut.Tuan)).IsActive = false);
        await Sets(env, Ut.Tuan, true);
    }

    [UtFact("UTC043", B, "Đang hoạt động, đặt hoạt động → không đổi, không lỗi")]
    public async Task UTC043()
    {
        E.Case(Ppl.Admin + " / phuonghtcb100025 (Hồ Thanh Phương) active", "staffId = 25, isActive = true", "No change, no error");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Sets(env, Ut.PhuongHt, true);
    }

    [UtFact("UTC044", A, "Đang là tổ trưởng và chủ nhiệm → 400")]
    public async Task UTC044()
    {
        E.Case(Ppl.Admin + " / kientdcb100005 (Trần Đức Kiên) is homeroom teacher of 6A1 and (test data) also head of Tổ Toán – Tin",
            "staffId = 5, isActive = false", "400 \"Cán bộ đang giữ: tổ trưởng, chủ nhiệm. Chuyển giao hoặc kết thúc...\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await env.ArrangeAsync(db => db.DepartmentHead.Add(new DepartmentHead
        {
            DepartmentId = Ut.DeptToanTin, StaffId = Ut.Kien, StartDate = Ut.YearStart, CreatedAt = UtArrange.Created,
        }));
        await Fails(env, Ut.Kien, "Cán bộ đang giữ: tổ trưởng, chủ nhiệm. Chuyển giao hoặc kết thúc...");
    }

    [UtFact("UTC045", A, "Đang phụ trách phân hiệu → 400")]
    public async Task UTC045()
    {
        E.Case(Ppl.Admin + " / landtcb100003 (Đinh Thùy Lan) leads campus PH1", "staffId = 3, isActive = false",
            "400 \"Cán bộ đang giữ: phụ trách phân hiệu...\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, Ut.Lan, "Cán bộ đang giữ: phụ trách phân hiệu...");
    }

    [UtFact("UTC046", A, "Còn tiết Đã xếp lịch chưa kết thúc → 400")]
    public async Task UTC046()
    {
        E.Case(Ppl.Admin + " / trangptcb100019 (Phạm Thùy Trang) has Scheduled lessons not ended", "staffId = 19, isActive = false",
            "400 \"Cán bộ còn ... tiết Đã xếp lịch chưa kết thúc...\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await env.ArrangeAsync(db =>
        {
            db.Lesson(Ut.C8A1, Ut.Khtn, Ut.TrangPt, Today.AddDays(1), Ut.Morning(1));
            db.Lesson(Ut.C8A1, Ut.Khtn, Ut.TrangPt, Today.AddDays(2), Ut.Morning(1));
        });
        await Fails(env, Ut.TrangPt, "Cán bộ còn ... tiết Đã xếp lịch chưa kết thúc...");
    }

    [UtFact("UTC047", A, "Cán bộ không tồn tại → 404")]
    public async Task UTC047()
    {
        E.Case(Ppl.Admin, "staffId = 999999, isActive = false", "404 \"Không tìm thấy hồ sơ cán bộ.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, 999999, "Không tìm thấy hồ sơ cán bộ.", 404);
    }
}

[Trait("Module", "PPL")]
[Trait("Function", "StudentService.CreateAsync")]
public class F05_StudentService_CreateAsync(ITestOutputHelper output) : UtTest(output)
{
    private static StudentRequest Request(string name = "Nguyễn Văn An", DateOnly? dob = null, string nationalId = "001214012345",
        string gender = "Nam", string? phone = null, int? classId = null, byte? grade = 6, int? campus = Ut.PH1) =>
        new(name, dob ?? new DateOnly(2014, 3, 1), nationalId, gender, phone, null, null, classId, classId is null ? grade : null, classId is null ? campus : null);

    private async Task Creates(StudentRequest r, string input)
    {
        E.Case(Ppl.Office + Ppl.Sql, $"request = {input}, classId = null, pendingGradeLevel = 6, pendingCampusId = PH1",
            "New HS code, Status = Studying, AdmissionDate = today; on the waiting list of grade 6, PH1");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Hoa, sql: true);
        var dto = await E.ReturnsAsync(() => env.Get<StudentService>().CreateAsync(r));
        Assert.StartsWith("HS", dto.PersonCode);
        Assert.Equal("Studying", dto.Status);
        await using var db = env.NewDb();
        var profile = await db.StudentProfile.FirstAsync(s => s.StudentId == dto.StudentId);
        Assert.Equal(env.Clock.Today, profile.AdmissionDate);
    }

    private async Task Fails(StudentRequest r, string input, string expected, string pre = Ppl.Office, int caller = Ut.Hoa, int status = 400)
    {
        E.Case(pre, $"request = {input}", $"{status} \"{expected}\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, caller);
        await E.ThrowsAsync(status, expected, () => env.Get<StudentService>().CreateAsync(r));
    }

    [UtSqlFact("UTC048", N, "Hồ sơ hợp lệ, chọn lớp 6A1 → mã HS mới, Đang học, ghi danh 6A1 từ hôm nay")]
    public async Task UTC048()
    {
        E.Case(Ppl.Office + Ppl.Sql, "request = fullName \"Nguyễn Văn An\", born 01/03/2014, nationalId \"001214012345\", gender \"Nam\", classId = 6A1",
            "New HS code, Status = Studying, AdmissionDate = today; enrolled in 6A1 from today");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Hoa, sql: true);
        var dto = await E.ReturnsAsync(() => env.Get<StudentService>().CreateAsync(Request(classId: Ut.C6A1)));
        Assert.StartsWith("HS", dto.PersonCode);
        await using var db = env.NewDb();
        var e = await db.Enrollment.SingleAsync(x => x.StudentId == dto.StudentId);
        E.Actual($"Enrollment class = {e.ClassId}, StartDate = {e.StartDate}, EndDate = {e.EndDate?.ToString() ?? "null"}");
        Assert.Equal(Ut.C6A1, e.ClassId);
        Assert.Equal(env.Clock.Today, e.StartDate);
    }

    [UtSqlFact("UTC049", B, "Đúng 5 tuổi (23/11/2021) → tạo")]
    public Task UTC049() => Creates(Request(dob: new DateOnly(2021, 11, 23)), "born 23/11/2021 (exactly 5)");

    [UtFact("UTC050", B, "4 tuổi (24/11/2021) → 400")]
    public Task UTC050() => Fails(Request(dob: new DateOnly(2021, 11, 24)), "born 24/11/2021 (4 years old)", "Học sinh phải từ 5 đến 25 tuổi tính đến hôm nay...");

    [UtFact("UTC051", B, "26 tuổi (23/11/2000) → 400")]
    public Task UTC051() => Fails(Request(dob: new DateOnly(2000, 11, 23)), "born 23/11/2000 (26 years old)", "Học sinh phải từ 5 đến 25 tuổi tính đến hôm nay...");

    [UtFact("UTC052", A, "Họ tên trống → 400")]
    public Task UTC052() => Fails(Request(name: "  "), "name blank", "Họ và tên không được để trống...");

    [UtFact("UTC053", A, "Số định danh 11 chữ số → 400")]
    public Task UTC053() => Fails(Request(nationalId: "00121401234"), "national ID 11 digits", "Số định danh cá nhân phải gồm đúng 12 chữ số.");

    [UtFact("UTC054", A, "Số định danh của datmxhs100067 → 400")]
    public async Task UTC054()
    {
        await using var probe = await Ppl.EnvAsync(UtEnv.Nov23);
        await using var db = probe.NewDb();
        var linhId = (await db.Person.FirstAsync(p => p.PersonId == Ut.Dat)).NationalId!;
        await Fails(Request(nationalId: linhId), $"nationalId of datmxhs100067 ({linhId})",
            "Số định danh ... đã thuộc hồ sơ ... Mở hồ sơ đó để sửa thay vì tạo mới.",
            Ppl.Admin + " / The national ID already belongs to datmxhs100067");
    }

    [UtFact("UTC055", A, "Giới tính X → 400")]
    public Task UTC055() => Fails(Request(gender: "X"), "gender \"X\"", "Giới tính chỉ gồm Nam, Nữ hoặc Khác.");

    [UtFact("UTC056", A, "SĐT sai đầu số → 400")]
    public Task UTC056() => Fails(Request(phone: "0123456789"), "phone \"0123456789\" (wrong prefix)",
        "Số điện thoại di động phải gồm đúng 10 chữ số, đầu số 03, 05, 07, 08 hoặc 09.");

    [UtFact("UTC057", A, "Không chọn lớp, không chọn khối → 400")]
    public Task UTC057() => Fails(Request(grade: null), "classId = null, pendingGradeLevel = null, pendingCampusId = PH1",
        "Chưa chọn lớp thì phải chọn khối (6–9) để vào danh sách chờ xếp lớp.");

    [UtFact("UTC058", B, "Khối chờ xếp lớp = 10 → 400")]
    public Task UTC058() => Fails(Request(grade: 10), "classId = null, pendingGradeLevel = 10, pendingCampusId = PH1",
        "Chưa chọn lớp thì phải chọn khối (6–9) để vào danh sách chờ xếp lớp.");

    [UtFact("UTC059", A, "Không chọn lớp, không chọn phân hiệu → 400")]
    public Task UTC059() => Fails(Request(campus: null), "classId = null, pendingGradeLevel = 6, pendingCampusId = null",
        "Chưa chọn lớp thì phải chọn phân hiệu sẽ xếp lớp.");

    [UtFact("UTC060", A, "Lớp không tồn tại → 400")]
    public Task UTC060() => Fails(Request(classId: 999), "classId = 999 (not existing)", "Không tìm thấy lớp. Chọn lại lớp từ danh sách.");

    [UtFact("UTC061", A, "Hiệu phó PH2 tạo học sinh vào lớp 6A1 (PH1) → 403")]
    public Task UTC061() => Fails(Request(classId: Ut.C6A1), "classId = 6A1 (campus PH1)",
        "Chỉ hiệu phó đang phụ trách phân hiệu này (hoặc hiệu trưởng, nhân viên hành chính) mới thao tác được hồ sơ học sinh của phân hiệu.",
        "Caller = quangbccb100004 (Bùi Công Quang, Vice Principal leading PH2 only)", Ut.Quang, 403);

    [UtSqlFact("UTC062", N, "Hiệu phó PH1 tạo học sinh vào danh sách chờ khối 7 của PH1 → tạo")]
    public async Task UTC062()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan, Vice Principal leading PH1)" + Ppl.Sql,
            "request = fullName \"Nguyễn Văn An\", classId = null, pendingGradeLevel = 7, pendingCampusId = PH1",
            "New HS code, Status = Studying; PendingGradeLevel = 7, PendingCampusId = PH1, no enrollment");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Lan, sql: true);
        var dto = await E.ReturnsAsync(() => env.Get<StudentService>().CreateAsync(Request(grade: 7)));
        await using var db = env.NewDb();
        var p = await db.StudentProfile.FirstAsync(x => x.StudentId == dto.StudentId);
        var enrolled = await db.Enrollment.AnyAsync(x => x.StudentId == dto.StudentId);
        E.Actual($"PendingGradeLevel = {p.PendingGradeLevel}, PendingCampusId = {p.PendingCampusId}, enrolled = {enrolled}");
        Assert.Equal((byte)7, p.PendingGradeLevel);
        Assert.Equal(Ut.PH1, p.PendingCampusId);
        Assert.False(enrolled);
    }

    [UtFact("UTC063", A, "School Admin tạo hồ sơ học sinh vào lớp → 403 (BR-02: không xếp lớp học sinh)")]
    public Task UTC063() => Fails(Request(classId: Ut.C6A1), "classId = 6A1 (campus PH1)",
        "Chỉ hiệu phó đang phụ trách phân hiệu này (hoặc hiệu trưởng, nhân viên hành chính) mới thao tác được hồ sơ học sinh của phân hiệu.",
        Ppl.Admin, Ut.Admin, 403);

    // Bổ sung 13/12/2026: ghi chú tối đa 255 ký tự như cột Note (PPL-02, commit f8c6a65).
    [UtSqlFact("UTC105", B, "Ghi chú đúng 255 ký tự → tạo hồ sơ")]
    public Task UTC105() => Creates(Request() with { Note = new string('x', 255) },
        "fullName \"Nguyễn Văn An\", born 01/03/2014, nationalId \"001214012345\", gender \"Nam\", note = \"x\" × 255");

    [UtFact("UTC106", B, "Ghi chú 256 ký tự → 400")]
    public Task UTC106() => Fails(Request() with { Note = new string('x', 256) },
        "fullName \"Nguyễn Văn An\", born 01/03/2014, nationalId \"001214012345\", note = \"x\" × 256, pendingGradeLevel = 6, pendingCampusId = PH1",
        "Ghi chú tối đa 255 ký tự. Rút gọn rồi lưu lại.");
}

[Trait("Module", "PPL")]
[Trait("Function", "StudentService.LeaveAsync")]
public class F06_StudentService_LeaveAsync(ITestOutputHelper output) : UtTest(output)
{
    private static async Task Enroll9A1Async(UtEnv env) => await env.ArrangeAsync(db =>
    {
        foreach (var e in db.Enrollment.Where(e => e.StudentId == Ut.Thu).ToList()) e.ClassId = Ut.C9A1;   // Thu chuyển sang lớp 9A1 (test data)
    });

    private async Task Leaves(UtEnv env, int studentId, string reason, string status)
    {
        await E.SucceedsAsync(() => env.Get<StudentService>().LeaveAsync(new StudentLeaveRequest([studentId], reason)));
        await using var db = env.NewDb();
        var e = await db.Enrollment.Where(x => x.StudentId == studentId).OrderByDescending(x => x.EnrollmentId).FirstAsync();
        var p = await db.StudentProfile.FirstAsync(x => x.StudentId == studentId);
        var a = await db.Account.FirstAsync(x => x.PersonId == studentId);
        E.Actual($"Enrollment EndDate = {e.EndDate}; Status = {p.Status}; Account = {a.Status}");
        Assert.NotNull(e.EndDate);
        Assert.Equal(status, p.Status);
        Assert.Equal(AccountStatuses.Locked, a.Status);
    }

    private async Task Fails(UtEnv env, List<int> ids, string reason, string expected) =>
        await E.ThrowsAsync(400, expected, () => env.Get<StudentService>().LeaveAsync(new StudentLeaveRequest(ids, reason)));

    [UtFact("UTC064", N, "Chuyển trường → đóng ghi danh, Transferred, khóa tài khoản")]
    public async Task UTC064()
    {
        E.Case(Ppl.Office + " / quanmxhs100054 (Mai Xuân Quân) (7A1) studying, open enrollment", "studentIds = [54], reason = SchoolTransfer",
            "Enrollment closed, Status = Transferred; Student account Locked in the same transaction");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Hoa);
        await Leaves(env, Ut.Quan, EnrollmentCloseReasons.SchoolTransfer, "Transferred");
    }

    [UtFact("UTC065", N, "Học sinh khối 9 tốt nghiệp → đóng ghi danh, Graduated, khóa tài khoản")]
    public async Task UTC065()
    {
        E.Case(Ppl.Office + " / Test data: thutths100056 (Trịnh Thị Thu) studying in class 9A1 (grade 9)", "studentIds = [56], reason = Graduated",
            "Enrollment closed, Status = Graduated; Student account Locked in the same transaction");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Hoa);
        await Enroll9A1Async(env);
        await Leaves(env, Ut.Thu, EnrollmentCloseReasons.Graduated, "Graduated");
    }

    [UtFact("UTC066", A, "Lý do Other → 400")]
    public async Task UTC066()
    {
        E.Case(Ppl.Office, "studentIds = [54], reason = Other", "400 \"Lý do chỉ gồm chuyển trường hoặc tốt nghiệp.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Hoa);
        await Fails(env, [Ut.Quan], "Other", "Lý do chỉ gồm chuyển trường hoặc tốt nghiệp.");
    }

    [UtFact("UTC067", B, "Danh sách rỗng → 400")]
    public async Task UTC067()
    {
        E.Case(Ppl.Office, "studentIds = [] (empty), reason = SchoolTransfer", "400 \"Chọn ít nhất một học sinh.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Hoa);
        await Fails(env, [], EnrollmentCloseReasons.SchoolTransfer, "Chọn ít nhất một học sinh.");
    }

    [UtFact("UTC068", A, "Học sinh khối 6 tốt nghiệp → 400")]
    public async Task UTC068()
    {
        E.Case(Ppl.Office + " / thangtvhs100034 (Trần Văn Thắng) (6A1, grade 6) studying", "studentIds = [34], reason = Graduated",
            "400 \"... chưa phải khối cuối cấp nên không cho tốt nghiệp được.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Hoa);
        await Fails(env, [Ut.Thang], EnrollmentCloseReasons.Graduated, "... chưa phải khối cuối cấp nên không cho tốt nghiệp được.");
    }

    [UtFact("UTC069", A, "Học sinh đã chuyển trường → 400")]
    public async Task UTC069()
    {
        E.Case(Ppl.Office + " / hieunqhs100038 (Ngô Quang Hiếu) already transferred (test data)", "studentIds = [38], reason = SchoolTransfer",
            "400 \"...: không còn học hoặc chưa thuộc lớp nào. Tải lại danh sách rồi chọn lại.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Hoa);
        await env.ArrangeAsync(async db =>
        {
            var e = await db.Enrollment.FirstAsync(x => x.StudentId == Ut.Hieu);
            e.EndDate = new DateOnly(2026, 11, 1);
            e.Reason = EnrollmentCloseReasons.SchoolTransfer;
            (await db.StudentProfile.FirstAsync(x => x.StudentId == Ut.Hieu)).Status = "Transferred";
        });
        await Fails(env, [Ut.Hieu], EnrollmentCloseReasons.SchoolTransfer, "...: không còn học hoặc chưa thuộc lớp nào. Tải lại danh sách rồi chọn lại.");
    }

    [UtFact("UTC070", A, "Hiệu phó PH2 cho học sinh 7A1 (PH1) chuyển trường → 403")]
    public async Task UTC070()
    {
        E.Case("Caller = quangbccb100004 (Bùi Công Quang, Vice Principal leading PH2 only) / quanmxhs100054 (Mai Xuân Quân) studying in 7A1 (PH1)",
            "studentIds = [54], reason = SchoolTransfer",
            "403 \"Chỉ hiệu phó đang phụ trách phân hiệu này (hoặc hiệu trưởng, nhân viên hành chính) mới thao tác được hồ sơ học sinh của phân hiệu.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Quang);
        await E.ThrowsAsync(403, "Chỉ hiệu phó đang phụ trách phân hiệu này (hoặc hiệu trưởng, nhân viên hành chính) mới thao tác được hồ sơ học sinh của phân hiệu.",
            () => env.Get<StudentService>().LeaveAsync(new StudentLeaveRequest([Ut.Quan], EnrollmentCloseReasons.SchoolTransfer)));
    }

    [UtFact("UTC071", N, "Hiệu phó PH1 cho học sinh 7A1 chuyển trường → Transferred")]
    public async Task UTC071()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan, Vice Principal leading PH1) / quanmxhs100054 (Mai Xuân Quân) studying in 7A1 (PH1)",
            "studentIds = [54], reason = SchoolTransfer", "Enrollment closed, Status = Transferred; Student account Locked");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Lan);
        await Leaves(env, Ut.Quan, EnrollmentCloseReasons.SchoolTransfer, "Transferred");
    }

    [UtFact("UTC072", A, "Một em khối 9, một em khối 6 tốt nghiệp → 400, không em nào bị đổi")]
    public async Task UTC072()
    {
        E.Case(Ppl.Office + " / Test data: thutths100056 in 9A1 (grade 9) and thangtvhs100034 in 6A1 (grade 6)", "studentIds = [56, 34], reason = Graduated",
            "Nothing changed for the valid student (all or nothing); 400 \"... chưa phải khối cuối cấp nên không cho tốt nghiệp được.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Hoa);
        await Enroll9A1Async(env);
        await Fails(env, [Ut.Thu, Ut.Thang], EnrollmentCloseReasons.Graduated, "... chưa phải khối cuối cấp nên không cho tốt nghiệp được.");
        await using var db = env.NewDb();
        var ngoc = await db.StudentProfile.FirstAsync(x => x.StudentId == Ut.Thu);
        var open = await db.Enrollment.AnyAsync(x => x.StudentId == Ut.Thu && x.EndDate == null);
        E.Actual($"thutths100056 Status = {ngoc.Status}; enrollment still open = {open}");
        Assert.Equal("Studying", ngoc.Status);
        Assert.True(open);
    }

    [UtFact("UTC073", A, "School Admin cho học sinh chuyển trường → 403 (BR-02)")]
    public async Task UTC073()
    {
        E.Case(Ppl.Admin + " / quanmxhs100054 (Mai Xuân Quân) studying in 7A1 (PH1)", "studentIds = [54], reason = SchoolTransfer",
            "403 \"Chỉ hiệu phó đang phụ trách phân hiệu này (hoặc hiệu trưởng, nhân viên hành chính) mới thao tác được hồ sơ học sinh của phân hiệu.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Admin);
        await E.ThrowsAsync(403, "Chỉ hiệu phó đang phụ trách phân hiệu này (hoặc hiệu trưởng, nhân viên hành chính) mới thao tác được hồ sơ học sinh của phân hiệu.",
            () => env.Get<StudentService>().LeaveAsync(new StudentLeaveRequest([Ut.Quan], EnrollmentCloseReasons.SchoolTransfer)));
    }
}

[Trait("Module", "PPL")]
[Trait("Function", "GuardianService.UpdateAsync")]
public class F07_GuardianService_UpdateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = Ppl.Admin + " / oanhtnph100035 (Trần Ngọc Oanh) (phone 0889821046), quangmmph100068 (Mai Minh Quang) (phone 0938178057)";

    private static GuardianRequest Request(string? phone = "0889821046", string email = "oanh.tn@example.com", string gender = "Nữ") =>
        new("Trần Ngọc Oanh", phone, email, null, gender);

    private async Task<GuardianDto> Updates(GuardianRequest r, string input)
    {
        E.Case(Pre, $"parentId = 35 (oanhtnph100035) / request = {input}", "Profile updated, returns GuardianDto");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        var dto = await E.ReturnsAsync(() => env.Get<GuardianService>().UpdateAsync(Ut.Oanh, r));
        Assert.Equal(r.Email, dto.Email);
        return dto;
    }

    private async Task Fails(GuardianRequest r, string input, string expected, int id = Ut.Oanh, int status = 400)
    {
        E.Case(Pre, $"parentId = {id} / request = {input}", $"{status} \"{expected}\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await E.ThrowsAsync(status, expected, () => env.Get<GuardianService>().UpdateAsync(id, r));
    }

    [UtFact("UTC074", N, "Cập nhật hợp lệ → trả GuardianDto")]
    public Task UTC074() => Updates(Request(), "fullName \"Trần Ngọc Oanh\", email \"oanh.tn@example.com\", phone \"0889821046\"");

    [UtFact("UTC075", B, "SĐT \"+84 889 821 046\" → chuẩn hóa 0889821046")]
    public async Task UTC075()
    {
        var dto = await Updates(Request(phone: "+84 889 821 046"), "phone \"+84 889 821 046\"");
        Assert.Equal("0889821046", dto.PhoneNumber);
    }

    [UtFact("UTC076", A, "Id là học sinh → 404")]
    public Task UTC076() => Fails(Request(), "fullName \"Trần Ngọc Oanh\" (parentId = 34, thangtvhs100034, a student)", "Không tìm thấy hồ sơ phụ huynh.", Ut.Thang, 404);

    [UtFact("UTC077", A, "SĐT trống → 400")]
    public Task UTC077() => Fails(Request(phone: ""), "phone empty", "Số điện thoại không được để trống. Đây là khóa nhận diện phụ huynh.");

    [UtFact("UTC078", A, "SĐT 12345 → 400")]
    public Task UTC078() => Fails(Request(phone: "12345"), "phone \"12345\"", "Số điện thoại di động phải gồm đúng 10 chữ số...");

    [UtFact("UTC079", A, "SĐT của phụ huynh khác → 400")]
    public Task UTC079() => Fails(Request(phone: "0938178057"), "phone \"0938178057\" (of quangmmph100068)",
        "Số điện thoại ... đã thuộc phụ huynh ... Dùng hồ sơ đó thay vì tạo mới.");

    [UtFact("UTC080", A, "Email \"a@b\" → 400")]
    public Task UTC080() => Fails(Request(email: "a@b"), "e-mail \"a@b\"", "Email chưa đúng định dạng...");

    [UtFact("UTC081", A, "Giới tính X → 400")]
    public Task UTC081() => Fails(Request(gender: "X"), "gender \"X\"", "Giới tính chỉ gồm Nam, Nữ hoặc Khác.");

    // BR-02: hiệu phó chỉ sửa phụ huynh có con thuộc phân hiệu mình phụ trách.
    private const string ScopePre = " / oanhtnph100035 (Trần Ngọc Oanh) has one child, thangtvhs100034, studying in 6A1 (PH1); quangmmph100068 has phone 0938178057";

    private async Task OutOfScope(GuardianRequest r, string input)
    {
        const string expected = "Không tìm thấy hồ sơ phụ huynh.";
        E.Case("Caller = quangbccb100004 (Bùi Công Quang, Vice Principal leading PH2 only)" + ScopePre, $"parentId = 35 (oanhtnph100035) / request = {input}", $"404 \"{expected}\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Quang);
        await E.ThrowsAsync(404, expected, () => env.Get<GuardianService>().UpdateAsync(Ut.Oanh, r));
        await using var db = env.NewDb();
        var saved = await db.Person.SingleAsync(p => p.PersonId == Ut.Oanh);
        Assert.NotEqual("oanh.tn@example.com", saved.Email);
        Assert.Equal("0889821046", saved.PhoneNumber);
    }

    [UtFact("UTC102", N, "Hiệu phó PH1 sửa phụ huynh có con học PH1 → lưu")]
    public async Task UTC102()
    {
        E.Case("Caller = landtcb100003 (Đinh Thùy Lan, Vice Principal leading PH1)" + ScopePre, "parentId = 35 (oanhtnph100035) / request = email \"oanh.tn@example.com\"",
            "Profile updated, returns GuardianDto");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23, Ut.Lan);
        var dto = await E.ReturnsAsync(() => env.Get<GuardianService>().UpdateAsync(Ut.Oanh, Request()));
        Assert.Equal("oanh.tn@example.com", dto.Email);
    }

    [UtFact("UTC103", A, "Hiệu phó PH2 sửa phụ huynh chỉ có con học PH1 → 404, không đổi dữ liệu")]
    public Task UTC103() => OutOfScope(Request(), "email \"oanh.tn@example.com\"");

    [UtFact("UTC104", A, "Hiệu phó PH2 gửi SĐT trùng phụ huynh khác → vẫn 404, không lộ SĐT đã tồn tại")]
    public Task UTC104() => OutOfScope(Request(phone: "0938178057"), "phone \"0938178057\" (of quangmmph100068)");
}

[Trait("Module", "PPL")]
[Trait("Function", "ResponsibilityService.AssignAsync")]
public class F08_ResponsibilityService_AssignAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(UtEnv.Nov23);

    private static string Input(string kind, string target, string staff, string start) =>
        $"kind / target = {kind} / {target}, staff = {staff}, startDate = {start}";

    private async Task Fails(UtEnv env, ResponsibilityAssignRequest r, string expected) =>
        await E.ThrowsAsync(400, expected, () => env.Get<ResponsibilityService>().AssignAsync(r));

    [UtFact("UTC082", N, "Lớp mới 7A9 chưa có chủ nhiệm → gán, kết thúc ngày cuối năm học, ghi Audit")]
    public async Task UTC082()
    {
        E.Case(Ppl.Admin + " / New class 7A9 without homeroom teacher", Input("homeroom", "7A9", "7 (tuannmcb100018)", "today"),
            "New HomeroomAssignment (tuannmcb100018, start today, EndDate = 31/05/2027); Audit Log \"Gán trách nhiệm\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        Class c = null!;
        await env.ArrangeAsync(db => c = db.NewClass("7A9", 7));
        await E.SucceedsAsync(() => env.Get<ResponsibilityService>()
            .AssignAsync(new ResponsibilityAssignRequest(ResponsibilityKinds.Homeroom, c.ClassId, Ut.Tuan, Today)));
        await using var db = env.NewDb();
        var h = await db.HomeroomAssignment.SingleAsync(x => x.ClassId == c.ClassId);
        var audit = await Ppl.AuditCountAsync(env, AuditActions.AssignResponsibility);
        E.Actual($"Homeroom: staff {h.StaffId}, start {h.StartDate}, end {h.EndDate}; Audit \"Gán trách nhiệm\" = {audit}");
        Assert.Equal(Ut.Tuan, h.StaffId);
        Assert.Equal(Today, h.StartDate);
        Assert.Equal(Ut.YearEnd, h.EndDate);
        Assert.Equal(1, audit);
    }

    [UtFact("UTC083", N, "Thay chủ nhiệm 6A1 → người cũ kết thúc hôm nay, người mới đến 31/05/2027, ghi Audit")]
    public async Task UTC083()
    {
        E.Case(Ppl.Admin + " / 6A1 homeroom teacher = kientdcb100005 (Trần Đức Kiên)", Input("homeroom", "6A1", "8 (trangptcb100019)", "today"),
            "Old record ends today with EndedAt, new record for trangptcb100019 with EndDate = 31/05/2027; Audit Log \"Thay người đảm nhiệm\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await E.SucceedsAsync(() => env.Get<ResponsibilityService>()
            .AssignAsync(new ResponsibilityAssignRequest(ResponsibilityKinds.Homeroom, Ut.C6A1, Ut.TrangPt, Today)));
        await using var db = env.NewDb();
        var old = await db.HomeroomAssignment.FirstAsync(x => x.Id == Ut.HomeroomKien6A1);
        var created = await db.HomeroomAssignment.SingleAsync(x => x.ClassId == Ut.C6A1 && x.StaffId == Ut.TrangPt);
        var audit = await Ppl.AuditCountAsync(env, AuditActions.ReplaceResponsibility);
        E.Actual($"Old: end {old.EndDate}, EndedAt {old.EndedAt}; new: end {created.EndDate}; Audit \"Thay người đảm nhiệm\" = {audit}");
        Assert.Equal(Today, old.EndDate);
        Assert.NotNull(old.EndedAt);
        Assert.Equal(Ut.YearEnd, created.EndDate);
        Assert.Equal(1, audit);
    }

    [UtFact("UTC084", B, "Ngày hiệu lực hôm qua → 400")]
    public async Task UTC084()
    {
        E.Case(Ppl.Admin, Input("homeroom", "8A1", "9 (phuonghtcb100025)", "yesterday"), "400 \"Ngày hiệu lực không được trước hôm nay...\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new(ResponsibilityKinds.Homeroom, Ut.C8A1, Ut.PhuongHt, Today.AddDays(-1)), "Ngày hiệu lực không được trước hôm nay...");
    }

    [UtFact("UTC085", A, "Cán bộ không tồn tại → 400")]
    public async Task UTC085()
    {
        E.Case(Ppl.Admin, Input("homeroom", "8A1", "999999", "today"), "400 \"Chọn cán bộ để gán.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new(ResponsibilityKinds.Homeroom, Ut.C8A1, 999999, Today), "Chọn cán bộ để gán.");
    }

    [UtFact("UTC086", A, "Cán bộ đã ngừng hoạt động → 400")]
    public async Task UTC086()
    {
        E.Case(Ppl.Admin + " / phuonghtcb100025 (Hồ Thanh Phương) profile inactive", Input("homeroom", "8A1", "9 (phuonghtcb100025)", "today"),
            "400 \"Cán bộ đã ngừng hoạt động. Chọn người khác.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await env.ArrangeAsync(async db => (await db.StaffProfile.FirstAsync(s => s.StaffId == Ut.PhuongHt)).IsActive = false);
        await Fails(env, new(ResponsibilityKinds.Homeroom, Ut.C8A1, Ut.PhuongHt, Today), "Cán bộ đã ngừng hoạt động. Chọn người khác.");
    }

    [UtFact("UTC087", A, "Gán phụ trách phân hiệu cho tài khoản Teacher → 400")]
    public async Task UTC087()
    {
        E.Case(Ppl.Admin, Input("campus", "PH1", "7 (tuannmcb100018, Teacher account)", "today"), "400 \"... chưa có tài khoản loại Hiệu phó...\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new(ResponsibilityKinds.Campus, Ut.PH1, Ut.Tuan, Today), "... chưa có tài khoản loại Hiệu phó...");
    }

    [UtFact("UTC088", A, "Tài khoản cán bộ đang bị khóa → 400")]
    public async Task UTC088()
    {
        E.Case(Ppl.Admin + " / Account trangptcb100019 Locked for the test", Input("homeroom", "8A1", "8 (trangptcb100019, account Locked)", "today"),
            "400 \"Tài khoản của ... đang bị khóa. Mở khóa trước khi gán.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await env.ArrangeAsync(async db => (await db.Account.FirstAsync(a => a.AccountId == Ut.TrangPt)).Status = AccountStatuses.Locked);
        await Fails(env, new(ResponsibilityKinds.Homeroom, Ut.C8A1, Ut.TrangPt, Today), "Tài khoản của ... đang bị khóa. Mở khóa trước khi gán.");
    }

    [UtFact("UTC089", A, "Gán lại cho người đang chủ nhiệm → 400")]
    public async Task UTC089()
    {
        E.Case(Ppl.Admin + " / 8A1 homeroom teacher = hanhhbcb100023 (Hồ Bích Hạnh)", Input("homeroom", "8A1", "5 (hanhhbcb100023, current holder)", "today"),
            "400 \"Người này đang đảm nhiệm sẵn. Chọn người khác để thay.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new(ResponsibilityKinds.Homeroom, Ut.C8A1, Ut.Hanh, Today), "Người này đang đảm nhiệm sẵn. Chọn người khác để thay.");
    }

    [UtFact("UTC090", A, "Giáo viên đã chủ nhiệm lớp khác trong năm → 400")]
    public async Task UTC090()
    {
        E.Case(Ppl.Admin + " / huyhacb100017 (Hoàng Anh Huy) already homeroom teacher of 7A1", Input("homeroom", "8A1", "6 (huyhacb100017)", "today"),
            "400 \"... Mỗi giáo viên chỉ chủ nhiệm một lớp trong một năm học...\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new(ResponsibilityKinds.Homeroom, Ut.C8A1, Ut.Huy, Today), "... Mỗi giáo viên chỉ chủ nhiệm một lớp trong một năm học...");
    }

    [UtFact("UTC091", B, "Thay người với ngày hiệu lực ngày mai → 400")]
    public async Task UTC091()
    {
        E.Case(Ppl.Admin + " / 8A1 homeroom teacher = hanhhbcb100023 (Hồ Bích Hạnh)", Input("homeroom", "8A1", "9 (phuonghtcb100025)", "tomorrow"),
            "400 \"Thay người có hiệu lực ngay hôm nay...\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new(ResponsibilityKinds.Homeroom, Ut.C8A1, Ut.PhuongHt, Today.AddDays(1)), "Thay người có hiệu lực ngay hôm nay...");
    }

    [UtFact("UTC092", A, "Loại trách nhiệm \"x\" → 400")]
    public async Task UTC092()
    {
        E.Case(Ppl.Admin, Input("\"x\"", "1", "9 (phuonghtcb100025)", "today"), "400 \"Loại trách nhiệm không hợp lệ.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new("x", 1, Ut.PhuongHt, Today), "Loại trách nhiệm không hợp lệ.");
    }
}

[Trait("Module", "PPL")]
[Trait("Function", "ResponsibilityService.EndAsync")]
public class F09_ResponsibilityService_EndAsync(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(UtEnv.Nov23);

    private async Task Fails(UtEnv env, ResponsibilityEndRequest r, string expected, int status = 400) =>
        await E.ThrowsAsync(status, expected, () => env.Get<ResponsibilityService>().EndAsync(r));

    [UtFact("UTC093", N, "Kết thúc chủ nhiệm 7A1 hôm nay → EndDate hôm nay, EndedAt có giá trị, ghi Audit")]
    public async Task UTC093()
    {
        E.Case(Ppl.Admin + " / Homeroom record of 7A1 (huyhacb100017, Hoàng Anh Huy) current", "kind = homeroom, record = homeroom 7A1 / huyhacb100017, endDate = today",
            "EndDate = today, EndedAt set (permission removed now); Audit Log \"Kết thúc trách nhiệm\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await E.SucceedsAsync(() => env.Get<ResponsibilityService>().EndAsync(new(ResponsibilityKinds.Homeroom, Ut.HomeroomHuy7A1, Today)));
        await using var db = env.NewDb();
        var h = await db.HomeroomAssignment.FirstAsync(x => x.Id == Ut.HomeroomHuy7A1);
        var audit = await Ppl.AuditCountAsync(env, AuditActions.EndResponsibility);
        E.Actual($"EndDate = {h.EndDate}; EndedAt = {h.EndedAt}; Audit \"Kết thúc trách nhiệm\" = {audit}");
        Assert.Equal(Today, h.EndDate);
        Assert.NotNull(h.EndedAt);
        Assert.Equal(1, audit);
    }

    [UtFact("UTC094", N, "Kết thúc chủ nhiệm 8A1 vào 03/12 → EndDate 03/12, EndedAt trống")]
    public async Task UTC094()
    {
        E.Case(Ppl.Admin + " / Homeroom record of 8A1 (hanhhbcb100023, Hồ Bích Hạnh) current", "kind = homeroom, record = homeroom 8A1 / hanhhbcb100023, endDate = 03/12 (future)",
            "EndDate = 03/12, EndedAt empty");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        var end = new DateOnly(2026, 12, 3);
        await E.SucceedsAsync(() => env.Get<ResponsibilityService>().EndAsync(new(ResponsibilityKinds.Homeroom, Ut.HomeroomHanh8A1, end)));
        await using var db = env.NewDb();
        var h = await db.HomeroomAssignment.FirstAsync(x => x.Id == Ut.HomeroomHanh8A1);
        E.Actual($"EndDate = {h.EndDate}; EndedAt = {h.EndedAt?.ToString() ?? "null"}");
        Assert.Equal(end, h.EndDate);
        Assert.Null(h.EndedAt);
    }

    [UtFact("UTC095", A, "Bản ghi không tồn tại → 404")]
    public async Task UTC095()
    {
        E.Case(Ppl.Admin, "kind = homeroom, record = 999999, endDate = today", "404 \"Không tìm thấy bản ghi trách nhiệm.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new(ResponsibilityKinds.Homeroom, 999999, Today), "Không tìm thấy bản ghi trách nhiệm.", 404);
    }

    [UtFact("UTC096", A, "Loại \"x\" → 400")]
    public async Task UTC096()
    {
        E.Case(Ppl.Admin, "kind = \"x\", record = homeroom 8A1 / hanhhbcb100023, endDate = today", "400 \"Loại trách nhiệm không hợp lệ.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new("x", Ut.HomeroomHanh8A1, Today), "Loại trách nhiệm không hợp lệ.");
    }

    [UtFact("UTC097", B, "Ngày kết thúc hôm qua → 400")]
    public async Task UTC097()
    {
        E.Case(Ppl.Admin + " / Department head record of Tổ Toán – Tin (kientdcb100005) current", "kind = department, record = Tổ Toán – Tin / kientdcb100005, endDate = yesterday",
            "400 \"Ngày kết thúc không được trước hôm nay...\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new(ResponsibilityKinds.Department, Ut.HeadKhoaToanTin, Today.AddDays(-1)), "Ngày kết thúc không được trước hôm nay...");
    }

    [UtFact("UTC098", A, "Bản ghi đã kết thúc 01/11 → 400")]
    public async Task UTC098()
    {
        E.Case(Ppl.Admin + " / Record ended on 01/11", "kind = homeroom, record = ended record, endDate = today", "400 \"Trách nhiệm này đã kết thúc từ trước.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        HomeroomAssignment ended = null!;
        await env.ArrangeAsync(db =>
        {
            ended = new HomeroomAssignment { Class = db.NewClass("8A1", 8), StaffId = Ut.PhuongHt, StartDate = Ut.YearStart,
                EndDate = new DateOnly(2026, 11, 1), EndedAt = new DateTime(2026, 11, 1, 10, 0, 0), CreatedAt = UtArrange.Created };
            db.HomeroomAssignment.Add(ended);
        });
        await Fails(env, new(ResponsibilityKinds.Homeroom, ended.Id, Today), "Trách nhiệm này đã kết thúc từ trước.");
    }

    [UtFact("UTC099", B, "Bản ghi bắt đầu 28/11, kết thúc 25/11 → 400")]
    public async Task UTC099()
    {
        E.Case(Ppl.Admin + " / Record starts 28/11 (future)", "kind = homeroom, record = future record, endDate = 25/11 (before start)",
            "400 \"Ngày kết thúc không được trước ngày bắt đầu (28/11/2026).\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        HomeroomAssignment future = null!;
        await env.ArrangeAsync(db =>
        {
            future = new HomeroomAssignment { Class = db.NewClass("8A1", 8), StaffId = Ut.PhuongHt, StartDate = new DateOnly(2026, 11, 28),
                EndDate = Ut.YearEnd, CreatedAt = UtArrange.Created };
            db.HomeroomAssignment.Add(future);
        });
        await Fails(env, new(ResponsibilityKinds.Homeroom, future.Id, new DateOnly(2026, 11, 25)), "Ngày kết thúc không được trước ngày bắt đầu (28/11/2026).");
    }

    [UtFact("UTC100", A, "Kết thúc phụ trách PH1 hôm nay khi chưa có người kế nhiệm → 400")]
    public async Task UTC100()
    {
        E.Case(Ppl.Admin + " / Campus lead record of PH1 (Phân Hiệu Chính_Lạc Sơn) (landtcb100003) current, no successor; PH1 has 5 active classes in the current year",
            "kind = campus, record = campus PH1 / landtcb100003, endDate = today",
            "400 \"Phân Hiệu Chính_Lạc Sơn còn 5 lớp hoạt động. Dùng Thay người để giao cho Hiệu phó khác, không kết thúc khi chưa có người nhận.\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        await Fails(env, new(ResponsibilityKinds.Campus, Ut.LeadLanPH1, Today),
            "Phân Hiệu Chính_Lạc Sơn còn 5 lớp hoạt động. Dùng Thay người để giao cho Hiệu phó khác, không kết thúc khi chưa có người nhận.");
    }

    [UtFact("UTC101", N, "Hẹn kết thúc phụ trách PH1 vào 05/12 → EndDate 05/12, EndedAt trống, ghi Audit")]
    public async Task UTC101()
    {
        E.Case(Ppl.Admin + " / Campus lead record of PH1 (Phân Hiệu Chính_Lạc Sơn) (landtcb100003) current, no successor; PH1 has 5 active classes",
            "kind = campus, record = campus PH1 / landtcb100003, endDate = 05/12 (future handover)",
            "EndDate = 05/12, EndedAt empty; Audit Log \"Kết thúc trách nhiệm\"");
        await using var env = await Ppl.EnvAsync(UtEnv.Nov23);
        var end = new DateOnly(2026, 12, 5);
        await E.SucceedsAsync(() => env.Get<ResponsibilityService>().EndAsync(new(ResponsibilityKinds.Campus, Ut.LeadLanPH1, end)));
        await using var db = env.NewDb();
        var l = await db.CampusLeadership.FirstAsync(x => x.Id == Ut.LeadLanPH1);
        var audit = await Ppl.AuditCountAsync(env, AuditActions.EndResponsibility);
        E.Actual($"EndDate = {l.EndDate}; EndedAt = {l.EndedAt?.ToString() ?? "null"}; Audit = {audit}");
        Assert.Equal(end, l.EndDate);
        Assert.Null(l.EndedAt);
        Assert.Equal(1, audit);
    }
}
