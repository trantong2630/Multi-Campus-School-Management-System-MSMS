using MSMS.Api.Common.Rules;
using MSMS.Api.Data.Entities;
using MSMS.Api.Modules.Lrn.Services;
using static MSMS.Api.Data.DemoSeedData;

namespace MSMS.Api.Data;

/// <summary>
/// Bài tập về nhà của năm học hiện hành (LRN): ngân hàng câu hỏi Sẵn dùng (Toán 6, 7, 8, Ngữ văn 8, Khoa học tự nhiên 9, đủ bốn mức độ),
/// các bài đã giao trong khoảng bốn tuần gần đây ở cả hai phân hiệu kèm bài nộp đã chấm, và một bài Toán 8A1 đang mở mà em Mai Xuân Đạt
/// chưa làm để demo làm bài và phân tích AI. Bài nộp được chấm theo đúng <see cref="QuizRules"/> như khi học sinh nộp thật; chưa có
/// phân tích AI. Tỷ lệ nộp và điểm khác nhau theo lớp, môn và mức độ để thống kê và MSMS AI có số liệu so sánh.
/// </summary>
public static partial class DemoSeeder
{
    /// <summary>Câu hỏi trắc nghiệm: bốn lựa chọn A–D, <paramref name="Correct"/> là các nhãn đúng (ví dụ "A" hoặc "AC").</summary>
    private sealed record QuizDef(string Key, string Subject, byte Grade, string Topic, string Difficulty, string Content, string[] Options, string Correct,
        string Explanation);

    private const string R = Difficulties.Recognize, U = Difficulties.Understand, A = Difficulties.Apply, H = Difficulties.HighApply;

