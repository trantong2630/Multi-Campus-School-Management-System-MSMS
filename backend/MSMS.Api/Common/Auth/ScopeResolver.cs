using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;

namespace MSMS.Api.Common.Auth;

/// <summary>
/// Tầng 2 của kiểm quyền (BR-01): đối tượng cụ thể có nằm trong phạm vi của người gọi không.
/// Phạm vi luôn tính tại ngày hiện tại theo bản đang hiệu lực, không theo bản mới nhất (BR-09).
/// </summary>
public sealed class ScopeResolver(MsmsDbContext db, CurrentUser user, IClock clock)
{
    private IReadOnlyList<int>? _ledCampuses;
    private IReadOnlyList<int>? _homeroomClasses;
    private IReadOnlyList<int>? _headDepartments;

    /// <summary>Các phân hiệu mà Vice Principal đang phụ trách tại hôm nay.</summary>
    public async Task<IReadOnlyList<int>> LedCampusIdsAsync()
    {
        if (user.AccountType != AccountTypes.VicePrincipal) return [];
        if (_ledCampuses is not null) return _ledCampuses;
        _ledCampuses = (await new AccountScopeResolver(db, clock).ResolveAsync(user.PersonId, user.AccountType)).LedCampusIds;
        return _ledCampuses;
    }

    /// <summary>Phạm vi danh bạ: SA và HT toàn trường; HP theo phân hiệu đang phụ trách.</summary>
    public async Task<IQueryable<StaffProfile>> FilterStaffAsync(IQueryable<StaffProfile> query)
    {
        if (user.AccountType is AccountTypes.SchoolAdmin or AccountTypes.Principal) return query;
        if (user.AccountType == AccountTypes.VicePrincipal)
        {
            var campuses = await LedCampusIdsAsync();
            return query.Where(s => campuses.Contains(s.PrimaryCampusId));
        }
        throw ApiException.Forbidden("Không có quyền xem danh bạ cán bộ.");
    }

    /// <summary>School Admin và Principal thấy toàn trường; vai trò khác bị giới hạn theo phạm vi.</summary>
    public bool SeesWholeSchool => user.AccountType is AccountTypes.SchoolAdmin or AccountTypes.Principal or AccountTypes.OfficeStaff;

    /// <summary>Các lớp mà giáo viên đang chủ nhiệm tại hôm nay.</summary>
    public async Task<IReadOnlyList<int>> HomeroomClassIdsAsync()
    {
        if (user.AccountType != AccountTypes.Teacher) return [];
        if (_homeroomClasses is not null) return _homeroomClasses;
        _homeroomClasses = (await new AccountScopeResolver(db, clock).ResolveAsync(user.PersonId, user.AccountType)).HomeroomClassIds;
        return _homeroomClasses;
    }

    /// <summary>Các tổ mà giáo viên đang làm tổ trưởng tại hôm nay.</summary>
    public async Task<IReadOnlyList<int>> HeadDepartmentIdsAsync()
    {
        if (user.AccountType != AccountTypes.Teacher) return [];
        if (_headDepartments is not null) return _headDepartments;
        _headDepartments = (await new AccountScopeResolver(db, clock).ResolveAsync(user.PersonId, user.AccountType)).HeadDepartmentIds;
        return _headDepartments;
    }

    /// <summary>
    /// Danh bạ học sinh: SA, HT và nhân viên hành chính toàn trường; HP học sinh từng ghi danh ở phân hiệu mình phụ trách,
    /// cộng học sinh đang chờ xếp lớp ở phân hiệu đó để HP xếp được.
    /// </summary>
    public async Task<IQueryable<StudentProfile>> FilterStudentsAsync(IQueryable<StudentProfile> query)
    {
        if (SeesWholeSchool) return query;
        if (user.AccountType == AccountTypes.VicePrincipal)
        {
            var campuses = await LedCampusIdsAsync();
            return query.Where(s => s.Enrollment.Any(e => campuses.Contains(e.Class.CampusId))
                || (s.PendingCampusId != null && campuses.Contains(s.PendingCampusId.Value)));
        }
        throw ApiException.Forbidden("Không có quyền xem danh bạ học sinh.");
    }

