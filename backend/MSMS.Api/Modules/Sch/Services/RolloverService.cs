using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;

namespace MSMS.Api.Modules.Sch.Services;

/// <summary>
/// SCH-06: kết chuyển năm học (BR-09, BR-33) do nhân viên hành chính làm. Bước 1 tạo lớp năm mới theo cơ cấu năm cũ (giữ tên, khối).
/// Bước 2 kết chuyển cả lớp theo kết quả năm học Hiệu trưởng đã duyệt: lên lớp thì ghi danh vào lớp khối kế tiếp đã chọn, ở lại lớp thì vào
/// danh sách chờ xếp lớp của khối cũ tại phân hiệu (hiệu phó xếp), lớp cuối cấp hoàn thành chương trình thì tốt nghiệp.
/// Không sao chép thời khóa biểu, phân công hay trách nhiệm; không sửa dữ liệu năm cũ.
/// </summary>
public sealed class RolloverService(MsmsDbContext db, IClock clock, EnrollmentService enrollments)
{
    private const string Studying = "Studying";

    /// <summary>
    /// 4.2.35: mỗi lớp đang hoạt động của năm cũ kèm lớp năm mới tạo từ nó, lớp đề xuất cho học sinh lên lớp, sĩ số cuối năm
    /// và số học sinh theo kết quả năm học.
    /// </summary>
    public async Task<List<RolloverRowDto>> OverviewAsync(int fromYearId, int toYearId, int? campusId)
    {
        var (from, to) = await LoadYearsAsync(fromYearId, toYearId);
        var sources = await db.Class.AsNoTracking().Include(c => c.Campus)
            .Where(c => c.AcademicYearId == from.AcademicYearId && c.IsActive && (campusId == null || c.CampusId == campusId))
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name).ThenBy(c => c.Campus.Name)
            .ToListAsync();
        var targets = await db.Class.AsNoTracking()
            .Where(c => c.AcademicYearId == to.AcademicYearId && (campusId == null || c.CampusId == campusId))
            .ToListAsync();

        // Học sinh của lớp ở ngày cuối năm cũ (BR-09), kèm kết quả năm học và việc đã kết chuyển chưa.
        var pupils = await db.Enrollment.AsNoTracking().Where(EnrollmentRules.ActiveAt(from.EndDate))
            .Where(e => e.Class.AcademicYearId == from.AcademicYearId && (e.Student.Status == Studying || e.Reason == EnrollmentCloseReasons.Graduated))
            .Select(e => new
            {
                e.ClassId, e.StudentId, e.Student.Status,
                Outcome = db.YearResult.Where(r => r.StudentId == e.StudentId && r.AcademicYearId == from.AcademicYearId).Select(r => r.Outcome).FirstOrDefault(),
                Moved = db.Enrollment.Any(n => n.StudentId == e.StudentId && n.Class.AcademicYearId == to.AcademicYearId),
                e.Student.PendingGradeLevel,
            })
            .ToListAsync();