    private static readonly QuizDef[] QuestionBank =
    [
        // ---- Toán 6 ----
        new("T6-01", "TOAN", 6, "Tập hợp", R, "Cho tập hợp A = {1; 3; 5; 7}. Khẳng định nào sau đây đúng?",
            ["3 ∈ A", "2 ∈ A", "7 ∉ A", "5 ∉ A"], "A", "3 là một phần tử của A nên 3 ∈ A."),
        new("T6-02", "TOAN", 6, "Tập hợp", U, "Tập hợp các số tự nhiên lớn hơn 4 và nhỏ hơn 9 có bao nhiêu phần tử?",
            ["3", "4", "5", "6"], "B", "Các phần tử là 5; 6; 7; 8 nên có 4 phần tử."),
        new("T6-03", "TOAN", 6, "Số nguyên tố", R, "Số nào sau đây là số nguyên tố?",
            ["21", "27", "29", "33"], "C", "29 chỉ có hai ước là 1 và 29; 21, 27, 33 đều chia hết cho 3."),
        new("T6-04", "TOAN", 6, "Dấu hiệu chia hết", U, "Số nào sau đây chia hết cho cả 2, 3 và 5?",
            ["120", "125", "132", "105"], "A", "120 có chữ số tận cùng là 0 và tổng các chữ số bằng 3 nên chia hết cho 2, 3 và 5."),
        new("T6-05", "TOAN", 6, "Số nguyên", A, "Kết quả của phép tính (−12) + 7 − (−5) là",
            ["0", "−10", "10", "−24"], "A", "(−12) + 7 + 5 = 0."),
        new("T6-06", "TOAN", 6, "Ước chung lớn nhất", A, "ƯCLN(24, 36) bằng",
            ["6", "12", "24", "72"], "B", "24 = 2³·3, 36 = 2²·3² nên ƯCLN = 2²·3 = 12."),
        new("T6-07", "TOAN", 6, "Ước chung lớn nhất", H,
            "Một lớp có 48 bạn nam và 60 bạn nữ được chia thành nhiều nhóm nhất sao cho số nam và số nữ ở các nhóm đều như nhau. Mỗi nhóm có bao nhiêu bạn?",
            ["9", "12", "4", "5"], "A", "Số nhóm nhiều nhất là ƯCLN(48, 60) = 12; mỗi nhóm có 4 nam và 5 nữ, tức 9 bạn."),

        // ---- Toán 7 ----
        new("T7-01", "TOAN", 7, "Số hữu tỉ", R, "Số nào sau đây là số hữu tỉ âm?",
            ["−3/4", "0", "2/5", "(−3)/(−4)"], "A", "−3/4 nhỏ hơn 0; (−3)/(−4) = 3/4 là số dương, còn 0 không âm cũng không dương."),
        new("T7-02", "TOAN", 7, "Số hữu tỉ", R, "Số đối của 2/3 là",
            ["3/2", "−2/3", "−3/2", "2/3"], "B", "Hai số đối nhau có tổng bằng 0: 2/3 + (−2/3) = 0."),
        new("T7-03", "TOAN", 7, "Số hữu tỉ", U, "Kết quả của 1/2 + 1/3 là",
            ["2/5", "5/6", "1/6", "1/5"], "B", "1/2 + 1/3 = 3/6 + 2/6 = 5/6."),
        new("T7-04", "TOAN", 7, "Lũy thừa của số hữu tỉ", U, "Giá trị của (−2)³ là",
            ["8", "−6", "−8", "6"], "C", "(−2)³ = (−2)·(−2)·(−2) = −8."),
        new("T7-05", "TOAN", 7, "Số hữu tỉ", A, "Tìm x, biết x − 1/4 = 3/4.",
            ["1/2", "1", "−1/2", "3/16"], "B", "x = 3/4 + 1/4 = 1."),
        new("T7-06", "TOAN", 7, "Lũy thừa của số hữu tỉ", A, "Giá trị của 2⁵ : 2³ là",
            ["4", "2", "8", "16"], "A", "2⁵ : 2³ = 2⁵⁻³ = 2² = 4."),
        new("T7-07", "TOAN", 7, "Số thực", R, "Số nào sau đây là số vô tỉ?",
            ["√9", "0,25", "√2", "−1/3"], "C", "√2 là số thập phân vô hạn không tuần hoàn; √9 = 3."),
        new("T7-08", "TOAN", 7, "Số thực", U, "Giá trị tuyệt đối |−3,5| bằng",
            ["−3,5", "3,5", "0", "7"], "B", "Giá trị tuyệt đối của một số luôn không âm: |−3,5| = 3,5."),
        new("T7-09", "TOAN", 7, "Số thực", U, "Những số nào sau đây là số hữu tỉ?",
            ["0,5", "√5", "−7", "π"], "AC", "0,5 = 1/2 và −7 = −7/1 viết được dưới dạng phân số; √5 và π là số vô tỉ."),
        new("T7-10", "TOAN", 7, "Góc và đường thẳng song song", R, "Hai góc đối đỉnh thì",
            ["bằng nhau", "bù nhau", "phụ nhau", "kề nhau"], "A", "Hai góc đối đỉnh luôn bằng nhau."),
        new("T7-11", "TOAN", 7, "Góc và đường thẳng song song", A, "Hai góc kề bù, trong đó một góc bằng 65°. Góc còn lại bằng",
            ["25°", "115°", "65°", "135°"], "B", "Hai góc kề bù có tổng bằng 180°: 180° − 65° = 115°."),
        new("T7-12", "TOAN", 7, "Góc và đường thẳng song song", A,
            "Đường thẳng c cắt hai đường thẳng song song a và b. Hai góc trong cùng phía tạo thành có một góc bằng 70°. Góc còn lại bằng",
            ["70°", "110°", "20°", "180°"], "B", "Hai góc trong cùng phía bù nhau: 180° − 70° = 110°."),
        new("T7-13", "TOAN", 7, "Tam giác", H, "Tam giác ABC có góc A bằng 50° và góc B bằng góc C. Số đo góc B là",
            ["65°", "50°", "130°", "75°"], "A", "Góc B + góc C = 180° − 50° = 130°, mà hai góc bằng nhau nên mỗi góc 65°."),

        // ---- Toán 8 ----
        new("T8-01", "TOAN", 8, "Đa thức", R, "Bậc của đa thức 3x²y + 2xy³ − 5 là",
            ["3", "4", "5", "2"], "B", "Hạng tử 2xy³ có bậc 1 + 3 = 4, là bậc cao nhất."),
        new("T8-02", "TOAN", 8, "Đa thức", R, "Đơn thức nào đồng dạng với đơn thức 2x²y?",
            ["−5x²y", "2xy²", "2x²y²", "x²"], "A", "Đơn thức đồng dạng có cùng phần biến x²y."),
        new("T8-03", "TOAN", 8, "Đa thức", U, "Thu gọn biểu thức 3x + 2y − x + y được",
            ["2x + 3y", "4x + 3y", "2x + y", "3x + 3y"], "A", "(3x − x) + (2y + y) = 2x + 3y."),
        new("T8-04", "TOAN", 8, "Đa thức", U, "Kết quả của phép nhân x(x − 2) là",
            ["x² − 2x", "x² − 2", "2x − x²", "x² + 2x"], "A", "x·x − x·2 = x² − 2x."),
        new("T8-05", "TOAN", 8, "Hằng đẳng thức đáng nhớ", R, "(a + b)² bằng",
            ["a² + b²", "a² + 2ab + b²", "a² − 2ab + b²", "a² + ab + b²"], "B", "Bình phương của một tổng: (a + b)² = a² + 2ab + b²."),
        new("T8-06", "TOAN", 8, "Hằng đẳng thức đáng nhớ", U, "Biểu thức x² − 9 viết thành tích là",
            ["(x − 3)(x + 3)", "(x − 3)²", "(x + 9)(x − 1)", "(x − 9)(x + 1)"], "A", "Hiệu hai bình phương: x² − 3² = (x − 3)(x + 3)."),
        new("T8-07", "TOAN", 8, "Hằng đẳng thức đáng nhớ", A, "Giá trị của biểu thức 101² − 99² là",
            ["400", "200", "4", "40 000"], "A", "101² − 99² = (101 − 99)(101 + 99) = 2·200 = 400."),
        new("T8-08", "TOAN", 8, "Hằng đẳng thức đáng nhớ", A, "Phân tích x² + 6x + 9 thành nhân tử được",
            ["(x + 3)²", "(x + 9)²", "(x + 3)(x − 3)", "(x + 6)²"], "A", "x² + 2·x·3 + 3² = (x + 3)²."),
        new("T8-09", "TOAN", 8, "Tứ giác", R, "Tổng các góc của một tứ giác bằng",
            ["180°", "360°", "540°", "90°"], "B", "Tổng các góc của một tứ giác bằng 360°."),
        new("T8-10", "TOAN", 8, "Hằng đẳng thức đáng nhớ", H, "Giá trị của x thỏa mãn x² − 4x + 4 = 0 là",
            ["2", "−2", "4", "0"], "A", "x² − 4x + 4 = (x − 2)² = 0 nên x = 2."),
        new("T8-11", "TOAN", 8, "Tứ giác", U, "Những khẳng định nào sau đây đúng?",
            ["Hình chữ nhật là hình bình hành", "Hình thoi có hai đường chéo vuông góc với nhau",
                "Hình thang cân có hai cạnh bên song song", "Tứ giác có hai góc vuông là hình chữ nhật"],
            "AB", "Hình chữ nhật là hình bình hành có một góc vuông; hai đường chéo của hình thoi vuông góc với nhau."),

        // ---- Ngữ văn 8 ----
        new("V8-01", "VAN", 8, "Văn bản nghị luận", R, "Tác giả của “Hịch tướng sĩ” là",
            ["Trần Quốc Tuấn", "Nguyễn Trãi", "Lý Thường Kiệt", "Trần Nhân Tông"], "A", "“Hịch tướng sĩ” do Hưng Đạo Vương Trần Quốc Tuấn viết."),
        new("V8-02", "VAN", 8, "Thơ Đường luật", R, "Bài thơ “Thu điếu” của Nguyễn Khuyến được viết theo thể thơ nào?",
            ["Thất ngôn bát cú Đường luật", "Lục bát", "Song thất lục bát", "Thơ tự do"], "A", "Bài thơ có 8 câu, mỗi câu 7 chữ, theo luật thơ Đường."),
        new("V8-03", "VAN", 8, "Từ tượng hình, từ tượng thanh", R, "Từ nào sau đây là từ tượng thanh?",
            ["lom khom", "róc rách", "lênh khênh", "thướt tha"], "B", "“Róc rách” mô phỏng âm thanh của dòng nước chảy."),
        new("V8-04", "VAN", 8, "Từ tượng hình, từ tượng thanh", U, "Từ nào sau đây là từ tượng hình?",
            ["lắc rắc", "ầm ầm", "lom khom", "ríu rít"], "C", "“Lom khom” gợi tả dáng người cúi xuống, là từ tượng hình."),
        new("V8-05", "VAN", 8, "Văn bản nghị luận", U, "Đoạn trích “Nước Đại Việt ta” được trích từ tác phẩm nào?",
            ["Bình Ngô đại cáo", "Hịch tướng sĩ", "Chiếu dời đô", "Nam quốc sơn hà"], "A", "Đoạn trích là phần mở đầu của “Bình Ngô đại cáo” của Nguyễn Trãi."),
        new("V8-06", "VAN", 8, "Truyện lịch sử", U, "Trong “Lá cờ thêu sáu chữ vàng”, Trần Quốc Toản bóp nát quả cam vì",
            ["căm giận vì bị coi là trẻ con, không được dự bàn việc nước", "quả cam đã bị hỏng", "muốn mang quả cam về tặng mẹ", "sợ bị nhà vua trách phạt"],
            "A", "Quốc Toản uất ức vì không được dự bàn việc đánh giặc, lòng căm giận làm em bóp nát quả cam lúc nào không biết."),
        new("V8-07", "VAN", 8, "Văn bản nghị luận", A, "Câu “Ta thường tới bữa quên ăn, nửa đêm vỗ gối” thể hiện điều gì?",
            ["Nỗi lo lắng, trăn trở vì vận mệnh đất nước", "Sự mệt mỏi vì công việc", "Thói quen sinh hoạt hằng ngày", "Niềm vui khi chiến thắng"],
            "A", "Câu văn cho thấy nỗi lo canh cánh của Trần Quốc Tuấn trước họa xâm lăng."),
        new("V8-08", "VAN", 8, "Thơ Đường luật", R, "Một bài thơ thất ngôn bát cú Đường luật có",
            ["8 câu, mỗi câu 7 chữ", "4 câu, mỗi câu 7 chữ", "8 câu, mỗi câu 5 chữ", "6 câu, mỗi câu 8 chữ"], "A", "“Thất ngôn” là bảy chữ, “bát cú” là tám câu."),
        new("V8-09", "VAN", 8, "Từ tượng hình, từ tượng thanh", U, "Những từ nào sau đây là từ tượng thanh?",
            ["ào ào", "khúc khích", "lom khom", "vời vợi"], "AB", "“Ào ào”, “khúc khích” mô phỏng âm thanh; “lom khom”, “vời vợi” gợi hình ảnh."),
        new("V8-10", "VAN", 8, "Thơ Đường luật", A, "Hai câu thơ “Sóng biếc theo làn hơi gợn tí, / Lá vàng trước gió khẽ đưa vèo” sử dụng chủ yếu biện pháp nào?",
            ["Phép đối", "Nói quá", "Hoán dụ", "Điệp ngữ"], "A", "“Sóng biếc” đối với “lá vàng”, “hơi gợn tí” đối với “khẽ đưa vèo” theo luật đối của thơ Đường."),
        new("V8-11", "VAN", 8, "Thơ Đường luật", H, "Trong “Thu điếu”, chi tiết nào thể hiện rõ nhất tâm trạng cô quạnh, uẩn khúc của nhà thơ?",
            ["Cá đâu đớp động dưới chân bèo", "Lá vàng trước gió khẽ đưa vèo", "Ao thu lạnh lẽo nước trong veo", "Tầng mây lơ lửng trời xanh ngắt"],
            "A", "Câu kết lấy tiếng động nhỏ để gợi sự tĩnh lặng tuyệt đối, cho thấy nỗi cô quạnh và tâm sự thầm kín của nhà thơ."),

        // ---- Khoa học tự nhiên 9 ----
        new("K9-01", "KHTN", 9, "Công và công suất", R, "Đơn vị của công suất là",
            ["Jun (J)", "Oát (W)", "Niutơn (N)", "Paxcan (Pa)"], "B", "Công suất đo bằng oát: 1 W = 1 J/s."),
        new("K9-02", "KHTN", 9, "Năng lượng cơ học", R, "Động năng của một vật phụ thuộc vào",
            ["khối lượng và tốc độ của vật", "độ cao của vật", "nhiệt độ của vật", "thể tích của vật"], "A", "Wđ = ½·m·v² phụ thuộc khối lượng và tốc độ."),
        new("K9-03", "KHTN", 9, "Năng lượng cơ học", A, "Một vật có khối lượng 2 kg chuyển động với tốc độ 3 m/s. Động năng của vật là",
            ["9 J", "6 J", "18 J", "3 J"], "A", "Wđ = ½·2·3² = 9 J."),
        new("K9-04", "KHTN", 9, "Năng lượng cơ học", A, "Thế năng trọng trường của vật 5 kg ở độ cao 4 m so với mặt đất (lấy g = 10 m/s²) là",
            ["200 J", "20 J", "100 J", "2 000 J"], "A", "Wt = m·g·h = 5·10·4 = 200 J."),
        new("K9-05", "KHTN", 9, "Năng lượng cơ học", U, "Khi một vật rơi tự do (bỏ qua sức cản của không khí), cơ năng của vật",
            ["không đổi", "tăng dần", "giảm dần", "bằng 0"], "A", "Thế năng chuyển hóa thành động năng, tổng cơ năng được bảo toàn."),
        new("K9-06", "KHTN", 9, "Khúc xạ ánh sáng", R, "Hiện tượng khúc xạ ánh sáng là hiện tượng tia sáng",
            ["bị gãy khúc tại mặt phân cách khi truyền từ môi trường trong suốt này sang môi trường trong suốt khác", "bị hắt trở lại môi trường cũ",
                "truyền thẳng trong một môi trường", "bị hấp thụ hoàn toàn"], "A", "Đó là định nghĩa của hiện tượng khúc xạ ánh sáng."),
        new("K9-07", "KHTN", 9, "Kim loại", R, "Kim loại nào sau đây dẫn điện tốt nhất?",
            ["Bạc", "Sắt", "Nhôm", "Chì"], "A", "Bạc dẫn điện tốt nhất, sau đó đến đồng, vàng, nhôm."),
        new("K9-08", "KHTN", 9, "Kim loại", U, "Những kim loại nào sau đây tác dụng với dung dịch HCl giải phóng khí hydrogen?",
            ["Zn", "Fe", "Cu", "Ag"], "AB", "Zn, Fe đứng trước H trong dãy hoạt động hóa học; Cu, Ag đứng sau H."),
        new("K9-09", "KHTN", 9, "Công và công suất", H, "Một người kéo đều thùng hàng 20 kg lên cao 3 m trong 10 giây (lấy g = 10 m/s²). Công suất của người đó là",
            ["60 W", "600 W", "6 W", "200 W"], "A", "A = P·h = 200·3 = 600 J; công suất = 600 : 10 = 60 W."),
        new("K9-10", "KHTN", 9, "Công và công suất", R, "Công cơ học được tính bằng công thức",
            ["A = F·s", "A = F/s", "A = F + s", "A = m·v"], "A", "Công bằng lực nhân quãng đường dịch chuyển theo phương của lực."),
    ];

