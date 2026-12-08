using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Adm.Dtos;
using MSMS.Api.Modules.Grd.Services;

namespace MSMS.Api.Modules.Adm.Services;

/// <summary>
/// Khu Học tập của các màn Tình hình (toàn trường / phân hiệu, tổ chuyên môn, lớp chủ nhiệm), dải cuối năm và việc của hiệu phó. Chỉ đọc; điểm tổng kết
/// và mức học tập tính bằng đúng quy tắc của sổ điểm (<see cref="GradingRules"/>, <see cref="ClassSummaryService"/>), không lưu số liệu suy ra.
/// </summary>
public sealed class LeadershipGradeBoard(MsmsDbContext db, IClock clock, ClassSummaryService summaries, GradeData data)
{
    /// <summary>Số sổ chậm nhất đưa lên màn.</summary>
    public const int SlowestCount = 6;

    /// <summary>Một sổ điểm lớp × môn của học kỳ với người dạy, số ô đã nhập và cần nhập.</summary>
    internal sealed record Book(int ClassId, string ClassName, int GradeLevel, GradeSubject Subject, List<(int Id, string Name)> Teachers, int Filled, int Required)
    {
        public double Rate => Math.Round(Filled * 100.0 / Required, 1);
        public GradeBookRow Row() => new(ClassId, ClassName, Subject.Name, string.Join(", ", Teachers.Select(t => t.Name).Order()), Filled, Required, Rate);
    }

    /// <summary>Điểm của các sổ trong phạm vi ở học kỳ đang đọc. Closed: đã qua hạn nhập điểm.</summary>
    internal sealed record Snapshot(Semester Sem, DateOnly Until, bool Closed, List<Book> Books, Dictionary<int, List<int>> Rosters,
        Dictionary<(int StudentId, int SubjectId, int SemesterId), List<ScoreCell>> Scores)
    {
        public List<ScoreCell>? Cells(int studentId, int subjectId) => Scores.GetValueOrDefault((studentId, subjectId, Sem.SemesterId));
    }

    /// <summary>Học kỳ để đọc điểm: học kỳ đang học, giữa hai học kỳ thì học kỳ vừa qua. Không có thì null.</summary>
    private async Task<Semester?> SemesterAsync(int yearId, DateOnly today) =>
        await db.Semester.AsNoTracking().Include(s => s.AcademicYear)
            .Where(s => s.AcademicYearId == yearId && s.StartDate <= today)
            .OrderByDescending(s => s.StartDate).FirstOrDefaultAsync();

    /// <summary>
    /// Đọc sổ điểm của các lớp (lọc theo môn nếu có): lớp × môn theo thời khóa biểu đã phát hành của học kỳ; mỗi em cần đủ số cột thường xuyên
    /// theo cấu hình môn, giữa kỳ và cuối kỳ. Chưa vào học kỳ nào thì null.
    /// </summary>
    private async Task<Snapshot?> LoadAsync(int yearId, IReadOnlyList<(int ClassId, string Name, int GradeLevel)> classes, IReadOnlyCollection<int>? subjectIds = null)
    {
        var sem = await SemesterAsync(yearId, clock.Today);
        return sem is null ? null : await LoadSemesterAsync(sem, classes, subjectIds);
    }

