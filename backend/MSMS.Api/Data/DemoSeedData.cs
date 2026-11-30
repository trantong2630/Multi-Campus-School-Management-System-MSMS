namespace MSMS.Api.Data;

/// <summary>
/// Dữ liệu người của <see cref="DemoSeeder"/>: 27 cán bộ và 45 học sinh kèm phụ huynh đại diện, trường THCS Lạc Sơn hai phân hiệu.
/// Thứ tự giữ cố định vì mã hồ sơ (và tên đăng nhập) sinh theo thứ tự tạo. Phụ huynh nhận diện theo số điện thoại: cùng số là một người.
/// </summary>
public static class DemoSeedData
{
    public const string MainCampus = "Phân Hiệu Chính_Lạc Sơn";
    public const string SecondCampus = "Phân Hiệu 2_Liên Vũ";

    public sealed record StaffDef(string Name, DateOnly Dob, string Gender, string Phone, string Email, string NationalId,
        string Campus, string AccountType, string Position, string? Abbr, string? Department);

    public sealed record PupilDef(string Name, DateOnly Dob, string Gender, string Address, string Class, string NationalId,
        string ParentName, string Relationship, string ParentPhone);

    public static readonly StaffDef[] Staff =
    [
        new("Phạm Công Trung", new(1975, 11, 17), "Male", "0939986987", "hieutruong@msms-demo.vn", "025075000001", MainCampus, "Principal", "Hiệu trưởng", null, null),
        new("Đinh Thùy Lan", new(1980, 2, 20), "Female", "0941707536", "hieupho1@msms-demo.vn", "025180000002", MainCampus, "VicePrincipal", "Phó hiệu trưởng", null, null),
        new("Bùi Công Quang", new(1982, 7, 12), "Male", "0515188447", "hieupho2@msms-demo.vn", "025082000003", SecondCampus, "VicePrincipal", "Phó hiệu trưởng", null, null),
        new("Trần Đức Kiên", new(1990, 3, 15), "Male", "0540557616", "kien241004@gmail.com", "025090000004", MainCampus, "Teacher", "Giáo viên", "KIENTD01", "Tổ Toán – Tin"),
        new("Mai Gia Khoa", new(1997, 9, 23), "Male", "0716229486", "khoamg01@msms-demo.vn", "025097000012", MainCampus, "Teacher", "Giáo viên", "KHOAMG01", "Tổ Toán – Tin"),
        new("Phạm Kim Dung", new(1997, 7, 16), "Female", "0546978809", "dungpk01@msms-demo.vn", "025197000005", MainCampus, "Teacher", "Giáo viên", "DUNGPK01", "Tổ Toán – Tin"),
        new("Lê Mai Phương", new(1993, 2, 12), "Female", "0362701079", "phuonglm01@msms-demo.vn", "025193000010", MainCampus, "Teacher", "Giáo viên", "PHUONGLM01", "Tổ Toán – Tin"),
        new("Hoàng Văn Duy", new(1994, 2, 22), "Male", "0567273177", "duyhv01@msms-demo.vn", "025094000006", MainCampus, "Teacher", "Giáo viên", "DUYHV01", "Tổ Toán – Tin"),
        new("Trần Đức Kiên", new(1990, 3, 15), "Male", "0786488766", "kientd02@msms-demo.vn", "025090000007", SecondCampus, "Teacher", "Giáo viên", "KIENTD02", "Tổ Toán – Tin"),
        new("Đỗ Hữu Hùng", new(1979, 11, 5), "Male", "0578753477", "hungdh01@msms-demo.vn", "025079000008", SecondCampus, "Teacher", "Giáo viên", "HUNGDH01", "Tổ Toán – Tin"),
        new("Lý Khánh Nga", new(1979, 5, 27), "Female", "0771784726", "ngalk01@msms-demo.vn", "025179000009", SecondCampus, "Teacher", "Giáo viên", "NGALK01", "Tổ Toán – Tin"),
        new("Vũ Quang Long", new(1997, 9, 2), "Male", "0752059972", "longvq01@msms-demo.vn", "025097000011", MainCampus, "Teacher", "Giáo viên", "LONGVQ01", "Tổ Toán – Tin"),
        new("Hoàng Khánh Xuân", new(1984, 1, 13), "Female", "0961055008", "xuanhk01@msms-demo.vn", "025184000013", SecondCampus, "Teacher", "Giáo viên", "XUANHK01", "Tổ Toán – Tin"),
        new("Hồ Mai Châu", new(1988, 8, 4), "Female", "0899229836", "chauhm01@msms-demo.vn", "025188000014", SecondCampus, "Teacher", "Giáo viên", "CHAUHM01", "Tổ Toán – Tin"),
        new("Đinh Thanh Trang", new(1980, 7, 18), "Female", "0932080737", "trangdt01@msms-demo.vn", "025180000015", SecondCampus, "Teacher", "Giáo viên", "TRANGDT01", "Tổ Toán – Tin"),
        new("Hoàng Anh Huy", new(1994, 3, 5), "Male", "0364686164", "huyha01@msms-demo.vn", "025094000016", MainCampus, "Teacher", "Giáo viên", "HUYHA01", "Tổ Khoa học tự nhiên"),
        new("Ngô Minh Tuấn", new(1992, 7, 16), "Male", "0772587718", "tuannm01@msms-demo.vn", "025092000017", MainCampus, "Teacher", "Giáo viên", "TUANNM01", "Tổ Khoa học tự nhiên"),
        new("Phạm Thùy Trang", new(1978, 8, 3), "Female", "0768205258", "trangpt01@msms-demo.vn", "025178000018", MainCampus, "Teacher", "Giáo viên", "TRANGPT01", "Tổ Khoa học tự nhiên"),
        new("Phạm Gia Duy", new(1986, 10, 18), "Male", "0394948214", "duypg01@msms-demo.vn", "025086000019", SecondCampus, "Teacher", "Giáo viên", "DUYPG01", "Tổ Khoa học tự nhiên"),
        new("Lý Minh Long", new(1979, 6, 25), "Male", "0318549145", "longlm01@msms-demo.vn", "025079000020", SecondCampus, "Teacher", "Giáo viên", "LONGLM01", "Tổ Khoa học tự nhiên"),
        new("Bùi Hữu Nam", new(1978, 5, 14), "Male", "0800130411", "nambh01@msms-demo.vn", "025078000021", SecondCampus, "Teacher", "Giáo viên", "NAMBH01", "Tổ Khoa học tự nhiên"),
        new("Hồ Bích Hạnh", new(1998, 12, 21), "Female", "0506593976", "hanhhb01@msms-demo.vn", "025198000022", MainCampus, "Teacher", "Giáo viên", "HANHHB01", "Tổ Ngữ văn"),
        new("Ngô Anh Khánh", new(1986, 5, 13), "Male", "0706045414", "khanhna01@msms-demo.vn", "025086000023", MainCampus, "Teacher", "Giáo viên", "KHANHNA01", "Tổ Ngữ văn"),
        new("Hồ Thanh Phương", new(1978, 6, 18), "Female", "0380129110", "phuonght01@msms-demo.vn", "025178000024", MainCampus, "Teacher", "Giáo viên", "PHUONGHT01", "Tổ Ngữ văn"),
        new("Trịnh Công Bình", new(1998, 5, 21), "Male", "0969256663", "binhtc01@msms-demo.vn", "025098000025", SecondCampus, "Teacher", "Giáo viên", "BINHTC01", "Tổ Ngữ văn"),
        new("Đặng Thu Thu", new(1995, 11, 1), "Female", "0586423004", "thudt01@msms-demo.vn", "025195000026", SecondCampus, "Teacher", "Giáo viên", "THUDT01", "Tổ Ngữ văn"),
        new("Lý Mai Anh", new(1982, 10, 21), "Female", "0928084585", "anhlm01@msms-demo.vn", "025182000027", SecondCampus, "Teacher", "Giáo viên", "ANHLM01", "Tổ Ngữ văn"),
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
}
