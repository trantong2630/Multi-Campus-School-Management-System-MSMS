using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;
using MSMS.Api.Modules.Sch.Services;
using MSMS.Tests.UnitTest.Infrastructure;
using Xunit.Abstractions;
using static MSMS.Tests.UnitTest.Infrastructure.UtType;

// Report-5.1 Unit Test, sheet SCH. Clock cố định 16/11/2026 09:00.
namespace MSMS.Tests.UnitTest.SCH;

[Trait("Module", "SCH")]
[Trait("Function", "SchoolCalendarRules.Classify")]
public class F01_SchoolCalendarRules_Classify(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Semesters: 05/09/2026–15/01/2027 and 18/01/2027–31/05/2027; holiday 20/11/2026";
    private static readonly (DateOnly, DateOnly)[] Semesters = [(new(2026, 9, 5), new(2027, 1, 15)), (new(2027, 1, 18), new(2027, 5, 31))];
    private static readonly HashSet<DateOnly> Holidays = [new(2026, 11, 20)];

    private void Check(int y, int m, int d, string label, SchoolDayStatus expected)
    {
        E.Case(Pre, $"date = {d:D2}/{m:D2}/{y} ({label})", $"Return: {expected}");
        var r = E.Returns(() => SchoolCalendarRules.Classify(new DateOnly(y, m, d), Semesters, Holidays));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC001", N, "Thứ Ba trong học kỳ → SchoolDay")]
    public void UTC001() => Check(2026, 11, 10, "Tuesday", SchoolDayStatus.SchoolDay);

    [UtFact("UTC002", A, "Chủ nhật → Sunday")]
    public void UTC002() => Check(2026, 11, 15, "Sunday", SchoolDayStatus.Sunday);

    [UtFact("UTC003", A, "Ngày nghỉ 20/11 → Holiday")]
    public void UTC003() => Check(2026, 11, 20, "holiday, Friday", SchoolDayStatus.Holiday);

    [UtFact("UTC004", A, "Giữa hai học kỳ → OutsideSemester")]
    public void UTC004() => Check(2027, 1, 16, "between semesters", SchoolDayStatus.OutsideSemester);

    [UtFact("UTC005", B, "Ngày đầu năm học → SchoolDay")]
    public void UTC005() => Check(2026, 9, 5, "first day", SchoolDayStatus.SchoolDay);

    [UtFact("UTC006", B, "Ngày cuối năm học → SchoolDay")]
    public void UTC006() => Check(2027, 5, 31, "last day", SchoolDayStatus.SchoolDay);

    [UtFact("UTC007", B, "Sau năm học → OutsideSemester")]
    public void UTC007() => Check(2027, 6, 1, "after year", SchoolDayStatus.OutsideSemester);
}

[Trait("Module", "SCH")]
[Trait("Function", "SemesterRules.LatestEnd")]
public class F02_SemesterRules_LatestEnd(ITestOutputHelper output) : UtTest(output)
{
    private void Check(int semesterNo, DateOnly yearEnd, DateOnly expected)
    {
        E.Case("N/A", $"semesterNo = {semesterNo}, yearEnd = {yearEnd:dd/MM/yyyy}", $"Return: {expected:dd/MM/yyyy}");
        var r = E.Returns(() => SemesterRules.LatestEnd(semesterNo, yearEnd));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC008", N, "Học kỳ 1 → 18/01")]
    public void UTC008() => Check(1, new(2027, 5, 31), new(2027, 1, 18));

    [UtFact("UTC009", N, "Học kỳ 2 → 31/05")]
    public void UTC009() => Check(2, new(2027, 5, 31), new(2027, 5, 31));

    [UtFact("UTC010", B, "Học kỳ 2, năm học kết thúc sớm hơn 31/05 → ngày kết thúc năm học")]
    public void UTC010() => Check(2, new(2027, 5, 20), new(2027, 5, 20));

    [UtFact("UTC011", B, "Học kỳ 1, năm học kết thúc sớm hơn 18/01 → ngày kết thúc năm học")]
    public void UTC011() => Check(1, new(2027, 1, 10), new(2027, 1, 10));
}

[Trait("Module", "SCH")]
[Trait("Function", "EnrollmentRules.Overlaps")]
public class F03_EnrollmentRules_Overlaps(ITestOutputHelper output) : UtTest(output)
{
    private static readonly DateOnly AStart = new(2026, 11, 1), AEnd = new(2026, 11, 5);

    private void Check(DateOnly bStart, DateOnly bEnd, string label, bool expected)
    {
        E.Case("Period A = 01/11 → 05/11", $"period B = {bStart:dd/MM} → {bEnd:dd/MM} ({label})", $"Return: {expected}");
        var r = E.Returns(() => EnrollmentRules.Overlaps(AStart, AEnd, bStart, bEnd));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC012", B, "B bắt đầu đúng ngày A kết thúc → chồng nhau")]
    public void UTC012() => Check(new(2026, 11, 5), new(2026, 11, 9), "touches end", true);

    [UtFact("UTC013", B, "B bắt đầu ngay ngày sau A → không chồng")]
    public void UTC013() => Check(new(2026, 11, 6), new(2026, 11, 9), "next day", false);

    [UtFact("UTC014", N, "B nằm trong A → chồng nhau")]
    public void UTC014() => Check(new(2026, 11, 2), new(2026, 11, 3), "inside A", true);

    [UtFact("UTC015", N, "B trùng hệt A → chồng nhau")]
    public void UTC015() => Check(new(2026, 11, 1), new(2026, 11, 5), "identical", true);

    [UtFact("UTC016", N, "B trước A → không chồng")]
    public void UTC016() => Check(new(2026, 10, 25), new(2026, 10, 31), "before A", false);

    [UtFact("UTC017", N, "B bao A → chồng nhau")]
    public void UTC017() => Check(new(2026, 10, 20), new(2026, 11, 30), "contains A", true);
}

[Trait("Module", "SCH")]
[Trait("Function", "CampusService.CreateAsync")]
public class F04_CampusService_CreateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Campuses PH1 \"Phân Hiệu Chính_Lạc Sơn\" and PH2 \"Phân Hiệu 2_Liên Vũ\" exist";

    private async Task Creates(string code, string name, string? phone)
    {
        E.Case(Pre, $"code = \"{code}\", name = \"{name}\", phoneNumber = {UtEvidence.Format(phone)}",
            "Campus created, IsActive = true, returned DTO has the values");
        await using var env = await UtEnv.CreateAsync(UtEnv.SeedAt);
        var dto = await E.ReturnsAsync(() => env.Get<CampusService>().CreateAsync(new CampusRequest(code, name, null, phone)));
        Assert.True(dto.IsActive);
        Assert.Equal(code, dto.Code);
        Assert.Equal(name, dto.Name);
        Assert.Equal(phone, dto.PhoneNumber);
        await using var db = env.NewDb();
        Assert.True(await db.Campus.AnyAsync(c => c.CampusId == dto.CampusId && c.IsActive));
    }

    private async Task Fails(string code, string name, string? phone, string expected)
    {
        E.Case(Pre, $"code = \"{code}\", name = \"{name}\", phoneNumber = {UtEvidence.Format(phone)}", $"400 \"{expected}\"");
        await using var env = await UtEnv.CreateAsync(UtEnv.SeedAt);
        await E.ThrowsAsync(400, expected, () => env.Get<CampusService>().CreateAsync(new CampusRequest(code, name, null, phone)));
    }

    [UtFact("UTC018", N, "Mã, tên mới, SĐT hợp lệ → tạo phân hiệu")]
    public Task UTC018() => Creates("PH3", "Phân hiệu 3", "0912345678");

    [UtFact("UTC019", N, "Không nhập SĐT → tạo phân hiệu")]
    public Task UTC019() => Creates("PH3", "Phân hiệu 3", null);

    [UtFact("UTC020", A, "Trùng mã PH1 → 400")]
    public Task UTC020() => Fails("PH1", "Phân hiệu 3", "0912345678", "Mã phân hiệu \"PH1\" đã có...");

    [UtFact("UTC021", A, "Trùng tên Phân Hiệu Chính_Lạc Sơn → 400")]
    public Task UTC021() => Fails("PH3", "Phân Hiệu Chính_Lạc Sơn", "0912345678", "Tên phân hiệu \"Phân Hiệu Chính_Lạc Sơn\" đã có...");

    [UtFact("UTC022", A, "Mã trống → 400")]
    public Task UTC022() => Fails("", "Phân hiệu 3", "0912345678", "Mã phân hiệu không được để trống...");

    [UtFact("UTC023", B, "Mã 21 ký tự → 400 tối đa 20 ký tự")]
    public Task UTC023() => Fails(new string('P', 21), "Phân hiệu 3", "0912345678", "Mã phân hiệu tối đa 20 ký tự...");

    [UtFact("UTC024", A, "SĐT sai đầu số → 400")]
    public Task UTC024() => Fails("PH3", "Phân hiệu 3", "0123456789", "Số điện thoại di động phải gồm đúng 10 chữ số...");
}

[Trait("Module", "SCH")]
[Trait("Function", "CatalogService.CreateSubjectAsync")]
public class F05_CatalogService_CreateSubjectAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Subjects Toán (TOAN), Tin học (TIN), KHTN, Ngữ văn (VAN), GDTC exist; department \"Tổ Toán – Tin\" active";

    private async Task<SubjectDto> Creates(SubjectRequest r, string input, string expected = "Subject created, IsActive = true, DepartmentName returned")
    {
        E.Case(Pre, input, expected);
        await using var env = await UtEnv.CreateAsync(UtEnv.SeedAt);
        var dto = await E.ReturnsAsync(() => env.Get<CatalogService>().CreateSubjectAsync(r));
        Assert.True(dto.IsActive);
        Assert.Equal("Tổ Toán – Tin", dto.DepartmentName);
        Assert.Equal(r.Abbreviation, dto.Abbreviation);
        return dto;
    }

    private Task<SubjectDto> Creates(string name, string abbr) =>
        Creates(new SubjectRequest(Ut.DeptToanTin, name, abbr), $"departmentId = Tổ Toán – Tin, name = \"{name}\", abbreviation = \"{abbr}\"");

    private async Task Fails(int? departmentId, string name, string abbr, string expected, string pre = Pre, string? type = null, byte? count = null)
    {
        E.Case(pre, $"departmentId = {departmentId?.ToString() ?? "inactive department"}, name = \"{name}\", abbreviation = \"{abbr}\""
                    + (type is null && count is null ? "" : $", assessmentType = {UtEvidence.Format(type)}, regularScoreCount = {count?.ToString() ?? "null"}"),
            $"400 \"{expected}\"");
        await using var env = await UtEnv.CreateAsync(UtEnv.SeedAt);
        var dept = departmentId;
        if (dept is null)
        {
            var old = new SubjectDepartment { Name = "Tổ cũ", IsActive = false };
            await env.ArrangeAsync(db => db.SubjectDepartment.Add(old));
            dept = old.DepartmentId;
        }
        await E.ThrowsAsync(400, expected, () => env.Get<CatalogService>().CreateSubjectAsync(new SubjectRequest(dept.Value, name, abbr, type, count)));
    }

    [UtFact("UTC025", N, "Môn mới Tiếng Anh (ANH) → tạo môn, mặc định chấm điểm, 4 cột thường xuyên")]
    public async Task UTC025()
    {
        var dto = await Creates(new SubjectRequest(Ut.DeptToanTin, "Tiếng Anh", "ANH"),
            "departmentId = Tổ Toán – Tin, name = \"Tiếng Anh\", abbreviation = \"ANH\", assessmentType = null, regularScoreCount = null",
            "Subject created, IsActive = true, DepartmentName returned; AssessmentType = Score, RegularScoreCount = 4 (defaults)");
        Assert.Equal("Score", dto.AssessmentType);
        Assert.Equal(4, dto.RegularScoreCount);
    }

    [UtFact("UTC026", A, "Trùng tên Toán → 400")]
    public Task UTC026() => Fails(Ut.DeptToanTin, "Toán", "ANH", "Môn học \"Toán\" đã có...");

    [UtFact("UTC027", A, "Trùng viết tắt TOAN → 400")]
    public Task UTC027() => Fails(Ut.DeptToanTin, "Tiếng Anh", "TOAN", "Viết tắt \"TOAN\" đã được môn khác dùng...");

    [UtFact("UTC028", A, "Viết tắt có dấu gạch → 400")]
    public Task UTC028() => Fails(Ut.DeptToanTin, "Tiếng Anh", "A-NH", "Viết tắt môn chỉ gồm chữ và số...");

    [UtFact("UTC029", B, "Viết tắt 10 ký tự → tạo môn")]
    public Task UTC029() => Creates("Tiếng Anh", "TIENGANHAB");

    [UtFact("UTC030", B, "Viết tắt 11 ký tự → 400 tối đa 10 ký tự")]
    public Task UTC030() => Fails(Ut.DeptToanTin, "Tiếng Anh", "TIENGANHABC", "Viết tắt môn tối đa 10 ký tự...");

    [UtFact("UTC031", A, "Tổ chuyên môn không tồn tại → 400")]
    public Task UTC031() => Fails(999, "Tiếng Anh", "ANH", "Chọn tổ chuyên môn cho môn học.");

    [UtFact("UTC032", A, "Tổ chuyên môn đã ngừng hoạt động → 400")]
    public Task UTC032() => Fails(null, "Tiếng Anh", "ANH", "Tổ chuyên môn đã ngừng hoạt động...", "Department \"Tổ cũ\" inactive");

    [UtFact("UTC033", N, "Môn đánh giá bằng nhận xét, 3 cột thường xuyên → tạo môn đúng cách đánh giá")]
    public async Task UTC033()
    {
        var dto = await Creates(new SubjectRequest(Ut.DeptToanTin, "Âm nhạc", "AMNHAC", "Comment", 3),
            "departmentId = Tổ Toán – Tin, name = \"Âm nhạc\", abbreviation = \"AMNHAC\", assessmentType = \"Comment\", regularScoreCount = 3",
            "Subject created, IsActive = true; AssessmentType = Comment, RegularScoreCount = 3");
        Assert.Equal("Comment", dto.AssessmentType);
        Assert.Equal(3, dto.RegularScoreCount);
    }

    [UtFact("UTC034", B, "2 cột thường xuyên (mức thấp nhất) → tạo môn")]
    public async Task UTC034()
    {
        var dto = await Creates(new SubjectRequest(Ut.DeptToanTin, "Tiếng Anh", "ANH", "Score", 2),
            "departmentId = Tổ Toán – Tin, name = \"Tiếng Anh\", abbreviation = \"ANH\", assessmentType = \"Score\", regularScoreCount = 2",
            "Subject created, IsActive = true; RegularScoreCount = 2");
        Assert.Equal(2, dto.RegularScoreCount);
    }

    [UtFact("UTC035", B, "1 cột thường xuyên → 400 số cột từ 2 đến 4")]
    public Task UTC035() => Fails(Ut.DeptToanTin, "Tiếng Anh", "ANH", "Số cột đánh giá thường xuyên mỗi học kỳ từ 2 đến 4.", type: "Score", count: 1);

    [UtFact("UTC036", B, "5 cột thường xuyên → 400 số cột từ 2 đến 4")]
    public Task UTC036() => Fails(Ut.DeptToanTin, "Tiếng Anh", "ANH", "Số cột đánh giá thường xuyên mỗi học kỳ từ 2 đến 4.", type: "Score", count: 5);

    [UtFact("UTC037", A, "Cách đánh giá không hợp lệ → 400")]
    public Task UTC037() => Fails(Ut.DeptToanTin, "Tiếng Anh", "ANH", "Cách đánh giá chỉ gồm chấm điểm hoặc nhận xét.", type: "Grade", count: 4);
}

[Trait("Module", "SCH")]
[Trait("Function", "PeriodSlotService.CreateAsync")]
public class F06_PeriodSlotService_CreateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Active slots: Morning 1–5 (07:00–11:20), Afternoon 1–5 (13:30–17:45)";

    private static string Input(string sod, int no, TimeOnly s, TimeOnly e) =>
        $"sessionOfDay = {sod}, periodNo = {no}, time = {s:HH\\:mm}–{e:HH\\:mm}";

    private async Task Creates(string sod, byte no, TimeOnly start, TimeOnly end)
    {
        E.Case(Pre, Input(sod, no, start, end), "Slot created, IsActive = true");
        await using var env = await UtEnv.CreateAsync(UtEnv.SeedAt);
        var dto = await E.ReturnsAsync(() => env.Get<PeriodSlotService>().CreateAsync(new PeriodSlotRequest(sod, no, start, end)));
        Assert.True(dto.IsActive);
        Assert.Equal(no, dto.PeriodNo);
    }

    private async Task Fails(string sod, byte no, TimeOnly start, TimeOnly end, string expected)
    {
        E.Case(Pre, Input(sod, no, start, end), $"400 \"{expected}\"");
        await using var env = await UtEnv.CreateAsync(UtEnv.SeedAt);
        await E.ThrowsAsync(400, expected, () => env.Get<PeriodSlotService>().CreateAsync(new PeriodSlotRequest(sod, no, start, end)));
    }

    [UtFact("UTC038", N, "Chiều tiết 6, 17:50–18:35 → tạo khung")]
    public Task UTC038() => Creates("Afternoon", 6, new(17, 50), new(18, 35));

    [UtFact("UTC039", A, "Buổi Evening → 400")]
    public Task UTC039() => Fails("Evening", 6, new(17, 50), new(18, 35), "Buổi chỉ có Sáng hoặc Chiều.");

    [UtFact("UTC040", B, "Tiết 0 → 400")]
    public Task UTC040() => Fails("Afternoon", 0, new(17, 50), new(18, 35), "Số tiết phải từ 1 đến 20.");

    [UtFact("UTC041", B, "Tiết 21 → 400")]
    public Task UTC041() => Fails("Afternoon", 21, new(17, 50), new(18, 35), "Số tiết phải từ 1 đến 20.");

    [UtFact("UTC042", B, "Tiết 20, 19:00–19:45 → tạo khung")]
    public Task UTC042() => Creates("Afternoon", 20, new(19, 0), new(19, 45));

    [UtFact("UTC043", B, "Giờ kết thúc bằng giờ bắt đầu → 400")]
    public Task UTC043() => Fails("Afternoon", 6, new(18, 0), new(18, 0), "Giờ kết thúc phải sau giờ bắt đầu.");

    [UtFact("UTC044", A, "Sáng tiết 1 đã có → 400")]
    public Task UTC044() => Fails("Morning", 1, new(17, 50), new(18, 35), "Khung ... tiết 1 đã có...");

    [UtFact("UTC045", A, "17:30–18:15 chồng với Chiều tiết 5 → 400")]
    public Task UTC045() => Fails("Afternoon", 6, new(17, 30), new(18, 15), "Giờ ... chồng hoặc sai thứ tự với khung ...");
}