    /// <summary>Đọc sổ điểm của một học kỳ bất kỳ (cần nạp kèm AcademicYear). Dùng chung với MSMS AI.</summary>
    internal async Task<Snapshot> LoadSemesterAsync(Semester sem, IReadOnlyList<(int ClassId, string Name, int GradeLevel)> classes, IReadOnlyCollection<int>? subjectIds = null)
    {
        var today = clock.Today;
        var until = sem.GradeEntryUntil ?? sem.EndDate;
        var on = today < sem.StartDate ? sem.StartDate : today > sem.EndDate ? sem.EndDate : today;
        var classIds = classes.Select(c => c.ClassId).ToList();

        var entries = await PublishedTimetable.LatestEntries(db, sem.SemesterId)
            .Where(e => classIds.Contains(e.ClassId) && (subjectIds == null || subjectIds.Contains(e.SubjectId)))
            .Select(e => new { e.ClassId, e.SubjectId, e.TeacherId, e.Teacher.Staff.FullName }).Distinct().ToListAsync();
        var rosters = (await db.Enrollment.AsNoTracking().Where(EnrollmentRules.ActiveAt(on)).Where(e => classIds.Contains(e.ClassId))
                .Select(e => new { e.ClassId, e.StudentId }).Distinct().ToListAsync())
            .GroupBy(e => e.ClassId).ToDictionary(g => g.Key, g => g.Select(x => x.StudentId).ToList());
        var pupils = rosters.Values.SelectMany(x => x).Distinct().ToList();
        var subjects = (await data.SubjectsAsync(entries.Select(e => e.SubjectId))).ToDictionary(s => s.SubjectId);
        var scores = await data.ScoresAsync(pupils, [sem.SemesterId]);

        var books = new List<Book>();
        foreach (var g in entries.GroupBy(e => (e.ClassId, e.SubjectId)))
        {
            var roster = rosters.GetValueOrDefault(g.Key.ClassId) ?? [];
            if (roster.Count == 0 || !subjects.TryGetValue(g.Key.SubjectId, out var sub)) continue;
            var cls = classes.First(c => c.ClassId == g.Key.ClassId);
            books.Add(new Book(cls.ClassId, cls.Name, cls.GradeLevel, sub, g.Select(e => (e.TeacherId, e.FullName)).Distinct().ToList(),
                roster.Sum(p => Filled(sub, scores.GetValueOrDefault((p, sub.SubjectId, sem.SemesterId)))), (sub.RegularCount + 2) * roster.Count));
        }
        return new Snapshot(sem, until, today > until, books, rosters, scores);
    }

    public async Task<GradeBoardDto?> GradesAsync(int yearId, IReadOnlyList<(int ClassId, string Name, int GradeLevel)> classes)
    {
        var s = await LoadAsync(yearId, classes);
        if (s is null) return null;

        // Cần chú ý: điểm trung bình các bài đã chấm của một môn (theo trọng số 1-2-3) dưới 5,0, hoặc môn nhận xét có lần Chưa đạt.
        var risky = new HashSet<(int StudentId, int GradeLevel)>();
        foreach (var b in s.Books)
            foreach (var p in s.Rosters[b.ClassId])
                if (AtRisk(b.Subject, s.Cells(p, b.Subject.SubjectId))) risky.Add((p, b.GradeLevel));
        var atRisk = risky.GroupBy(r => r.GradeLevel).OrderBy(g => g.Key).Select(g => new GradeCountRow(g.Key, g.Count())).ToList();

        // Đã qua hạn nhập: phân bố mức học tập và rèn luyện học kỳ theo khối, tính như màn Kết quả học tập.
        var academic = new List<LevelRow>();
        var conduct = new List<LevelRow>();
        if (s.Closed)
        {
            var rows = new List<(int GradeLevel, string? Academic, string? Conduct)>();
            foreach (var r in await SummaryRowsAsync(s, classes.Select(c => c.ClassId).ToList()))
                rows.Add((r.GradeLevel, r.Row.AcademicLevel, r.Row.Conduct));
            academic = Levels(rows.Select(r => (r.GradeLevel, r.Academic)));
            conduct = Levels(rows.Select(r => (r.GradeLevel, r.Conduct)));
        }

        return new GradeBoardDto(s.Sem.SemesterId, s.Sem.Name, s.Until, s.Closed, s.Books.Count, s.Books.Count(b => b.Filled >= b.Required),
            s.Books.Sum(b => b.Filled), s.Books.Sum(b => b.Required),
            s.Books.Where(b => b.Filled < b.Required).OrderBy(b => b.Rate).ThenBy(b => b.ClassName).Take(SlowestCount).Select(b => b.Row()).ToList(),
            risky.Count, atRisk, academic, conduct);
    }

