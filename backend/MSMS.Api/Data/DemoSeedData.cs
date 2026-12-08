namespace MSMS.Api.Data;

/// <summary>
/// Dữ liệu người của <see cref="DemoSeeder"/>: 30 cán bộ (kèm bằng cấp), 45 học sinh đã xếp lớp, 18 học sinh lớp 6 chờ xếp lớp và 12 học sinh
/// năm học cũ, kèm phụ huynh
/// đại diện, trường THCS Lạc Sơn hai phân hiệu.
/// Thứ tự giữ cố định vì mã hồ sơ (và tên đăng nhập) sinh theo thứ tự tạo. Phụ huynh nhận diện theo số điện thoại: cùng số là một người.
/// </summary>
public static class DemoSeedData
{
    public const string MainCampus = "Phân Hiệu Chính_Lạc Sơn";
    public const string SecondCampus = "Phân Hiệu 2_Liên Vũ";

    public sealed record StaffDef(string Name, DateOnly Dob, string Gender, string Phone, string Email, string NationalId,
        string Campus, string AccountType, string Position, string? Abbr, string? Department, Degree Degree);

    /// <summary>Bằng cấp cao nhất (College, Bachelor, Master, Doctor), chuyên ngành, nơi và năm tốt nghiệp, ngày vào làm.</summary>
    public sealed record Degree(string Qualification, string Specialization, string GraduatedFrom, short GraduationYear, DateOnly HireDate);

    public sealed record PupilDef(string Name, DateOnly Dob, string Gender, string Address, string Class, string NationalId,
        string ParentName, string Relationship, string ParentPhone);

    /// <summary>
    /// Học sinh năm học cũ 2025-2026: mức điểm cả năm từng môn (Toán, Ngữ văn, KHTN, Tin học; điểm thành phần dao động quanh mức này),
    /// mức rèn luyện học kỳ I, II, cả năm, lời nhận xét của chủ nhiệm và số ngày nghỉ cả buổi.
    /// </summary>
    public sealed record PastPupilDef(string Name, DateOnly Dob, string Gender, string Address, string Class, string NationalId,
        string ParentName, string Relationship, string ParentPhone, decimal Toan, decimal Van, decimal Khtn, decimal Tin, string[] Conduct, string Comment,
        int AbsentDays);

    public sealed record NewPupilDef(string Name, DateOnly Dob, string Gender, string Address, string Campus, string NationalId, decimal EntranceScore,
        string ParentName, string Relationship, string ParentPhone);

