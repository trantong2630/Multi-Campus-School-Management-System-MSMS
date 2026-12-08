using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Modules.Adm.Services;
using MSMS.Api.Modules.Grd.Services;

namespace MSMS.Api.Modules.Adm.Ai;

/// <summary>
/// Tool students của MSMS AI (năm học hiện tại): xếp hạng theo một chỉ số, em cần chú ý kèm lý do, hồ sơ một em.
/// Không có hạng tổng hợp (Thông tư 22 đánh giá theo mức): mỗi chỉ số xếp riêng; cùng số thì đồng hạng.
/// </summary>
internal sealed partial class AiTools
{
    /// <summary>Ngưỡng cảnh báo chuyên cần (mục 5.1).</summary>
    private const double AttendanceAlert = 90;

    /// <summary>Em cần chú ý vì chuyên cần chỉ xét khi em đã được điểm danh từ ngần này tiết trong kỳ.</summary>
    private const int MinMarkedForRisk = 10;

    private async Task<AiYear> CurrentYearOnlyAsync(JsonElement args)
    {
        var year = await scope.YearAsync(db, args);
        if (!year.IsCurrent) throw ApiException.BadRequest($"Tool students chỉ xem học sinh của năm học hiện tại; năm học {year.Name} hãy hỏi số tổng hợp qua grades hoặc attendance.");
        return year;
    }

    /// <summary>Học kỳ đang học của năm hiện tại; chưa vào học kỳ thì null.</summary>
    private static ScopeSemester? CurrentSemester(AiYear year, DateOnly today) =>
        year.Semesters.Where(s => s.Start <= today).OrderByDescending(s => s.Start).FirstOrDefault();

    /// <summary>Thứ hạng kiểu thi đấu (1, 1, 3…) của từng em theo một giá trị; em không có giá trị không xếp.</summary>
    private static Dictionary<int, int> Ranks(IEnumerable<(int Id, double? Value)> values, bool higherIsBetter = true)
    {
        var list = values.Where(v => v.Value is not null).ToList();
        return list.ToDictionary(v => v.Id, v => 1 + list.Count(o => higherIsBetter ? o.Value > v.Value : o.Value < v.Value));
    }

    // ---------------------------------------------------------------- Xếp hạng theo một chỉ số