    /// <summary>
    /// Học tập của lớp chủ nhiệm: tiến độ nhập điểm từng môn, em cần chú ý (có tên, kèm môn và điểm), số em chưa được xếp rèn luyện học kỳ;
    /// qua hạn nhập thì thêm phân bố mức học tập và rèn luyện của lớp.
    /// </summary>
    public async Task<HomeroomStudyDto?> HomeroomAsync(int yearId, int classId, string className, int gradeLevel)
    {
        var s = await LoadAsync(yearId, [(classId, className, gradeLevel)]);
        if (s is null) return null;
        var roster = s.Rosters.GetValueOrDefault(classId) ?? [];
        var names = roster.Count == 0 ? [] : await db.StudentProfile.AsNoTracking().Where(p => roster.Contains(p.StudentId))
            .Select(p => new { p.StudentId, p.Student.FullName }).ToDictionaryAsync(p => p.StudentId, p => p.FullName);

        var atRisk = roster.Select(p => new
            {
                StudentId = p,
                Marks = s.Books.Where(b => AtRisk(b.Subject, s.Cells(p, b.Subject.SubjectId)))
                    .Select(b => new RiskMark(b.Subject.Name, b.Subject.AssessmentType == Grading.Comment ? null : Weighted(s.Cells(p, b.Subject.SubjectId))))
                    .OrderBy(m => m.Average ?? -1).ToList(),
            })
            .Where(x => x.Marks.Count > 0)
            .Select(x => new RiskPupilRow(x.StudentId, names.GetValueOrDefault(x.StudentId) ?? "", x.Marks))
            .OrderByDescending(r => r.Marks.Count).ThenBy(r => r.Marks.Min(m => m.Average ?? -1)).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var rated = await db.ConductResult.AsNoTracking()
            .Where(c => c.AcademicYearId == yearId && c.Term == s.Sem.SemesterNo && c.Level != null && roster.Contains(c.StudentId))
            .Select(c => c.StudentId).Distinct().CountAsync();

        var results = new List<LevelGroup>();
        if (s.Closed)
        {
            var rows = (await SummaryRowsAsync(s, [classId])).Select(r => r.Row).ToList();
            results = [Group("Học lực", rows.Select(r => r.AcademicLevel)), Group("Rèn luyện", rows.Select(r => r.Conduct))];
        }

        return new HomeroomStudyDto(s.Sem.Name, s.Until, s.Closed, s.Books.Sum(b => b.Filled), s.Books.Sum(b => b.Required), s.Books.Count,
            s.Books.Where(b => b.Filled < b.Required).OrderBy(b => b.Rate).ThenBy(b => b.Subject.Name).Select(b => b.Row()).ToList(),
            atRisk, roster.Count - rated, results);
    }

    /// <summary>
    /// Học tập của tổ chuyên môn (môn của tổ, mọi lớp đang học): tiến độ nhập điểm theo giáo viên và tỷ lệ học sinh cần chú ý theo lớp ở từng môn;
    /// qua hạn nhập thì thêm phân bố điểm trung bình môn học kỳ theo các mốc 8,0 / 6,5 / 5,0 của môn tính điểm. Không có tên học sinh.
    /// </summary>
    public async Task<DepartmentStudyDto?> DepartmentAsync(int yearId, IReadOnlyCollection<int> subjectIds)
    {
        var classes = (await db.Class.AsNoTracking().Where(c => c.IsActive && c.AcademicYearId == yearId)
                .Select(c => new { c.ClassId, c.Name, c.GradeLevel }).ToListAsync())
            .Select(c => (c.ClassId, c.Name, (int)c.GradeLevel)).ToList();
        var s = await LoadAsync(yearId, classes, subjectIds);
        if (s is null) return null;

        var teachers = s.Books.SelectMany(b => b.Teachers.Select(t => (t.Id, t.Name, Book: b)))
            .GroupBy(x => (x.Id, x.Name))
            .Select(g =>
            {
                int filled = g.Sum(x => x.Book.Filled), required = g.Sum(x => x.Book.Required);
                return new TeacherBooksRow(g.Key.Id, g.Key.Name, g.Count(), g.Count(x => x.Book.Filled < x.Book.Required),
                    required == 0 ? 0 : Math.Round(filled * 100.0 / required, 1));
            })
            .OrderBy(t => t.Incomplete == 0).ThenBy(t => t.Rate).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        // Mỗi môn: phần trăm học sinh cần chú ý trong số em đủ dữ liệu để xét (môn tính điểm: đã có điểm giữa kỳ), theo lớp.
        var subjects = s.Books.GroupBy(b => b.Subject.SubjectId)
            .Select(g => new SubjectRiskRow(g.Key, g.First().Subject.Name, g.First().Subject.AssessmentType == Grading.Comment,
                g.OrderBy(b => b.ClassName).Select(b =>
                {
                    var graded = s.Rosters[b.ClassId].Where(p => Evaluable(b.Subject, s.Cells(p, g.Key))).ToList();
                    return new RateRow(b.ClassId, b.ClassName,
                        graded.Count == 0 ? null : Math.Round(graded.Count(p => AtRisk(b.Subject, s.Cells(p, g.Key))) * 100.0 / graded.Count, 1));
                }).ToList()))
            .OrderBy(r => r.SubjectName, StringComparer.CurrentCultureIgnoreCase).ToList();

        var bands = new List<LevelGroup>();
        if (s.Closed)
            bands = s.Books.Where(b => b.Subject.AssessmentType != Grading.Comment).GroupBy(b => b.Subject.SubjectId)
                .Select(g => Group(g.First().Subject.Name, g.SelectMany(b => s.Rosters[b.ClassId]
                    .Select(p => Band(GradingRules.SemesterAverage(s.Cells(p, g.Key) ?? []))))))
                .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        return new DepartmentStudyDto(s.Sem.Name, s.Until, s.Closed, s.Books.Count, s.Books.Count(b => b.Filled >= b.Required),
            s.Books.Sum(b => b.Filled), s.Books.Sum(b => b.Required), teachers, subjects, bands);
    }