    public static readonly StaffDef[] Staff =
    [
        new("Phạm Công Trung", new(1975, 11, 17), "Male", "0939986987", "hieutruong@msms-demo.vn", "025075000001", MainCampus, "Principal", "Hiệu trưởng", null, null,
            new("Master", "Quản lý giáo dục", "Trường Đại học Sư phạm Hà Nội", 1997, new(1998, 9, 1))),
        new("Đinh Thùy Lan", new(1980, 2, 20), "Female", "0941707536", "hieupho1@msms-demo.vn", "025180000002", MainCampus, "VicePrincipal", "Phó hiệu trưởng", null, null,
            new("Master", "Quản lý giáo dục", "Trường Đại học Sư phạm Hà Nội", 2002, new(2003, 9, 1))),
        new("Bùi Công Quang", new(1982, 7, 12), "Male", "0515188447", "hieupho2@msms-demo.vn", "025082000003", SecondCampus, "VicePrincipal", "Phó hiệu trưởng", null, null,
            new("Master", "Quản lý giáo dục", "Trường Đại học Sư phạm – Đại học Thái Nguyên", 2004, new(2005, 9, 1))),
        new("Trần Đức Kiên", new(1990, 3, 15), "Male", "0540557616", "kien241004@gmail.com", "025090000004", MainCampus, "Teacher", "Giáo viên", "KIENTD01", "Tổ Toán – Tin",
            new("Bachelor", "Sư phạm Toán học", "Trường Đại học Hùng Vương", 2012, new(2013, 9, 1))),
        new("Mai Gia Khoa", new(1997, 9, 23), "Male", "0716229486", "khoamg01@msms-demo.vn", "025097000012", MainCampus, "Teacher", "Giáo viên", "KHOAMG01", "Tổ Toán – Tin",
            new("Bachelor", "Sư phạm Tin học", "Trường Đại học Sư phạm Hà Nội", 2019, new(2020, 9, 1))),
        new("Phạm Kim Dung", new(1997, 7, 16), "Female", "0546978809", "dungpk01@msms-demo.vn", "025197000005", MainCampus, "Teacher", "Giáo viên", "DUNGPK01", "Tổ Toán – Tin",
            new("Bachelor", "Sư phạm Toán học", "Trường Đại học Sư phạm Hà Nội 2", 2019, new(2020, 9, 1))),
        new("Lê Mai Phương", new(1993, 2, 12), "Female", "0362701079", "phuonglm01@msms-demo.vn", "025193000010", MainCampus, "Teacher", "Giáo viên", "PHUONGLM01", "Tổ Toán – Tin",
            new("Master", "Sư phạm Toán học", "Trường Đại học Sư phạm Hà Nội", 2015, new(2016, 9, 1))),
        new("Hoàng Văn Duy", new(1994, 2, 22), "Male", "0567273177", "duyhv01@msms-demo.vn", "025094000006", MainCampus, "Teacher", "Giáo viên", "DUYHV01", "Tổ Toán – Tin",
            new("Bachelor", "Sư phạm Tin học", "Trường Đại học Hùng Vương", 2016, new(2017, 9, 1))),
        new("Trần Đức Kiên", new(1990, 3, 15), "Male", "0786488766", "kientd02@msms-demo.vn", "025090000007", SecondCampus, "Teacher", "Giáo viên", "KIENTD02", "Tổ Toán – Tin",
            new("Bachelor", "Sư phạm Toán học", "Trường Đại học Sư phạm – Đại học Thái Nguyên", 2012, new(2013, 9, 1))),
        new("Đỗ Hữu Hùng", new(1979, 11, 5), "Male", "0578753477", "hungdh01@msms-demo.vn", "025079000008", SecondCampus, "Teacher", "Giáo viên", "HUNGDH01", "Tổ Toán – Tin",
            new("College", "Sư phạm Toán – Tin", "Trường Cao đẳng Sư phạm Phú Thọ", 2000, new(2000, 9, 1))),
        new("Lý Khánh Nga", new(1979, 5, 27), "Female", "0771784726", "ngalk01@msms-demo.vn", "025179000009", SecondCampus, "Teacher", "Giáo viên", "NGALK01", "Tổ Toán – Tin",
            new("Bachelor", "Sư phạm Toán học", "Trường Đại học Hùng Vương", 2001, new(2002, 9, 1))),
        new("Vũ Quang Long", new(1997, 9, 2), "Male", "0752059972", "longvq01@msms-demo.vn", "025097000011", MainCampus, "Teacher", "Giáo viên", "LONGVQ01", "Tổ Toán – Tin",
            new("Bachelor", "Sư phạm Tin học", "Trường Đại học Sư phạm – Đại học Thái Nguyên", 2019, new(2020, 9, 1))),
        new("Hoàng Khánh Xuân", new(1984, 1, 13), "Female", "0961055008", "xuanhk01@msms-demo.vn", "025184000013", SecondCampus, "Teacher", "Giáo viên", "XUANHK01", "Tổ Toán – Tin",
            new("Master", "Sư phạm Toán học", "Trường Đại học Sư phạm Hà Nội", 2006, new(2007, 9, 1))),
        new("Hồ Mai Châu", new(1988, 8, 4), "Female", "0899229836", "chauhm01@msms-demo.vn", "025188000014", SecondCampus, "Teacher", "Giáo viên", "CHAUHM01", "Tổ Toán – Tin",
            new("Bachelor", "Sư phạm Toán học", "Trường Đại học Sư phạm Hà Nội 2", 2010, new(2011, 9, 1))),
        new("Đinh Thanh Trang", new(1980, 7, 18), "Female", "0932080737", "trangdt01@msms-demo.vn", "025180000015", SecondCampus, "Teacher", "Giáo viên", "TRANGDT01", "Tổ Toán – Tin",
            new("Bachelor", "Sư phạm Tin học", "Trường Đại học Hùng Vương", 2002, new(2003, 9, 1))),
        new("Hoàng Anh Huy", new(1994, 3, 5), "Male", "0364686164", "huyha01@msms-demo.vn", "025094000016", MainCampus, "Teacher", "Giáo viên", "HUYHA01", "Tổ Khoa học tự nhiên",
            new("Bachelor", "Sư phạm Vật lý", "Trường Đại học Sư phạm Hà Nội", 2016, new(2017, 9, 1))),
        new("Ngô Minh Tuấn", new(1992, 7, 16), "Male", "0772587718", "tuannm01@msms-demo.vn", "025092000017", MainCampus, "Teacher", "Giáo viên", "TUANNM01", "Tổ Khoa học tự nhiên",
            new("Master", "Sư phạm Hóa học", "Trường Đại học Sư phạm Hà Nội", 2014, new(2015, 9, 1))),
        new("Phạm Thùy Trang", new(1978, 8, 3), "Female", "0768205258", "trangpt01@msms-demo.vn", "025178000018", MainCampus, "Teacher", "Giáo viên", "TRANGPT01", "Tổ Khoa học tự nhiên",
            new("College", "Sư phạm Sinh học", "Trường Cao đẳng Sư phạm Phú Thọ", 1999, new(1999, 9, 1))),
        new("Phạm Gia Duy", new(1986, 10, 18), "Male", "0394948214", "duypg01@msms-demo.vn", "025086000019", SecondCampus, "Teacher", "Giáo viên", "DUYPG01", "Tổ Khoa học tự nhiên",
            new("Bachelor", "Sư phạm Vật lý", "Trường Đại học Sư phạm – Đại học Thái Nguyên", 2008, new(2009, 9, 1))),
        new("Lý Minh Long", new(1979, 6, 25), "Male", "0318549145", "longlm01@msms-demo.vn", "025079000020", SecondCampus, "Teacher", "Giáo viên", "LONGLM01", "Tổ Khoa học tự nhiên",
            new("Bachelor", "Sư phạm Hóa học", "Trường Đại học Hùng Vương", 2001, new(2002, 9, 1))),
        new("Bùi Hữu Nam", new(1978, 5, 14), "Male", "0800130411", "nambh01@msms-demo.vn", "025078000021", SecondCampus, "Teacher", "Giáo viên", "NAMBH01", "Tổ Khoa học tự nhiên",
            new("Bachelor", "Sư phạm Sinh học", "Trường Đại học Sư phạm Hà Nội 2", 2000, new(2001, 9, 1))),
        new("Hồ Bích Hạnh", new(1998, 12, 21), "Female", "0506593976", "hanhhb01@msms-demo.vn", "025198000022", MainCampus, "Teacher", "Giáo viên", "HANHHB01", "Tổ Ngữ văn",
            new("Bachelor", "Sư phạm Ngữ văn", "Trường Đại học Sư phạm Hà Nội", 2020, new(2021, 9, 1))),
        new("Ngô Anh Khánh", new(1986, 5, 13), "Male", "0706045414", "khanhna01@msms-demo.vn", "025086000023", MainCampus, "Teacher", "Giáo viên", "KHANHNA01", "Tổ Ngữ văn",
            new("Master", "Sư phạm Ngữ văn", "Trường Đại học Sư phạm Hà Nội", 2008, new(2009, 9, 1))),
        new("Hồ Thanh Phương", new(1978, 6, 18), "Female", "0380129110", "phuonght01@msms-demo.vn", "025178000024", MainCampus, "Teacher", "Giáo viên", "PHUONGHT01", "Tổ Ngữ văn",
            new("Bachelor", "Sư phạm Ngữ văn", "Trường Đại học Hùng Vương", 2000, new(2001, 9, 1))),
        new("Trịnh Công Bình", new(1998, 5, 21), "Male", "0969256663", "binhtc01@msms-demo.vn", "025098000025", SecondCampus, "Teacher", "Giáo viên", "BINHTC01", "Tổ Ngữ văn",
            new("Bachelor", "Sư phạm Ngữ văn", "Trường Đại học Sư phạm – Đại học Thái Nguyên", 2020, new(2021, 9, 1))),
        new("Đặng Thu Thu", new(1995, 11, 1), "Female", "0586423004", "thudt01@msms-demo.vn", "025195000026", SecondCampus, "Teacher", "Giáo viên", "THUDT01", "Tổ Ngữ văn",
            new("Bachelor", "Sư phạm Ngữ văn", "Trường Đại học Sư phạm Hà Nội 2", 2017, new(2018, 9, 1))),
        new("Lý Mai Anh", new(1982, 10, 21), "Female", "0928084585", "anhlm01@msms-demo.vn", "025182000027", SecondCampus, "Teacher", "Giáo viên", "ANHLM01", "Tổ Ngữ văn",
            new("College", "Sư phạm Ngữ văn", "Trường Cao đẳng Sư phạm Phú Thọ", 2003, new(2003, 9, 1))),
        new("Nguyễn Thị Hòa", new(1987, 4, 9), "Female", "0912447085", "vanphong@msms-demo.vn", "025187000028", MainCampus, "OfficeStaff", "Nhân viên văn phòng", null, null,
            new("Bachelor", "Quản trị văn phòng", "Trường Đại học Nội vụ Hà Nội", 2009, new(2010, 9, 1))),
        new("Lò Văn Thành", new(1991, 6, 2), "Male", "0386110254", "thanhlv01@msms-demo.vn", "025091000029", MainCampus, "Teacher", "Giáo viên", "THANHLV01", "Tổ Thể dục – Nghệ thuật",
            new("Bachelor", "Giáo dục Thể chất", "Trường Đại học Sư phạm Hà Nội", 2013, new(2014, 9, 1))),
        new("Hà Thị Mến", new(1989, 10, 23), "Female", "0347921568", "menht01@msms-demo.vn", "025189000030", SecondCampus, "Teacher", "Giáo viên", "MENHT01", "Tổ Thể dục – Nghệ thuật",
            new("Bachelor", "Giáo dục Thể chất", "Trường Đại học Hùng Vương", 2011, new(2012, 9, 1))),
    ];