    private async Task<JsonObject> StudentRankingAsync(JsonElement args)
    {
        var metric = AiArgs.Str(args, "metric")
            ?? throw ApiException.BadRequest("Xếp hạng cần metric: subject_avg (điểm trung bình một môn), attendance_rate, submission_rate hoặc homework_score. Không có xếp hạng tổng hợp; hỏi lại thầy cô muốn xếp theo tiêu chí nào.");
        if (metric is not ("subject_avg" or "attendance_rate" or "submission_rate" or "homework_score"))
            throw ApiException.BadRequest($"Không xếp hạng theo \"{metric}\" được.");
        var f = AiArgs.Filter(args);
        var year = await CurrentYearOnlyAsync(args);
        var classes = scope.ClassesFor(f, year.Classes);
        var subjectIds = scope.SubjectIdsFor(f);
        var period = scope.PeriodFor(args, year);
        var bottom = AiArgs.Str(args, "order") == "bottom";
        var limit = Math.Clamp(AiArgs.Int(args, "limit") ?? MaxPeople, 1, MaxPeople);
        double? minAttendance = AiArgs.Number(args, "min_attendance_rate"), minRate = AiArgs.Number(args, "min_submission_rate"),
            minScore = AiArgs.Number(args, "min_homework_score"), minAvg = AiArgs.Number(args, "min_subject_avg");
        var stats = await StudentStatsAsync(classes, subjectIds, period);

        // Điểm trung bình môn của học kỳ đang học: cần đúng một môn.
        Dictionary<int, decimal?> subjectAvg = [];
        ScopeSemester? sem = null;
        if (metric == "subject_avg" || minAvg is not null)
        {
            if (subjectIds is not { Count: 1 })
                throw ApiException.BadRequest("Xếp theo điểm trung bình môn cần đúng một môn (subject_ids). Hỏi lại thầy cô muốn xếp theo môn nào.");
            sem = CurrentSemester(year, scope.Today) ?? throw ApiException.BadRequest("Năm học hiện tại chưa vào học kỳ nào nên chưa có điểm.");
            var snap = await SnapshotAsync(sem, classes, subjectIds);
            subjectAvg = snap.Books.SelectMany(b => snap.Rosters[b.ClassId].Select(p => (p, Mark(b.Subject, snap.Cells(p, b.Subject.SubjectId), Closed(sem)).Average)))
                .GroupBy(x => x.p).ToDictionary(g => g.Key, g => g.First().Average);
        }

        // Chuyên cần chỉ xếp em được điểm danh từ một nửa số tiết thường gặp (trung vị) trở lên, tránh em mới vào lớp vắng một tiết đã đứng cuối.
        var markedCounts = stats.Where(s => s.Marked > 0).Select(s => s.Marked).Order().ToList();
        var minMarked = markedCounts.Count == 0 ? 1 : Math.Max(1, (markedCounts[markedCounts.Count / 2] + 1) / 2);
        double? Attendance(StudentStats s) => s.Marked >= minMarked ? s.AttendanceRate : null;
        double? Submission(StudentStats s) => s.Assigned >= MinSubmissions ? s.SubmissionRate : null;
        double? HomeworkScore(StudentStats s) => s.Submitted >= MinSubmissions ? s.AvgScore : null;
        double? Avg(StudentStats s) => subjectAvg.GetValueOrDefault(s.StudentId) is { } a ? (double)a : null;
        Func<StudentStats, double?> value = metric switch
        {
            "subject_avg" => Avg, "attendance_rate" => Attendance, "submission_rate" => Submission, _ => HomeworkScore,
        };
        var eligible = stats.Where(s => value(s) is not null
            && (minAttendance is null || Attendance(s) >= minAttendance) && (minRate is null || Submission(s) >= minRate)
            && (minScore is null || HomeworkScore(s) >= minScore) && (minAvg is null || Avg(s) >= minAvg)).ToList();
        var ordered = (bottom ? eligible.OrderBy(value) : eligible.OrderByDescending(value)).ThenBy(s => s.StudentId).ToList();
        var ranks = Ranks(ordered.Select(s => (s.StudentId, value(s))), !bottom);

        var result = Result(f, metric == "subject_avg" ? null : period, "student", null, subjects: true);
        result["metric"] = metric;
        result["order"] = bottom ? "bottom" : "top";
        result["students_in_scope"] = stats.Count;
        result["eligible_students"] = eligible.Count;
        if (sem is not null)
        {
            result["semester"] = $"{sem.Name} năm học {year.Name}";
            result["status"] = Closed(sem) ? "final" : "provisional";
        }
        result["rule"] = $"Mỗi lần chỉ xếp theo một chỉ số, không có hạng tổng hợp. subject_avg = điểm trung bình môn của học kỳ đang học (status provisional: tạm tính từ các bài đã chấm). "
            + $"attendance_rate = (có mặt + muộn) / lượt cần điểm danh của em trong kỳ, chỉ xếp em được điểm danh từ {minMarked} tiết. "
            + $"submission_rate, homework_score (điểm bài tập về nhà thang 10) chỉ tính bài đã hết hạn trong kỳ, chỉ xếp em được giao hoặc đã nộp từ {MinSubmissions} bài. "
            + "Cùng số thì cùng rank (đồng hạng); same_as_last_not_shown là số em cùng số với dòng cuối nhưng không hiện.";
        AddRows(result, ordered.Select(s => StudentRow(s.StudentId, s.Class, new JsonObject
        {
            ["rank"] = ranks[s.StudentId], ["subject_avg"] = Avg(s), ["attendance_rate"] = s.AttendanceRate,
            ["submission_rate"] = s.SubmissionRate, ["homework_score"] = s.AvgScore,
        })), limit);
        AddTies(result, ordered.Select(value).ToList(), limit);
        return result;
    }

    // ---------------------------------------------------------------- Em cần chú ý