    /// <summary>
    /// Bài đã giao: lớp, môn, tên, mã câu theo thứ tự, hạn nộp (số ngày trước hôm nay; âm là còn mở), thời lượng (phút, null không giới hạn)
    /// và tỷ lệ nộp của lớp (phần nghìn).
    /// </summary>
    private sealed record HomeworkDef(string Class, string Subject, string Title, string[] Questions, int DueDaysAgo, short? Duration, int SubmitRate);

    private static readonly HomeworkDef[] Homework =
    [
        new("7A1", "TOAN", "Luyện tập số hữu tỉ", ["T7-01", "T7-02", "T7-03", "T7-04", "T7-05", "T7-06"], 24, null, 1000),
        new("7A2", "TOAN", "Luyện tập số hữu tỉ", ["T7-01", "T7-02", "T7-03", "T7-04", "T7-05", "T7-06"], 23, null, 600),
        new("8A1", "TOAN", "Đa thức và tứ giác", ["T8-01", "T8-02", "T8-03", "T8-04", "T8-09", "T8-11"], 17, null, 1000),
        new("8A2", "TOAN", "Đa thức và tứ giác", ["T8-01", "T8-02", "T8-03", "T8-04", "T8-09", "T8-11"], 16, null, 800),
        new("8A1", "VAN", "Thơ Đường luật và từ tượng hình, tượng thanh", ["V8-02", "V8-03", "V8-04", "V8-08", "V8-09", "V8-10"], 12, null, 1000),
        new("7A1", "TOAN", "Số thực và góc", ["T7-07", "T7-08", "T7-09", "T7-10", "T7-11", "T7-12", "T7-13"], 10, null, 1000),
        new("9A1", "KHTN", "Năng lượng cơ học", ["K9-01", "K9-02", "K9-03", "K9-04", "K9-05", "K9-09"], 8, 30, 1000),
        new("9A2", "KHTN", "Năng lượng cơ học", ["K9-01", "K9-02", "K9-03", "K9-04", "K9-05", "K9-09"], 7, 30, 800),
        new("6A2", "TOAN", "Tập hợp và số nguyên tố", ["T6-01", "T6-02", "T6-03", "T6-04", "T6-06", "T6-07"], 5, null, 1000),
        new("8A1", "TOAN", "Hằng đẳng thức đáng nhớ", ["T8-05", "T8-06", "T8-07", "T8-08", "T8-10"], -3, null, 400),
    ];

