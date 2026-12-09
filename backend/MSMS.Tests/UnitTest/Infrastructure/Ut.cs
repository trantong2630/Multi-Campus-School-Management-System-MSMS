using MSMS.Api.Common.Auth;

namespace MSMS.Tests.UnitTest.Infrastructure;

/// <summary>
/// Id của dữ liệu demo (<c>DemoSeeder</c>, nạp lúc 16/11/2026 09:00 trên DB in-memory). Mỗi lần nạp cho cùng id,
/// và PersonId = AccountId. Username giống hệt DB dev (cũng nạp bằng DemoSeeder).
/// </summary>
internal static class Ut
{
    public const string Password = "Msms123#";

    // Ban giám hiệu, văn phòng
    public const int Admin = 1;       // admin123 Quản trị demo, School Admin
    public const int Trung = 2;       // trungpccb100002 Phạm Công Trung, Hiệu trưởng
    public const int Lan = 3;         // landtcb100003 Đinh Thùy Lan, Hiệu phó phụ trách PH1
    public const int Quang = 4;       // quangbccb100004 Bùi Công Quang, Hiệu phó phụ trách PH2
    public const int Hoa = 29;        // hoantcb100029 Nguyễn Thị Hòa, nhân viên văn phòng PH1

    // Giáo viên
    public const int Kien = 5;        // kientdcb100005 Trần Đức Kiên (KIENTD01), Tổ Toán – Tin, PH1, chủ nhiệm 6A1, dạy Toán 6A1, 7A1
    public const int Kien02 = 10;     // kientdcb100010 Trần Đức Kiên (KIENTD02), Tổ Toán – Tin, PH2, chủ nhiệm 6A3, dạy Toán 6A3
    public const int Khoa = 6;        // khoamgcb100006 Mai Gia Khoa (KHOAMG01), tổ trưởng Toán – Tin
    public const int Dung = 7;        // dungpkcb100007 Phạm Kim Dung (DUNGPK01), Tổ Toán – Tin, chủ nhiệm 9A1
    public const int PhuongLm = 8;    // phuonglmcb100008 Lê Mai Phương (PHUONGLM01), Tổ Toán – Tin, chủ nhiệm 6A2
    public const int Duy = 9;         // duyhvcb100009 Hoàng Văn Duy (DUYHV01), Tổ Toán – Tin, không chủ nhiệm
    public const int Nga = 12;        // ngalkcb100012 Lý Khánh Nga (NGALK01), Tổ Toán – Tin, PH2
    public const int Huy = 17;        // huyhacb100017 Hoàng Anh Huy (HUYHA01), Tổ KHTN, chủ nhiệm 7A1
    public const int Tuan = 18;       // tuannmcb100018 Ngô Minh Tuấn (TUANNM01), tổ trưởng Khoa học tự nhiên
    public const int TrangPt = 19;    // trangptcb100019 Phạm Thùy Trang (TRANGPT01), Tổ KHTN, không chủ nhiệm
    public const int Hanh = 23;       // hanhhbcb100023 Hồ Bích Hạnh (HANHHB01), Tổ Ngữ văn, chủ nhiệm 8A1, dạy Văn 6A1
    public const int Khanh = 24;      // khanhnacb100024 Ngô Anh Khánh (KHANHNA01), tổ trưởng Ngữ văn
    public const int PhuongHt = 25;   // phuonghtcb100025 Hồ Thanh Phương (PHUONGHT01), Tổ Ngữ văn, không chủ nhiệm
    public const int Thanh = 30;      // thanhlvcb100030 Lò Văn Thành (THANHLV01), tổ trưởng Thể dục – Nghệ thuật

