using MSMS.Api.Common.Rules;

namespace MSMS.Tests.Modules.Sch;

/// <summary>Chia lớp tự động cho học sinh chờ xếp lớp (SCH-05): sĩ số đều, tùy chọn chia đều học lực và cân bằng nam nữ.</summary>
public class PlacementRulesTests
{
    private static PlacementClass Empty(int id) => new(id, 0, 0, 0, 0);

    private static List<PlacementPupil> Pupils(int n) =>
        Enumerable.Range(1, n).Select(i => new PlacementPupil(i, $"HS {i:00}", i % 2 == 0 ? "Female" : "Male", 100 - i)).ToList();

    private static Dictionary<int, List<int>> ByClass(List<(int StudentId, int ClassId)> plan) =>
        plan.GroupBy(p => p.ClassId).ToDictionary(g => g.Key, g => g.Select(x => x.StudentId).ToList());

    [Fact(DisplayName = "SCH | Chia lớp tự động | Sĩ số | mọi em đều được xếp, sĩ số các lớp chênh nhau không quá một")]
    public void Sizes_Differ_By_At_Most_One()
    {
        var plan = PlacementRules.Distribute(Pupils(11), [Empty(1), Empty(2), Empty(3)]);
        Assert.Equal(11, plan.Select(p => p.StudentId).Distinct().Count());
        var sizes = ByClass(plan).Values.Select(v => v.Count).ToList();
        Assert.True(sizes.Max() - sizes.Min() <= 1);
    }

    [Fact(DisplayName = "SCH | Chia lớp tự động | Sĩ số | lớp đang có sẵn học sinh nhận ít em mới hơn")]
    public void Existing_Pupils_Are_Counted()
    {
        var plan = PlacementRules.Distribute(Pupils(4), [new PlacementClass(1, 3, 2, 1, 0), Empty(2)]);
        var by = ByClass(plan);
        Assert.Equal(3, by[2].Count);
        Assert.Single(by[1]);
    }

    [Fact(DisplayName = "SCH | Chia lớp tự động | Chia đều học lực | hai em điểm cao nhất vào hai lớp khác nhau, tổng điểm các lớp gần nhau")]
    public void Score_Balanced()
    {
        var pupils = Pupils(8);
        var plan = PlacementRules.Distribute(pupils, [Empty(1), Empty(2)]);
        var classOf = plan.ToDictionary(p => p.StudentId, p => p.ClassId);
        Assert.NotEqual(classOf[1], classOf[2]);
        var sums = ByClass(plan).Values.Select(ids => ids.Sum(id => pupils.First(p => p.StudentId == id).EntranceScore ?? 0)).ToList();
        Assert.True(Math.Abs(sums[0] - sums[1]) <= 4, $"Tổng điểm lệch {sums[0]} / {sums[1]}");
    }

    [Fact(DisplayName = "SCH | Chia lớp tự động | Tắt chia đều học lực | xét theo họ tên, không nhìn điểm")]
    public void Score_Off_Orders_By_Name()
    {
        var pupils = new List<PlacementPupil>
        {
            new(1, "An", "Male", 10), new(2, "Bình", "Male", 99), new(3, "Chi", "Male", 98), new(4, "Dũng", "Male", 97),
        };
        var plan = PlacementRules.Distribute(pupils, [Empty(1), Empty(2)], balanceScore: false, balanceGender: false);
        // Theo tên: An → lớp 1, Bình → lớp 2, Chi → lớp 1, Dũng → lớp 2. Bật học lực thì Bình (99) mới là em được xét đầu tiên.
        Assert.Equal(new List<(int, int)> { (1, 1), (2, 2), (3, 1), (4, 2) }, plan);
    }

    [Fact(DisplayName = "SCH | Chia lớp tự động | Cân bằng nam nữ | lớp nào cũng có cả nam và nữ, chênh không quá một")]
    public void Gender_Balanced()
    {
        // Nam điểm cao hết, nữ điểm thấp hết: không cân giới thì dễ lệch.
        var pupils = Enumerable.Range(1, 4).Select(i => new PlacementPupil(i, $"Nam {i}", "Male", 90 + i))
            .Concat(Enumerable.Range(5, 4).Select(i => new PlacementPupil(i, $"Nữ {i}", "Female", 10 + i))).ToList();
        var plan = PlacementRules.Distribute(pupils, [Empty(1), Empty(2)]);
        foreach (var ids in ByClass(plan).Values)
        {
            var male = ids.Count(id => id <= 4);
            Assert.True(Math.Abs(male - (ids.Count - male)) <= 1);
        }
    }

    [Fact(DisplayName = "SCH | Chia lớp tự động | Tắt cân bằng nam nữ | giới tính không ảnh hưởng lớp được chọn")]
    public void Gender_Off_Ignores_Gender()
    {
        // Lớp 1 đã có 2 nam, lớp 2 đã có 2 nữ, cùng sĩ số và tổng điểm: em nam mới vào lớp có mã nhỏ hơn khi tắt, vào lớp 2 khi bật.
        PlacementClass[] classes = [new(1, 2, 2, 0, 0), new(2, 2, 0, 2, 0)];
        var pupil = new[] { new PlacementPupil(9, "Nam mới", "Male", 50) };
        Assert.Equal(1, PlacementRules.Distribute(pupil, classes, balanceGender: false).Single().ClassId);
        Assert.Equal(2, PlacementRules.Distribute(pupil, classes).Single().ClassId);
    }

    [Fact(DisplayName = "SCH | Chia lớp tự động | Không có lớp | không xếp em nào")]
    public void No_Classes_No_Plan() => Assert.Empty(PlacementRules.Distribute(Pupils(3), []));
}