    /// <summary>Mốc điểm trung bình môn học kỳ (Thông tư 22): từ 8,0; từ 6,5; từ 5,0; dưới 5,0. Chưa đủ điểm thì null.</summary>
    private static string? Band(decimal? avg) => avg switch
    {
        null => null,
        >= 8m => Grading.Good,
        >= 6.5m => Grading.Fair,
        >= 5m => Grading.Pass,
        _ => Grading.Fail,
    };

    /// <summary>Bảng tổng kết học kỳ của các lớp, như màn Kết quả học tập.</summary>
    private async Task<List<(int GradeLevel, ComputedRow Row)>> SummaryRowsAsync(Snapshot s, List<int> classIds)
    {
        var semesters = await data.SemestersAsync(s.Sem.AcademicYearId);
        var rows = new List<(int, ComputedRow)>();
        foreach (var c in await db.Class.AsNoTracking().Where(c => classIds.Contains(c.ClassId)).ToListAsync())
            rows.AddRange((await summaries.ComputeAsync(c, s.Sem.AcademicYear, semesters, s.Sem.SemesterNo)).Rows.Select(r => ((int)c.GradeLevel, r)));
        return rows;
    }

    /// <summary>Số ô đã nhập của một em trong một môn: cột thường xuyên tính tới số cột của môn, cộng giữa kỳ, cuối kỳ.</summary>
    private static int Filled(GradeSubject s, List<ScoreCell>? cells)
    {
        if (cells is null) return 0;
        bool Has(ScoreCell c) => c.Value is not null || c.Passed is not null;
        return Math.Min(cells.Count(c => c.Kind == Grading.Regular && Has(c)), s.RegularCount)
               + (cells.Any(c => c.Kind == Grading.Midterm && Has(c)) ? 1 : 0)
               + (cells.Any(c => c.Kind == Grading.Final && Has(c)) ? 1 : 0);
    }

    /// <summary>Điểm trung bình các bài đã chấm theo trọng số 1-2-3 (thường xuyên, giữa kỳ, cuối kỳ), làm tròn một chữ số. Chưa có bài thì null.</summary>
    internal static decimal? Weighted(List<ScoreCell>? cells)
    {
        decimal sum = 0; var weight = 0;
        foreach (var c in cells?.Where(c => c.Value is not null) ?? [])
        {
            var w = c.Kind == Grading.Midterm ? 2 : c.Kind == Grading.Final ? 3 : 1;
            sum += c.Value!.Value * w;
            weight += w;
        }
        return weight == 0 ? null : GradingRules.Round1(sum / weight);
    }

    /// <summary>
    /// Đủ dữ liệu để xét cần chú ý: môn nhận xét khi có ít nhất một lần đánh giá; môn tính điểm khi đã có điểm giữa kỳ
    /// (trước đó vài bài thường xuyên chưa đủ để kết luận).
    /// </summary>
    internal static bool Evaluable(GradeSubject s, List<ScoreCell>? cells) =>
        cells is { Count: > 0 } && (s.AssessmentType == Grading.Comment || cells.Any(c => c.Kind == Grading.Midterm && c.Value is not null));

    /// <summary>
    /// Cần chú ý ở một môn: môn nhận xét có lần Chưa đạt (một lần là học kỳ đã Chưa đạt, BR-30);
    /// môn tính điểm đã có điểm giữa kỳ mà trung bình các bài đã chấm (hệ số 1-2-3) dưới 5,0.
    /// </summary>
    internal static bool AtRisk(GradeSubject s, List<ScoreCell>? cells)
    {
        if (!Evaluable(s, cells)) return false;
        if (s.AssessmentType == Grading.Comment) return cells!.Any(c => c.Passed == false);
        return Weighted(cells) < 5.0m;
    }