    // Học sinh và phụ huynh
    public const int Quynh = 32;      // quynhdkhs100032 Đặng Khánh Quỳnh, 6A1
    public const int Hau = 33;        // haudaph100033 Đặng Anh Hậu, phụ huynh của Quỳnh (6A1) và Nghĩa (8A1)
    public const int Thang = 34;      // thangtvhs100034 Trần Văn Thắng, 6A1
    public const int Oanh = 35;       // oanhtnph100035 Trần Ngọc Oanh, phụ huynh của Thắng
    public const int Hieu = 38;       // hieunqhs100038 Ngô Quang Hiếu, 6A1
    public const int Vinh = 39;       // vinhncph100039 Ngô Công Vinh, phụ huynh của Hiếu
    public const int ThaoVh = 40;     // thaovhhs100040 Vũ Hồng Thảo, 6A1
    public const int Thinh = 42;      // thinhlnhs100042 Lương Ngọc Thịnh, 6A1
    public const int BaoDq = 44;      // baodqhs100044 Đỗ Quang Bảo, 6A2
    public const int HieuDd = 45;     // hieuddph100045 Đỗ Đức Hiếu, phụ huynh của Bảo (6A2)
    public const int ThaoMt = 46;     // thaomths100046 Mai Thị Thảo, 6A2
    public const int Quan = 54;       // quanmxhs100054 Mai Xuân Quân, 7A1
    public const int PhuongMt = 55;   // phuongmtph100055 Mai Thùy Phương, phụ huynh của Quân (7A1)
    public const int Thu = 56;        // thutths100056 Trịnh Thị Thu, 7A1
    public const int NamTm = 48;      // namtmhs100048 Trần Minh Nam, 6A2
    public const int ThinhPv = 58;    // thinhpvhs100058 Phan Văn Thịnh, 7A1
    public const int Nghia = 64;
    public const int DungHk = 65;     // dunghkhs100065 Hồ Kim Dung, 8A1
    public const int QuangMm = 68;    // quangmmph100068 Mai Minh Quang, phụ huynh của Mai Xuân Đạt (8A1)
    public const int Dang = 156;      // dangnhhs100156 Nguyễn Hải Đăng, 6B1 năm 2025-2026 (Học sinh Xuất sắc)
    public const int Chau = 162;      // chaupmhs100162 Phạm Minh Châu, 6B1 năm 2025-2026 (phải kiểm tra lại Toán)      // nghiadhhs100064 Đặng Hữu Nghĩa, 8A1
    public const int Dat = 67;        // datmxhs100067 Mai Xuân Đạt, 8A1
    public const int GiaDung = 81;    // dungdghs100081 Đỗ Gia Dũng, 6A3 (PH2)

    // Trường, năm học, lớp
    public const int PH1 = 1, PH2 = 2;
    public const int Year = 1;          // 2026-2027: 05/09/2026 – 31/05/2027 (năm hiện hành)
    public const int NextYear = 2;      // 2027-2028
    public const int PastYear = 3;      // 2025-2026, đã duyệt kết quả năm
    public const int Semester1 = 1;     // 05/09/2026 – 15/01/2027
    public const int Semester2 = 2;     // 18/01/2027 – 31/05/2027
    public const int C6A1 = 1, C6A2 = 2, C7A1 = 3, C8A1 = 4, C9A1 = 5, C6A3 = 6, C7A2 = 7, C8A2 = 8, C9A2 = 9;

    // Tổ chuyên môn và môn
    public const int DeptToanTin = 1, DeptKhtn = 2, DeptVan = 3, DeptTdNt = 4;
    public const int Toan = 1, Tin = 2, Khtn = 3, Van = 4, Gdtc = 5;

    // Bản ghi trách nhiệm (Id)
    public const int HomeroomKien6A1 = 1, HomeroomPhuongLm6A2 = 2, HomeroomHuy7A1 = 3, HomeroomHanh8A1 = 4;
    public const int HeadKhoaToanTin = 1, HeadTuanKhtn = 2, HeadKhanhVan = 3, HeadThanhTdNt = 4;
    public const int LeadLanPH1 = 1, LeadQuangPH2 = 2;

    // Khung tiết: Sáng 1–5 = id 1–5, Chiều 1–5 = id 6–10
    public static int Morning(int period) => period;
    public static int Afternoon(int period) => 5 + period;

    public static readonly DateOnly YearStart = new(2026, 9, 5);
    public static readonly DateOnly YearEnd = new(2027, 5, 31);

    public static string Username(int id) => Accounts.First(a => a.Id == id).Username;
    public static string Name(int id) => Accounts.First(a => a.Id == id).Name;
    public static string Who(int id) => $"{Username(id)} ({Name(id)})";

    internal sealed record Seeded(int Id, string Username, string Name, string AccountType);

