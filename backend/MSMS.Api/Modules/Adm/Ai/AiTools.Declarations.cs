using System.Text.Json.Nodes;
using MSMS.Api.Common.Ai;
using MSMS.Api.Modules.Adm.Services;

namespace MSMS.Api.Modules.Adm.Ai;

/// <summary>Khai báo năm tool (và show_chart) gửi cho AI: mỗi tool một mảng câu hỏi, mỗi tham số có ví dụ để AI chọn đúng.</summary>
internal sealed partial class AiTools
{
    public static IReadOnlyList<AiTool> Declarations() =>
    [
        new("attendance",
            "Chuyên cần học sinh. mode=summary (mặc định): tỷ lệ chuyên cần, cơ cấu điểm danh, số lượt chưa điểm danh; nhóm được theo phân hiệu, khối, lớp, tuần, thứ, tiết. "
            + $"mode=students: tối đa {MaxPeople} em (mã HS#) vắng nhiều nhất (kind=most_absent), vắng không phép nhiều nhất (unexcused) hoặc đang vắng liền từ {AttendanceSupport.StreakDays} ngày (streak, không cần kỳ). "
            + "Ví dụ: \"lớp nào chuyên cần thấp nhất tháng này\" → mode=summary, group_by=class, period=this_month.",
            Params(
                ("mode", Enum("summary (mặc định) hoặc students.", "summary", "students")),
                ("kind", Enum("Khi mode=students: most_absent (mặc định), unexcused, streak.", "most_absent", "unexcused", "streak")),
                Filters(), YearParam(), PeriodParams(), CompareParam(),
                ("group_by", Enum("Khi mode=summary. none = một dòng tổng.", "none", "campus", "grade", "class", "week", "weekday", "period_slot")),
                ("sort", Enum("worst_first (mặc định, thấp trước), best_first, name.", "worst_first", "best_first", "name")),
                ("limit", Int("Số dòng tối đa.")))),
        new("teaching",
            "Giáo viên. mode=absence (mặc định): giáo viên vắng và tiết bị ảnh hưởng (dạy thay, hủy, chờ xử lý), pending_now là số tiết sắp tới chưa có người dạy; nhóm theo tổ, giáo viên (mã GV#) hoặc tuần. "
            + $"mode=load: tải dạy (số tiết mỗi tuần theo thời khóa biểu học kỳ hiện tại) từng giáo viên, so với trung bình tổ khi tổ có từ {MinDepartmentPeers} người; hoặc tổng hợp theo tổ. "
            + "Ví dụ: \"ai dạy nhiều tiết nhất tổ Toán\" → mode=load, department_ids=[id tổ].",
            Params(
                ("mode", Enum("absence (mặc định) hoặc load.", "absence", "load")),
                TeacherFilters(), YearParam(), PeriodParams(), CompareParam(),
                ("group_by", Enum("absence: none, department, teacher, week. load: teacher (mặc định) hoặc department.", "none", "department", "teacher", "week")),
                ("order", Enum("Khi mode=load: top (nhiều tiết nhất, mặc định) hoặc bottom.", "top", "bottom")),
                ("min_above_average", Num("Khi mode=load: chỉ lấy giáo viên dạy hơn trung bình tổ ít nhất ngần này tiết.")),
                ("limit", Int($"Số dòng tối đa; theo giáo viên tối đa {MaxPeople}.")))),
        new("homework",
            "Bài tập về nhà (bài rèn luyện trên hệ thống): số bài giao trong kỳ, bài đang mở, tỷ lệ nộp, điểm trung bình bài tập (thang 10), so với kỳ trước; "
            + "nhóm theo phân hiệu, khối, lớp, môn, giáo viên giao bài, tuần; hoặc tỷ lệ trả lời đúng theo mức nhận thức (difficulty) hay chủ đề (topic, yếu trước). "
            + "Đây KHÔNG phải điểm sổ điểm chính thức (dùng grades).",
            Params(Filters(subjects: true), YearParam(), PeriodParams(), CompareParam(),
                ("teacher", Str("Mã giáo viên dạng GV#số: chỉ bài do giáo viên này giao.")),
                ("group_by", Enum("Nhóm kết quả.", "none", "campus", "grade", "class", "subject", "teacher", "week", "difficulty", "topic")),
                ("metric", Enum("Chỉ số để sắp xếp: submission_rate (mặc định), avg_score hoặc given (số bài đã giao).", "submission_rate", "avg_score", "given")),
                ("sort", Enum("worst_first (mặc định), best_first, name.", "worst_first", "best_first", "name")),
                ("limit", Int("Số dòng tối đa.")))),
        new("grades",
            "Điểm sổ điểm chính thức và xếp loại theo Thông tư 22. "
            + "view=progress: tiến độ nhập điểm một học kỳ (% ô đã nhập, sổ chưa đủ, hạn nhập), nhóm theo campus, grade, class, subject, teacher, department. "
            + "view=results, metric=levels: số em theo mức học lực và rèn luyện (Tốt, Khá, Đạt, Chưa đạt); cả năm thêm danh hiệu Học sinh Xuất sắc, Giỏi và, khi năm đã duyệt, số em lên lớp, ở lại, chờ xét hè; "
            + "chỉ có sau khi học kỳ hết hạn nhập điểm. "
            + "view=results, metric=subject_avg: điểm trung bình môn và số, tỷ lệ em dưới 5,0 (môn nhận xét: Chưa đạt); cần group_by=subject hoặc đúng một môn trong subject_ids; giữa học kỳ là số tạm tính. "
            + "Ví dụ: \"học kỳ I khối 8 bao nhiêu em học lực Tốt\" → view=results, metric=levels, semester=1, grade_levels=[8]; \"so điểm Toán các lớp khối 7\" → view=results, metric=subject_avg, subject_ids=[id Toán], grade_levels=[7], group_by=class.",
            Params(
                ("view", Enum("progress hoặc results. Bắt buộc.", "progress", "results")),
                ("metric", Enum("Khi view=results: levels (mặc định) hoặc subject_avg.", "levels", "subject_avg")),
                ("semester", Enum("current (mặc định: học kỳ đang học; năm học cũ là cả năm), 1, 2, hoặc year (cả năm).", "current", "1", "2", "year")),
                YearParam(), Filters(subjects: true),
                ("teacher", Str("Khi view=progress: mã GV#số, chỉ các sổ giáo viên này dạy.")),
                ("group_by", Enum("Nhóm kết quả. none = một dòng tổng.", "none", "campus", "grade", "class", "subject", "teacher", "department")),
                ("sort", Enum("worst_first (mặc định, thấp trước), best_first, name.", "worst_first", "best_first", "name")),
                ("limit", Int("Số dòng tối đa.")))),
        new("students",
            $"Học sinh của năm học hiện tại, trả mã HS#. mode=ranking: xếp hạng tối đa {MaxPeople} em theo MỘT chỉ số (không có hạng tổng hợp): subject_avg (điểm trung bình một môn trong học kỳ đang học, cần đúng một môn), "
            + "attendance_rate, submission_rate, homework_score (điểm bài tập về nhà); lọc thêm bằng các min_*. "
            + "mode=at_risk: em cần chú ý, mỗi em kèm lý do (môn dưới 5,0 hoặc Chưa đạt, chuyên cần dưới 90%, đang vắng liền). "
            + "mode=profile: một em (student=HS#số): điểm từng môn so với trung bình lớp và thứ hạng trong lớp, mức học lực, rèn luyện nếu đã chốt, chuyên cần, bài tập về nhà, mỗi chỉ số có thứ hạng trong lớp. "
            + "So hai em: gọi profile cho từng em.",
            Params(
                ("mode", Enum("ranking, at_risk hoặc profile. Bắt buộc.", "ranking", "at_risk", "profile")),
                ("student", Str("Khi mode=profile: mã học sinh dạng HS#số.")),
                ("metric", Enum("Khi mode=ranking: chỉ số xếp hạng. Bắt buộc.", "subject_avg", "attendance_rate", "submission_rate", "homework_score")),
                ("order", Enum("top (cao nhất, mặc định) hoặc bottom (thấp nhất).", "top", "bottom")),
                ("min_subject_avg", Num("Điểm trung bình môn tối thiểu (cần đúng một môn).")),
                ("min_attendance_rate", Num("Chuyên cần tối thiểu (%).")),
                ("min_submission_rate", Num("Tỷ lệ nộp bài tập tối thiểu (%).")),
                ("min_homework_score", Num("Điểm bài tập về nhà tối thiểu (thang 10).")),
                Filters(subjects: true), PeriodParams(),
                ("limit", Int($"Tối đa {MaxPeople}.")))),
        new(ShowChart,
            "Vẽ một biểu đồ từ các dòng (rows) của một kết quả tool đã có. Dùng khi so sánh hoặc xếp hạng từ 3 dòng trở lên, hay xem xu hướng theo tuần. Tối đa 2 biểu đồ mỗi câu trả lời.",
            Schema(["result_id", "metric", "title"],
                ("result_id", Int("result_id của kết quả tool cần vẽ.")),
                ("metric", Str("Tên trường số trong rows, ví dụ rate, submission_rate, average, below5_rate, filled_rate, affected_sessions, periods_per_week.")),
                ("title", Str("Tiêu đề ngắn của biểu đồ.")))),
    ];

    private static (string, JsonObject)[] YearParam() =>
    [
        ("school_year", Str("Năm học dạng \"2025-2026\". Bỏ trống là năm học hiện tại. Năm học cũ chỉ dùng được period month, semester_1, semester_2, school_year, custom.")),
    ];

    private static (string, JsonObject)[] PeriodParams() =>
    [
        ("period", Enum("Kỳ. Mặc định: năm hiện tại last_4_weeks, năm cũ school_year. month cần thêm month (1–12, tháng trong năm học). custom cần from và to.",
            "today", "this_week", "last_week", "last_4_weeks", "this_month", "last_month", "month", "this_semester", "semester_1", "semester_2", "school_year", "custom")),
        ("month", Int("Tháng 1–12 khi period = month, ví dụ tháng 10 là 10.")),
        ("from", Str("Ngày bắt đầu yyyy-MM-dd khi period = custom.")),
        ("to", Str("Ngày kết thúc yyyy-MM-dd khi period = custom.")),
    ];

    private static JsonObject Schema(string[] required, params object[] parts) => Build(parts, required);
}