    private async Task<JsonObject> AtRiskAsync(JsonElement args)
    {
        var f = AiArgs.Filter(args);
        var year = await CurrentYearOnlyAsync(args);
        var classes = scope.ClassesFor(f, year.Classes);
        var classIds = classes.Select(c => c.Id).ToList();
        var period = scope.PeriodFor(args, year);
        var limit = Math.Clamp(AiArgs.Int(args, "limit") ?? MaxPeople, 1, MaxPeople);
        var classAt = (await ClassAtAsync(classes, scope.Today));
        var byId = classes.ToDictionary(c => c.Id);
        var reasons = new Dictionary<int, List<JsonObject>>();
        void Add(int id, JsonObject r) { if (classAt.ContainsKey(id)) (reasons.TryGetValue(id, out var l) ? l : reasons[id] = []).Add(r); }

        // Điểm: môn có điểm trung bình các bài đã chấm dưới 5,0 hoặc môn nhận xét có lần Chưa đạt (cùng quy tắc màn Tình hình).
        var sem = CurrentSemester(year, scope.Today);
        if (sem is not null)
        {
            var snap = await SnapshotAsync(sem, classes, null);
            foreach (var b in snap.Books)
                foreach (var p in snap.Rosters[b.ClassId])
                {
                    var cells = snap.Cells(p, b.Subject.SubjectId);
                    if (!LeadershipGradeBoard.AtRisk(b.Subject, cells)) continue;
                    Add(p, b.Subject.AssessmentType == Grading.Comment
                        ? new JsonObject { ["kind"] = "comment_fail", ["subject"] = b.Subject.Name }
                        : new JsonObject { ["kind"] = "below5", ["subject"] = b.Subject.Name, ["average"] = (double?)LeadershipGradeBoard.Weighted(cells) });
                }
        }
        // Chuyên cần: có mặt dưới 90% trên các tiết đã điểm danh trong kỳ (em đã được điểm danh đủ nhiều tiết), và đang vắng liền.
        foreach (var (id, a) in await StudentAttendanceAsync(classIds, period))
            if (a.Marked >= MinMarkedForRisk && DashboardSupport.Percent(a.Attended, a.Marked) is { } rate && rate < AttendanceAlert)
                Add(id, new JsonObject { ["kind"] = "attendance", ["present_rate"] = rate, ["marked"] = a.Marked });
        foreach (var (id, s) in await AttendanceSupport.StreaksAsync(db, classIds, scope.Today))
            Add(id, new JsonObject { ["kind"] = "streak", ["days"] = s.Days });

        double Lowest(List<JsonObject> r) => r.Select(x => (double?)x["average"]).Where(v => v is not null).DefaultIfEmpty(10).Min()!.Value;
        var ordered = reasons.OrderByDescending(r => r.Value.Count).ThenBy(r => Lowest(r.Value)).ThenBy(r => r.Key).ToList();
        var result = Result(f, period, "student", null);
        if (sem is not null) result["semester"] = $"{sem.Name} năm học {year.Name} ({(Closed(sem) ? "điểm chốt" : "điểm tạm tính")})";
        result["total_students"] = ordered.Count;
        result["students_below5"] = reasons.Count(r => r.Value.Any(x => (string?)x["kind"] == "below5"));
        result["students_comment_fail"] = reasons.Count(r => r.Value.Any(x => (string?)x["kind"] == "comment_fail"));
        result["students_with_low_attendance"] = reasons.Count(r => r.Value.Any(x => (string?)x["kind"] == "attendance"));
        result["students_on_streak"] = reasons.Count(r => r.Value.Any(x => (string?)x["kind"] == "streak"));
        result["definition"] = "Em cần chú ý khi có ít nhất một lý do: below5 = môn đã có điểm giữa kỳ mà điểm trung bình các bài đã chấm (hệ số 1-2-3) dưới 5,0 trong học kỳ đang học (chưa có điểm giữa kỳ thì chưa xét); "
            + "comment_fail = môn nhận xét có lần Chưa đạt; attendance = có mặt (kể cả muộn) dưới 90% trên các tiết ĐÃ điểm danh trong kỳ, xét khi em được điểm danh từ "
            + $"{MinMarkedForRisk} tiết; streak = đang vắng mọi tiết từ {AttendanceSupport.StreakDays} ngày học liên tiếp. Nhiều lý do hơn lên trước.";
        AddRows(result, ordered.Select(r => StudentRow(r.Key, byId[classAt[r.Key]], new JsonObject
        {
            ["reason_count"] = r.Value.Count, ["reasons"] = new JsonArray(r.Value.Select(x => (JsonNode)x).ToArray()),
        })), limit);
        return result;
    }