    public static readonly Seeded[] Accounts =
    [
        new(Admin, "admin123", "Quản trị demo", AccountTypes.SchoolAdmin),
        new(Trung, "trungpccb100002", "Phạm Công Trung", AccountTypes.Principal),
        new(Lan, "landtcb100003", "Đinh Thùy Lan", AccountTypes.VicePrincipal),
        new(Quang, "quangbccb100004", "Bùi Công Quang", AccountTypes.VicePrincipal),
        new(Hoa, "hoantcb100029", "Nguyễn Thị Hòa", AccountTypes.OfficeStaff),
        new(Kien, "kientdcb100005", "Trần Đức Kiên", AccountTypes.Teacher),
        new(Kien02, "kientdcb100010", "Trần Đức Kiên", AccountTypes.Teacher),
        new(Khoa, "khoamgcb100006", "Mai Gia Khoa", AccountTypes.Teacher),
        new(Dung, "dungpkcb100007", "Phạm Kim Dung", AccountTypes.Teacher),
        new(PhuongLm, "phuonglmcb100008", "Lê Mai Phương", AccountTypes.Teacher),
        new(Duy, "duyhvcb100009", "Hoàng Văn Duy", AccountTypes.Teacher),
        new(Nga, "ngalkcb100012", "Lý Khánh Nga", AccountTypes.Teacher),
        new(Huy, "huyhacb100017", "Hoàng Anh Huy", AccountTypes.Teacher),
        new(Tuan, "tuannmcb100018", "Ngô Minh Tuấn", AccountTypes.Teacher),
        new(TrangPt, "trangptcb100019", "Phạm Thùy Trang", AccountTypes.Teacher),
        new(Hanh, "hanhhbcb100023", "Hồ Bích Hạnh", AccountTypes.Teacher),
        new(Khanh, "khanhnacb100024", "Ngô Anh Khánh", AccountTypes.Teacher),
        new(PhuongHt, "phuonghtcb100025", "Hồ Thanh Phương", AccountTypes.Teacher),
        new(Thanh, "thanhlvcb100030", "Lò Văn Thành", AccountTypes.Teacher),
        new(Quynh, "quynhdkhs100032", "Đặng Khánh Quỳnh", AccountTypes.Student),
        new(Hau, "haudaph100033", "Đặng Anh Hậu", AccountTypes.Parent),
        new(Thang, "thangtvhs100034", "Trần Văn Thắng", AccountTypes.Student),
        new(Oanh, "oanhtnph100035", "Trần Ngọc Oanh", AccountTypes.Parent),
        new(Hieu, "hieunqhs100038", "Ngô Quang Hiếu", AccountTypes.Student),
        new(Vinh, "vinhncph100039", "Ngô Công Vinh", AccountTypes.Parent),
        new(ThaoVh, "thaovhhs100040", "Vũ Hồng Thảo", AccountTypes.Student),
        new(Thinh, "thinhlnhs100042", "Lương Ngọc Thịnh", AccountTypes.Student),
        new(BaoDq, "baodqhs100044", "Đỗ Quang Bảo", AccountTypes.Student),
        new(HieuDd, "hieuddph100045", "Đỗ Đức Hiếu", AccountTypes.Parent),
        new(ThaoMt, "thaomths100046", "Mai Thị Thảo", AccountTypes.Student),
        new(Quan, "quanmxhs100054", "Mai Xuân Quân", AccountTypes.Student),
        new(PhuongMt, "phuongmtph100055", "Mai Thùy Phương", AccountTypes.Parent),
        new(Thu, "thutths100056", "Trịnh Thị Thu", AccountTypes.Student),
        new(NamTm, "namtmhs100048", "Trần Minh Nam", AccountTypes.Student),
        new(ThinhPv, "thinhpvhs100058", "Phan Văn Thịnh", AccountTypes.Student),
        new(DungHk, "dunghkhs100065", "Hồ Kim Dung", AccountTypes.Student),
        new(QuangMm, "quangmmph100068", "Mai Minh Quang", AccountTypes.Parent),
        new(Dang, "dangnhhs100156", "Nguyễn Hải Đăng", AccountTypes.Student),
        new(Chau, "chaupmhs100162", "Phạm Minh Châu", AccountTypes.Student),
        new(Nghia, "nghiadhhs100064", "Đặng Hữu Nghĩa", AccountTypes.Student),
        new(Dat, "datmxhs100067", "Mai Xuân Đạt", AccountTypes.Student),
        new(GiaDung, "dungdghs100081", "Đỗ Gia Dũng", AccountTypes.Student),
    ];
}