    /// <summary>
    /// Hồ sơ một học sinh (chỉ xem): như danh bạ, thêm giáo viên chủ nhiệm với học sinh từng ghi danh ở lớp đang chủ nhiệm.
    /// Danh bạ vẫn không mở cho giáo viên.
    /// </summary>
    public async Task<IQueryable<StudentProfile>> FilterStudentProfileAsync(IQueryable<StudentProfile> query)
    {
        if (user.AccountType != AccountTypes.Teacher) return await FilterStudentsAsync(query);
        var classes = await HomeroomClassIdsAsync();
        return query.Where(s => s.Enrollment.Any(e => classes.Contains(e.ClassId)));
    }

    /// <summary>Danh sách lớp cũng phải lọc trước khi trả sĩ số và chủ nhiệm.</summary>
    public async Task<IQueryable<Class>> FilterClassesAsync(IQueryable<Class> query)
    {
        if (SeesWholeSchool) return query;
        if (user.AccountType == AccountTypes.VicePrincipal)
        {
            var campuses = await LedCampusIdsAsync();
            return query.Where(c => campuses.Contains(c.CampusId));
        }
        if (user.AccountType == AccountTypes.Teacher)
        {
            var accountScope = await new AccountScopeResolver(db, clock).ResolveAsync(user.PersonId, user.AccountType);
            var classIds = accountScope.HomeroomClassIds
                .Concat(accountScope.SubjectResponsibilities.Select(x => x.ClassId)).Distinct().ToList();
            return query.Where(c => classIds.Contains(c.ClassId));
        }
        throw ApiException.Forbidden("Không có quyền xem danh sách lớp.");
    }

    /// <summary>Có đọc được lịch dạy và thời khóa biểu của phân hiệu này không. School Admin không làm thời khóa biểu.</summary>
    public async Task<bool> CanReadCampusAsync(int campusId) => user.AccountType switch
    {
        AccountTypes.Principal or AccountTypes.OfficeStaff => true,
        AccountTypes.VicePrincipal => (await LedCampusIdsAsync()).Contains(campusId),
        _ => false,
    };

    /// <summary>Có ghi được (thời khóa biểu, điều chỉnh lịch) cho phân hiệu này không. Chỉ hiệu phó phụ trách phân hiệu; Principal chỉ đọc.</summary>
    public async Task<bool> CanManageCampusAsync(int campusId) => user.AccountType switch
    {
        AccountTypes.VicePrincipal => (await LedCampusIdsAsync()).Contains(campusId),
        _ => false,
    };

    public async Task EnsureCanManageCampusAsync(int campusId)
    {
        if (!await CanManageCampusAsync(campusId))
            throw ApiException.Forbidden("Chỉ hiệu phó đang phụ trách phân hiệu này mới thao tác được. Liên hệ hiệu trưởng để được gán phụ trách phân hiệu.");
    }

    /// <summary>
    /// Ghi hồ sơ học sinh gắn với một phân hiệu (tạo, sửa, import, xếp lớp): nhân viên hành chính và hiệu trưởng toàn trường,
    /// hiệu phó chỉ phân hiệu mình phụ trách.
    /// </summary>
    public async Task EnsureCanManagePupilsAsync(int campusId)
    {
        if (user.AccountType is AccountTypes.OfficeStaff or AccountTypes.Principal) return;
        if (user.AccountType == AccountTypes.VicePrincipal && (await LedCampusIdsAsync()).Contains(campusId)) return;
        throw ApiException.Forbidden("Chỉ hiệu phó đang phụ trách phân hiệu này (hoặc hiệu trưởng, nhân viên hành chính) mới thao tác được hồ sơ học sinh của phân hiệu.");
    }

    public async Task EnsureCanReadCampusAsync(int campusId)
    {
        if (!await CanReadCampusAsync(campusId))
            throw ApiException.Forbidden("Không có quyền xem dữ liệu của phân hiệu này.");
    }
}