        return sources.Select(s =>
        {
            var list = pupils.Where(p => p.ClassId == s.ClassId).ToList();
            // Lớp năm mới nhận học sinh lên lớp: khối kế tiếp (6A1 → 7A1); khối 9 không có lớp kế tiếp vì hoàn thành chương trình là tốt nghiệp.
            var nextGrade = RolloverRules.NextGrade(s.GradeLevel);
            var suggestedName = nextGrade is byte ng ? RolloverRules.SuggestName(s.Name, s.GradeLevel, ng) : s.Name;
            var target = targets.FirstOrDefault(t => t.CopiedFromClassId == s.ClassId)
                         ?? (nextGrade is byte g
                             ? targets.FirstOrDefault(t => t.CampusId == s.CampusId && t.GradeLevel == g
                                                           && string.Equals(t.Name, suggestedName, StringComparison.OrdinalIgnoreCase))
                             : null);
            var handled = list.Count(p => p.Moved || p.Status == "Graduated" || p.PendingGradeLevel != null);
            return new RolloverRowDto(s.ClassId, s.Name, s.CampusId, s.Campus.Name, s.GradeLevel,
                list.Count, list.Count(p => p.Moved), suggestedName, nextGrade,
                target is null ? null : new RolloverTargetDto(target.ClassId, target.Name, target.GradeLevel, target.IsActive),
                list.Count(p => p.Outcome == Grading.Promoted), list.Count(p => p.Outcome == Grading.Retained),
                list.Count(p => p.Outcome == Grading.Graduated), list.Count(p => p.Outcome == null),
                list.Count > 0 && handled == list.Count);
        }).ToList();
    }

    /// <summary>
    /// 4.2.36: tạo lớp đã chốt cho năm mới trong một lần lưu (có lỗi là không tạo lớp nào). Mỗi lớp mới thuộc cùng phân hiệu với lớp gốc
    /// và ghi nhớ lớp gốc. KHÔNG sao chép thời khóa biểu, chủ nhiệm hay trách nhiệm.
    /// </summary>
    public async Task<RolloverCreateResult> CreateClassesAsync(RolloverCreateRequest r)
    {
        var (from, to) = await LoadYearsAsync(r.FromYearId, r.ToYearId);
        if (r.Items is not { Count: > 0 }) throw ApiException.BadRequest("Chọn ít nhất một lớp để tạo.");

        var sourceIds = r.Items.Select(i => i.SourceClassId).ToList();
        if (sourceIds.Distinct().Count() != sourceIds.Count)
            throw ApiException.BadRequest("Một lớp năm cũ xuất hiện hai lần trong danh sách. Mỗi lớp cũ chỉ tạo một lớp mới.");
        var sources = await db.Class.Include(c => c.Campus).Where(c => sourceIds.Contains(c.ClassId)).ToDictionaryAsync(c => c.ClassId);

        var existing = await db.Class.AsNoTracking().Where(c => c.AcademicYearId == to.AcademicYearId)
            .Select(c => new { c.CampusId, c.Name, c.CopiedFromClassId }).ToListAsync();
        var taken = existing.Select(e => $"{e.CampusId}|{e.Name}").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var alreadyCopied = existing.Where(e => e.CopiedFromClassId != null).Select(e => e.CopiedFromClassId!.Value).ToHashSet();

        var created = new List<Class>();
        foreach (var item in r.Items)
        {
            if (!sources.TryGetValue(item.SourceClassId, out var source) || source.AcademicYearId != from.AcademicYearId)
                throw ApiException.BadRequest($"Có lớp không thuộc năm học {from.Name}. Tải lại danh sách rồi chọn lại.");
            if (alreadyCopied.Contains(source.ClassId))
                throw ApiException.BadRequest($"Lớp {source.Name} đã có lớp tương ứng ở năm học {to.Name}. Bỏ lớp này khỏi danh sách.");
            if (!source.Campus.IsActive)
                throw ApiException.BadRequest($"{source.Campus.Name} đã ngừng hoạt động nên không tạo lớp mới được.");

            var name = Guard.Required(item.Name, "Tên lớp", 50);
            if (item.GradeLevel is < 6 or > 9) throw ApiException.BadRequest($"Lớp \"{name}\": khối chỉ từ 6 đến 9.");
            if (!taken.Add($"{source.CampusId}|{name}"))
                throw ApiException.BadRequest(
                    $"Lớp \"{name}\" đã có hoặc bị trùng trong danh sách ở {source.Campus.Name}, năm học {to.Name}. Tên lớp phải duy nhất trong phạm vi đó, đổi tên khác.");

            created.Add(new Class
            {
                CampusId = source.CampusId, AcademicYearId = to.AcademicYearId, Name = name, GradeLevel = item.GradeLevel,
                IsActive = true, CopiedFromClassId = source.ClassId, CreatedAt = clock.Now,
            });
        }

        db.Class.AddRange(created);
        await db.SaveChangesAsync();   // một lần lưu = một transaction
        return new RolloverCreateResult(created.Count, created.Select(c =>
            new ClassDto(c.ClassId, c.CampusId, sources[c.CopiedFromClassId!.Value].Campus.Name, to.AcademicYearId, to.Name, c.Name, c.GradeLevel, true, 0, null)).ToList());
    }

    /// <summary>
    /// 4.2.37: kết chuyển cả lớp theo kết quả năm học đã duyệt (BR-33), các lớp trong một transaction. Lên lớp: ghi danh vào lớp đích (khối kế tiếp,
    /// năm sau) từ ngày đầu năm mới; ở lại lớp: vào danh sách chờ xếp lớp của khối cũ tại phân hiệu cũ; hoàn thành chương trình lớp cuối cấp:
    /// tốt nghiệp (khóa tài khoản, BR-05). Lớp đã kết chuyển xong thì báo lỗi, không chạy lại; em đã có lớp năm sau thì bỏ qua. Còn em chưa có kết quả
    /// thì không lớp nào được kết chuyển.
    /// </summary>
    public async Task<RolloverMoveResult> MoveStudentsAsync(RolloverMoveRequest r)
    {
        if (r.Pairs is not { Count: > 0 }) throw ApiException.BadRequest("Chọn ít nhất một lớp để kết chuyển.");
        if (r.Pairs.Select(p => p.SourceClassId).Distinct().Count() != r.Pairs.Count)
            throw ApiException.BadRequest("Một lớp năm cũ xuất hiện hai lần trong danh sách kết chuyển.");

        var ids = r.Pairs.SelectMany(p => new[] { p.SourceClassId, p.TargetClassId ?? 0 }).Where(i => i != 0).Distinct().ToList();
        var classes = await db.Class.Include(c => c.AcademicYear).Include(c => c.Campus).Where(c => ids.Contains(c.ClassId)).ToDictionaryAsync(c => c.ClassId);
        var results = new List<RolloverMoveItemResult>();
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var p in r.Pairs)
        {
            if (!classes.TryGetValue(p.SourceClassId, out var source)) throw ApiException.BadRequest("Có lớp không tồn tại. Tải lại danh sách rồi chọn lại.");
            var year = source.AcademicYear;
            if (year.ResultsApprovedAt is null)
                throw ApiException.BadRequest($"Năm học {year.Name} chưa được Hiệu trưởng duyệt kết quả nên chưa kết chuyển được.");

            var nextYearId = await db.AcademicYear.Where(y => y.StartDate > year.StartDate).OrderBy(y => y.StartDate)
                .Select(y => (int?)y.AcademicYearId).FirstOrDefaultAsync();
            var pupils = await db.Enrollment.Where(EnrollmentRules.ActiveAt(year.EndDate))
                .Where(e => e.ClassId == source.ClassId && e.Student.Status == Studying)
                .Select(e => new
                {
                    e.StudentId, e.Student.Student.FullName,
                    Outcome = db.YearResult.Where(x => x.StudentId == e.StudentId && x.AcademicYearId == year.AcademicYearId).Select(x => x.Outcome).FirstOrDefault(),
                    Placed = db.Enrollment.Any(n => n.StudentId == e.StudentId && n.Class.AcademicYearId == nextYearId),
                    Waiting = e.Student.PendingGradeLevel != null,
                })
                .Distinct().ToListAsync();
            // Cùng cách tính "đã kết chuyển xong" với màn tổng quan: mọi em đã có lớp năm sau, đang chờ xếp lớp, hoặc đã tốt nghiệp.
            // Em đang chờ xếp lớp (ở lại lớp, hoặc hiệu phó vừa hủy lớp năm sau) do hiệu phó quyết: kết chuyển lại không đụng vào.
            var graduatedBefore = await db.Enrollment.AnyAsync(e => e.ClassId == source.ClassId && e.Reason == EnrollmentCloseReasons.Graduated);
            if ((pupils.Count > 0 || graduatedBefore) && pupils.All(x => x.Placed || x.Waiting))
                throw ApiException.BadRequest($"Lớp {source.Name} đã kết chuyển.");
            var undecided = pupils.FirstOrDefault(x => x.Outcome == null);
            if (undecided is not null)
                throw ApiException.BadRequest($"Lớp {source.Name}: {undecided.FullName} chưa có kết quả cuối năm (chưa duyệt kết quả hoặc còn chờ xét hè).");

            var promoted = pupils.Where(x => x.Outcome == Grading.Promoted && !x.Waiting).Select(x => x.StudentId).ToList();
            var retained = pupils.Where(x => x.Outcome == Grading.Retained && !x.Placed && !x.Waiting).Select(x => x.StudentId).ToList();
            var graduated = pupils.Where(x => x.Outcome == Grading.Graduated).Select(x => x.StudentId).ToList();

            var moved = 0;
            if (promoted.Count > 0)
            {
                if (p.TargetClassId is not int targetId || !classes.TryGetValue(targetId, out var target))
                    throw ApiException.BadRequest($"Lớp {source.Name}: chọn lớp năm mới cho học sinh lên lớp.");
                if (!target.IsActive) throw ApiException.BadRequest($"Lớp {target.Name} đã ngừng hoạt động nên không chuyển học sinh vào được.");
                if (target.CampusId != source.CampusId)
                    throw ApiException.BadRequest($"Học sinh lớp {source.Name} lên lớp thì vào lớp cùng phân hiệu {source.Campus.Name}; lớp {target.Name} thuộc phân hiệu khác.");
                if (target.AcademicYear.StartDate <= year.StartDate)
                    throw ApiException.BadRequest($"Lớp {target.Name} (năm học {target.AcademicYear.Name}) không thuộc năm học sau năm học {year.Name}.");
                if (RolloverRules.NextGrade(source.GradeLevel) != target.GradeLevel)
                    throw ApiException.BadRequest($"Học sinh lớp {source.Name} lên lớp thì vào lớp khối {source.GradeLevel + 1}; lớp {target.Name} thuộc khối {target.GradeLevel}.");

                var already = await db.Enrollment.Where(e => promoted.Contains(e.StudentId) && e.Class.AcademicYearId == target.AcademicYearId)
                    .Select(e => e.StudentId).Distinct().ToListAsync();
                var toMove = promoted.Except(already).ToList();
                db.Enrollment.AddRange(toMove.Select(id => new Enrollment
                {
                    StudentId = id, ClassId = target.ClassId, StartDate = target.AcademicYear.StartDate, CreatedAt = clock.Now,
                }));
                moved = toMove.Count;
            }

            // Ở lại lớp: chờ xếp lớp khối cũ tại phân hiệu cũ; hiệu phó phân hiệu xếp vào lớp năm mới.
            var stay = await db.StudentProfile.Where(s => retained.Contains(s.StudentId)).ToListAsync();
            foreach (var s in stay) { s.PendingGradeLevel = source.GradeLevel; s.PendingCampusId = source.CampusId; }
            await db.SaveChangesAsync();   // lưu từng lớp để lớp sau thấy ghi danh vừa tạo

            if (graduated.Count > 0) await enrollments.GraduateAsync(source.ClassId, new GraduateRequest(graduated));
            results.Add(new RolloverMoveItemResult(source.ClassId, p.TargetClassId, moved, stay.Count, graduated.Count));
        }
        await tx.CommitAsync();
        return new RolloverMoveResult(results.Sum(x => x.Promoted), results.Sum(x => x.Retained), results.Sum(x => x.Graduated), results);
    }

    /// <summary>Học sinh của một lớp năm cũ ở ngày cuối năm, kèm kết quả năm học và lớp năm mới em đã được xếp (để xem trước khi kết chuyển).</summary>
    public async Task<List<RolloverStudentDto>> StudentsAsync(int fromClassId, int toYearId)
    {
        var source = await db.Class.AsNoTracking().Include(c => c.AcademicYear).FirstOrDefaultAsync(c => c.ClassId == fromClassId)
                     ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        var (from, to) = await LoadYearsAsync(source.AcademicYearId, toYearId);

        var students = await db.Enrollment.AsNoTracking().Where(EnrollmentRules.ActiveAt(from.EndDate))
            .Where(e => e.ClassId == fromClassId && (e.Student.Status == Studying || (e.Student.Status == "Graduated" && e.Reason == EnrollmentCloseReasons.Graduated)))
            .Select(e => new
            {
                e.StudentId, e.Student.Student.PersonCode, e.Student.Student.FullName, Graduated = e.Student.Status == "Graduated",
                e.Student.Student.DateOfBirth, e.Student.Student.Gender, Waiting = e.Student.PendingGradeLevel != null,
                Outcome = db.YearResult.Where(r => r.StudentId == e.StudentId && r.AcademicYearId == from.AcademicYearId).Select(r => r.Outcome).FirstOrDefault(),
            })
            .Distinct().ToListAsync();
        var ids = students.Select(s => s.StudentId).ToList();
        var placed = await db.Enrollment.AsNoTracking()
            .Where(e => ids.Contains(e.StudentId) && e.Class.AcademicYearId == to.AcademicYearId)
            .Select(e => new { e.StudentId, e.ClassId, ClassName = e.Class.Name })
            .ToListAsync();
        var byStudent = placed.GroupBy(p => p.StudentId).ToDictionary(g => g.Key, g => g.First());

        return students.OrderBy(s => s.FullName).Select(s =>
        {
            var p = byStudent.GetValueOrDefault(s.StudentId);
            return new RolloverStudentDto(s.StudentId, s.PersonCode, s.FullName, p?.ClassId, p?.ClassName, s.Graduated, s.DateOfBirth, s.Gender,
                s.Outcome, s.Waiting && p is null);
        }).ToList();
    }

    /// <summary>
    /// Hoàn tác kết chuyển một lớp khi năm mới chưa bắt đầu: bỏ ghi danh năm mới mở từ ngày đầu năm của học sinh lên lớp, đưa học sinh ở lại
    /// chưa được xếp ra khỏi danh sách chờ. Học sinh đã tốt nghiệp không hoàn tác.
    /// </summary>
    public async Task<int> UndoAsync(RolloverUndoRequest r)
    {
        var source = await db.Class.AsNoTracking().Include(c => c.AcademicYear).FirstOrDefaultAsync(c => c.ClassId == r.SourceClassId)
                     ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        var (from, to) = await LoadYearsAsync(source.AcademicYearId, r.ToYearId);
        if (to.StartDate <= clock.Today)
            throw ApiException.BadRequest($"Năm học {to.Name} đã bắt đầu nên không hoàn tác được. Dùng Chuyển lớp hoặc Rời lớp ở màn Xếp lớp.");

        var ids = await db.Enrollment.Where(EnrollmentRules.ActiveAt(from.EndDate)).Where(e => e.ClassId == source.ClassId)
            .Select(e => e.StudentId).Distinct().ToListAsync();
        var created = await db.Enrollment.Where(e => ids.Contains(e.StudentId) && e.Class.AcademicYearId == to.AcademicYearId
                                                    && e.StartDate == to.StartDate && e.EndDate == null).ToListAsync();
        var waiting = await db.StudentProfile.Where(s => ids.Contains(s.StudentId) && s.PendingGradeLevel != null
                                                        && !s.Enrollment.Any(e => e.Class.AcademicYearId == to.AcademicYearId)).ToListAsync();
        db.Enrollment.RemoveRange(created);
        foreach (var s in waiting) { s.PendingGradeLevel = null; s.PendingCampusId = null; }
        await db.SaveChangesAsync();
        return created.Count + waiting.Count;
    }

    private async Task<(AcademicYear From, AcademicYear To)> LoadYearsAsync(int fromYearId, int toYearId)
    {
        var from = await db.AcademicYear.AsNoTracking().FirstOrDefaultAsync(y => y.AcademicYearId == fromYearId)
                   ?? throw ApiException.BadRequest("Chọn năm học nguồn.");
        var to = await db.AcademicYear.AsNoTracking().FirstOrDefaultAsync(y => y.AcademicYearId == toYearId)
                 ?? throw ApiException.BadRequest("Chọn năm học đích.");
        if (to.StartDate <= from.StartDate)
            throw ApiException.BadRequest($"Năm học đích ({to.Name}) phải sau năm học nguồn ({from.Name}).");
        return (from, to);
    }
}