    private static List<LevelRow> Levels(IEnumerable<(int GradeLevel, string? Level)> rows) =>
        rows.GroupBy(r => r.GradeLevel).OrderBy(g => g.Key).Select(g => new LevelRow(g.Key,
            g.Count(r => r.Level == Grading.Good), g.Count(r => r.Level == Grading.Fair), g.Count(r => r.Level == Grading.Pass),
            g.Count(r => r.Level == Grading.Fail), g.Count(r => r.Level is null))).ToList();

    private static LevelGroup Group(string name, IEnumerable<string?> levels)
    {
        var l = levels.ToList();
        return new LevelGroup(name, l.Count(x => x == Grading.Good), l.Count(x => x == Grading.Fair), l.Count(x => x == Grading.Pass),
            l.Count(x => x == Grading.Fail), l.Count(x => x is null));
    }

    /// <summary>
    /// Việc hè của chủ nhiệm: năm học vừa kết thúc đã duyệt kết quả mà chưa duyệt sau hè, ở các lớp người này chủ nhiệm vào ngày cuối năm:
    /// số em phải kiểm tra lại, phải rèn luyện hè, và số em rèn luyện hè chưa được đánh giá. Không có thì null.
    /// </summary>
    public async Task<SummerTasksDto?> HomeroomSummerAsync(int staffId)
    {
        var today = clock.Today;
        var year = await db.AcademicYear.AsNoTracking().Where(y => y.EndDate < today).OrderByDescending(y => y.StartDate).FirstOrDefaultAsync();
        if (year is null || year.ResultsApprovedAt is null || year.SummerApprovedAt is not null) return null;
        var end = year.EndDate;
        var rows = await db.YearResult.AsNoTracking()
            .Where(r => r.AcademicYearId == year.AcademicYearId && r.Outcome == null
                        && db.HomeroomAssignment.Any(h => h.ClassId == r.ClassId && h.StaffId == staffId && h.StartDate <= end && (h.EndDate == null || h.EndDate >= end)))
            .Select(r => new { r.NeedsRetest, r.NeedsSummerTraining, r.SummerPassed }).ToListAsync();
        if (rows.Count == 0) return null;
        return new SummerTasksDto(year.Name, rows.Count(r => r.NeedsRetest), rows.Count(r => r.NeedsSummerTraining),
            rows.Count(r => r.NeedsSummerTraining && r.SummerPassed == null));
    }

    /// <summary>
    /// Năm học gần nhất đã kết thúc mà chưa kết chuyển xong mọi lớp (trong các phân hiệu đang xem). Lớp kết chuyển xong khi mọi em ở ngày cuối năm đã có lớp
    /// năm sau, đã tốt nghiệp, hoặc ở lại và đang chờ xếp lớp (cùng cách tính với màn Kết chuyển). Không có năm như vậy thì null.
    /// </summary>
    public async Task<YearStageDto?> StageAsync(IReadOnlyCollection<int> campusIds)
    {
        var today = clock.Today;
        var year = await db.AcademicYear.AsNoTracking().Where(y => y.EndDate < today).OrderByDescending(y => y.StartDate).FirstOrDefaultAsync();
        if (year is null) return null;
        var nextYearId = await db.AcademicYear.AsNoTracking().Where(y => y.StartDate > year.StartDate).OrderBy(y => y.StartDate)
            .Select(y => (int?)y.AcademicYearId).FirstOrDefaultAsync();

        var pupils = await db.Enrollment.AsNoTracking().Where(EnrollmentRules.ActiveAt(year.EndDate))
            .Where(e => e.Class.AcademicYearId == year.AcademicYearId && campusIds.Contains(e.Class.CampusId)
                        && (e.Student.Status == "Studying" || e.Reason == EnrollmentCloseReasons.Graduated))
            .Select(e => new
            {
                e.ClassId, e.StudentId, e.Student.Status, Waiting = e.Student.PendingGradeLevel != null,
                Outcome = db.YearResult.Where(r => r.StudentId == e.StudentId && r.AcademicYearId == year.AcademicYearId).Select(r => r.Outcome).FirstOrDefault(),
                Placed = db.Enrollment.Any(n => n.StudentId == e.StudentId && n.Class.AcademicYearId == nextYearId),
            }).ToListAsync();
        if (pupils.Count == 0) return null;
        var classes = pupils.GroupBy(p => p.ClassId).ToList();
        var rolled = classes.Count(g => g.All(p => p.Placed || p.Status == "Graduated" || p.Outcome == Grading.Retained && p.Waiting));
        if (rolled == classes.Count) return null;

        var classIds = classes.Select(g => g.Key).ToList();
        var undecided = await db.YearResult.AsNoTracking()
            .Where(r => r.AcademicYearId == year.AcademicYearId && r.Outcome == null && classIds.Contains(r.ClassId)).ToListAsync();
        var missing = year.SummerApprovedAt is null ? await SummerMissingAsync(year, undecided) : 0;
        return new YearStageDto(year.AcademicYearId, year.Name, year.ResultsApprovedAt, undecided.Count, missing, year.SummerApprovedAt,
            classes.Count, rolled);
    }

