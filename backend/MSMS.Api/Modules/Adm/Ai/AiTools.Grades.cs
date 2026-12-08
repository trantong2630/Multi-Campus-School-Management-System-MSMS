using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Adm.Services;
using MSMS.Api.Modules.Grd.Services;

namespace MSMS.Api.Modules.Adm.Ai;

/// <summary>
/// Tool grades của MSMS AI: tiến độ nhập điểm và kết quả học tập theo sổ điểm chính thức (Thông tư 22, BR-30 – BR-33).
/// Số tính bằng đúng quy tắc của sổ điểm và màn Tình hình (<see cref="LeadershipGradeBoard"/>, <see cref="ClassSummaryService"/>).
/// Mức học lực, rèn luyện chỉ có khi học kỳ đã hết hạn nhập điểm; giữa kỳ chỉ có điểm trung bình môn tạm tính, ghi rõ status.
/// </summary>
internal sealed partial class AiTools
{
    private static readonly JsonElement NoArgs = JsonDocument.Parse("{}").RootElement.Clone();

    private async Task<JsonObject> GradesAsync(JsonElement args)
    {
        var view = AiArgs.Str(args, "view") ?? throw ApiException.BadRequest("grades cần view: progress (tiến độ nhập điểm) hoặc results (kết quả học tập).");
        var f = AiArgs.Filter(args);
        var year = await scope.YearAsync(db, args);
        var classes = scope.ClassesFor(f, year.Classes);
        var subjectIds = scope.SubjectIdsFor(f);
        return view switch
        {
            "progress" => await ProgressAsync(args, f, year, classes, subjectIds),
            "results" => (AiArgs.Str(args, "metric") ?? "levels") switch
            {
                "levels" => await LevelsAsync(args, f, year, classes),
                "subject_avg" => await SubjectAverageAsync(args, f, year, classes, subjectIds),
                var m => throw ApiException.BadRequest($"results không có metric \"{m}\"; dùng levels hoặc subject_avg."),
            },
            _ => throw ApiException.BadRequest($"grades không có view \"{view}\"; dùng progress hoặc results."),
        };
    }

    /// <summary>Kỳ điểm của câu hỏi: học kỳ (1, 2) hoặc cả năm (3). current là học kỳ đang học của năm hiện tại; với năm cũ là cả năm.</summary>
    private (byte Term, ScopeSemester? Semester) TermOf(JsonElement args, AiYear year, bool allowYear)
    {
        var key = AiArgs.Str(args, "semester") ?? "current";
        if (key == "current")
        {
            if (!year.IsCurrent) key = allowYear ? "year" : "2";
            else
            {
                var now = year.Semesters.Where(s => s.Start <= scope.Today).OrderByDescending(s => s.Start).FirstOrDefault()
                          ?? throw ApiException.BadRequest("Năm học hiện tại chưa vào học kỳ nào nên chưa có điểm.");
                return (now.No, now);
            }
        }
        if (key == "year")
            return allowYear ? (Grading.YearTerm, null) : throw ApiException.BadRequest("Tiến độ nhập điểm xem theo từng học kỳ: chọn semester 1 hoặc 2.");
        if (key is not ("1" or "2")) throw ApiException.BadRequest($"semester \"{key}\" không hợp lệ; dùng current, 1, 2 hoặc year.");
        var no = (byte)(key == "1" ? 1 : 2);
        var sem = year.Semesters.FirstOrDefault(s => s.No == no) ?? throw ApiException.BadRequest($"Năm học {year.Name} chưa khai học kỳ {Roman(no)}.");
        if (sem.Start > scope.Today) throw ApiException.BadRequest($"{sem.Name} năm học {year.Name} chưa bắt đầu (từ {sem.Start:dd/MM/yyyy}) nên chưa có điểm.");
        return (no, sem);
    }

    private static string Roman(byte no) => no == 1 ? "I" : "II";

    private bool Closed(ScopeSemester s) => scope.Today > s.EntryUntil;

    private async Task<LeadershipGradeBoard.Snapshot> SnapshotAsync(ScopeSemester s, IEnumerable<ScopeClass> classes, IReadOnlyCollection<int>? subjectIds)
    {
        var semester = await db.Semester.AsNoTracking().Include(x => x.AcademicYear).FirstAsync(x => x.SemesterId == s.Id);
        return await grades.LoadSemesterAsync(semester, classes.Select(c => (c.Id, c.Name, c.Grade)).ToList(), subjectIds);
    }