    // ---------------------------------------------------------------- Hồ sơ một em

    private async Task<JsonObject> StudentProfileAsync(JsonElement args)
    {
        var studentId = AiArgs.Person(args, "student", "HS") ?? throw ApiException.BadRequest("Cần mã học sinh dạng HS#số.");
        var year = await CurrentYearOnlyAsync(args);
        var period = scope.PeriodFor(args, year);
        var scopeIds = year.Classes.Select(c => c.Id).ToList();
        var classId = await db.Enrollment.AsNoTracking().Where(EnrollmentRules.ActiveAt(scope.Today))
            .Where(e => e.StudentId == studentId && scopeIds.Contains(e.ClassId)).Select(e => (int?)e.ClassId).FirstOrDefaultAsync()
            ?? throw ApiException.Forbidden("Học sinh này không thuộc phạm vi được xem.");
        var cls = year.Classes.First(c => c.Id == classId);
        var gender = await db.Person.AsNoTracking().Where(p => p.PersonId == studentId).Select(p => p.Gender).FirstOrDefaultAsync();

        // Chuyên cần của em tính ở mọi lớp trong phạm vi (em chuyển lớp giữa kỳ vẫn đủ phần ở lớp cũ); so với lớp hiện tại.
        var (mine, myAbsences) = await AttendanceAsync(scopeIds, period, studentId);
        mine = [.. mine, .. await ExpectedAsync(scopeIds, period, studentId)];
        var (classTallies, classAbsences) = await AttendanceAsync([classId], period);
        classTallies = [.. classTallies, .. await ExpectedAsync([classId], period)];
        var streak = (await AttendanceSupport.StreaksAsync(db, [classId], scope.Today)).TryGetValue(studentId, out var st) ? st.Days : 0;
        var classmates = await StudentStatsAsync([cls], null, period);
        var size = classmates.Count;

        var attendance = AttendanceRow(mine, myAbsences);
        attendance.Remove("students_absent");
        attendance["days_with_absence"] = myAbsences.Select(a => a.Date).Distinct().Count();
        attendance["streak_days"] = streak;
        attendance["class_rate"] = (double?)AttendanceRow(classTallies, classAbsences)["rate"];
        attendance["class_rank"] = Ranks(classmates.Select(s => (s.StudentId, s.AttendanceRate))).TryGetValue(studentId, out var ar) ? ar : null;
        attendance["class_size"] = size;

        var hw = await ClosedAssignmentsAsync([classId], null, period);
        var myHw = await ClosedAssignmentsAsync(scopeIds, null, period, recipientId: studentId);
        var given = myHw.Select(a => a.Id).ToList();
        var done = await db.Submission.AsNoTracking().Where(s => s.StudentId == studentId && given.Contains(s.AssignmentId) && s.SubmittedAt != null)
            .Select(s => new { s.AssignmentId, s.Score }).ToListAsync();
        var scored = done.Where(d => d.Score is not null).ToList();
        var homework = new JsonObject
        {
            ["assigned"] = given.Count, ["submitted"] = done.Count,
            ["submission_rate"] = DashboardSupport.Percent(done.Count, given.Count),
            ["homework_score"] = Avg(scored.Sum(d => d.Score!.Value), scored.Count),
            ["class_submission_rate"] = DashboardSupport.Percent(hw.Sum(a => a.Submitted), hw.Sum(a => a.Recipients)),
            ["class_homework_score"] = Avg(hw.Sum(a => a.ScoreSum), hw.Sum(a => a.Scored)),
            ["class_rank_submission"] = Ranks(classmates.Select(s => (s.StudentId, s.Assigned >= MinSubmissions ? s.SubmissionRate : null))).TryGetValue(studentId, out var hr) ? hr : null,
        };

        var result = new JsonObject
        {
            ["student"] = StudentRow(studentId, cls, new JsonObject { ["gender"] = gender switch { "Male" => "Nam", "Female" => "Nữ", _ => null } }),
            ["period"] = period.ToJson(),
            ["definition"] = "attendance, homework tính trong period. class_rank là thứ hạng trong lớp theo từng chỉ số (1 = cao nhất, cùng số thì đồng hạng), class_size là sĩ số; không có hạng tổng hợp. "
                + "grades là học kỳ đang học: average là điểm trung bình môn của em, class_average trung bình lớp, class_rank thứ hạng trong lớp ở môn đó; "
                + "status provisional = tạm tính từ các bài đã chấm, final = điểm chốt. previous_average là điểm trung bình môn học kỳ I (khi đang học kỳ II). "
                + "days_with_absence = số ngày có ít nhất một tiết vắng; streak_days = số ngày học liên tiếp vắng mọi tiết đã điểm danh.",
            ["attendance"] = attendance,
            ["homework"] = homework,
        };
        if (CurrentSemester(year, scope.Today) is { } sem) result["grades"] = await ProfileGradesAsync(studentId, cls, year, sem);
        return result;
    }

