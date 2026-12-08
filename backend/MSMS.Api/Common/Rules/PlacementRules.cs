namespace MSMS.Api.Common.Rules;

/// <summary>Một học sinh chờ xếp lớp đưa vào chia tự động. Điểm khảo sát trống coi như thấp nhất.</summary>
public sealed record PlacementPupil(int StudentId, string FullName, string? Gender, decimal? EntranceScore);

/// <summary>Một lớp nhận học sinh: sĩ số và số nam, nữ đang có, tổng điểm khảo sát đang có.</summary>
public sealed record PlacementClass(int ClassId, int Count, int Male, int Female, decimal ScoreSum);

/// <summary>
/// Chia lớp tự động cho danh sách chờ xếp lớp (SCH-05). Mỗi em vào lớp đang ít học sinh nhất nên sĩ số chênh nhau không quá một. Hai tiêu chí bật tắt được:
/// <list type="bullet">
/// <item>Chia đều học lực: xét học sinh theo điểm khảo sát từ cao xuống thấp, hòa thì vào lớp có tổng điểm thấp hơn (tương đương chia "zic-zắc" theo điểm).
/// Tắt thì xét theo họ tên, không nhìn điểm.</item>
/// <item>Cân bằng nam nữ: hòa sĩ số thì vào lớp ít bạn cùng giới hơn. Tắt thì bỏ qua giới tính.</item>
/// </list>
/// Chỉ là đề xuất, hiệu phó xem lại rồi mới xác nhận.
/// </summary>
public static class PlacementRules
{
    /// <summary>Điểm khảo sát đầu vào lớp 6 là tổng ba môn Toán, Tiếng Việt, Tiếng Anh, mỗi môn thang 10.</summary>
    public const decimal MaxEntranceScore = 30m;

    public static List<(int StudentId, int ClassId)> Distribute(IEnumerable<PlacementPupil> pupils, IEnumerable<PlacementClass> classes,
        bool balanceScore = true, bool balanceGender = true)
    {
        var state = classes.Select(c => new State(c.ClassId, c.Count, c.Male, c.Female, c.ScoreSum)).ToList();
        if (state.Count == 0) return [];

        var ordered = (balanceScore ? pupils.OrderByDescending(p => p.EntranceScore ?? -1) : pupils.OrderBy(_ => 0))
            .ThenBy(p => p.FullName, StringComparer.Ordinal).ThenBy(p => p.StudentId);
        var result = new List<(int, int)>();
        foreach (var p in ordered)
        {
            var male = p.Gender == "Male";
            var female = p.Gender == "Female";
            var target = state
                .OrderBy(c => c.Count)
                .ThenBy(c => !balanceGender ? 0 : male ? c.Male : female ? c.Female : 0)
                .ThenBy(c => balanceScore ? c.ScoreSum : 0)
                .ThenBy(c => c.ClassId)
                .First();
            target.Count++;
            if (male) target.Male++;
            if (female) target.Female++;
            target.ScoreSum += p.EntranceScore ?? 0;
            result.Add((p.StudentId, target.ClassId));
        }
        return result;
    }

    private sealed class State(int classId, int count, int male, int female, decimal scoreSum)
    {
        public int ClassId { get; } = classId;
        public int Count { get; set; } = count;
        public int Male { get; set; } = male;
        public int Female { get; set; } = female;
        public decimal ScoreSum { get; set; } = scoreSum;
    }
}