    /// <summary>Số em xét hè còn thiếu điểm kiểm tra lại một môn phải thi hoặc chưa được đánh giá rèn luyện hè (cùng điều kiện chặn duyệt sau hè).</summary>
    private async Task<int> SummerMissingAsync(AcademicYear year, List<YearResult> undecided)
    {
        if (undecided.Count == 0) return 0;
        var ids = undecided.Select(r => r.StudentId).ToList();
        var retest = (await db.RetestScore.AsNoTracking().Where(r => r.AcademicYearId == year.AcademicYearId && ids.Contains(r.StudentId))
                .Where(r => r.Value != null || r.Passed != null).Select(r => new { r.StudentId, r.SubjectId }).ToListAsync())
            .ToHashSet();
        var semesters = await data.SemestersAsync(year.AcademicYearId);
        var missing = 0;
        foreach (var g in undecided.GroupBy(r => r.ClassId))
        {
            var needRetest = g.Where(r => r.NeedsRetest).ToList();
            var computed = needRetest.Count == 0 ? [] : (await summaries.ComputeAsync(await db.Class.AsNoTracking().FirstAsync(c => c.ClassId == g.Key),
                year, semesters, Grading.YearTerm)).Rows.ToDictionary(r => r.Pupil.StudentId);
            foreach (var r in g)
            {
                var lacksRetest = r.NeedsRetest && computed.TryGetValue(r.StudentId, out var row)
                                  && row.Outcomes.Where(GradingRules.NeedsRetest).Any(s => !retest.Contains(new { r.StudentId, s.SubjectId }));
                if (lacksRetest || r.NeedsSummerTraining && r.SummerPassed is null) missing++;
            }
        }
        return missing;
    }

    /// <summary>
    /// Việc của hiệu phó: học sinh chờ xếp lớp của các phân hiệu đang xem (chưa có lớp trong năm hiện hành), trong đó em có kết quả năm gần nhất là ở lại;
    /// tiết Chờ xử lý chưa kết thúc mà hiệu phó xử lý (không thuộc đơn nghỉ mà tổ còn tổ trưởng khác người nghỉ, BR-16).
    /// </summary>
    public async Task<ViceTasksDto> ViceAsync(int yearId, IReadOnlyCollection<int> campusIds)
    {
        var today = clock.Today;
        var waiting = await db.StudentProfile.AsNoTracking()
            .Where(s => s.Status == "Studying" && s.PendingGradeLevel != null && s.PendingCampusId != null && campusIds.Contains(s.PendingCampusId.Value))
            .Where(s => !s.Enrollment.Any(e => e.Class.AcademicYearId == yearId && (e.EndDate == null || e.EndDate >= today)))
            .Select(s => db.YearResult.Where(r => r.StudentId == s.StudentId).OrderByDescending(r => r.AcademicYear.StartDate)
                .Select(r => r.Outcome).FirstOrDefault())
            .ToListAsync();
        var heads = db.DepartmentHead.Where(EffectivePeriod.CurrentResponsibility<DepartmentHead>(today));
        var pending = await db.TeachingSession.AsNoTracking().Where(SessionLockRules.NotEnded(clock))
            .Where(s => s.Status == "Pending" && campusIds.Contains(s.Class.CampusId))
            .Where(s => !(s.TeacherAbsence != null
                          && heads.Any(h => h.DepartmentId == s.TeacherAbsence.Teacher.DepartmentId && h.StaffId != s.TeacherAbsence.TeacherId)))
            .CountAsync();
        return new ViceTasksDto(waiting.Count, waiting.Count(o => o == Grading.Retained), pending);
    }
}
