using System.Security.Cryptography;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Audit;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Notifications;
using MSMS.Api.Common.Excel;
using MSMS.Api.Common.Text;
using MSMS.Api.Common.Rules;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Iam.Dtos;
using MSMS.Api.Modules.Ppl.Services;

namespace MSMS.Api.Modules.Iam.Services;

/// <summary>IAM-02: quản lý tài khoản. Chỉ School Admin; mỗi hồ sơ đúng một tài khoản (BR-01).</summary>
public sealed class AccountService(MsmsDbContext db, CurrentUser user, IClock clock, AuditWriter audit, SessionService sessions, NotificationSender notifier)
{
    private static readonly string[] StaffTypes =
        [AccountTypes.SchoolAdmin, AccountTypes.Principal, AccountTypes.VicePrincipal, AccountTypes.OfficeStaff, AccountTypes.Teacher];

    public Task<PagedResult<AccountDto>> ListAsync(string? search, string? accountType, string? status, int? campusId, int page, int pageSize)
    {
        var query = db.Account.AsNoTracking()
            .Where(a => accountType == null || a.AccountType == accountType)
            .Where(a => status == null || a.Status == status)
            .Where(a => campusId == null || (a.Person.StaffProfile != null && a.Person.StaffProfile.PrimaryCampusId == campusId));

        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            // Họ tên không phân biệt dấu và hoa thường: "kien" khớp "Kiên".
            query = query.Where(a => SearchCollation.Fold(a.Person.FullName)!.Contains(SearchCollation.Fold(term)!) || a.Person.PersonCode.Contains(term) || a.Username.Contains(term));
        }