    /// <summary>
    /// Kết quả một môn của một em trong một học kỳ. Đã hết hạn nhập: điểm trung bình môn chính thức (null nếu thiếu cột), môn nhận xét Đạt/Chưa đạt.
    /// Chưa hết hạn: điểm trung bình các bài đã chấm theo hệ số 1-2-3 (tạm tính); môn nhận xét chỉ biết Chưa đạt khi đã có lần Chưa đạt.
    /// </summary>
    private static (decimal? Average, bool? Passed) Mark(GradeSubject s, List<ScoreCell>? cells, bool closed)
    {
        if (s.AssessmentType == Grading.Comment)
            return (null, closed ? GradingRules.SemesterPassed(cells ?? [], s.RegularCount) : cells?.Any(c => c.Passed == false) == true ? false : null);
        return (closed ? GradingRules.SemesterAverage(cells ?? []) : LeadershipGradeBoard.Weighted(cells), null);
    }

    private static string? LevelName(string? level) => level switch
    {
        Grading.Good => "Tốt", Grading.Fair => "Khá", Grading.Pass => "Đạt", Grading.Fail => "Chưa đạt", _ => null,
    };

    // ---------------------------------------------------------------- Tiến độ nhập điểm

    private async Task<JsonObject> ProgressAsync(JsonElement args, AiFilter f, AiYear year, List<ScopeClass> classes, List<int>? subjectIds)
    {
        var (_, sem) = TermOf(args, year, allowYear: false);
        var snap = await SnapshotAsync(sem!, classes, subjectIds);
        var books = snap.Books.Where(b => f.TeacherId is null || b.Teachers.Any(t => t.Id == f.TeacherId)).ToList();
        var groupBy = AiArgs.Str(args, "group_by") ?? "none";
        var byId = classes.ToDictionary(c => c.Id);
        var deptOf = scope.Subjects.ToDictionary(s => s.Id, s => s.DepartmentId);
        var label = scope.Describe(f, subjects: true, year);

        IEnumerable<(string Key, string Label)> Keys(LeadershipGradeBoard.Book b) => groupBy switch
        {
            "none" => [("all", label)],
            "campus" => [($"c{byId[b.ClassId].CampusId}", byId[b.ClassId].CampusName)],
            "grade" => [($"g{b.GradeLevel}", $"Khối {b.GradeLevel}")],
            "class" => [($"l{b.ClassId}", b.ClassName)],
            "subject" => [($"s{b.Subject.SubjectId}", b.Subject.Name)],
            "teacher" => b.Teachers.Select(t => ($"t{t.Id}", AiCodes.Teacher(t.Id))),
            "department" => [($"d{deptOf.GetValueOrDefault(b.Subject.SubjectId)}", DepartmentName(deptOf.GetValueOrDefault(b.Subject.SubjectId)))],
            _ => throw ApiException.BadRequest($"Không nhóm tiến độ nhập điểm theo \"{groupBy}\" được."),
        };

        var rows = books.SelectMany(b => Keys(b).Select(k => (k.Key, k.Label, Book: b)))
            .GroupBy(x => (x.Key, x.Label))
            .Select(g =>
            {
                int filled = g.Sum(x => x.Book.Filled), required = g.Sum(x => x.Book.Required);
                var complete = g.Count(x => x.Book.Filled >= x.Book.Required);
                return new JsonObject
                {
                    ["label"] = g.Key.Label, ["books"] = g.Count(), ["complete_books"] = complete, ["incomplete_books"] = g.Count() - complete,
                    ["filled_rate"] = DashboardSupport.Percent(filled, required),
                };
            });
        var result = Result(f, null, groupBy, null, subjects: true, year: year);
        result["term"] = sem!.Name;
        result["entry_until"] = sem.EntryUntil.ToString("yyyy-MM-dd");
        var closed = Closed(sem);
        result["status"] = closed ? "closed" : "open";
        if (!closed) result["days_left"] = sem.EntryUntil.DayNumber - scope.Today.DayNumber;
        if (books.Count == 0) result["note"] = "Phạm vi này chưa có sổ điểm (chưa có thời khóa biểu đã phát hành cho học kỳ): chưa có số liệu, không phải 0%.";
        result["definition"] = "Sổ điểm = một lớp × một môn theo thời khóa biểu đã phát hành. filled_rate = ô điểm đã nhập / ô cần nhập (mỗi em mỗi môn: số cột thường xuyên theo cấu hình môn, 1 giữa kỳ, 1 cuối kỳ). "
            + "complete_books = sổ mọi em đã đủ ô. status open = còn trong hạn nhập (days_left ngày nữa), closed = đã hết hạn nhập. Nhóm theo giáo viên: sổ có hai người dạy tính cho cả hai.";
        AddRows(result, Sort(rows, r => (double?)r["filled_rate"], AiArgs.Str(args, "sort")), AiArgs.Int(args, "limit") ?? 30);
        return result;
    }