    /// <summary>Học sinh học yếu ở kịch bản demo: nộp ít, điểm thấp; còn để trống bài đang mở để tự làm khi demo.</summary>
    private const string WeakPupil = "Mai Xuân Đạt";

    private static async Task SeedHomeworkAsync(Ctx c)
    {
        var db = c.Db;
        var now = c.Now;
        var bankStart = c.Today.AddDays(-40).ToDateTime(new TimeOnly(20, 0));

        // ---- Ngân hàng câu hỏi: câu do giáo viên đầu tiên dạy môn đó ở khối đó soạn ----
        var questions = new Dictionary<string, Question>();
        foreach (var (q, i) in QuestionBank.Select((q, i) => (q, i)))
        {
            var author = CurrentPlans.First(p => c.Classes[p.Class].GradeLevel == q.Grade).TeacherOf(q.Subject);
            var question = new Question
            {
                SubjectId = c.Subjects[q.Subject].SubjectId, GradeLevel = q.Grade, Topic = q.Topic, Difficulty = q.Difficulty, Content = q.Content,
                Explanation = q.Explanation, Status = QuestionStatuses.Ready, IsAiGenerated = false, IsHidden = false,
                CreatedByPersonId = c.Teachers[author].PersonId, CreatedAt = bankStart.AddMinutes(i * 7),
            };
            for (var k = 0; k < QuizRules.OptionLabels.Length; k++)
            {
                var label = QuizRules.OptionLabels[k];
                question.QuestionOption.Add(new QuestionOption { OptionLabel = label, Content = q.Options[k], IsCorrect = q.Correct.Contains(label) });
            }
            questions[q.Key] = question;
            db.Question.Add(question);
        }

        // ---- Bài đã giao và bài nộp ----
        var rng = new Random(20261020);
        var ability = Pupils.ToDictionary(p => p.Name, p => p.Name == WeakPupil ? 0.35 : 0.6 + rng.Next(0, 31) / 100.0);
        foreach (var h in Homework)
        {
            var dueAt = c.Today.AddDays(-h.DueDaysAgo).ToDateTime(new TimeOnly(21, 0));
            var openAt = h.DueDaysAgo < 0 ? c.Today.AddDays(-1).ToDateTime(new TimeOnly(18, 0)) : dueAt.AddDays(-4).Date.AddHours(17);
            if (DateOnly.FromDateTime(openAt) < c.Year.StartDate) continue;   // chạy seeder đầu năm học thì bỏ các bài rơi về trước khai giảng
            var cls = c.Classes[h.Class];
            var teacher = c.Teachers[CurrentPlans.Single(p => p.Class == h.Class).TeacherOf(h.Subject)];
            var lines = h.Questions.Select(k => questions[k]).ToList();
            var points = SectionPoints(lines);
            var assignment = new Assignment
            {
                SubjectId = c.Subjects[h.Subject].SubjectId, ClassId = cls.ClassId, Title = h.Title, OpenAt = openAt, DueAt = dueAt,
                DurationMinutes = h.Duration, AssignedByPersonId = teacher.PersonId, CreatedAt = openAt.AddMinutes(-10),
                Instruction = h.Duration is null ? "Đọc kỹ từng câu trước khi chọn đáp án." : $"Làm trong {h.Duration} phút kể từ khi bắt đầu.",
            };
            short order = 0;
            var aqs = lines.Select((q, i) => new AssignmentQuestion { Question = q, OrderNo = ++order, Points = points[i] }).ToList();
            foreach (var aq in aqs) assignment.AssignmentQuestion.Add(aq);
            var roster = Pupils.Where(p => p.Class == h.Class).ToList();
            foreach (var p in roster) assignment.AssignmentRecipient.Add(new AssignmentRecipient { StudentId = c.Pupils[p.Name].PersonId });
            db.Assignment.Add(assignment);

            foreach (var p in roster)
            {
                var open = h.DueDaysAgo < 0;
                // Bài đang mở chỉ vài em làm trước, em học yếu chưa làm; bài đã đóng em học yếu bỏ bài Ngữ văn và bài cách đây lâu nhất.
                var submits = p.Name == WeakPupil
                    ? !open && h.Subject != "VAN" && h.DueDaysAgo < 20
                    : rng.Next(1000) < h.SubmitRate;
                if (!submits) continue;
                var latest = open ? now.AddHours(-1) : dueAt.AddMinutes(-30);
                var submittedAt = Floor(openAt.AddMinutes(rng.Next(60, Math.Max(61, (int)(latest - openAt).TotalMinutes))));
                var startedAt = submittedAt.AddMinutes(-rng.Next(8, h.Duration is { } d ? Math.Min((int)d, 26) : 26));
                var submission = new Submission
                {
                    Assignment = assignment, StudentId = c.Pupils[p.Name].PersonId, StartedAt = startedAt, LastSavedAt = submittedAt, SubmittedAt = submittedAt,
                };
                var earned = 0m;
                short correctCount = 0;
                foreach (var aq in aqs)
                {
                    var options = aq.Question.QuestionOption.ToList();
                    var right = options.Where(o => o.IsCorrect).ToList();
                    var isCorrect = rng.NextDouble() < ability[p.Name] - DifficultyPenalty(aq.Question.Difficulty);
                    // Sai: câu một đáp án chọn một lựa chọn sai; câu nhiều đáp án chỉ chọn một trong các đáp án đúng (chưa đủ nên vẫn sai).
                    var chosen = isCorrect ? right
                        : right.Count > 1 ? [right[rng.Next(right.Count)]]
                        : [options.Where(o => !o.IsCorrect).ElementAt(rng.Next(options.Count - right.Count))];
                    var answer = new SubmissionAnswer { AssignmentQuestion = aq, IsCorrect = isCorrect };
                    foreach (var o in chosen) answer.SubmissionAnswerOption.Add(new SubmissionAnswerOption { Option = o });
                    submission.SubmissionAnswer.Add(answer);
                    if (isCorrect) { earned += aq.Points; correctCount++; }
                }
                submission.Score = QuizRules.ScoreOutOfTen(earned, aqs.Sum(x => x.Points));
                submission.CorrectCount = correctCount;
                db.Submission.Add(submission);
            }
        }
        await db.SaveChangesAsync();
    }