        return query.OrderBy(a => a.Person.FullName).ThenBy(a => a.AccountId)
            .Select(a => new AccountDto(a.AccountId, a.PersonId, a.Person.PersonCode, a.Person.FullName, a.Person.PersonType,
                a.Username, a.AccountType, a.Status, a.LastLoginAt,
                a.Person.StaffProfile == null ? null : a.Person.StaffProfile.PrimaryCampus.Name))
            .ToPagedAsync(page, pageSize);
    }

    public async Task<TempPasswordItem> CreateAsync(CreateAccountRequest r)
    {
        var personType = await db.Person.Where(p => p.PersonId == r.PersonId).Select(p => p.PersonType).FirstOrDefaultAsync()
            ?? throw ApiException.NotFound("Không tìm thấy hồ sơ.");
        if (!IsCompatible(personType, r.AccountType))
            throw ApiException.BadRequest("Loại tài khoản không phù hợp với loại hồ sơ.");
        var result = await CreateManyAsync(new BulkCreateAccountsRequest([r.PersonId], r.AccountType), bulk: false);
        if (result.Created.Count == 1) return result.Created[0];
        throw ApiException.BadRequest(result.Skipped.FirstOrDefault()?.Reason ?? "Không tạo được tài khoản.");
    }

    /// <summary>
    /// Danh bạ chọn hồ sơ để tạo tài khoản. <paramref name="classId"/> chỉ dùng cho học sinh và phụ huynh, theo lớp hiện tại (của học sinh,
    /// hoặc của một trong các con): số lớp thì lọc theo lớp đó, 0 là chưa xếp lớp, trống là tất cả.
    /// </summary>
    public async Task<PagedResult<AccountDirectoryItem>> DirectoryAsync(string personType, string? search, int? classId, int page, int pageSize)
    {
        if (personType is not ("Staff" or "Student" or "Parent"))
            throw ApiException.BadRequest("Loại hồ sơ không hợp lệ.");
        var today = clock.Today;
        var query = db.Person.AsNoTracking().Where(p => p.PersonType == personType);
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
            query = query.Where(p => SearchCollation.Fold(p.FullName)!.Contains(SearchCollation.Fold(term)!) || p.PersonCode.Contains(term));
        if (classId is { } cid && personType == "Student")
            query = cid == 0
                ? query.Where(p => !p.StudentProfile!.Enrollment.AsQueryable().Any(EnrollmentRules.ActiveAt(today)))
                : query.Where(p => p.StudentProfile!.Enrollment.AsQueryable().Where(EnrollmentRules.ActiveAt(today)).Any(e => e.ClassId == cid));
        if (classId is { } pid && personType == "Parent")
            query = pid == 0
                ? query.Where(p => !p.ParentStudentLink.Any(l => l.Student.Enrollment.AsQueryable().Any(EnrollmentRules.ActiveAt(today))))
                : query.Where(p => p.ParentStudentLink.Any(l => l.Student.Enrollment.AsQueryable().Where(EnrollmentRules.ActiveAt(today)).Any(e => e.ClassId == pid)));

        var paged = await query.OrderBy(p => p.FullName).ThenBy(p => p.PersonId)
            .Select(p => new AccountDirectoryItem(p.PersonId, p.PersonCode, p.FullName, p.PersonType,
                p.StaffProfile == null ? null : p.StaffProfile.PrimaryCampus.Name, p.Account != null,
                p.PersonType != "Staff" || (p.StaffProfile != null && p.StaffProfile.IsActive), null))
            .ToPagedAsync(page, pageSize);
        if (personType == "Staff") return paged;

        var ids = paged.Items.Select(i => i.PersonId).ToList();
        if (personType == "Student")
        {
            var classes = await CurrentClassesAsync(ids);
            return paged with
            {
                Items = paged.Items.Select(i => classes.TryGetValue(i.PersonId, out var c) ? i with { ClassName = c.Name, CampusName = c.Campus } : i).ToList(),
            };
        }
        var children = await ChildrenAsync(ids);
        return paged with
        {
            Items = paged.Items.Select(i => i with
            {
                ClassName = children.TryGetValue(i.PersonId, out var kids) && kids.Any(k => k.Class is not null)
                    ? string.Join(", ", kids.Where(k => k.Class is not null).Select(k => k.Class!.Name).Distinct()) : null,
            }).ToList(),
        };
    }

    private sealed record CurrentClass(string Name, byte Grade, string Campus);

    /// <summary>Lớp hiện tại (hôm nay) của từng học sinh; em chưa xếp lớp thì không có trong kết quả.</summary>
    private async Task<Dictionary<int, CurrentClass>> CurrentClassesAsync(IReadOnlyCollection<int> studentIds)
    {
        var today = clock.Today;
        var rows = await db.Enrollment.AsNoTracking().Where(EnrollmentRules.ActiveAt(today)).Where(e => studentIds.Contains(e.StudentId))
            .Select(e => new { e.StudentId, e.StartDate, e.Class.Name, e.Class.GradeLevel, Campus = e.Class.Campus.Name }).ToListAsync();
        return rows.GroupBy(r => r.StudentId).ToDictionary(g => g.Key, g =>
        {
            var r = g.OrderByDescending(x => x.StartDate).First();
            return new CurrentClass(r.Name, r.GradeLevel, r.Campus);
        });
    }

    /// <summary>Các con của từng phụ huynh kèm lớp hiện tại của mỗi em; con có lớp xếp trước, theo khối rồi tên lớp.</summary>
    private async Task<Dictionary<int, List<(string Name, CurrentClass? Class)>>> ChildrenAsync(IReadOnlyCollection<int> parentIds)
    {
        var links = await db.ParentStudentLink.AsNoTracking().Where(l => parentIds.Contains(l.ParentId))
            .Select(l => new { l.ParentId, l.StudentId, l.Student.Student.FullName }).ToListAsync();
        var classes = await CurrentClassesAsync(links.Select(l => l.StudentId).Distinct().ToList());
        return links.GroupBy(l => l.ParentId).ToDictionary(g => g.Key, g => g
            .Select(l => (Name: l.FullName, Class: classes.GetValueOrDefault(l.StudentId)))
            .OrderBy(k => k.Class is null).ThenBy(k => k.Class?.Grade).ThenBy(k => k.Class?.Name).ThenBy(k => k.Name)
            .ToList());
    }

    private static bool IsCompatible(string personType, string? accountType) => personType switch
    {
        "Student" => accountType == AccountTypes.Student,
        "Parent" => accountType == AccountTypes.Parent,
        "Staff" => accountType is not null && StaffTypes.Contains(accountType),
        _ => false,
    };

    /// <summary>
    /// Danh bạ học sinh → Student, phụ huynh → Parent, cán bộ → một loại chọn cho cả lô. Hồ sơ đã có tài khoản thì bỏ qua (BR-04).
    /// Đơn lẻ và hàng loạt cùng một đường đi để cùng một bộ quy tắc.
    /// </summary>
    public Task<BulkCreateResult> BulkCreateAsync(BulkCreateAccountsRequest r) => CreateManyAsync(r, bulk: true);

    private async Task<BulkCreateResult> CreateManyAsync(BulkCreateAccountsRequest r, bool bulk)
    {
        if (r.PersonIds is null || r.PersonIds.Count == 0) throw ApiException.BadRequest("Chọn ít nhất một hồ sơ để tạo tài khoản.");
        if (r.PersonIds.Count > 200) throw ApiException.BadRequest("Mỗi lần tạo tối đa 200 tài khoản.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var people = await db.Person.Include(p => p.Account).Include(p => p.StaffProfile)
            .Where(p => r.PersonIds.Contains(p.PersonId)).ToListAsync();

        var created = new List<(Account Account, Person Person, string Password)>();
        var skipped = new List<SkippedAccount>();
        // BR-01: tối đa một Hiệu trưởng chưa khóa; trong cùng lô chỉ người đầu tiên được tạo.
        var principal = r.AccountType == AccountTypes.Principal ? await ActivePrincipalNameAsync() : null;

        foreach (var id in r.PersonIds.Distinct().Except(people.Select(p => p.PersonId)))
            skipped.Add(new SkippedAccount(id, $"Hồ sơ #{id}", "Không tìm thấy hồ sơ."));
        foreach (var person in people.OrderBy(p => p.PersonId))
        {
            if (person.Account is not null)
            {
                skipped.Add(new SkippedAccount(person.PersonId, person.FullName, "Hồ sơ đã có tài khoản."));
                continue;
            }
            var type = person.PersonType switch
            {
                "Student" => AccountTypes.Student,
                "Parent" => AccountTypes.Parent,
                _ => r.AccountType,
            };
            if (!IsCompatible(person.PersonType, type))
            {
                skipped.Add(new SkippedAccount(person.PersonId, person.FullName, "Loại tài khoản không phù hợp với loại hồ sơ."));
                continue;
            }
            if (person.PersonType == "Staff")
            {
                if (person.StaffProfile is not { IsActive: true })
                {
                    skipped.Add(new SkippedAccount(person.PersonId, person.FullName, "Hồ sơ cán bộ đã ngừng hoạt động."));
                    continue;
                }
                if (type == AccountTypes.Principal)
                {
                    if (principal is not null)
                    {
                        skipped.Add(new SkippedAccount(person.PersonId, person.FullName, PrincipalTaken(principal)));
                        continue;
                    }
                    principal = person.FullName;
                }
            }

            var password = TempPasswords.Generate();
            var account = new Account
            {
                Person = person, Username = UsernameGenerator.Build(person.FullName, person.PersonCode), AccountType = type!,
                Status = AccountStatuses.PendingPasswordChange, CreatedAt = clock.Now, PasswordHash = "",
            };
            account.PasswordHash = AuthService.HashPassword(account, password);
            db.Account.Add(account);
            created.Add((account, person, password));
        }
        await db.SaveChangesAsync();

        if (created.Count > 0)
        {
            audit.Add(AuditCategories.Account, bulk ? AuditActions.BulkCreateAccounts : AuditActions.CreateAccount,
                created.Select(c => c.Account.AccountId), ("Số tài khoản", created.Count));
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();

        var items = created.Select(c => new TempPasswordItem(c.Person.PersonId, c.Person.PersonCode, c.Person.FullName,
            c.Account.Username, c.Account.AccountType, c.Password)).ToList();
        return new BulkCreateResult(items, skipped);
    }

    /// <summary>
    /// BR-01: trường có tối đa một tài khoản Hiệu trưởng chưa khóa (Đang hoạt động hoặc Chờ đổi mật khẩu).
    /// Trả tên người đang giữ, bỏ qua <paramref name="exceptAccountId"/>; null là chưa có ai.
    /// </summary>
    private Task<string?> ActivePrincipalNameAsync(int? exceptAccountId = null) =>
        db.Account.Where(a => a.AccountType == AccountTypes.Principal && a.Status != AccountStatuses.Locked && a.AccountId != exceptAccountId)
            .Select(a => a.Person.FullName).FirstOrDefaultAsync();

    private static string PrincipalTaken(string name) =>
        $"Trường đã có hiệu trưởng ({name}). Khóa hoặc đổi loại tài khoản của người này trước.";

    /// <summary>Xem trước hệ quả khóa tài khoản để màn hình cảnh báo trước khi xác nhận (BR-05).</summary>
    public async Task<LockImpact> LockImpactAsync(int accountId)
    {
        var account = await FindAsync(accountId);
        var sessions = account.AccountType == AccountTypes.Teacher ? await AffectedSessionsAsync(account.PersonId) : [];
        var byCampus = sessions.GroupBy(s => s.Class.Campus.Name)
            .Select(g => new CampusSessionCount(g.Key, g.Count())).ToList();
        var duties = (await EffectiveDutiesAsync(account.PersonId)).Select(d => new DutyImpact(d.Kind, d.TargetName)).ToList();
        var upcoming = await ResponsibilityService.UpcomingDutiesAsync(db, account.PersonId, clock.Today, cancel: false);
        return new LockImpact(sessions.Count, byCampus, duties, upcoming);
    }

    /// <summary>
    /// Khóa tài khoản không bị chặn bởi lịch dạy. Cùng transaction: tiết Đã xếp lịch từ hôm nay của Teacher chuyển Chờ xử lý,
    /// trách nhiệm đang hiệu lực kết thúc vào ngày khóa (BR-05, BR-09).
    /// </summary>
    public async Task LockAsync(int accountId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var account = await FindForUpdateAsync(accountId);
        if (account.AccountId == user.AccountId) throw ApiException.BadRequest("Không khóa được tài khoản đang đăng nhập.");
        if (account.Status == AccountStatuses.Locked) throw ApiException.BadRequest("Tài khoản đã bị khóa từ trước.");

        var (sessionCount, dutyCount) = await ReleaseDutiesAsync(account);
        account.Status = AccountStatuses.Locked;
        await PasswordResetState.InvalidateAsync(db, accountId, clock.Now);
        audit.Add(AuditCategories.Account, AuditActions.LockAccount, [account.AccountId],
            ("Số tiết chuyển Chờ xử lý", sessionCount), ("Số trách nhiệm đã kết thúc", dutyCount));
        await sessions.RevokeAllAsync(account.AccountId);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    /// <summary>
    /// Ngừng hồ sơ cán bộ thì khóa luôn tài khoản và đăng xuất các phiên đang mở. Kích hoạt lại hồ sơ không tự mở khóa.
    /// Trách nhiệm và tiết dạy đã được StaffService chặn trước nên không phải giải phóng ở đây.
    /// Chỉ thêm vào context, người gọi SaveChanges trong transaction của mình.
    /// </summary>
    public async Task LockForInactiveStaffAsync(int personId)
    {
        var accountId = await db.Account.Where(a => a.PersonId == personId).Select(a => (int?)a.AccountId).FirstOrDefaultAsync();
        if (accountId is not { } id) return;
        if (id == user.AccountId) throw ApiException.BadRequest("Không ngừng được hồ sơ của chính tài khoản đang đăng nhập.");
        var account = await FindForUpdateAsync(id);
        if (account.Status == AccountStatuses.Locked) return;

        account.Status = AccountStatuses.Locked;
        await PasswordResetState.InvalidateAsync(db, id, clock.Now);
        audit.Add(AuditCategories.Account, AuditActions.LockAccount, [id], ("Lý do", "Ngừng hoạt động hồ sơ cán bộ"));
        await sessions.RevokeAllAsync(id);
    }

    /// <summary>Ghi nhật ký ngừng hoặc kích hoạt hồ sơ cán bộ, kể cả người chưa có tài khoản. Chỉ thêm vào context.</summary>
    public async Task RecordStaffActiveAsync(int personId, bool isActive)
    {
        var name = await db.Person.Where(p => p.PersonId == personId).Select(p => p.FullName).FirstOrDefaultAsync();
        var accountIds = await db.Account.Where(a => a.PersonId == personId).Select(a => a.AccountId).ToListAsync();
        audit.Add(AuditCategories.Account, isActive ? AuditActions.ReactivateStaff : AuditActions.DeactivateStaff, accountIds, ("Cán bộ", name));
    }

    /// <summary>Hồ sơ cán bộ đã ngừng thì không được đưa tài khoản về dùng được bằng bất kỳ đường nào.</summary>
    private async Task EnsureStaffStillWorksAsync(Account account)
    {
        if (await db.StaffProfile.AnyAsync(s => s.StaffId == account.PersonId && !s.IsActive))
            throw ApiException.BadRequest("Hồ sơ cán bộ đã ngừng hoạt động. Kích hoạt lại hồ sơ trước.");
    }

    private async Task<List<TeachingSession>> AffectedSessionsAsync(int teacherId)
    {
        return await db.TeachingSession.Include(s => s.Class).ThenInclude(c => c.Campus)
            .Where(SessionLockRules.NotEnded(clock))
            .Where(s => s.TeacherId == teacherId && s.Status == "Scheduled" && !s.AttendanceRecord.Any())
            .ToListAsync();
    }

    private record Duty(string Kind, string TargetName, IEffectivePeriod Record);

    private async Task<List<Duty>> EffectiveDutiesAsync(int staffId)
    {
        var today = clock.Today;
        var duties = new List<Duty>();
        duties.AddRange((await db.CampusLeadership.Include(x => x.Campus)
            .Where(EffectivePeriod.CurrentResponsibility<CampusLeadership>(today)).Where(x => x.StaffId == staffId).ToListAsync())
            .Select(x => new Duty("Campus", x.Campus.Name, x)));
        duties.AddRange((await db.DepartmentHead.Include(x => x.Department)
            .Where(EffectivePeriod.CurrentResponsibility<DepartmentHead>(today)).Where(x => x.StaffId == staffId).ToListAsync())
            .Select(x => new Duty("Department", x.Department.Name, x)));
        duties.AddRange((await db.HomeroomAssignment.Include(x => x.Class)
            .Where(EffectivePeriod.CurrentResponsibility<HomeroomAssignment>(today)).Where(x => x.StaffId == staffId).ToListAsync())
            .Select(x => new Duty("Homeroom", x.Class.Name, x)));
        return duties;
    }

    /// <summary>
    /// Dùng chung cho khóa và đổi loại tài khoản: tiết tương lai của Teacher sang Chờ xử lý và để trống giáo viên,
    /// Vice Principal phân hiệu chứa tiết nhận thông báo; trách nhiệm đang hiệu lực kết thúc vào ngày hôm nay, lịch hẹn chưa bắt đầu bị hủy.
    /// Chỉ thêm vào context, người gọi SaveChanges trong transaction của mình.
    /// </summary>
    private async Task<(int Sessions, int Duties)> ReleaseDutiesAsync(Account account)
    {
        var today = clock.Today;
        var affected = account.AccountType == AccountTypes.Teacher ? await AffectedSessionsAsync(account.PersonId) : [];
        foreach (var s in affected)
        {
            s.Status = "Pending";
            s.Source = "Manual";
            s.UpdatedByPersonId = user.PersonId;
            s.UpdatedAt = clock.Now;
            s.TeacherId = null;
            s.TeacherAbsenceId = null;
            s.ChangeNote = "Giáo viên không còn dùng tài khoản";
        }

        foreach (var campusGroup in affected.GroupBy(s => s.Class.CampusId))
        {
            var viceIds = await db.CampusLeadership
                .Where(EffectivePeriod.CurrentResponsibility<CampusLeadership>(today))
                .Where(x => x.CampusId == campusGroup.Key && x.Staff.Staff.Account != null
                    && x.Staff.Staff.Account.AccountType == AccountTypes.VicePrincipal
                    && x.Staff.Staff.Account.Status != AccountStatuses.Locked)
                .Select(x => x.StaffId).ToListAsync();
            notifier.Add(viceIds, NotificationTypes.SessionPending, "Có tiết chuyển Chờ xử lý",
                $"{campusGroup.Count()} tiết của {account.Person.FullName} cần đổi giáo viên hoặc hủy vì tài khoản không còn hoạt động.");
        }

        var duties = await EffectiveDutiesAsync(account.PersonId);
        foreach (var d in duties) d.Record.EndDate = today;
        // Lịch hẹn chưa bắt đầu bị hủy luôn, để tới ngày đó đích không rơi vào người không còn dùng tài khoản (BR-09).
        var upcoming = await ResponsibilityService.UpcomingDutiesAsync(db, account.PersonId, today, cancel: true);
        return (affected.Count, duties.Count + upcoming.Count);
    }

    /// <summary>
    /// Mở khóa. UpdatedAt của tài khoản là lần đổi mật khẩu gần nhất (null = chưa từng đổi mật khẩu lần đầu),
    /// nên chưa từng đổi thì quay về Chờ đổi mật khẩu (BR-05).
    /// </summary>
    public async Task UnlockAsync(int accountId)
    {
        var account = await FindAsync(accountId);
        if (account.Status != AccountStatuses.Locked) throw ApiException.BadRequest("Tài khoản không ở trạng thái Đã khóa.");
        await EnsureStaffStillWorksAsync(account);
        // Hiệu trưởng cũ bị khóa để bàn giao: đã có hiệu trưởng mới thì không mở lại được (BR-01).
        if (account.AccountType == AccountTypes.Principal && await ActivePrincipalNameAsync(account.AccountId) is { } current)
            throw ApiException.BadRequest(PrincipalTaken(current));
        account.Status = account.UpdatedAt is null ? AccountStatuses.PendingPasswordChange : AccountStatuses.Active;
        audit.Add(AuditCategories.Account, AuditActions.UnlockAccount, [account.AccountId]);
        await db.SaveChangesAsync();
    }

    public async Task<ResetPasswordResult> ResetPasswordAsync(int accountId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var account = await FindForUpdateAsync(accountId);
        await EnsureStaffStillWorksAsync(account);
        var password = TempPasswords.Generate();
        account.PasswordHash = AuthService.HashPassword(account, password);
        account.Status = AccountStatuses.PendingPasswordChange;
        account.UpdatedAt = null;
        await PasswordResetState.InvalidateAsync(db, accountId, clock.Now);
        audit.Add(AuditCategories.Account, AuditActions.ResetPassword, [account.AccountId]);   // không ghi mật khẩu
        await sessions.RevokeAllAsync(account.AccountId);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new ResetPasswordResult(account.Username, password);
    }

    /// <summary>Cấp sai loại thì đổi loại: ghi Audit, cấp lại mật khẩu tạm, về Chờ đổi mật khẩu. Hồ sơ và lịch sử giữ nguyên (BR-01).</summary>
    public async Task<ResetPasswordResult> ChangeTypeAsync(int accountId, ChangeAccountTypeRequest r)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var account = await FindForUpdateAsync(accountId);
        if (account.AccountId == user.AccountId) throw ApiException.BadRequest("Không đổi loại của tài khoản đang đăng nhập.");
        await EnsureStaffStillWorksAsync(account);
        if (!IsCompatible(account.Person.PersonType, r.AccountType)) throw ApiException.BadRequest("Loại tài khoản không phù hợp với loại hồ sơ.");
        if (account.AccountType == r.AccountType) throw ApiException.BadRequest("Tài khoản đã đúng loại này.");
        if (r.AccountType == AccountTypes.Principal && await ActivePrincipalNameAsync(account.AccountId) is { } current)
            throw ApiException.BadRequest(PrincipalTaken(current));

        var (sessionCount, dutyCount) = await ReleaseDutiesAsync(account);   // loại cũ chưa bị đổi nên Teacher vẫn nhận diện được
        var password = TempPasswords.Generate();
        var from = account.AccountType;
        account.AccountType = r.AccountType;
        account.PasswordHash = AuthService.HashPassword(account, password);
        account.Status = AccountStatuses.PendingPasswordChange;
        account.UpdatedAt = null;
        await PasswordResetState.InvalidateAsync(db, accountId, clock.Now);
        audit.Add(AuditCategories.Account, AuditActions.ChangeAccountType, [account.AccountId],
            ("Loại cũ", AuditLabels.AccountType(from)), ("Loại mới", AuditLabels.AccountType(r.AccountType)),
            ("Số tiết chuyển Chờ xử lý", sessionCount), ("Số trách nhiệm đã kết thúc", dutyCount));
        await sessions.RevokeAllAsync(account.AccountId);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new ResetPasswordResult(account.Username, password);
    }

    /// <summary>
    /// File mật khẩu tạm sinh tức thời từ kết quả vừa tạo, không lưu, không xuất lại (BR-04). Thêm cột để phát tài khoản:
    /// cán bộ có Phân hiệu và Email, học sinh có Lớp và Phân hiệu, phụ huynh có Con – Lớp; lớp tính theo hôm nay.
    /// Sắp để cắt ra phát: cán bộ theo phân hiệu rồi họ tên; học sinh theo khối, lớp rồi họ tên; phụ huynh theo lớp của con đầu tiên rồi họ tên.
    /// </summary>
    public async Task<FileContentResult> BuildTempPasswordSheetAsync(TempPasswordSheetRequest r)
    {
        if (r.Items is null || r.Items.Count == 0 || r.Items.Count > 200)
            throw ApiException.BadRequest("Chỉ tải danh sách vừa cấp, từ 1 đến 200 tài khoản.");
        var ids = r.Items.Select(i => i.PersonId).Distinct().ToList();
        var staff = await db.StaffProfile.AsNoTracking().Where(s => ids.Contains(s.StaffId))
            .Select(s => new { s.StaffId, Campus = s.PrimaryCampus.Name, s.Staff.Email }).ToDictionaryAsync(s => s.StaffId);
        var classes = await CurrentClassesAsync(ids);
        var children = await ChildrenAsync(ids);

        static bool IsStudent(TempPasswordItem i) => i.AccountType == AccountTypes.Student;
        static bool IsParent(TempPasswordItem i) => i.AccountType == AccountTypes.Parent;
        var hasStaff = r.Items.Any(i => !IsStudent(i) && !IsParent(i));
        var hasStudent = r.Items.Any(IsStudent);
        var hasParent = r.Items.Any(IsParent);
        CurrentClass? ClassOf(TempPasswordItem i) => IsStudent(i) ? classes.GetValueOrDefault(i.PersonId)
            : IsParent(i) && children.TryGetValue(i.PersonId, out var kids) && kids.Count > 0 ? kids[0].Class : null;
        string? CampusOf(TempPasswordItem i) => IsStudent(i) ? ClassOf(i)?.Campus : staff.GetValueOrDefault(i.PersonId)?.Campus;

        var vi = StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), true);
        var ordered = r.Items
            .OrderBy(i => IsStudent(i) ? 1 : IsParent(i) ? 2 : 0)
            .ThenBy(i => (IsStudent(i) || IsParent(i)) && ClassOf(i) is null ? 1 : 0)
            .ThenBy(i => ClassOf(i)?.Grade ?? 0).ThenBy(i => ClassOf(i)?.Name ?? "", vi)
            .ThenBy(i => CampusOf(i) ?? "", vi).ThenBy(i => i.FullName, vi).ToList();

        var columns = new List<(string Header, Func<TempPasswordItem, string?> Value)>
        {
            ("Mã hồ sơ", i => i.PersonCode), ("Họ và tên", i => i.FullName), ("Tên đăng nhập", i => i.Username),
            ("Loại tài khoản", i => i.AccountType switch
            {
                AccountTypes.SchoolAdmin => "Quản trị hệ thống", AccountTypes.Principal => "Hiệu trưởng",
                AccountTypes.VicePrincipal => "Hiệu phó", AccountTypes.OfficeStaff => "Nhân viên hành chính", AccountTypes.Teacher => "Giáo viên",
                AccountTypes.Student => "Học sinh", AccountTypes.Parent => "Phụ huynh", _ => i.AccountType,
            }),
        };
        if (hasStudent) columns.Add(("Lớp", i => IsStudent(i) ? ClassOf(i)?.Name ?? "Chưa xếp lớp" : null));
        if (hasStaff || hasStudent) columns.Add(("Phân hiệu", CampusOf));
        if (hasStaff) columns.Add(("Email", i => staff.GetValueOrDefault(i.PersonId)?.Email));
        if (hasParent) columns.Add(("Con – Lớp", i => !IsParent(i) ? null
            : children.TryGetValue(i.PersonId, out var kids) && kids.Count > 0
                ? string.Join("; ", kids.Select(k => $"{k.Name} ({k.Class?.Name ?? "chưa xếp lớp"})")) : "Chưa liên kết học sinh"));
        columns.Add(("Mật khẩu tạm", i => i.TempPassword));

        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("Mat_khau_tam");
        ws.Cell(1, 1).Value = "STT";
        for (var c = 0; c < columns.Count; c++) ws.Cell(1, c + 2).Value = columns[c].Header;
        ws.Range(1, 1, 1, columns.Count + 1).StyleHeader();
        var row = 2;
        foreach (var item in ordered)
        {
            ws.Cell(row, 1).Value = row - 1;
            for (var c = 0; c < columns.Count; c++) ws.Cell(row, c + 2).Value = columns[c].Value(item) ?? "";
            row++;
        }
        ws.Columns().AdjustToContents();
        return wb.ToFile("MSMS_Mat_khau_tam.xlsx");
    }

    private async Task<Account> FindForUpdateAsync(int accountId) =>
        await PasswordResetState.AccountsForUpdate(db).Include(a => a.Person).FirstOrDefaultAsync(a => a.AccountId == accountId)
        ?? throw ApiException.NotFound("Không tìm thấy tài khoản.");

    private async Task<Account> FindAsync(int accountId) =>
        await db.Account.Include(a => a.Person).FirstOrDefaultAsync(a => a.AccountId == accountId)
        ?? throw ApiException.NotFound("Không tìm thấy tài khoản.");
}

public static class TempPasswords
{
    private const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz";
    private const string Digits = "23456789";
    private const string Symbols = "@#$%";

    /// <summary>12 ký tự ngẫu nhiên, loại bỏ ký tự dễ nhầm (0/O, 1/l/I) vì mật khẩu được bàn giao bằng giấy.</summary>
    public static string Generate()
    {
        var chars = new List<char>(12);
        for (var i = 0; i < 8; i++) chars.Add(Letters[RandomNumberGenerator.GetInt32(Letters.Length)]);
        for (var i = 0; i < 3; i++) chars.Add(Digits[RandomNumberGenerator.GetInt32(Digits.Length)]);
        chars.Add(Symbols[RandomNumberGenerator.GetInt32(Symbols.Length)]);
        RandomNumberGenerator.Shuffle(CollectionsMarshalSpan(chars));
        return new string(chars.ToArray());
    }

    private static Span<char> CollectionsMarshalSpan(List<char> list) =>
        System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);
}