[Trait("Module", "SCH")]
[Trait("Function", "RolloverRules.NextGrade")]
public class F07_RolloverRules_NextGrade(ITestOutputHelper output) : UtTest(output)
{
    private void Check(byte grade, byte? expected)
    {
        E.Case("None (pure function)", $"grade = {grade}", $"Return: {expected?.ToString() ?? "null (graduates, no next grade)"}");
        var r = E.Returns(() => RolloverRules.NextGrade(grade));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC046", N, "Khối 6 → 7")]
    public void UTC046() => Check(6, 7);

    [UtFact("UTC047", N, "Khối 7 → 8")]
    public void UTC047() => Check(7, 8);

    [UtFact("UTC048", B, "Khối 8 → 9")]
    public void UTC048() => Check(8, 9);

    [UtFact("UTC049", B, "Khối 9 → null (tốt nghiệp)")]
    public void UTC049() => Check(9, null);
}

[Trait("Module", "SCH")]
[Trait("Function", "RolloverRules.SuggestName")]
public class F08_RolloverRules_SuggestName(ITestOutputHelper output) : UtTest(output)
{
    private void Check(string name, byte from, byte to, string expected)
    {
        E.Case("None (pure function)", $"name = \"{name}\", grade = {from} → {to}", $"Return: \"{expected}\"");
        var r = E.Returns(() => RolloverRules.SuggestName(name, from, to));
        Assert.Equal(expected, r);
    }

