using Microsoft.EntityFrameworkCore;
using MSMS.Api.Common.Auth;
using MSMS.Api.Common.Errors;
using MSMS.Api.Common.Storage;
using MSMS.Api.Common.Time;
using MSMS.Api.Data;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Sch.Dtos;

namespace MSMS.Api.Modules.Sch.Services;

/// <summary>
/// SCH-07: thông tin nhận diện của trường (tên, địa chỉ, liên hệ, logo). Đúng một dòng; chưa lưu lần nào thì
/// các trường trả về null và giao diện dùng tên mặc định. Hiệu trưởng và School Admin sửa được.
/// </summary>
public sealed class SchoolProfileService(MsmsDbContext db, CurrentUser user, IClock clock, IImageStorage storage)
{
    /// <summary>Trường chỉ có một bản thông tin, luôn ở Id này (cột không tự tăng); seeder cũng ghi vào Id này.</summary>
    public const int ProfileId = 1;
    private const long MaxLogoBytes = 2 * 1024 * 1024;   // cùng giới hạn ảnh với bảng tin (BR-27)

    public async Task<SchoolProfileDto> GetAsync()
    {
        var p = await db.SchoolProfile.AsNoTracking().FirstOrDefaultAsync(x => x.SchoolProfileId == ProfileId);
        return p is null ? new SchoolProfileDto(null, null, null, null, null, false, null) : ToDto(p);
    }

    /// <summary>Tên hiệu trưởng hiện ở trang Thông tin trường. Tách khỏi GetAsync vì thông tin trường công khai, tên người thì không.</summary>
    public async Task<SchoolPrincipalDto> PrincipalAsync() => new(await db.Account.AsNoTracking()
        .Where(a => a.AccountType == AccountTypes.Principal && a.Status != AccountStatuses.Locked)
        .Select(a => a.Person.FullName).FirstOrDefaultAsync());

    public async Task<SchoolProfileDto> UpdateAsync(SchoolProfileRequest r)
    {
        var name = Guard.Required(r.Name, "Tên trường", 200);
        var email = Guard.Optional(r.Email, "Email", 150);
        if (email is not null && !Guard.IsEmail(email)) throw ApiException.BadRequest("Email chưa đúng định dạng. Kiểm tra lại địa chỉ email.");
        var website = Guard.Optional(r.Website, "Website", 200);
        if (website is not null && !(Uri.TryCreate(website, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"))
            throw ApiException.BadRequest("Website phải bắt đầu bằng http:// hoặc https://.");

        var p = await db.SchoolProfile.FirstOrDefaultAsync(x => x.SchoolProfileId == ProfileId);
        if (p is null)
        {
            p = new SchoolProfile { SchoolProfileId = ProfileId };
            db.SchoolProfile.Add(p);
        }
        p.Name = name;
        p.Address = Guard.Optional(r.Address, "Địa chỉ", 255);
        p.PhoneNumber = Guard.MobilePhone(r.PhoneNumber);
        p.Email = email;
        p.Website = website;
        Stamp(p);
        await db.SaveChangesAsync();
        return ToDto(p);
    }

    /// <summary>Chỉ nhận JPG hoặc PNG, tối đa 2 MB. Kiểm theo nội dung file chứ không tin đuôi file hay Content-Type.</summary>
    public async Task<SchoolProfileDto> SetLogoAsync(IFormFile file)
    {
        if (file.Length == 0) throw ApiException.BadRequest("File rỗng. Chọn lại ảnh logo.");
        if (file.Length > MaxLogoBytes) throw ApiException.BadRequest("Logo tối đa 2 MB. Chọn ảnh nhỏ hơn.");

        var p = await db.SchoolProfile.FirstOrDefaultAsync(x => x.SchoolProfileId == ProfileId)
            ?? throw ApiException.BadRequest("Nhập tên trường và lưu trước, sau đó mới tải logo.");

        await using var input = file.OpenReadStream();
        using var ms = new MemoryStream((int)file.Length);
        await input.CopyToAsync(ms);
        var bytes = ms.ToArray();
        var extension = DetectImageExtension(bytes)
            ?? throw ApiException.BadRequest("Logo chỉ nhận ảnh JPG hoặc PNG. Chọn lại ảnh đúng định dạng.");

        var fileName = await storage.SaveAsync(ImageFolders.School, "logo", bytes, extension);

        var oldFile = p.LogoPath;
        p.LogoPath = fileName;
        Stamp(p);
        try
        {
            await db.SaveChangesAsync();
        }
        catch
        {
            await DeleteLogoFileAsync(fileName);   // DB không lưu được thì không để lại file mồ côi
            throw;
        }
        await DeleteLogoFileAsync(oldFile);
        return ToDto(p);
    }

    public async Task<SchoolProfileDto> RemoveLogoAsync()
    {
        var p = await db.SchoolProfile.FirstOrDefaultAsync(x => x.SchoolProfileId == ProfileId);
        if (p?.LogoPath is null) return await GetAsync();
        var oldFile = p.LogoPath;
        p.LogoPath = null;
        Stamp(p);
        await db.SaveChangesAsync();
        await DeleteLogoFileAsync(oldFile);
        return ToDto(p);
    }

    /// <summary>Logo của trường; null nếu trường chưa có logo hoặc ảnh đã mất.</summary>
    public async Task<StoredImage?> FindLogoAsync()
    {
        var name = await db.SchoolProfile.AsNoTracking().Where(x => x.SchoolProfileId == ProfileId).Select(x => x.LogoPath).FirstOrDefaultAsync();
        return name is null ? null : await storage.OpenAsync(ImageFolders.School, name);
    }

    private void Stamp(SchoolProfile p)
    {
        p.UpdatedByPersonId = user.PersonId;
        p.UpdatedAt = clock.Now;
    }

    private Task DeleteLogoFileAsync(string? fileName) => storage.DeleteAsync(ImageFolders.School, fileName);

    private static string? DetectImageExtension(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 && b[4] == 0x0D && b[5] == 0x0A && b[6] == 0x1A && b[7] == 0x0A) return ".png";
        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF) return ".jpg";
        return null;
    }

    private static SchoolProfileDto ToDto(SchoolProfile p) => new(
        p.Name, p.Address, p.PhoneNumber, p.Email, p.Website, p.LogoPath is not null, p.UpdatedAt?.Ticks);
}