    private async Task<JsonObject> ProfileGradesAsync(int studentId, ScopeClass cls, AiYear year, ScopeSemester sem)
    {
        var closed = Closed(sem);
        var snap = await SnapshotAsync(sem, [cls], null);
        var roster = snap.Rosters.GetValueOrDefault(cls.Id) ?? [];
        LeadershipGradeBoard.Snapshot? first = null;
        if (sem.No == 2 && year.Semesters.FirstOrDefault(s => s.No == 1) is { } s1) first = await SnapshotAsync(s1, [cls], null);

        var subjects = new JsonArray();
        foreach (var b in snap.Books.OrderBy(b => b.Subject.Name))
        {
            var marks = roster.ToDictionary(p => p, p => Mark(b.Subject, snap.Cells(p, b.Subject.SubjectId), closed));
            var (avg, passed) = marks.GetValueOrDefault(studentId);
            var row = new JsonObject { ["subject"] = b.Subject.Name };
            if (b.Subject.AssessmentType == Grading.Comment)
            {
                row["result"] = passed switch { true => "Đạt", false => "Chưa đạt", _ => null };
                row["class_failed"] = marks.Values.Count(m => m.Passed == false);
            }
            else
            {
                var values = marks.Where(m => m.Value.Average is not null).ToList();
                row["average"] = (double?)avg;
                row["class_average"] = values.Count == 0 ? null : Math.Round((double)values.Average(m => m.Value.Average!.Value), 2);
                row["class_rank"] = avg is null ? null : Ranks(values.Select(m => (m.Key, (double?)m.Value.Average))).GetValueOrDefault(studentId);
                row["ranked_pupils"] = values.Count;
                if (first is not null && first.Books.Any(x => x.Subject.SubjectId == b.Subject.SubjectId))
                    row["previous_average"] = (double?)GradingRules.SemesterAverage(first.Cells(studentId, b.Subject.SubjectId) ?? []);
            }
            subjects.Add(row);
        }

        var grades = new JsonObject
        {
            ["semester"] = $"{sem.Name} năm học {year.Name}",
            ["status"] = closed ? "final" : "provisional",
            ["subjects"] = subjects,
        };
        if (closed)
        {
            var entity = await db.AcademicYear.AsNoTracking().FirstAsync(y => y.AcademicYearId == year.Id);
            var c = await db.Class.AsNoTracking().FirstAsync(x => x.ClassId == cls.Id);
            var row = (await summaries.ComputeAsync(c, entity, await data.SemestersAsync(year.Id), sem.No)).Rows.FirstOrDefault(r => r.Pupil.StudentId == studentId);
            grades["academic_level"] = LevelName(row?.AcademicLevel);
            grades["conduct"] = LevelName(row?.Conduct);
        }
        return grades;
    }
}