    [UtFact("UTC050", N, "6A1 → 7A1")]
    public void UTC050() => Check("6A1", 6, 7, "7A1");

    [UtFact("UTC051", N, "Lớp 6B → Lớp 7B")]
    public void UTC051() => Check("Lớp 6B", 6, 7, "Lớp 7B");

    [UtFact("UTC052", N, "8A2 → 9A2")]
    public void UTC052() => Check("8A2", 8, 9, "9A2");

    [UtFact("UTC053", B, "6A6 → 7A6 (chỉ thay chữ số khối đầu tiên)")]
    public void UTC053() => Check("6A6", 6, 7, "7A6");

    [UtFact("UTC054", B, "16A → giữ nguyên 16A")]
    public void UTC054() => Check("16A", 6, 7, "16A");

    [UtFact("UTC055", A, "Chuyên Toán (không có số khối) → giữ nguyên")]
    public void UTC055() => Check("Chuyên Toán", 6, 7, "Chuyên Toán");
}

[Trait("Module", "SCH")]
[Trait("Function", "ClassService.CreateAsync")]
public class F09_ClassService_CreateAsync(ITestOutputHelper output) : UtTest(output)
{
    private const string Pre = "Caller = admin123 (Quản trị demo, School Admin) / Campus PH1 active, year 2026-2027";