    public static readonly PupilDef[] Pupils =
    [
        new("Đặng Khánh Quỳnh", new(2015, 12, 5), "Female", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A1", "025315000029", "Đặng Anh Hậu", "Bố", "0537555597"),
        new("Trần Văn Thắng", new(2015, 8, 8), "Male", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A1", "025215000028", "Trần Ngọc Oanh", "Mẹ", "0889821046"),
        new("Hồ Đức Khánh", new(2012, 8, 25), "Male", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A1", "025212000063", "Hồ Thùy Linh", "Mẹ", "0834999248"),
        new("Ngô Quang Hiếu", new(2015, 5, 27), "Male", "Phố Chiến Thắng, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A1", "025215000030", "Ngô Công Vinh", "Bố", "0707207547"),
        new("Vũ Hồng Thảo", new(2015, 11, 15), "Female", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A1", "025315000031", "Vũ Hữu Trung", "Bố", "0843906188"),
        new("Lương Ngọc Thịnh", new(2015, 11, 26), "Male", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A1", "025215000032", "Lương Mai Chi", "Mẹ", "0518895755"),
        new("Đỗ Quang Bảo", new(2015, 7, 21), "Male", "Khu Trung Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A2", "025215000033", "Đỗ Đức Hiếu", "Bố", "0348861930"),
        new("Mai Thị Thảo", new(2015, 9, 27), "Female", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A2", "025315000034", "Mai Quang Minh", "Bố", "0582834728"),
        new("Trần Minh Nam", new(2015, 6, 10), "Male", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A2", "025215000035", "Trần Hồng Thảo", "Mẹ", "0889832982"),
        new("Bùi Thu Thủy", new(2015, 2, 24), "Female", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A2", "025315000036", "Bùi Thu Xuân", "Mẹ", "0500442248"),
        new("Lương Quang Phúc", new(2015, 12, 28), "Male", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A2", "025215000037", "Lương Thu Châu", "Mẹ", "0320226978"),
        new("Mai Xuân Quân", new(2014, 9, 26), "Male", "Khu Trung Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A1", "025214000043", "Mai Thùy Phương", "Mẹ", "0808244560"),
        new("Trịnh Thị Thu", new(2014, 9, 11), "Female", "Khu Trung Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A1", "025314000044", "Trịnh Ngọc Thịnh", "Bố", "0757212835"),
        new("Phan Văn Thịnh", new(2014, 9, 4), "Male", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A1", "025214000045", "Phan Gia Thắng", "Bố", "0508541775"),
        new("Ngô Ngọc Thảo", new(2014, 4, 10), "Female", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A1", "025314000046", "Ngô Khánh Diệp", "Mẹ", "0514401901"),
        new("Hoàng Gia Bình", new(2014, 3, 8), "Male", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A1", "025214000047", "Hoàng Bích Oanh", "Mẹ", "0969797802"),
        new("Đặng Hữu Nghĩa", new(2013, 4, 22), "Male", "Khu Trung Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A1", "025213000053", "Đặng Anh Hậu", "Bố", "0537555597"),
        new("Hồ Kim Dung", new(2013, 6, 18), "Female", "Phố Chiến Thắng, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A1", "025313000054", "Hồ Kim Nhung", "Mẹ", "0933042845"),
        new("Mai Xuân Đạt", new(2013, 4, 6), "Male", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A1", "025213000055", "Mai Minh Quang", "Bố", "0938178057"),
        new("Đặng Hồng Vân", new(2013, 6, 26), "Female", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A1", "025313000056", "Đặng Khánh Hằng", "Mẹ", "0937041214"),
        new("Dương Quang Khoa", new(2013, 12, 15), "Male", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A1", "025213000057", "Dương Hữu Bình", "Bố", "0974182889"),
        new("Trịnh Thùy Vy", new(2012, 11, 12), "Female", "Phố Chiến Thắng, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A1", "025312000064", "Trịnh Văn Đạt", "Bố", "0379137298"),
        new("Trần Xuân Hậu", new(2012, 1, 6), "Male", "Phố Chiến Thắng, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A1", "025212000065", "Trần Bích Linh", "Mẹ", "0920984264"),
        new("Lương Mai Hà", new(2012, 10, 11), "Female", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A1", "025312000066", "Lương Gia Sơn", "Bố", "0360791135"),
        new("Lý Ngọc Phúc", new(2012, 6, 16), "Male", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A1", "025212000067", "Lý Đức Phúc", "Bố", "0847744796"),
        new("Đỗ Gia Dũng", new(2015, 7, 13), "Male", "Xóm Suối Rút, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A3", "025215000038", "Đỗ Mai Trang", "Mẹ", "0558176252"),
        new("Trịnh Thu Dung", new(2015, 2, 4), "Female", "Xóm Liên Vũ 1, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A3", "025315000039", "Trịnh Thị Chi", "Mẹ", "0901594502"),
        new("Dương Công Hiếu", new(2015, 5, 9), "Male", "Xóm Chiềng Trào, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A3", "025215000040", "Dương Ngọc Vy", "Mẹ", "0832337352"),
        new("Vũ Thu Phương", new(2015, 5, 10), "Female", "Xóm Suối Rút, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A3", "025315000041", "Vũ Kim Tâm", "Mẹ", "0875347897"),
        new("Đỗ Công Khoa", new(2015, 4, 13), "Male", "Xóm Chiềng Trào, Xã Lạc Sơn, Tỉnh Phú Thọ", "6A3", "025215000042", "Đỗ Quang Hậu", "Bố", "0311592123"),
        new("Hồ Ngọc Long", new(2014, 12, 28), "Male", "Xóm Chiềng Trào, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A2", "025214000048", "Hồ Thu Lan", "Mẹ", "0961284001"),
        new("Dương Mai Hạnh", new(2014, 11, 10), "Female", "Xóm Chiềng Trào, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A2", "025314000049", "Dương Khánh Linh", "Mẹ", "0724735736"),
        new("Ngô Ngọc Quang", new(2014, 2, 16), "Male", "Xóm Suối Rút, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A2", "025214000050", "Ngô Công Minh", "Bố", "0973927319"),
        new("Trịnh Thùy Diệp", new(2014, 11, 12), "Female", "Xóm Đồi Cao, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A2", "025314000051", "Trịnh Xuân Việt", "Bố", "0507360872"),
        new("Ngô Đức Nam", new(2014, 2, 25), "Male", "Xóm Đồi Cao, Xã Lạc Sơn, Tỉnh Phú Thọ", "7A2", "025214000052", "Ngô Anh Đạt", "Bố", "0769059828"),
        new("Hoàng Xuân Tuấn", new(2013, 2, 11), "Male", "Xóm Liên Vũ 2, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A2", "025213000058", "Hoàng Bích Diệp", "Mẹ", "0985386713"),
        new("Bùi Bích Ngọc", new(2013, 9, 5), "Female", "Xóm Liên Vũ 2, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A2", "025313000059", "Bùi Xuân Hải", "Bố", "0517922328"),
        new("Đặng Công Khoa", new(2013, 2, 18), "Male", "Xóm Liên Vũ 2, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A2", "025213000060", "Đặng Công Hải", "Bố", "0727105129"),
        new("Đỗ Thanh Châu", new(2013, 7, 21), "Female", "Xóm Đồi Cao, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A2", "025313000061", "Đỗ Thùy Diệp", "Mẹ", "0825278120"),
        new("Nguyễn Anh Duy", new(2013, 11, 11), "Male", "Xóm Đồi Cao, Xã Lạc Sơn, Tỉnh Phú Thọ", "8A2", "025213000062", "Nguyễn Ngọc Thủy", "Mẹ", "0869585190"),
        new("Trần Quang Thắng", new(2012, 11, 4), "Male", "Xóm Liên Vũ 2, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A2", "025212000068", "Trần Công Vinh", "Bố", "0319803346"),
        new("Hồ Thị Vân", new(2012, 8, 7), "Female", "Xóm Suối Rút, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A2", "025312000069", "Hồ Công Bảo", "Bố", "0936295863"),
        new("Bùi Gia Thắng", new(2012, 2, 12), "Male", "Xóm Suối Rút, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A2", "025212000070", "Bùi Mai Huyền", "Mẹ", "0586457328"),
        new("Vũ Khánh Vân", new(2012, 2, 1), "Female", "Xóm Liên Vũ 1, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A2", "025312000071", "Vũ Gia Vinh", "Bố", "0342692767"),
        new("Hồ Quang Tùng", new(2012, 10, 7), "Male", "Xóm Liên Vũ 1, Xã Lạc Sơn, Tỉnh Phú Thọ", "9A2", "025212000072", "Hồ Thanh Yến", "Mẹ", "0998584638"),
    ];

    /// <summary>
    /// Năm học cũ 2025-2026, phân hiệu chính: lớp 6B1 và 9B1. Đủ một em Xuất sắc, em Giỏi, em lên lớp, em kiểm tra lại, em rèn luyện hè,
    /// em ở lại vì nghỉ quá 45 ngày (6B1); lớp cuối cấp có em hoàn thành chương trình và em chờ xét hè (9B1).
    /// </summary>
    public static readonly PastPupilDef[] PastPupils =
    [
        new("Nguyễn Hải Đăng", new(2014, 3, 12), "Male", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", "6B1", "025214000091", "Nguyễn Văn Quý", "Bố", "0915224631",
            9.4m, 9.1m, 9.3m, 9.6m, ["Good", "Good", "Good"], "Học tập xuất sắc, gương mẫu, tích cực giúp đỡ bạn bè.", 0),
        new("Trần Mai Anh", new(2014, 8, 25), "Female", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "6B1", "025314000092", "Trần Thị Liên", "Mẹ", "0984557210",
            8.6m, 8.9m, 8.2m, 9.0m, ["Good", "Good", "Good"], "Chăm chỉ, cẩn thận, có tinh thần trách nhiệm với lớp.", 1),
        new("Lê Văn Hùng", new(2014, 1, 30), "Male", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "6B1", "025214000093", "Lê Văn Phúc", "Bố", "0367249815",
            7.2m, 6.8m, 7.5m, 8.0m, ["Fair", "Fair", "Fair"], "Ngoan, học khá đều các môn, cần mạnh dạn phát biểu hơn.", 2),
        new("Phạm Minh Châu", new(2014, 6, 7), "Female", "Khu Trung Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "6B1", "025314000094", "Phạm Thị Hạnh", "Mẹ", "0858136427",
            4.3m, 6.0m, 5.6m, 7.0m, ["Good", "Good", "Good"], "Lễ phép, chăm ngoan; môn Toán còn yếu, cần ôn tập thêm trong hè.", 1),
        new("Hoàng Đức Long", new(2014, 10, 19), "Male", "Phố Chiến Thắng, Xã Lạc Sơn, Tỉnh Phú Thọ", "6B1", "025214000095", "Hoàng Văn Hải", "Bố", "0935681204",
            6.2m, 5.8m, 6.5m, 7.1m, ["Pass", "Fail", "Fail"], "Nhiều lần vi phạm nội quy, chưa nghiêm túc trong giờ học; cần rèn luyện thêm trong hè.", 3),
        new("Vũ Hồng Nhung", new(2014, 12, 2), "Female", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", "6B1", "025314000096", "Vũ Thị Lan", "Mẹ", "0399702146",
            6.5m, 7.0m, 6.8m, 7.4m, ["Fair", "Fair", "Fair"], "Ngoan, có cố gắng nhưng nghỉ học dài ngày vì ốm nên chưa theo kịp chương trình.", 48),
        new("Đỗ Minh Quân", new(2011, 4, 15), "Male", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "9B1", "025211000097", "Đỗ Văn Thành", "Bố", "0912880347",
            8.8m, 8.4m, 8.5m, 9.2m, ["Good", "Good", "Good"], "Học tốt, năng động, là lớp trưởng gương mẫu.", 0),
        new("Bùi Thanh Hà", new(2011, 9, 3), "Female", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", "9B1", "025311000098", "Bùi Thị Ngọc", "Mẹ", "0976402518",
            7.8m, 8.2m, 7.0m, 8.5m, ["Fair", "Good", "Good"], "Chăm ngoan, tiến bộ rõ trong học kỳ II.", 1),
        new("Ngô Văn Toàn", new(2011, 2, 21), "Male", "Khu Trung Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "9B1", "025211000099", "Ngô Văn Sáng", "Bố", "0346915720",
            5.6m, 5.9m, 5.2m, 6.8m, ["Fair", "Fair", "Fair"], "Hiền lành, chấp hành nội quy; cần chăm học hơn.", 2),
        new("Lý Thu Hằng", new(2011, 7, 28), "Female", "Phố Chiến Thắng, Xã Lạc Sơn, Tỉnh Phú Thọ", "9B1", "025311000100", "Lý Văn Tuấn", "Bố", "0827364519",
            7.0m, 7.6m, 6.9m, 8.1m, ["Good", "Good", "Good"], "Ngoan, nhiệt tình tham gia hoạt động của lớp.", 0),
        new("Trịnh Văn Khải", new(2011, 11, 11), "Male", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", "9B1", "025211000101", "Trịnh Thị Hoa", "Mẹ", "0918247063",
            5.5m, 4.4m, 5.8m, 6.2m, ["Fair", "Fair", "Fair"], "Có ý thức nhưng môn Ngữ văn còn yếu, cần ôn tập thêm trong hè.", 2),
        new("Đặng Thị Yến", new(2011, 5, 9), "Female", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", "9B1", "025311000102", "Đặng Văn Bình", "Bố", "0963518042",
            4.6m, 5.4m, 5.1m, 6.0m, ["Pass", "Fail", "Fail"], "Hay đi học muộn, chưa tập trung; cần rèn luyện thêm trong hè và ôn tập môn Toán.", 3),
    ];

    /// <summary>Học sinh lớp 6 mới tiếp nhận, chưa có lớp: nằm trong danh sách chờ xếp lớp của phân hiệu, có điểm khảo sát để chia lớp.</summary>
    public static readonly NewPupilDef[] NewPupils =
    [
        new("Nguyễn Minh Anh", new(2015, 3, 14), "Female", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025315000073", 26.5m, "Nguyễn Văn Toàn", "Bố", "0912345601"),
        new("Lê Hoàng Nam", new(2015, 7, 2), "Male", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025215000074", 21.75m, "Lê Thị Hoa", "Mẹ", "0983120456"),
        new("Phạm Thu Trang", new(2015, 1, 25), "Female", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025315000075", 27.25m, "Phạm Quốc Hưng", "Bố", "0904671238"),
        new("Dương Gia Huy", new(2015, 9, 30), "Male", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025215000076", 19.5m, "Dương Hữu Bình", "Bố", "0974182889"),
        new("Vũ Ngọc Diệp", new(2015, 5, 19), "Female", "Khu Trung Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025315000077", 23.75m, "Vũ Thanh Hải", "Bố", "0965238104"),
        new("Trần Đức Mạnh", new(2015, 11, 8), "Male", "Phố Chiến Thắng, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025215000078", 16.5m, "Trần Thị Nhàn", "Mẹ", "0389452017"),
        new("Hoàng Bảo Ngọc", new(2015, 4, 3), "Female", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025315000079", 28.5m, "Hoàng Minh Tâm", "Bố", "0936782145"),
        new("Đinh Quang Minh", new(2015, 8, 21), "Male", "Khu Đồng Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025215000080", 20.5m, "Đinh Thị Thu", "Mẹ", "0352198764"),
        new("Bùi Khánh Linh", new(2015, 12, 12), "Female", "Phố Chiến Thắng, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025315000081", 25m, "Bùi Văn Lực", "Bố", "0917635402"),
        new("Ngô Thành Đạt", new(2015, 2, 17), "Male", "Khu Trung Tâm, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025215000082", 14.25m, "Ngô Thị Hằng", "Mẹ", "0868241903"),
        new("Mai Phương Thảo", new(2015, 6, 28), "Female", "Phố Thanh Bình, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025315000083", 22.75m, "Mai Đức Thắng", "Bố", "0943517826"),
        new("Lương Tuấn Kiệt", new(2015, 10, 5), "Male", "Phố Hữu Nghị, Xã Lạc Sơn, Tỉnh Phú Thọ", MainCampus, "025215000084", 18.25m, "Lương Thị Mai", "Mẹ", "0375986214"),
        new("Hà Văn Phong", new(2015, 3, 22), "Male", "Xóm Chiềng Trào, Xã Lạc Sơn, Tỉnh Phú Thọ", SecondCampus, "025215000085", 21.25m, "Hà Văn Sơn", "Bố", "0396284715"),
        new("Đinh Thị Ánh", new(2015, 9, 9), "Female", "Xóm Suối Rút, Xã Lạc Sơn, Tỉnh Phú Thọ", SecondCampus, "025315000086", 25.75m, "Đinh Văn Kha", "Bố", "0978341260"),
        new("Bùi Văn Tài", new(2015, 1, 11), "Male", "Xóm Liên Vũ 1, Xã Lạc Sơn, Tỉnh Phú Thọ", SecondCampus, "025215000087", 15.5m, "Bùi Thị Xuân", "Mẹ", "0337182594"),
        new("Quách Thị Hương", new(2015, 5, 27), "Female", "Xóm Đồi Cao, Xã Lạc Sơn, Tỉnh Phú Thọ", SecondCampus, "025315000088", 23.5m, "Quách Văn Định", "Bố", "0889516372"),
        new("Xa Văn Lâm", new(2015, 7, 15), "Male", "Xóm Liên Vũ 2, Xã Lạc Sơn, Tỉnh Phú Thọ", SecondCampus, "025215000089", 19.75m, "Xa Thị Nụ", "Mẹ", "0946273518"),
        new("Lò Thị Ngân", new(2015, 11, 30), "Female", "Xóm Chiềng Trào, Xã Lạc Sơn, Tỉnh Phú Thọ", SecondCampus, "025315000090", 27.75m, "Lò Văn Pắn", "Bố", "0962817435"),
    ];
}
