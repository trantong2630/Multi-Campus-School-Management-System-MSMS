namespace MSMS.Api.Common.Rules;

/// <summary>Một học sinh chờ xếp lớp đưa vào chia tự động. Điểm khảo sát trống coi như thấp nhất.</summary>
public sealed record PlacementPupil(int StudentId, string FullName, string? Gender, decimal? EntranceScore);

/// <summary>Một lớp nhận học sinh: sĩ số và số nam, nữ đang có, tổng điểm khảo sát đang có.</summary>
public sealed record PlacementClass(int ClassId, int Count, int Male, int Female, decimal ScoreSum);

/// <summary>
/// Chia lớp tự động cho danh sách chờ xếp lớp (SCH-05). Xét học sinh theo điểm khảo sát từ cao xuống thấp; mỗi em vào lớp đang ít học sinh nhất,
/// hòa thì lớp ít bạn cùng giới hơn, hòa nữa thì lớp có tổng điểm thấp hơn. Kết quả: sĩ số chênh nhau không quá một, nam nữ và trình độ
/// rải đều (tương đương chia "zic-zắc" theo điểm). Chỉ là đề xuất, hiệu phó xem lại rồi mới xác nhận.
/// </summary>
public static class PlacementRules
{
    public static List<(int StudentId, int ClassId)> Distribute(IEnumerable<PlacementPupil> pupils, IEnumerable<PlacementClass> classes)
    {
        var state = classes.Select(c => new State(c.ClassId, c.Count, c.Male, c.Female, c.ScoreSum)).ToList();
        if (state.Count == 0) return [];

        var ordered = pupils.OrderByDescending(p => p.EntranceScore ?? -1).ThenBy(p => p.FullName, StringComparer.Ordinal).ThenBy(p => p.StudentId);
        var result = new List<(int, int)>();
        foreach (var p in ordered)
        {
            var male = p.Gender == "Male";
            var female = p.Gender == "Female";
            var target = state
                .OrderBy(c => c.Count)
                .ThenBy(c => male ? c.Male : female ? c.Female : 0)
                .ThenBy(c => c.ScoreSum)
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