    // ---------------------------------------------------------------- Mức học lực, rèn luyện, danh hiệu, kết quả năm

    private sealed record LevelRowData(int ClassId, string? Academic, string? Conduct, string? Title, YearResult? Year);

    private async Task<JsonObject> LevelsAsync(JsonElement args, AiFilter f, AiYear year, List<ScopeClass> classes)
    {
        var (term, sem) = TermOf(args, year, allowYear: true);
        var groupBy = AiArgs.Str(args, "group_by") ?? "none";
        if (groupBy is not ("none" or "campus" or "grade" or "class"))
            throw ApiException.BadRequest($"Mức học lực, rèn luyện nhóm theo none, campus, grade hoặc class; không theo \"{groupBy}\".");
        if (sem is not null && !Closed(sem))
            throw ApiException.BadRequest($"{sem.Name} năm học {year.Name} chưa hết hạn nhập điểm (hạn {sem.EntryUntil:dd/MM/yyyy}) nên chưa xếp mức học lực, rèn luyện. "
                + "Có thể xem điểm trung bình môn tạm tính (metric subject_avg) hoặc tiến độ nhập điểm (view progress).");
        var second = year.Semesters.FirstOrDefault(s => s.No == 2);
        if (term == Grading.YearTerm && (second is null || !Closed(second)))
            throw ApiException.BadRequest($"Kết quả cả năm {year.Name} chỉ có sau khi học kỳ II hết hạn nhập điểm"
                + (second is null ? "." : $" (hạn {second.EntryUntil:dd/MM/yyyy}).") + " Có thể xem từng học kỳ đã hết hạn.");

        var entity = await db.AcademicYear.AsNoTracking().FirstAsync(y => y.AcademicYearId == year.Id);
        var approved = term == Grading.YearTerm && entity.ResultsApprovedAt is not null;
        var classIds = classes.Select(c => c.Id).ToList();
        var levelRows = new List<LevelRowData>();
        if (approved)
        {
            // Đã duyệt kết quả năm: đọc bản chốt lúc duyệt, kèm kết quả lên lớp, xét hè.
            levelRows = (await db.YearResult.AsNoTracking().Where(r => r.AcademicYearId == year.Id && classIds.Contains(r.ClassId)).ToListAsync())
                .Select(r => new LevelRowData(r.ClassId, r.AcademicLevel, r.Conduct, r.Title, r)).ToList();
        }
        else
        {
            var semesters = await data.SemestersAsync(year.Id);
            foreach (var c in await db.Class.AsNoTracking().Where(c => classIds.Contains(c.ClassId)).ToListAsync())
                levelRows.AddRange((await summaries.ComputeAsync(c, entity, semesters, term)).Rows
                    .Select(r => new LevelRowData(c.ClassId, r.AcademicLevel, r.Conduct, r.Title, null)));
        }

        var byId = classes.ToDictionary(c => c.Id);
        var label = scope.Describe(f, year: year);
        (string Key, string Label, double Order) KeyOf(int classId) => groupBy switch
        {
            "campus" => ($"c{byId[classId].CampusId}", byId[classId].CampusName, 0),
            "grade" => ($"g{byId[classId].Grade}", $"Khối {byId[classId].Grade}", byId[classId].Grade),
            "class" => ($"l{classId}", byId[classId].Name, 0),
            _ => ("all", label, 0),
        };
        var rows = levelRows.GroupBy(d => KeyOf(d.ClassId)).OrderBy(g => g.Key.Order).ThenBy(g => g.Key.Label, StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), true))
            .Select(g =>
            {
                var list = g.ToList();
                var row = new JsonObject { ["label"] = g.Key.Label, ["pupils"] = list.Count };
                AddLevels(row, "academic", list.Select(x => x.Academic).ToList());
                AddLevels(row, "conduct", list.Select(x => x.Conduct).ToList());
                if (term == Grading.YearTerm)
                {
                    row["title_outstanding"] = list.Count(x => x.Title == Grading.Outstanding);
                    row["title_excellent"] = list.Count(x => x.Title == Grading.Excellent);
                }
                if (approved)
                {
                    var results = list.Select(x => x.Year!).ToList();
                    row["promoted"] = results.Count(r => r.Outcome is Grading.Promoted or Grading.Graduated);
                    row["retained"] = results.Count(r => r.Outcome == Grading.Retained);
                    row["awaiting_summer"] = results.Count(r => r.Outcome is null);
                    row["needs_retest"] = results.Count(r => r.NeedsRetest);
                    row["needs_summer_training"] = results.Count(r => r.NeedsSummerTraining);
                }
                return row;
            });

        var result = Result(f, null, groupBy, null, year: year);
        result["term"] = term == Grading.YearTerm ? "Cả năm" : sem!.Name;
        result["status"] = approved ? "approved" : "final";
        result["definition"] = "Mức theo Thông tư 22: academic_* là học lực (kết quả học tập), conduct_* là rèn luyện; good = Tốt, fair = Khá, pass = Đạt, fail = Chưa đạt, "
            + "not_rated = chưa xếp được vì thiếu điểm hoặc chưa được xếp rèn luyện. *_rate là phần trăm trên số em đã xếp mức của nhóm đó. "
            + (term == Grading.YearTerm ? "title_outstanding = Học sinh Xuất sắc, title_excellent = Học sinh Giỏi. " : "")
            + (approved ? "Năm học đã duyệt kết quả: promoted = lên lớp hoặc hoàn thành chương trình, retained = ở lại lớp, awaiting_summer = đang chờ xét sau hè "
                          + "(needs_retest phải kiểm tra lại, needs_summer_training phải rèn luyện hè); học lực là mức lúc duyệt, trước kiểm tra lại." :
               term == Grading.YearTerm ? "Năm học chưa duyệt kết quả nên chưa có lên lớp hay ở lại." : "");
        AddRows(result, rows, AiArgs.Int(args, "limit") ?? 30);
        return result;
    }

    private static void AddLevels(JsonObject row, string prefix, List<string?> levels)
    {
        var rated = levels.Count(l => l is not null);
        foreach (var (name, code) in new[] { ("good", Grading.Good), ("fair", Grading.Fair), ("pass", Grading.Pass), ("fail", Grading.Fail) })
        {
            var n = levels.Count(l => l == code);
            row[$"{prefix}_{name}"] = n;
            row[$"{prefix}_{name}_rate"] = DashboardSupport.Percent(n, rated);
        }
        row[$"{prefix}_not_rated"] = levels.Count - rated;
    }

    // ---------------------------------------------------------------- Điểm trung bình môn

    private sealed record SubjectMark(int StudentId, int ClassId, GradeSubject Subject, decimal? Average, bool? Passed);

    private async Task<JsonObject> SubjectAverageAsync(JsonElement args, AiFilter f, AiYear year, List<ScopeClass> classes, List<int>? subjectIds)
    {
        var groupBy = AiArgs.Str(args, "group_by") ?? "none";
        if (groupBy != "subject" && subjectIds is not { Count: 1 })
            throw ApiException.BadRequest("Điểm trung bình môn cần đúng một môn (subject_ids) hoặc nhóm theo môn (group_by subject). Hỏi lại thầy cô muốn xem môn nào.");
        if (groupBy is not ("none" or "campus" or "grade" or "class" or "subject"))
            throw ApiException.BadRequest($"Điểm trung bình môn nhóm theo none, campus, grade, class hoặc subject; không theo \"{groupBy}\".");
        var (term, sem) = TermOf(args, year, allowYear: true);

        List<SubjectMark> marks;
        string status;
        if (term == Grading.YearTerm)
        {
            var first = year.Semesters.FirstOrDefault(s => s.No == 1);
            var second = year.Semesters.FirstOrDefault(s => s.No == 2);
            if (first is null || second is null || !Closed(second))
                throw ApiException.BadRequest($"Điểm cả năm {year.Name} chỉ có sau khi học kỳ II hết hạn nhập điểm. Có thể xem từng học kỳ.");
            var s1 = await SnapshotAsync(first, classes, subjectIds);
            var s2 = await SnapshotAsync(second, classes, subjectIds);
            var in1 = s1.Books.Select(b => (b.ClassId, b.Subject.SubjectId)).ToHashSet();
            var in2 = s2.Books.Select(b => (b.ClassId, b.Subject.SubjectId)).ToHashSet();
            marks = s2.Books.Concat(s1.Books.Where(b => !in2.Contains((b.ClassId, b.Subject.SubjectId))))
                .SelectMany(b => (s2.Rosters.GetValueOrDefault(b.ClassId) ?? s1.Rosters.GetValueOrDefault(b.ClassId) ?? []).Select(p =>
                {
                    var key = (b.ClassId, b.Subject.SubjectId);
                    var o = GradeData.YearOutcome(b.Subject, in1.Contains(key), in2.Contains(key), s1.Cells(p, b.Subject.SubjectId), s2.Cells(p, b.Subject.SubjectId));
                    return new SubjectMark(p, b.ClassId, b.Subject, o.Average, o.Passed);
                })).ToList();
            status = "final";
        }
        else
        {
            var snap = await SnapshotAsync(sem!, classes, subjectIds);
            var closed = Closed(sem!);
            marks = snap.Books.SelectMany(b => snap.Rosters[b.ClassId].Select(p =>
            {
                var (avg, passed) = Mark(b.Subject, snap.Cells(p, b.Subject.SubjectId), closed);
                return new SubjectMark(p, b.ClassId, b.Subject, avg, passed);
            })).ToList();
            status = closed ? "final" : "provisional";
        }

        var byId = classes.ToDictionary(c => c.Id);
        var label = scope.Describe(f, subjects: true, year);
        (string Key, string Label) KeyOf(SubjectMark m) => groupBy switch
        {
            "campus" => ($"c{byId[m.ClassId].CampusId}", byId[m.ClassId].CampusName),
            "grade" => ($"g{byId[m.ClassId].Grade}", $"Khối {byId[m.ClassId].Grade}"),
            "class" => ($"l{m.ClassId}", byId[m.ClassId].Name),
            "subject" => ($"s{m.Subject.SubjectId}", m.Subject.Name),
            _ => ("all", label),
        };
        var rows = marks.GroupBy(KeyOf).Select(g =>
        {
            var subject = g.First().Subject;
            var row = new JsonObject { ["label"] = g.Key.Label, ["subject"] = subject.Name };
            if (subject.AssessmentType == Grading.Comment)
            {
                var decided = g.Where(m => m.Passed is not null).ToList();
                row["assessment"] = "comment";
                row["pupils_with_result"] = decided.Count;
                row["passed"] = decided.Count(m => m.Passed == true);
                row["failed"] = decided.Count(m => m.Passed == false);
                row["fail_rate"] = DashboardSupport.Percent(decided.Count(m => m.Passed == false), g.Count());
            }
            else
            {
                var scored = g.Where(m => m.Average is not null).ToList();
                row["assessment"] = "score";
                row["pupils_with_result"] = scored.Count;
                row["average"] = scored.Count == 0 ? null : Math.Round((double)scored.Average(m => m.Average!.Value), 2);
                row["below5"] = scored.Count(m => m.Average < 5.0m);
                row["below5_rate"] = DashboardSupport.Percent(scored.Count(m => m.Average < 5.0m), scored.Count);
            }
            row["pupils"] = g.Count();
            return row;
        });

        var result = Result(f, null, groupBy, null, subjects: true, year: year);
        result["term"] = term == Grading.YearTerm ? "Cả năm" : sem!.Name;
        result["status"] = status;
        if (marks.Count == 0) result["note"] = "Phạm vi này chưa có sổ điểm cho môn được hỏi: chưa có số liệu.";
        result["definition"] = "Môn tính điểm: average = trung bình cộng điểm trung bình môn của các em đã có điểm (thang 10); below5 = số em có điểm trung bình môn dưới 5,0; below5_rate = below5 / pupils_with_result. "
            + "Môn nhận xét: passed = Đạt, failed = Chưa đạt, fail_rate = failed / pupils. pupils = sĩ số các lớp có môn này. "
            + (status == "provisional"
                ? "status provisional: học kỳ chưa hết hạn nhập điểm, điểm trung bình môn TẠM TÍNH từ các bài đã chấm theo hệ số 1-2-3 (chưa phải điểm chốt); môn nhận xét chỉ biết em đã có lần Chưa đạt."
                : "status final: điểm trung bình môn chính thức sau hạn nhập; em thiếu cột điểm không tính vào average.");
        AddRows(result, AiArgs.Str(args, "sort") == "name" ? rows : Sort(rows, r => (double?)r["average"] ?? (100 - (double?)r["fail_rate"]), AiArgs.Str(args, "sort")),
            AiArgs.Int(args, "limit") ?? 30);
        return result;
    }
}
