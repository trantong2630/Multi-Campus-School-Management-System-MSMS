using MSMS.Api.Modules.Ppl.Services;

namespace MSMS.Tests.Modules.Ppl;

/// <summary>PPL-01: năm tốt nghiệp và ngày vào làm phải từ khi cán bộ đủ 18 tuổi; tốt nghiệp sau ngày vào làm vẫn hợp lệ (bằng cao nhất học khi đã đi làm).</summary>
public class StaffDatesTests
{
    private static readonly DateOnly Dob = new(1990, 5, 20);

    [Theory]
    [InlineData((short)2007, true)]    // 17 tuổi
    [InlineData((short)2008, false)]   // năm đủ 18 tuổi
    [InlineData((short)2020, false)]   // thạc sĩ khi đã đi làm
    public void GraduationYear_MustBeFromTheYearOfAge18(short year, bool error) =>
        Assert.Equal(error, StaffService.GraduationYearAgeError(Dob, year) is not null);

    [Fact]
    public void HireDate_MustBeFromTheDayOfAge18()
    {
        Assert.NotNull(StaffService.HireDateAgeError(Dob, new DateOnly(2000, 9, 1)));
        Assert.NotNull(StaffService.HireDateAgeError(Dob, new DateOnly(2008, 5, 19)));
        Assert.Null(StaffService.HireDateAgeError(Dob, new DateOnly(2008, 5, 20)));
        Assert.Null(StaffService.HireDateAgeError(Dob, new DateOnly(2013, 9, 1)));
        Assert.Null(StaffService.HireDateAgeError(Dob, null));
        Assert.Null(StaffService.GraduationYearAgeError(Dob, null));
    }
}
