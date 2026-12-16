using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Text;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Iam.Services;
using MSMS.Api.Modules.Sch.Dtos;

namespace MSMS.Api.Modules.Sch.Services;

/// <summary>SCH-05: danh sách học sinh của lớp, ghi danh, chuyển lớp giữa năm, kết thúc ghi danh (BR-09).</summary>
public sealed class EnrollmentService(MsmsDbContext db, IClock clock, CurrentUser user, ScopeResolver scope,
    AuditWriter audit, SessionService sessions)
{
    private const string Studying = "Studying";

    /// <summary>4.2.29 / 4.2.33: học sinh có ghi danh hiệu lực của lớp tại ngày xem (mặc định hôm nay).</summary>
    public async Task<RosterDto> GetRosterAsync(int classId, DateOnly? date)
    {
        var cls = await db.Class.AsNoTracking().Include(c => c.AcademicYear).FirstOrDefaultAsync(c => c.ClassId == classId)
                  ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        await EnsureCanReadRosterAsync(cls);

        var on = date ?? EnrollmentRules.DefaultViewDate(clock.Today, cls.AcademicYear.StartDate);
        var students = await db.Enrollment.AsNoTracking().RosterAt(classId, on)
            .OrderBy(e => e.Student.Student.FullName)
            .Select(e => new RosterItemDto(e.EnrollmentId, e.StudentId, e.Student.Student.PersonCode, e.Student.Student.FullName,
                e.Student.Student.DateOfBirth, e.Student.Student.Gender, e.StartDate, e.EndDate, e.Reason))
            .ToListAsync();
        return new RosterDto(cls.ClassId, cls.Name, on, students);
    }

    /// <summary>
    /// Học sinh đang học chưa có ghi danh còn hiệu lực trong năm học. Có khối và phân hiệu thì là danh sách chờ xếp lớp của khối đó
    /// tại phân hiệu đó (học sinh mới tiếp nhận, học sinh ở lại lớp sau kết chuyển), lấy ĐỦ mọi em để chia lớp không sót ai;
    /// không có thì tìm theo tên, mã, số định danh, tối đa <paramref name="limit"/> kết quả.
    /// <paramref name="onDate"/> là ngày hiệu lực định xếp (mặc định hôm nay): em rời lớp trước ngày đó thì được tính là chưa có lớp.
    /// </summary>
    public async Task<List<StudentCandidateDto>> FindCandidatesAsync(int yearId, string? search, int limit = 30, byte? gradeLevel = null, int? campusId = null, DateOnly? onDate = null)
    {
        limit = Math.Clamp(limit, 1, 500);
        var from = onDate ?? clock.Today;
        var q = TextNormalizer.Normalize(search);
        var query = await scope.FilterStudentsAsync(db.StudentProfile.AsNoTracking());
        if (gradeLevel is not null || campusId is not null)
        {
            if (gradeLevel is null || campusId is null) throw ApiException.BadRequest("Chọn cả khối và phân hiệu để xem danh sách chờ xếp lớp.");
            await scope.EnsureCanManagePupilsAsync(campusId.Value);
            query = query.Where(s => s.PendingGradeLevel == gradeLevel && s.PendingCampusId == campusId);
        }
        var ordered = query
            .Where(s => s.Status == Studying)
            .Where(s => !s.Enrollment.Any(e => e.Class.AcademicYearId == yearId && (e.EndDate == null || e.EndDate >= from)))
            .Where(s => q == "" || SearchCollation.Fold(s.Student.FullName)!.Contains(SearchCollation.Fold(q)!) || s.Student.PersonCode.Contains(q)
                        || (s.Student.NationalId != null && s.Student.NationalId.Contains(q)))
            .OrderBy(s => s.Student.FullName);
        return await (gradeLevel is null ? ordered.Take(limit) : ordered)
            .Select(s => new StudentCandidateDto(s.StudentId, s.Student.PersonCode, s.Student.FullName, s.Student.DateOfBirth, s.Student.Gender,
                s.PendingGradeLevel, s.EntranceScore,
                db.YearResult.Where(r => r.StudentId == s.StudentId).OrderByDescending(r => r.AcademicYear.StartDate)
                    .Select(r => r.Outcome).FirstOrDefault() == Grading.Retained))
            .ToListAsync();
    }

    /// <summary>
    /// Đề xuất chia tự động danh sách chờ xếp lớp vào các lớp được chọn (cùng năm, phân hiệu, khối): cân sĩ số, nam nữ và điểm khảo sát
    /// (<see cref="PlacementRules"/>). Chưa lưu gì; hiệu phó xem lại, chỉnh rồi xác nhận bằng <see cref="ApplyPlacementAsync"/>.
    /// </summary>
    public async Task<List<PlacementClassDto>> AutoPlanAsync(AutoPlacementRequest r)
    {
        await scope.EnsureCanManagePupilsAsync(r.CampusId);
        var classIds = r.ClassIds?.Distinct().ToList() ?? [];
        if (classIds.Count == 0) throw ApiException.BadRequest("Chọn ít nhất một lớp để chia.");
        var classes = await db.Class.AsNoTracking().Include(c => c.AcademicYear).Where(c => classIds.Contains(c.ClassId)).ToListAsync();
        if (classes.Count != classIds.Count || classes.Any(c => c.AcademicYearId != r.YearId || c.CampusId != r.CampusId || c.GradeLevel != r.GradeLevel))
            throw ApiException.BadRequest($"Chỉ chọn lớp khối {r.GradeLevel} của phân hiệu và năm học đang xem.");
        var inactive = classes.FirstOrDefault(c => !c.IsActive);
        if (inactive is not null) throw ApiException.BadRequest($"Lớp {inactive.Name} đã ngừng hoạt động. Bỏ lớp này khỏi danh sách.");

        var on = EnrollmentRules.DefaultViewDate(clock.Today, classes[0].AcademicYear.StartDate);
        var current = await db.Enrollment.AsNoTracking().Where(EnrollmentRules.ActiveAt(on)).Where(e => classIds.Contains(e.ClassId))
            .Select(e => new { e.ClassId, e.Student.Student.Gender, e.Student.EntranceScore }).ToListAsync();
        var waiting = await FindCandidatesAsync(r.YearId, null, 500, r.GradeLevel, r.CampusId);
        if (waiting.Count == 0) throw ApiException.BadRequest($"Không còn học sinh khối {r.GradeLevel} nào chờ xếp lớp ở phân hiệu này.");

        var plan = PlacementRules.Distribute(
            // Em ở lại lớp xếp theo thứ tự còn lại như em chưa có điểm (BR-34): điểm khảo sát đầu vào lớp 6 không còn phản ánh trình độ.
            waiting.Select(w => new PlacementPupil(w.StudentId, w.FullName, w.Gender, w.Retained ? null : w.EntranceScore)),
            classes.Select(c =>
            {
                var rows = current.Where(x => x.ClassId == c.ClassId).ToList();
                return new PlacementClass(c.ClassId, rows.Count, rows.Count(x => x.Gender == "Male"), rows.Count(x => x.Gender == "Female"),
                    rows.Sum(x => x.EntranceScore ?? 0));
            }), r.BalanceScore, r.BalanceGender);
        var byId = waiting.ToDictionary(w => w.StudentId);
        return classes.OrderBy(c => c.Name).Select(c =>
        {
            var rows = current.Where(x => x.ClassId == c.ClassId).ToList();
            var added = plan.Where(p => p.ClassId == c.ClassId).Select(p => byId[p.StudentId])
                .Select(w => new PlacementPupilDto(w.StudentId, w.PersonCode, w.FullName, w.Gender, w.EntranceScore, w.Retained)).ToList();
            return new PlacementClassDto(c.ClassId, c.Name, rows.Count,
                rows.Count(x => x.Gender == "Male") + added.Count(a => a.Gender == "Male"),
                rows.Count(x => x.Gender == "Female") + added.Count(a => a.Gender == "Female"), added);
        }).ToList();
    }

    /// <summary>Số học sinh chờ xếp lớp trong năm học theo phân hiệu và khối, trong phạm vi hiệu phó (số trên tab và nút chọn khối).</summary>
    public async Task<List<WaitingCountDto>> WaitingCountsAsync(int yearId)
    {
        var today = clock.Today;
        var query = await scope.FilterStudentsAsync(db.StudentProfile.AsNoTracking());
        return await query
            .Where(s => s.Status == Studying && s.PendingGradeLevel != null && s.PendingCampusId != null)
            .Where(s => !s.Enrollment.Any(e => e.Class.AcademicYearId == yearId && (e.EndDate == null || e.EndDate >= today)))
            .GroupBy(s => new { CampusId = s.PendingCampusId!.Value, GradeLevel = s.PendingGradeLevel!.Value })
            .Select(g => new WaitingCountDto(g.Key.CampusId, g.Key.GradeLevel, g.Count()))
            .ToListAsync();
    }

    /// <summary>
    /// Bảng chia lớp đầu năm: các lớp đang hoạt động của khối tại phân hiệu trong năm học (kèm sĩ số, nam nữ, điểm khảo sát của học sinh đang học)
    /// và học sinh chờ xếp lớp của khối đó. Hiệu phó kéo thả hoặc chia tự động trên bảng rồi xác nhận bằng <see cref="ApplyPlacementAsync"/>.
    /// </summary>
    public async Task<PlacementBoardDto> BoardAsync(int yearId, int campusId, byte gradeLevel)
    {
        await scope.EnsureCanManagePupilsAsync(campusId);
        var year = await db.AcademicYear.AsNoTracking().FirstOrDefaultAsync(y => y.AcademicYearId == yearId)
                   ?? throw ApiException.NotFound("Không tìm thấy năm học.");
        var classes = await db.Class.AsNoTracking()
            .Where(c => c.AcademicYearId == yearId && c.CampusId == campusId && c.GradeLevel == gradeLevel && c.IsActive)
            .OrderBy(c => c.Name).Select(c => new { c.ClassId, c.Name }).ToListAsync();
        var classIds = classes.Select(c => c.ClassId).ToList();
        var on = EnrollmentRules.DefaultViewDate(clock.Today, year.StartDate);
        var current = await db.Enrollment.AsNoTracking().Where(EnrollmentRules.ActiveAt(on)).Where(e => classIds.Contains(e.ClassId))
            .Select(e => new { e.ClassId, e.Student.Student.Gender, e.Student.EntranceScore }).ToListAsync();
        var waiting = await FindCandidatesAsync(yearId, null, 500, gradeLevel, campusId);
        return new PlacementBoardDto(
            classes.Select(c =>
            {
                var rows = current.Where(x => x.ClassId == c.ClassId).ToList();
                return new PlacementBoardClassDto(c.ClassId, c.Name, rows.Count, rows.Count(x => x.Gender == "Male"), rows.Count(x => x.Gender == "Female"),
                    rows.Sum(x => x.EntranceScore ?? 0), rows.Count(x => x.EntranceScore != null));
            }).ToList(),
            waiting.OrderByDescending(w => w.EntranceScore ?? -1).ThenBy(w => w.FullName)
                .Select(w => new PlacementPupilDto(w.StudentId, w.PersonCode, w.FullName, w.Gender, w.EntranceScore, w.Retained)).ToList());
    }

    /// <summary>Xác nhận chia lớp: ghi danh mọi học sinh vào lớp đã chọn trong một transaction; một em lỗi thì không ghi em nào.</summary>
    public async Task<int> ApplyPlacementAsync(PlacementApplyRequest r)
    {
        if (r.Items is not { Count: > 0 }) throw ApiException.BadRequest("Chưa có học sinh nào để xếp lớp.");
        if (r.Items.Select(i => i.StudentId).Distinct().Count() != r.Items.Count)
            throw ApiException.BadRequest("Một học sinh xuất hiện hai lần trong danh sách chia lớp.");
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var g in r.Items.GroupBy(i => i.ClassId))
            await EnrollManyAsync(g.Key, new EnrollManyRequest(g.Select(i => i.StudentId).ToList(), r.StartDate));
        await tx.CommitAsync();
        return r.Items.Count;
    }

    /// <summary>4.2.30: ghi danh học sinh vào lớp; để trống ngày kết thúc nghĩa là tới hết năm học.</summary>
    public async Task EnrollAsync(int classId, EnrollRequest r)
    {
        var cls = await db.Class.Include(c => c.AcademicYear).FirstOrDefaultAsync(c => c.ClassId == classId)
                  ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        if (!cls.IsActive) throw ApiException.BadRequest("Lớp đã ngừng hoạt động. Kích hoạt lại lớp trước khi xếp lớp.");
        await scope.EnsureCanManagePupilsAsync(cls.CampusId);
        var student = await db.StudentProfile.Include(s => s.Student).FirstOrDefaultAsync(s => s.StudentId == r.StudentId)
                      ?? throw ApiException.BadRequest("Không tìm thấy học sinh. Chọn lại học sinh từ danh sách.");
        if (student.Status != Studying)
            throw ApiException.BadRequest($"{student.Student.FullName} không còn ở trạng thái Đang học nên không xếp lớp được.");

        EnsureInYear(cls.AcademicYear, r.StartDate);
        await EnsureNoOverlapAsync(student, cls.AcademicYear, r.StartDate);
        EnsureWaitingGrade(student, cls);

        db.Enrollment.Add(new Enrollment { StudentId = r.StudentId, ClassId = classId, StartDate = r.StartDate, CreatedAt = clock.Now });
        student.PendingGradeLevel = null;   // đã có lớp thì ra khỏi danh sách chờ xếp lớp
        student.PendingCampusId = null;
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// 4.2.31: chuyển lớp giữa năm trong một transaction, chỉ trong cùng khối và cùng năm học. Ghi danh cũ kết thúc vào ngày liền trước ngày hiệu lực,
    /// ghi danh mới mở từ ngày hiệu lực; dữ liệu đã phát sinh ở lớp cũ giữ nguyên (BR-09).
    /// </summary>
    public async Task TransferAsync(int enrollmentId, TransferRequest r)
    {
        var old = await FindEnrollmentAsync(enrollmentId);
        var target = await db.Class.Include(c => c.AcademicYear).FirstOrDefaultAsync(c => c.ClassId == r.ToClassId)
                     ?? throw ApiException.BadRequest("Chọn lớp muốn chuyển đến.");
        await scope.EnsureCanManagePupilsAsync(old.Class.CampusId);
        await scope.EnsureCanManagePupilsAsync(target.CampusId);
        await EnsureNoAttendanceFromAsync(old, r.EffectiveDate);
        TransferCore(old, target, r.EffectiveDate);

        await using var tx = await db.Database.BeginTransactionAsync();
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>Chuyển lớp giữa năm cho nhiều học sinh cùng lúc tới một lớp, cùng ngày hiệu lực. Một em sai thì không chuyển em nào.</summary>
    public async Task TransferManyAsync(TransferManyRequest r)
    {
        if (r.EnrollmentIds is not { Count: > 0 }) throw ApiException.BadRequest("Chọn ít nhất một học sinh để chuyển lớp.");
        var target = await db.Class.Include(c => c.AcademicYear).FirstOrDefaultAsync(c => c.ClassId == r.ToClassId)
                     ?? throw ApiException.BadRequest("Chọn lớp muốn chuyển đến.");
        var items = await LoadManyAsync(r.EnrollmentIds);
        await scope.EnsureCanManagePupilsAsync(target.CampusId);
        foreach (var campusId in items.Select(i => i.Class.CampusId).Distinct()) await scope.EnsureCanManagePupilsAsync(campusId);
        foreach (var old in items)
        {
            await EnsureNoAttendanceFromAsync(old, r.EffectiveDate);
            try { TransferCore(old, target, r.EffectiveDate); }
            catch (ApiException ex) { throw ApiException.BadRequest($"{old.Student.Student.FullName}: {ex.Message}"); }
        }
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>Kiểm tra rồi đánh dấu chuyển lớp trên các thực thể đang theo dõi; chưa lưu.</summary>
    private void TransferCore(Enrollment old, Class target, DateOnly effectiveDate)
    {
        // Kiểm trạng thái hồ sơ trước để nêu đúng lý do; em rời trường thì ghi danh vốn đã bị đóng nên đường "đã rời lớp" bên dưới cũng chặn, nhưng không nói rõ.
        if (old.Student.Status != Studying)
            throw ApiException.BadRequest(old.Student.Status switch
            {
                "Transferred" => "Học sinh đã chuyển trường nên không chuyển lớp được.",
                "Graduated" => "Học sinh đã tốt nghiệp nên không chuyển lớp được.",
                _ => "Chỉ chuyển lớp được học sinh đang học.",
            });
        if (old.EndDate != null)
            throw ApiException.BadRequest("Học sinh này đã rời lớp hoặc đã có lịch chuyển lớp. Chỉ chuyển lớp được học sinh đang ở lớp.");
        if (target.ClassId == old.ClassId) throw ApiException.BadRequest("Lớp chuyển đến trùng lớp hiện tại. Chọn lớp khác.");
        if (target.AcademicYearId != old.Class.AcademicYearId)
            throw ApiException.BadRequest("Chỉ chuyển lớp trong cùng năm học. Sang năm mới dùng Kết chuyển năm học.");
        if (target.GradeLevel != old.Class.GradeLevel)
            throw ApiException.BadRequest($"Chỉ chuyển lớp trong cùng khối. Lớp {target.Name} thuộc khối {target.GradeLevel}, học sinh đang học khối {old.Class.GradeLevel}.");
        if (!target.IsActive) throw ApiException.BadRequest("Lớp chuyển đến đã ngừng hoạt động. Chọn lớp khác.");
        EnsureInYear(target.AcademicYear, effectiveDate);

        EffectivePeriod.CloseBefore(old, effectiveDate);
        old.Reason = EnrollmentCloseReasons.ClassTransfer;
        db.Enrollment.Add(new Enrollment { StudentId = old.StudentId, ClassId = target.ClassId, StartDate = effectiveDate, CreatedAt = clock.Now });
    }

    /// <summary>
    /// Không chuyển lùi ngày qua những buổi em đã được điểm danh ở lớp cũ: nếu không thì hồ sơ nói em học lớp mới còn điểm danh nói em ở lớp cũ.
    /// </summary>
    private async Task EnsureNoAttendanceFromAsync(Enrollment old, DateOnly effectiveDate)
    {
        var last = await db.AttendanceRecord
            .Where(a => a.StudentId == old.StudentId && a.Session.ClassId == old.ClassId && a.Session.SessionDate >= effectiveDate)
            .MaxAsync(a => (DateOnly?)a.Session.SessionDate);
        if (last is { } date)
            throw ApiException.BadRequest(
                $"{old.Student.Student.FullName} đã được điểm danh ở lớp {old.Class.Name} đến ngày {date:dd/MM/yyyy}. Chọn ngày hiệu lực từ {date.AddDays(1):dd/MM/yyyy}.");
    }

    private async Task<List<Enrollment>> LoadManyAsync(IEnumerable<int> enrollmentIds)
    {
        var ids = enrollmentIds.Distinct().ToList();
        var items = await db.Enrollment.Include(e => e.Class).ThenInclude(c => c.AcademicYear).Include(e => e.Student).ThenInclude(s => s.Student)
            .Where(e => ids.Contains(e.EnrollmentId)).ToListAsync();
        if (items.Count != ids.Count) throw ApiException.NotFound("Không tìm thấy học sinh trong lớp. Tải lại danh sách rồi chọn lại.");
        return items;
    }

    /// <summary>
    /// Ghi danh nhiều học sinh vào một lớp cùng ngày hiệu lực, trong một lần lưu: một em không hợp lệ thì không ghi danh em nào
    /// và báo rõ tên em đó.
    /// </summary>
    public async Task EnrollManyAsync(int classId, EnrollManyRequest r)
    {
        if (r.StudentIds is not { Count: > 0 }) throw ApiException.BadRequest("Chọn ít nhất một học sinh để xếp lớp.");
        var cls = await db.Class.Include(c => c.AcademicYear).FirstOrDefaultAsync(c => c.ClassId == classId)
                  ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        if (!cls.IsActive) throw ApiException.BadRequest("Lớp đã ngừng hoạt động. Kích hoạt lại lớp trước khi xếp lớp.");
        await scope.EnsureCanManagePupilsAsync(cls.CampusId);
        EnsureInYear(cls.AcademicYear, r.StartDate);

        var ids = r.StudentIds.Distinct().ToList();
        var students = await db.StudentProfile.Include(s => s.Student).Where(s => ids.Contains(s.StudentId)).ToListAsync();
        if (students.Count != ids.Count) throw ApiException.BadRequest("Có học sinh không tồn tại. Tải lại danh sách rồi chọn lại.");
        foreach (var s in students)
        {
            if (s.Status != Studying)
                throw ApiException.BadRequest($"{s.Student.FullName} không còn ở trạng thái Đang học nên không xếp lớp được.");
            await EnsureNoOverlapAsync(s, cls.AcademicYear, r.StartDate);
            EnsureWaitingGrade(s, cls);
        }

        db.Enrollment.AddRange(students.Select(s => new Enrollment { StudentId = s.StudentId, ClassId = classId, StartDate = r.StartDate, CreatedAt = clock.Now }));
        foreach (var s in students) { s.PendingGradeLevel = null; s.PendingCampusId = null; }
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// 4.2.32: kết thúc ghi danh đang mở, ngày kết thúc là ngày thao tác (BR-09). Chuyển trường hoặc tốt nghiệp đồng thời đổi trạng thái học sinh,
    /// khóa tài khoản học sinh (BR-05) và kết thúc MỌI ghi danh còn lại của em: ghi danh đang hiệu lực thì đóng, ghi danh chưa bắt đầu
    /// (ví dụ lớp năm sau tạo bởi kết chuyển) thì bỏ hẳn vì chưa từng có hiệu lực.
    /// </summary>
    public async Task CloseAsync(int enrollmentId, CloseEnrollmentRequest r)
    {
        if (!EnrollmentCloseReasons.All.Contains(r.Reason))
            throw ApiException.BadRequest("Chọn lý do rời lớp: chuyển lớp, chuyển trường hoặc tốt nghiệp.");
        var e = await FindEnrollmentAsync(enrollmentId);
        await scope.EnsureCanManagePupilsAsync(e.Class.CampusId);
        if (e.EndDate != null) throw ApiException.BadRequest("Học sinh này đã rời lớp từ trước.");

        await using var tx = await db.Database.BeginTransactionAsync();
        var lockedAccountId = await CloseCoreAsync(e, r.Reason, clock.Today);
        AuditLocks(lockedAccountId is int locked ? [locked] : [], r.Reason, [enrollmentId]);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        if (lockedAccountId is int id) await sessions.RevokeAllAsync(id);
    }

    /// <summary>Kết thúc ghi danh của nhiều học sinh cùng lý do trong một transaction; một em sai thì không kết thúc em nào.</summary>
    public async Task CloseManyAsync(CloseManyRequest r)
    {
        if (!EnrollmentCloseReasons.All.Contains(r.Reason))
            throw ApiException.BadRequest("Chọn lý do rời lớp: chuyển lớp, chuyển trường hoặc tốt nghiệp.");
        if (r.EnrollmentIds is not { Count: > 0 }) throw ApiException.BadRequest("Chọn ít nhất một học sinh để cho rời lớp.");
        var items = await LoadManyAsync(r.EnrollmentIds);
        foreach (var campusId in items.Select(i => i.Class.CampusId).Distinct()) await scope.EnsureCanManagePupilsAsync(campusId);
        var bad = items.FirstOrDefault(e => e.EndDate != null);
        if (bad is not null) throw ApiException.BadRequest($"{bad.Student.Student.FullName}: đã rời lớp từ trước.");

        var today = clock.Today;
        var locked = new List<int>();
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var e in items)
            if (await CloseCoreAsync(e, r.Reason, today) is int accountId) locked.Add(accountId);
        AuditLocks(locked, r.Reason, r.EnrollmentIds);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        foreach (var id in locked) await sessions.RevokeAllAsync(id);
    }

    /// <summary>Ghi nhật ký khóa tài khoản: thao tác hàng loạt chỉ ghi MỘT bản ghi kèm danh sách ID (BR-28). Không có tài khoản nào bị khóa thì không ghi.</summary>
    private void AuditLocks(IReadOnlyCollection<int> accountIds, string reason, IEnumerable<int> enrollmentIds)
    {
        if (accountIds.Count == 0) return;
        audit.Add(AuditCategories.Account, accountIds.Count == 1 ? AuditActions.LockAccount : AuditActions.BulkLockAccounts, accountIds,
            ("Lý do", AuditLabels.CloseReason(reason)), ("Mã xếp lớp", enrollmentIds));
    }

    /// <summary>Đặt ngày kết thúc cho một ghi danh (và khóa tài khoản nếu em rời trường); chưa lưu. Trả về tài khoản vừa khóa để bên gọi ghi nhật ký và hủy phiên sau khi lưu.</summary>
    private async Task<int?> CloseCoreAsync(Enrollment e, string reason, DateOnly today)
    {
        var leaving = reason != EnrollmentCloseReasons.ClassTransfer;
        // Tốt nghiệp chỉ có ở khối cuối cấp, cùng quy tắc với GraduateAsync; khối thấp hơn mà em rời trường thì chọn Chuyển trường.
        if (reason == EnrollmentCloseReasons.Graduated && RolloverRules.NextGrade(e.Class.GradeLevel) is not null)
            throw ApiException.BadRequest($"Lớp {e.Class.Name} chưa phải khối cuối cấp nên không cho tốt nghiệp được. Em rời trường thì chọn lý do Chuyển trường.");

        if (!leaving && e.StartDate > today)
        {
            await CancelNotStartedAsync(e, today);
            return null;
        }

        DateOnly leftDate;
        if (leaving && e.StartDate > today)
        {
            db.Enrollment.Remove(e);   // chưa bắt đầu thì không có gì để đóng, em đã rời trường
            leftDate = today;
        }
        else
        {
            var endDate = e.StartDate > today ? e.StartDate : today;   // ghi danh chưa hiệu lực thì rút về đúng ngày bắt đầu
            var yearEnd = e.Class.AcademicYear.EndDate;
            e.EndDate = endDate > yearEnd ? yearEnd : endDate;          // đóng sau khi hết năm học thì ghi đúng ngày cuối năm học
            e.Reason = reason;
            leftDate = e.EndDate.Value;
        }

        // Rời lớp mà chưa xếp lớp mới giữa năm: vào danh sách chờ của đúng khối, phân hiệu để chia lớp không sót (SCH-05).
        if (!leaving && today < e.Class.AcademicYear.EndDate && !await db.Enrollment.Where(EnrollmentRules.OpenOrUpcoming(today))
                .AnyAsync(x => x.StudentId == e.StudentId && x.EnrollmentId != e.EnrollmentId))
        {
            e.Student.PendingGradeLevel = e.Class.GradeLevel;
            e.Student.PendingCampusId = e.Class.CampusId;
        }

        if (!leaving) return null;
        await EndOtherEnrollmentsAsync(e.StudentId, e.EnrollmentId, today, reason);
        return await MarkLeftAsync(e.Student, reason, leftDate);
    }

    /// <summary>
    /// Rời lớp trên ghi danh chưa bắt đầu là hủy nó (chưa từng có hiệu lực, để lại thì em nằm trong lớp đúng một ngày). Nếu đó là lịch chuyển lớp
    /// (lớp cũ kết thúc ngay ngày liền trước và em vẫn đang ở lớp đó) thì mở lại lớp cũ; không thì em vào danh sách chờ xếp lớp.
    /// </summary>
    private async Task CancelNotStartedAsync(Enrollment e, DateOnly today)
    {
        var dayBefore = e.StartDate.AddDays(-1);
        var previous = dayBefore < today ? null : await db.Enrollment.FirstOrDefaultAsync(x => x.StudentId == e.StudentId && x.EnrollmentId != e.EnrollmentId
            && x.Class.AcademicYearId == e.Class.AcademicYearId && x.EndDate == dayBefore && x.Reason == EnrollmentCloseReasons.ClassTransfer);
        db.Enrollment.Remove(e);
        if (previous is not null)
        {
            previous.EndDate = null;
            previous.Reason = null;
        }
        // Chỉ xét ghi danh từ năm học của lớp bị hủy trở đi: kết chuyển trước ngày cuối năm thì lớp năm cũ còn mở, em vẫn phải vào danh sách chờ.
        else if (!await db.Enrollment.Where(EnrollmentRules.OpenOrUpcoming(today))
                     .AnyAsync(x => x.StudentId == e.StudentId && x.EnrollmentId != e.EnrollmentId
                                    && x.Class.AcademicYear.StartDate >= e.Class.AcademicYear.StartDate))
        {
            e.Student.PendingGradeLevel = e.Class.GradeLevel;
            e.Student.PendingCampusId = e.Class.CampusId;
        }
    }

    /// <summary>Đổi hồ sơ sang đã rời trường, ra khỏi danh sách chờ xếp lớp và khóa tài khoản; trả về tài khoản vừa khóa.</summary>
    private async Task<int?> MarkLeftAsync(StudentProfile student, string reason, DateOnly leftDate)
    {
        student.Status = reason == EnrollmentCloseReasons.Graduated ? "Graduated" : "Transferred";
        student.LeftDate = leftDate;
        student.PendingGradeLevel = null;
        student.PendingCampusId = null;
        var account = await db.Account.FirstOrDefaultAsync(a => a.PersonId == student.StudentId);
        if (account is not { Status: not AccountStatuses.Locked }) return null;
        account.Status = AccountStatuses.Locked;
        return account.AccountId;
    }

    /// <summary>
    /// Chuyển trường (PPL-02) cho học sinh đang học, kể cả em chưa có lớp: đang chờ xếp lớp, vừa rời lớp hoặc đã hẹn chuyển lớp. Em đang ở lớp
    /// thì đóng ghi danh như Rời lớp; em còn lại thì đóng hoặc bỏ mọi ghi danh chưa kết thúc. Một lần lưu cho cả danh sách. Người gọi kiểm phạm vi.
    /// </summary>
    public async Task TransferOutAsync(IReadOnlyCollection<StudentProfile> students)
    {
        const string reason = EnrollmentCloseReasons.SchoolTransfer;
        var today = clock.Today;
        var ids = students.Select(s => s.StudentId).ToList();
        var active = await db.Enrollment.Include(e => e.Class).ThenInclude(c => c.AcademicYear).Include(e => e.Student)
            .Where(EnrollmentRules.ActiveAt(today)).Where(e => ids.Contains(e.StudentId) && e.EndDate == null).ToListAsync();

        var locked = new List<int>();
        var closed = new List<int>();
        await using var tx = await db.Database.BeginTransactionAsync();
        foreach (var student in students)
        {
            int? accountId;
            var current = active.FirstOrDefault(e => e.StudentId == student.StudentId);
            if (current is not null)
            {
                closed.Add(current.EnrollmentId);
                accountId = await CloseCoreAsync(current, reason, today);
            }
            else
            {
                closed.AddRange(await EndOtherEnrollmentsAsync(student.StudentId, 0, today, reason));
                accountId = await MarkLeftAsync(student, reason, today);
            }
            if (accountId is int lockedId) locked.Add(lockedId);
        }
        AuditLocks(locked, reason, closed);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        foreach (var id in locked) await sessions.RevokeAllAsync(id);
    }

    /// <summary>
    /// Kết chuyển lớp 9 (gọi từ kết chuyển theo kết quả năm học): cho các học sinh hoàn thành chương trình tốt nghiệp (không có khối 10). Mỗi em: ghi danh đóng vào cuối năm học với lý do Tốt nghiệp,
    /// hồ sơ chuyển sang Đã tốt nghiệp, tài khoản khóa (BR-05), ghi danh năm sau (nếu đã xếp) bị bỏ. Không hoàn tác từ màn kết chuyển.
    /// </summary>
    public async Task<int> GraduateAsync(int classId, GraduateRequest r)
    {
        if (r.StudentIds is not { Count: > 0 }) throw ApiException.BadRequest("Chọn ít nhất một học sinh để cho tốt nghiệp.");
        var cls = await db.Class.Include(c => c.AcademicYear).FirstOrDefaultAsync(c => c.ClassId == classId)
                  ?? throw ApiException.NotFound("Không tìm thấy lớp.");
        if (RolloverRules.NextGrade(cls.GradeLevel) is not null)
            throw ApiException.BadRequest($"Lớp {cls.Name} chưa phải khối cuối cấp nên không cho tốt nghiệp được.");

        var year = cls.AcademicYear;
        var wanted = r.StudentIds.Distinct().ToList();
        var enrollments = await db.Enrollment.Include(e => e.Student).Where(EnrollmentRules.ActiveAt(year.EndDate))
            .Where(e => e.ClassId == classId && e.Student.Status == Studying && wanted.Contains(e.StudentId))
            .ToListAsync();
        if (enrollments.Select(e => e.StudentId).Distinct().Count() != wanted.Count)
            throw ApiException.BadRequest("Có học sinh không còn học ở lớp này. Tải lại danh sách rồi chọn lại.");

        var today = clock.Today;
        var lockedIds = new List<int>();
        // Kết chuyển gọi trong transaction của nó thì dùng chung transaction đó.
        await using var tx = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync() : null;
        foreach (var e in enrollments)
        {
            e.EndDate = year.EndDate;
            e.Reason = EnrollmentCloseReasons.Graduated;
            await EndOtherEnrollmentsAsync(e.StudentId, e.EnrollmentId, today, EnrollmentCloseReasons.Graduated);
            e.Student.Status = "Graduated";
            e.Student.LeftDate = year.EndDate;
            var account = await db.Account.FirstOrDefaultAsync(a => a.PersonId == e.StudentId);
            if (account is { Status: not AccountStatuses.Locked })
            {
                account.Status = AccountStatuses.Locked;
                lockedIds.Add(account.AccountId);
            }
        }
        AuditLocks(lockedIds, EnrollmentCloseReasons.Graduated, enrollments.Select(e => e.EnrollmentId));
        await db.SaveChangesAsync();
        if (tx is not null) await tx.CommitAsync();
        foreach (var id in lockedIds) await sessions.RevokeAllAsync(id);
        return enrollments.Count;
    }

    /// <summary>Học sinh rời trường: đóng ghi danh đang hiệu lực khác của em, bỏ ghi danh chưa bắt đầu. Ghi danh đã kết thúc không đụng tới.</summary>
    private async Task<List<int>> EndOtherEnrollmentsAsync(int studentId, int keptEnrollmentId, DateOnly today, string reason)
    {
        var others = await db.Enrollment.Include(x => x.Class).ThenInclude(c => c.AcademicYear)
            .Where(x => x.StudentId == studentId && x.EnrollmentId != keptEnrollmentId)
            .Where(EnrollmentRules.OpenOrUpcoming(today))
            .ToListAsync();
        foreach (var o in others)
        {
            if (o.StartDate > today) db.Enrollment.Remove(o);
            else
            {
                var yearEnd = o.Class.AcademicYear.EndDate;
                o.EndDate = today > yearEnd ? yearEnd : today;
                o.Reason = reason;
            }
        }
        return others.Select(o => o.EnrollmentId).ToList();
    }

    private async Task<Enrollment> FindEnrollmentAsync(int id) =>
        await db.Enrollment.Include(e => e.Class).ThenInclude(c => c.AcademicYear).Include(e => e.Student).ThenInclude(s => s.Student).FirstOrDefaultAsync(e => e.EnrollmentId == id)
        ?? throw ApiException.NotFound("Không tìm thấy học sinh trong lớp.");

    /// <summary>
    /// Em đang chờ xếp lớp khối nào thì chỉ vào lớp khối đó: xếp sang khối khác là lên lớp không qua kết quả năm học, và khối chờ ban đầu bị mất.
    /// Nhập nhầm khối thì sửa khối chờ ở hồ sơ học sinh trước.
    /// </summary>
    private static void EnsureWaitingGrade(StudentProfile student, Class cls)
    {
        if (student.PendingGradeLevel is { } grade && grade != cls.GradeLevel)
            throw ApiException.BadRequest($"{student.Student.FullName} đang chờ xếp lớp khối {grade} nên không xếp vào lớp {cls.Name} được.");
    }

    private static void EnsureInYear(AcademicYear year, DateOnly date)
    {
        if (date < year.StartDate || date > year.EndDate)
            throw ApiException.BadRequest(
                $"Ngày hiệu lực phải nằm trong năm học {year.Name} ({year.StartDate:dd/MM/yyyy} – {year.EndDate:dd/MM/yyyy}).");
    }

    /// <summary>Mỗi học sinh một ghi danh mở trong một năm học: khoảng mới không được chạm khoảng nào đã có (BR-09).</summary>
    private async Task EnsureNoOverlapAsync(StudentProfile student, AcademicYear year, DateOnly start)
    {
        var existing = await db.Enrollment.AsNoTracking()
            .Where(e => e.StudentId == student.StudentId && e.Class.AcademicYearId == year.AcademicYearId)
            .Select(e => new { e.StartDate, e.EndDate, ClassName = e.Class.Name })
            .ToListAsync();
        var clash = existing.FirstOrDefault(e =>
            EnrollmentRules.Overlaps(start, year.EndDate, e.StartDate, EnrollmentRules.EffectiveEnd(e.EndDate, year.EndDate)));
        if (clash is not null)
            throw ApiException.BadRequest(
                $"{student.Student.FullName} đã được xếp vào lớp {clash.ClassName} trong năm học {year.Name}. " +
                "Dùng Chuyển lớp, hoặc cho rời lớp cũ trước khi xếp lớp mới.");
    }

    /// <summary>Quản lý và hiệu phó phân hiệu đọc được; giáo viên chỉ đọc lớp mình đang chủ nhiệm.</summary>
    private async Task EnsureCanReadRosterAsync(Class cls)
    {
        switch (user.AccountType)
        {
            case AccountTypes.SchoolAdmin or AccountTypes.Principal or AccountTypes.OfficeStaff:
                return;
            case AccountTypes.VicePrincipal when await scope.CanReadCampusAsync(cls.CampusId):
                return;
            case AccountTypes.Teacher:
                var today = clock.Today;
                if (await db.HomeroomAssignment.Where(EffectivePeriod.CurrentResponsibility<HomeroomAssignment>(today))
                        .AnyAsync(h => h.ClassId == cls.ClassId && h.StaffId == user.PersonId))
                    return;
                break;
        }
        throw ApiException.Forbidden("Không có quyền xem danh sách học sinh của lớp này.");
    }
}