    private static async Task<UtEnv> EnvAsync()
    {
        var env = await UtEnv.CreateAsync(UtEnv.SeedAt);
        env.As(Ut.Admin);
        return env;
    }

    private async Task<ClassDto> Creates(string name, byte grade)
    {
        E.Case(Pre, $"name = \"{name}\", grade = {grade}, campus / year = PH1 / 2026-2027", "Class created, IsActive = true, StudentCount = 0");
        await using var env = await EnvAsync();
        var dto = await E.ReturnsAsync(() => env.Get<ClassService>().CreateAsync(new ClassRequest(Ut.PH1, Ut.Year, name, grade)));
        Assert.True(dto.IsActive);
        Assert.Equal(0, dto.StudentCount);
        Assert.Equal(grade, dto.GradeLevel);
        return dto;
    }

    private async Task Fails(string name, byte grade, string expected, int campus = Ut.PH1, int year = Ut.Year,
        string pre = Pre, string? campusLabel = null, bool inactiveCampus = false)
    {
        E.Case(pre, $"name = \"{name}\", grade = {grade}, campus / year = {campusLabel ?? campus.ToString()} / {year}", $"400 \"{expected}\"");
        await using var env = await EnvAsync();
        if (inactiveCampus)
        {
            Campus ph9 = null!;
            await env.ArrangeAsync(db => ph9 = db.NewCampus("PH9", "Phân hiệu 9", active: false));
            campus = ph9.CampusId;
        }
        await E.ThrowsAsync(400, expected, () => env.Get<ClassService>().CreateAsync(new ClassRequest(campus, year, name, grade)));
    }

