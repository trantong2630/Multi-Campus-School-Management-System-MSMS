using Microsoft.EntityFrameworkCore;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Ppl.Dtos;

namespace MSMS.Tests.Modules.Ppl;

/// <summary>
/// Chuyên môn giảng dạy của cán bộ (PPL-01, BR-10): một hoặc nhiều môn chọn từ danh mục, lưu ở bảng StaffSpecialization.
/// Sửa dùng giáo viên có sẵn; import dừng ở bước validate như các test import khác.
/// </summary>
public class StaffSpecializationTests
{
    private static StaffRequest Request(params int[] subjectIds) =>
        new("Giáo viên A", new DateOnly(1990, 1, 1), null, "Nam", "0912345678", "a@school.vn", PplEnv.Campus1, PplEnv.Dept1, "ABC", "Giáo viên",
            SpecializationSubjectIds: subjectIds);

    private static Task<StaffDto> Update(PplEnv e, StaffRequest r) => e.Staff.UpdateAsync(PplEnv.Teacher, r);

    private static Task<List<int>> Stored(PplEnv e) =>
        e.Db.StaffSpecialization.Where(x => x.StaffId == PplEnv.Teacher).Select(x => x.SubjectId).OrderBy(x => x).ToListAsync();

    [Fact(DisplayName = "PPL | Cán bộ | Chuyên môn | chọn nhiều môn thì lưu đủ, trả về theo thứ tự tên môn")]
    public async Task ManySubjects_Saved()
    {
        using var e = new PplEnv();
        var dto = await Update(e, Request(PplEnv.SubjectMath, PplEnv.SubjectIt));
        Assert.Equal(["Tin học", "Toán"], dto.Specializations!.Select(s => s.Name));
        Assert.Equal([PplEnv.SubjectMath, PplEnv.SubjectIt], await Stored(e));
    }

    [Fact(DisplayName = "PPL | Cán bộ | Chuyên môn | sửa lại thì bỏ môn không chọn nữa và thêm môn mới")]
    public async Task Update_ReplacesSubjects()
    {
        using var e = new PplEnv();
        await Update(e, Request(PplEnv.SubjectMath));
        await Update(e, Request(PplEnv.SubjectIt));
        Assert.Equal([PplEnv.SubjectIt], await Stored(e));
    }

    [Fact(DisplayName = "PPL | Cán bộ | Chuyên môn | để trống thì xóa hết môn đã có")]
    public async Task Empty_ClearsSubjects()
    {
        using var e = new PplEnv();
        await Update(e, Request(PplEnv.SubjectMath, PplEnv.SubjectIt));
        var dto = await Update(e, Request());
        Assert.Empty(dto.Specializations!);
        Assert.Empty(await Stored(e));
    }

    [Fact(DisplayName = "PPL | Cán bộ | Chuyên môn | chọn trùng một môn hai lần chỉ lưu một dòng")]
    public async Task Duplicate_SavedOnce()
    {
        using var e = new PplEnv();
        await Update(e, Request(PplEnv.SubjectMath, PplEnv.SubjectMath));
        Assert.Equal([PplEnv.SubjectMath], await Stored(e));
    }

    [Fact(DisplayName = "PPL | Cán bộ | Chuyên môn | môn không có trong danh mục bị từ chối")]
    public async Task UnknownSubject_Rejected()
    {
        using var e = new PplEnv();
        await PplEnv.Rejects(() => Update(e, Request(PplEnv.SubjectMath, 999)), "danh mục môn học");
        Assert.Empty(await Stored(e));
    }

    [Fact(DisplayName = "PPL | Cán bộ | Chuyên môn | môn đã ngừng hoạt động không chọn mới được")]
    public async Task InactiveSubject_NewPick_Rejected()
    {
        using var e = new PplEnv();
        await PplEnv.Rejects(() => Update(e, Request(PplEnv.SubjectInactive)), "Môn cũ");
    }

    [Fact(DisplayName = "PPL | Cán bộ | Chuyên môn | môn đã ngừng mà cán bộ đang có thì vẫn giữ được khi sửa hồ sơ")]
    public async Task InactiveSubject_AlreadyHeld_Kept()
    {
        using var e = new PplEnv();
        e.Db.StaffSpecialization.Add(new StaffSpecialization { StaffId = PplEnv.Teacher, SubjectId = PplEnv.SubjectInactive });
        e.Db.SaveChanges();
        await Update(e, Request(PplEnv.SubjectInactive, PplEnv.SubjectMath));
        Assert.Equal([PplEnv.SubjectMath, PplEnv.SubjectInactive], await Stored(e));
    }

    [Fact(DisplayName = "PPL | Cán bộ | Chuyên môn | danh bạ trả về môn của từng cán bộ, cán bộ chưa khai thì danh sách rỗng")]
    public async Task List_ShowsSubjects()
    {
        using var e = new PplEnv();
        await Update(e, Request(PplEnv.SubjectMath));
        var page = await e.Staff.ListAsync(null, null, null, null, null, false, 1, 50);
        Assert.Equal(["Toán"], page.Items.Single(s => s.StaffId == PplEnv.Teacher).Specializations!.Select(s => s.Name));
        Assert.Empty(page.Items.Single(s => s.StaffId == PplEnv.OtherTeacher).Specializations!);
    }

    // ---------- Import, cột 11 Chuyên môn giảng dạy ----------
    private static string[] Row(string specialization) =>
        ["Nguyễn Văn A", "01/01/1990", "Nam", "0912345678", "a@school.vn", "Tổ Toán", "Phân hiệu 1", "NVA", "222222222222",
            "Đại học", specialization, "ĐH Sư phạm Hà Nội", "2012", "01/09/2013"];

    [Theory(DisplayName = "PPL | Import cán bộ | Chuyên môn | tên môn đúng danh mục (không phân biệt hoa thường, thừa khoảng trắng) qua được")]
    [InlineData("Toán")] [InlineData("Toán, Tin học")] [InlineData("  toán ,TIN HỌC  ")] [InlineData("Toán, Toán")] [InlineData("")]
    public async Task Import_KnownSubjects_Pass(string value)
    {
        using var e = new PplEnv();
        Assert.True((await ImportRun.Staff(e, null, Row(value))).Passed);
    }

    [Fact(DisplayName = "PPL | Import cán bộ | Chuyên môn | môn chưa khai trong danh mục bị báo lỗi ở đúng cột")]
    public async Task Import_UnknownSubject_Rejected()
    {
        using var e = new PplEnv();
        var o = await ImportRun.Staff(e, null, Row("Toán, Sư phạm Vật lý"));
        Assert.False(o.Passed);
        Assert.True(o.HasError("Chuyên môn giảng dạy", "Sư phạm Vật lý"));
    }

    [Fact(DisplayName = "PPL | Import cán bộ | Chuyên môn | môn đã ngừng hoạt động bị báo lỗi ở đúng cột")]
    public async Task Import_InactiveSubject_Rejected()
    {
        using var e = new PplEnv();
        var o = await ImportRun.Staff(e, null, Row("Môn cũ"));
        Assert.False(o.Passed);
        Assert.True(o.HasError("Chuyên môn giảng dạy", "ngừng hoạt động"));
    }
}