    /// <summary>Mỗi mức độ trong bài là một phần, điểm phần tỷ lệ với số câu, cộng lại đúng 10; chia cho các câu như khi giao bài thật.</summary>
    private static decimal[] SectionPoints(IReadOnlyList<Question> lines)
    {
        var groups = lines.GroupBy(q => q.Difficulty!).ToList();
        var sections = new List<(string Difficulty, decimal Points)>();
        var given = 0m;
        foreach (var (g, i) in groups.Select((g, i) => (g, i)))
        {
            var pts = i == groups.Count - 1 ? QuizRules.TotalPoints - given : Math.Round(QuizRules.TotalPoints * g.Count() / lines.Count, 2);
            sections.Add((g.Key, pts));
            given += pts;
        }
        var ids = lines.Select((_, i) => i).ToList();
        var byIndex = QuizRules.AssignPoints(ids, ids.ToDictionary(i => i, i => lines[i].Difficulty!), sections);
        return ids.Select(i => byIndex[i]).ToArray();
    }

    private static double DifficultyPenalty(string? difficulty) => difficulty switch
    {
        Difficulties.Understand => 0.1, Difficulties.Apply => 0.2, Difficulties.HighApply => 0.35, _ => 0,
    };

    private static DateTime Floor(DateTime v) => new(v.Ticks - v.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Unspecified);
}