    [UtFact("UTC056", N, "Lớp 6A9 khối 6 → tạo lớp, sĩ số 0")]
    public Task UTC056() => Creates("6A9", 6);

    [UtFact("UTC057", B, "Lớp 9B9 khối 9 → tạo lớp, khối 9")]
    public Task UTC057() => Creates("9B9", 9);

    [UtFact("UTC058", A, "Tên lớp trống → 400")]
    public Task UTC058() => Fails("   ", 6, "Tên lớp không được để trống...");

    [UtFact("UTC059", B, "Tên lớp 51 ký tự → 400 tối đa 50 ký tự")]
    public Task UTC059() => Fails(new string('A', 51), 6, "Tên lớp tối đa 50 ký tự...");

    [UtFact("UTC060", B, "Khối 5 → 400")]
    public Task UTC060() => Fails("5A1", 5, "Khối chỉ từ 6 đến 9.");

    [UtFact("UTC061", B, "Khối 10 → 400")]
    public Task UTC061() => Fails("10A1", 10, "Khối chỉ từ 6 đến 9.");

    [UtFact("UTC062", A, "Trùng tên lớp 6A1 → 400")]
    public Task UTC062() => Fails("6A1", 6, "Lớp \"6A1\" đã có ở ... Tên lớp phải duy nhất trong phạm vi đó.");

    [UtFact("UTC063", A, "Phân hiệu không tồn tại → 400")]
    public Task UTC063() => Fails("6A8", 6, "Chọn phân hiệu cho lớp.", campus: 999);

    [UtFact("UTC064", A, "Phân hiệu đã ngừng hoạt động → 400")]
    public Task UTC064() => Fails("6A8", 6, "Phân hiệu đã ngừng hoạt động. Chọn phân hiệu khác.",
        pre: "Caller = admin123 (Quản trị demo, School Admin) / Campus PH9 inactive", campusLabel: "PH9 (inactive)", inactiveCampus: true);

    [UtFact("UTC065", A, "Năm học không tồn tại → 400")]
    public Task UTC065() => Fails("6A8", 6, "Chọn năm học cho lớp.", year: 999);
}
