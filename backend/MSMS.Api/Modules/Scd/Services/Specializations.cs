using Microsoft.EntityFrameworkCore;
using MSMS.Api.Data;

namespace MSMS.Api.Modules.Scd.Services;

/// <summary>
/// Chuyên môn giảng dạy khi xếp giáo viên cho tiết (dạy thay, xử lý tiết, sửa bản Nháp, đổi giáo viên, tiết bù). Chỉ dùng để xếp hạng
/// và cảnh báo, không chặn: trường vẫn phải xếp trái chuyên môn khi thiếu người. Giáo viên chưa khai chuyên môn không bị coi là trái chuyên môn.
/// </summary>
public static class Specializations
{
    /// <summary>Môn chuyên môn theo giáo viên; giáo viên chưa khai thì không có trong từ điển.</summary>
    public static async Task<Dictionary<int, int[]>> MapAsync(MsmsDbContext db) =>
        (await db.StaffSpecialization.AsNoTracking().Select(x => new { x.StaffId, x.SubjectId }).ToListAsync())
        .GroupBy(x => x.StaffId).ToDictionary(g => g.Key, g => g.Select(x => x.SubjectId).Order().ToArray());

    public static int[] Of(Dictionary<int, int[]> map, int teacherId) => map.GetValueOrDefault(teacherId) ?? [];

    public static bool Matches(Dictionary<int, int[]> map, int teacherId, int subjectId) => Of(map, teacherId).Contains(subjectId);

    /// <summary>Đã khai chuyên môn mà không có môn này.</summary>
    public static bool IsOff(Dictionary<int, int[]> map, int teacherId, int subjectId) =>
        Of(map, teacherId) is { Length: > 0 } subjects && !subjects.Contains(subjectId);

    /// <summary>Thứ tự ưu tiên: 0 đúng chuyên môn, 1 chưa khai chuyên môn, 2 trái chuyên môn.</summary>
    public static int Rank(Dictionary<int, int[]> map, int teacherId, int subjectId) =>
        Matches(map, teacherId, subjectId) ? 0 : IsOff(map, teacherId, subjectId) ? 2 : 1;
}
