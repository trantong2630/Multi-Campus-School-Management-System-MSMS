# 4. Software Product Development — MSMS

Cấu trúc phân rã: Module → Feature → Task. Mỗi Task là một hành động nghiệp vụ hoàn chỉnh của một actor. Các task thuộc cùng một Feature tô cùng màu ở cột Feature. Căn theo Business Specification V3.1 (Oct 20, 2026) — 9 Module / 33 Feature / 241 Task.

Cột Platform của mỗi Task: `BE` (không có giao diện), `BE + Web`, `BE + Web + Mobile` hoặc `QA` (kiểm thử). Task chỉ làm phần máy khách của một Task Backend đã có ghi `Web`, `Mobile` hoặc `Web + Mobile`. Mọi Task có giao diện đều có trên web; chỉ một số có thêm trên mobile app (Business Specification V3 mục 8.1–8.2).

## Mục lục
- 4.1 IAM — Identity & Access (Định danh & Truy cập)
- 4.2 SCH — School Setup (Thiết lập trường)
- 4.3 PPL — People & Responsibility (Hồ sơ & Trách nhiệm)
- 4.4 SCD — Timetable & Teaching Schedule (Thời khóa biểu & Lịch dạy)
- 4.5 ATT — Attendance (Điểm danh)
- 4.6 LRN — Learning (Học tập)
- 4.7 PAR — Parent Services (Dịch vụ phụ huynh)
- 4.8 COM — Communication (Truyền thông)
- 4.9 ADM — Administration & Oversight (Quản trị & Giám sát)
- 4.10 GRD — Grades & Year Results (Điểm & đánh giá)

---

## 4.1 IAM — Identity & Access (Định danh & Truy cập)

### IAM-01 Authentication & Authorization (Đăng nhập & Phân quyền)

**4.1.1 — Đăng nhập / Log In**  
`BE + Web + Mobile` · 1.5 MD  
Đăng nhập bằng tên đăng nhập và mật khẩu, dùng chung cho cả bảy loại tài khoản. Tài khoản Đã khóa không vào được; thông báo lỗi không tiết lộ tài khoản có tồn tại hay không (BR-01, BR-05). Mỗi lần đăng nhập tạo một phiên theo thiết bị và trả access token ngắn hạn (15 phút) kèm refresh token (7 ngày, xoay vòng mỗi lần dùng, chỉ lưu bản băm); Web nhận refresh token qua cookie HttpOnly không đặt hạn (các tab dùng chung, đóng trình duyệt là phải đăng nhập lại; access token chỉ giữ trong bộ nhớ trang); mobile nhận trong body. Client gọi `POST /api/auth/refresh` để lấy access token mới; web và API phải cùng domain khi deploy.

**4.1.2 — Đăng xuất / Log Out**  
`BE + Web + Mobile` · 0.5 MD · dep: 4.1.1  
Thu hồi phiên của thiết bị hiện tại ở Backend (`POST /api/auth/logout`): access token và refresh token của phiên đó mất hiệu lực ngay. Không có chức năng đăng xuất khỏi mọi thiết bị (BR-05).

**4.1.3 — Phân giải phạm vi và trách nhiệm tại ngày hiện tại / Resolve Scope and Responsibilities**  
`BE` · 2 MD · dep: 4.1.1  
Sau khi đăng nhập, hệ thống xác định phạm vi dữ liệu người đó chạm tới được TẠI NGÀY HIỆN TẠI: phân hiệu phụ trách, tổ chuyên môn, lớp chủ nhiệm, lớp và môn mình phụ trách chuyên môn, xếp lớp hiệu lực, hoặc liên kết phụ huynh – học sinh. Luôn lấy bản đang hiệu lực, không lấy bản mới nhất (BR-09).

**4.1.4 — Kiểm quyền hai tầng cho mọi chức năng / Enforce Two-layer Authorization**  
`BE` · 2 MD · dep: 4.1.3  
Mọi yêu cầu qua hai lần kiểm độc lập: loại tài khoản có được gọi chức năng này không, và đối tượng cụ thể có nằm trong phạm vi của người gọi không. Giao diện không bao giờ là căn cứ phân quyền (BR-01).

**4.1.5 — Cấp quyền hành vi theo vai trò / Role-bound Action Policies**  
`BE` · 0.5 MD · dep: 4.1.4  
Các hành vi chỉ đúng vai trò làm được — làm và nộp bài, gửi và rút đơn nghỉ, tạo hội thoại và nhắn tin, soạn câu hỏi, giao bài, điểm danh với tư cách giáo viên của tiết — chỉ được cấp cho vai trò tương ứng bằng Authorization Policy thông thường. School Admin không nằm trong policy nào của chúng và không có cờ bỏ qua phân quyền (BR-02).

**4.1.6 — Kiểm trạng thái tài khoản ở mỗi request / Enforce Account Status per Request**  
`BE` · 1 MD · dep: 4.1.4  
Backend đọc trạng thái tài khoản và kiểm phiên (chưa đăng xuất, chưa bị thu hồi, chưa hết hạn) ở mỗi request, nên tài khoản bị khóa hoặc phiên đã đăng xuất bị từ chối ngay ở thao tác kế tiếp. Khóa tài khoản, reset mật khẩu và đổi loại tài khoản thu hồi mọi phiên của tài khoản; đổi mật khẩu thu hồi các phiên khác ngoài phiên đang dùng. Refresh token cũ bị dùng lại thì thu hồi cả phiên (BR-05).

**4.1.7 — Hiển thị menu theo loại tài khoản và trách nhiệm / Render Role-based Navigation**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.1.3  
Menu dựng theo loại tài khoản cộng trách nhiệm đang hiệu lực. Giáo viên chỉ thấy chức năng của lớp và môn mình phụ trách; thêm mục chủ nhiệm hoặc tổ trưởng khi đang giữ trách nhiệm đó. School Admin chỉ thấy Thống kê hệ thống trong Bảng điều khiển; không thấy Thời khóa biểu, Trách nhiệm và các chức năng làm việc đứng tên người khác.

**4.1.8 — Kiểm thử phạm vi theo loại tài khoản và trách nhiệm / Scope Tests per Role**  
`QA` · 2.5 MD · dep: 4.1.4, 4.1.5  
Mỗi loại tài khoản và mỗi trách nhiệm có bộ kiểm thử riêng trên dữ liệu mẫu. Không dùng tài khoản School Admin để kiểm phạm vi của loại khác vì tài khoản này có phạm vi toàn trường nên không phát hiện được rò rỉ (mục 2.5).

### IAM-02 Account Management (Quản lý tài khoản)

**4.1.9 — Xem danh sách tài khoản / View Account List**  
`BE + Web` · 1.5 MD · dep: 4.1.4  
Xem toàn bộ tài khoản cùng loại, trạng thái, phân hiệu chính và thời điểm đăng nhập gần nhất. Mỗi hồ sơ có đúng một tài khoản (BR-01).

**4.1.10 — Tìm kiếm và lọc tài khoản / Search and Filter Accounts**  
`BE + Web` · 1 MD · dep: 4.1.9  
Thu hẹp danh sách theo tên, mã hồ sơ, tên đăng nhập, loại tài khoản, trạng thái và phân hiệu.

**4.1.11 — Tạo tài khoản cho một hồ sơ / Create Single Account**  
`BE + Web` · 1.5 MD · dep: 4.1.9  
Chọn một hồ sơ chưa có tài khoản, chọn loại tài khoản phù hợp với loại hồ sơ; hệ thống sinh tên đăng nhập và mật khẩu tạm (BR-03, BR-04). Đã có một Principal chưa khóa thì không tạo thêm Principal (BR-01). School Admin đầu tiên không tạo qua màn này mà có sẵn trong dữ liệu nạp vào cơ sở dữ liệu.

**4.1.12 — Tạo tài khoản hàng loạt từ danh bạ / Bulk Create Accounts from Directory**  
`BE + Web` · 2 MD · dep: 4.1.11  
Chọn nhiều dòng trên danh bạ rồi tạo một lượt, tối đa 200 hồ sơ mỗi lần. Danh bạ học sinh ra Pupil, danh bạ phụ huynh ra Parent, danh bạ cán bộ chọn một loại cho cả lô. Học sinh và phụ huynh lọc được theo lớp hiện tại (phụ huynh theo lớp của con), có lựa chọn Chưa xếp lớp, để tạo và phát tài khoản theo từng lớp; danh bạ hiện 50 dòng mỗi trang kèm cột lớp. Hồ sơ đã có tài khoản thì bỏ qua (BR-04). Chọn loại Principal thì chỉ người đầu tiên của lô được tạo, và chỉ khi trường chưa có Principal chưa khóa; các hồ sơ còn lại bị bỏ qua kèm lý do (BR-01).

**4.1.13 — Nhận danh sách mật khẩu tạm sau khi tạo / Receive Temporary Password List**  
`BE + Web` · 1 MD · dep: 4.1.12  
Mật khẩu tạm hiển thị MỘT lần ngay trong màn hình kết quả tạo, kèm file Excel tải ngay để bàn giao. Ngoài mã hồ sơ, họ tên, tên đăng nhập và loại tài khoản, file có Phân hiệu và Email với cán bộ, Lớp và Phân hiệu với học sinh, Con – Lớp với phụ huynh; cán bộ sắp theo phân hiệu, học sinh và phụ huynh sắp theo lớp để cắt ra phát. File không được lưu và không xuất lại được; mất thì phải cấp lại mật khẩu (BR-04).

**4.1.14 — Khóa tài khoản / Lock Account**  
`BE + Web` · 1 MD · dep: 4.1.9  
Khóa tài khoản khiến người đó không đăng nhập được và phiên đang mở bị từ chối ở request kế tiếp; Backend thu hồi mọi phiên của tài khoản. Hồ sơ và lịch sử nghiệp vụ giữ nguyên. Hệ quả lên lịch dạy và trách nhiệm xử lý ở 4.1.15 (BR-05).

**4.1.15 — Khóa tài khoản giáo viên: chuyển tiết và đóng trách nhiệm / Lock Teacher: Reassign Lessons and Close Duties**  
`BE + Web` · 1.5 MD · dep: 4.1.14  
Khóa tài khoản không bị chặn bởi lịch dạy. Cùng một transaction: với tài khoản Teacher, tiết Đã xếp lịch chưa khóa từ hôm nay trở đi ở mọi phân hiệu chuyển Chờ xử lý (Chỉnh tay, để trống giáo viên) và Vice Principal phân hiệu chứa tiết nhận thông báo để xử lý theo 4.4.27–4.4.31; với mọi tài khoản cán bộ, trách nhiệm đang hiệu lực (phụ trách phân hiệu, tổ trưởng, chủ nhiệm) được đặt ngày kết thúc là ngày khóa và quyền mất ngay lúc khóa. Mở khóa lại không khôi phục các trách nhiệm đã đóng. Màn hình cảnh báo số tiết, phân hiệu và danh sách trách nhiệm trước khi xác nhận; Audit ghi số tiết và số trách nhiệm bị ảnh hưởng (BR-05, BR-09).

**4.1.16 — Mở khóa tài khoản / Unlock Account**  
`BE + Web` · 0.5 MD · dep: 4.1.14  
Mở lại tài khoản đang bị khóa. Tài khoản chưa từng đổi mật khẩu lần đầu quay về trạng thái Chờ đổi mật khẩu (BR-05). Không mở khóa được một Principal khi trường đã có Principal khác chưa khóa (BR-01).

**4.1.17 — Đổi loại tài khoản / Change Account Type**  
`BE + Web` · 1.5 MD · dep: 4.1.9, 4.1.15  
Cấp sai loại thì đổi loại tài khoản bằng MỘT thao tác: ghi Audit, cấp lại mật khẩu tạm, đưa tài khoản về Chờ đổi mật khẩu và thu hồi mọi phiên. Trách nhiệm đang hiệu lực kết thúc vào ngày đổi, và nếu loại cũ là Teacher thì tiết tương lai chuyển Chờ xử lý, cùng cách với 4.1.15. Hồ sơ và mọi lịch sử nghiệp vụ giữ nguyên vì chúng gắn với hồ sơ, không gắn với tài khoản (BR-01, BR-05, BR-28). Không đổi sang Principal khi trường đã có Principal khác chưa khóa (BR-01).

**4.1.18 — Kiểm thử vòng đời tài khoản / Account Lifecycle Tests**  
`QA` · 1.5 MD · dep: 4.1.12, 4.1.15, 4.1.17  
Tạo đơn lẻ và hàng loạt; một hồ sơ không tạo được tài khoản thứ hai; khóa tài khoản giáo viên còn tiết sắp tới không bị chặn, tiết chuyển Chờ xử lý, Vice Principal nhận thông báo, trách nhiệm đang hiệu lực kết thúc vào ngày khóa và lịch hẹn chưa bắt đầu bị hủy; đổi loại tài khoản cũng đóng trách nhiệm mà không làm mất lịch sử; mật khẩu tạm không xem lại được.

### IAM-03 Password (Mật khẩu)

**4.1.19 — Đổi mật khẩu bắt buộc ở lần đăng nhập đầu / Force First-time Password Change**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.1.1  
Tài khoản ở trạng thái Chờ đổi mật khẩu chỉ gọi được chức năng đổi mật khẩu và đăng xuất; đổi xong chuyển sang Đang hoạt động (BR-04).

**4.1.20 — Đổi mật khẩu khi đang đăng nhập / Change Password**  
`BE + Web + Mobile` · 1 MD · dep: 4.1.1  
Yêu cầu nhập mật khẩu hiện tại rồi đặt mật khẩu mới: tối thiểu 8 ký tự và khác mật khẩu hiện tại. Đổi xong thu hồi các phiên khác của tài khoản. Mật khẩu chỉ lưu dạng băm (BR-04).

**4.1.21 — Yêu cầu đặt lại mật khẩu khi quên / Request Password Reset**  
`BE + Web + Mobile` · 1.5 MD  
Người dùng nhập tên đăng nhập. Nếu tài khoản Đang hoạt động và hồ sơ có email thì hệ thống sinh OTP 6 chữ số. Màn hình luôn trả cùng một thông điệp, không tiết lộ tài khoản có tồn tại hay có email không (BR-04).

**4.1.22 — Gửi mã OTP dùng Gmail SMTP / Send OTP via Gmail SMTP**  
`BE` · 1.5 MD · dep: 4.1.21  
Gửi email chỉ chứa mã OTP và thời hạn, từ hộp thư chung của trường, tới email ghi trong hồ sơ. Không hàng đợi, không thử lại tự động; Gmail SMTP hỏng thì người dùng bấm Gửi lại mã (mục 3.2).

**4.1.23 — Gửi lại mã / Resend Code**  
`BE + Web + Mobile` · 0.5 MD · dep: 4.1.21  
Gửi lại OTP, sớm nhất 60 giây sau lần gửi trước. Mã mới thay mã cũ; mỗi tài khoản chỉ có một OTP còn hiệu lực (BR-04).

**4.1.24 — Đặt lại mật khẩu bằng mã / Reset Password with Code**  
`BE + Web + Mobile` · 1 MD · dep: 4.1.21  
Hai bước: nhập đúng OTP để xác minh (nhận một bằng chứng xác minh dùng một lần, chỉ giữ trong bộ nhớ trang), rồi đặt mật khẩu mới (tối thiểu 8 ký tự, khác mật khẩu hiện tại). Đặt xong, OTP hết giá trị và mọi phiên của tài khoản bị thu hồi. OTP hết hạn sau 10 phút và mất hiệu lực sau 5 lần nhập sai (BR-04).

**4.1.25 — School Admin cấp lại mật khẩu tạm / Admin Reset Password**  
`BE + Web` · 1 MD · dep: 4.1.9  
Đường dự phòng cho hồ sơ không có email hoặc khi Gmail SMTP hỏng. Sinh mật khẩu tạm mới, hiển thị một lần, tài khoản quay về Chờ đổi mật khẩu; ghi Audit (BR-04, BR-28).

**4.1.26 — Kiểm thử mật khẩu và OTP / Password and OTP Tests**  
`QA` · 1.5 MD · dep: 4.1.21, 4.1.24  
Mã hết hạn, nhập sai quá số lần, gửi lại quá sớm, mã cũ mất hiệu lực khi có mã mới, hồ sơ không có email, Gmail SMTP hỏng.

### IAM-04 User Profile (Hồ sơ cá nhân)

**4.1.27 — Xem hồ sơ cá nhân / View Own Profile**  
`BE + Web + Mobile` · 1 MD · dep: 4.1.3  
Xem họ tên, mã hồ sơ, loại hồ sơ, ngày sinh, giới tính, số định danh, số điện thoại, email, địa chỉ, loại tài khoản và các trách nhiệm đang hiệu lực tại ngày hiện tại (hiệu phó: phân hiệu phụ trách; giáo viên: tổ trưởng, chủ nhiệm) của chính mình (BR-09).

**4.1.28 — Cập nhật trường cá nhân được phép / Update Own Profile**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.1.27  
Người dùng tự sửa số điện thoại, email (dùng để nhận OTP) và địa chỉ; bỏ trống là xóa giá trị. Số điện thoại kiểm cùng quy tắc với danh bạ và import: số di động đúng 10 chữ số, đầu 03, 05, 07, 08 hoặc 09. Họ tên, ngày sinh, giới tính, số định danh do School Admin quản lý ở danh bạ. Phụ huynh không tự sửa số điện thoại vì đó là khóa nhận diện khi import (BR-10). Không có luồng xác nhận email riêng — email là một trường thông tin bình thường (BR-04).

**4.1.29 — Tải và đổi ảnh đại diện / Upload Avatar**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.1.27  
Tải ảnh JPG hoặc PNG, tối đa 2 MB, kiểm theo nội dung file, làm ảnh đại diện; đổi ảnh thì file cũ bị xóa, người dùng cũng gỡ được ảnh để quay về chữ cái đầu tên. Dùng chung cách lưu file với ảnh bài đăng bảng tin (BR-27).

**4.1.30 — Xem trạng thái tài khoản của mình / View Own Account Status**  
`BE + Web + Mobile` · 0.5 MD · dep: 4.1.27  
Xem loại tài khoản, trạng thái và lần đăng nhập gần nhất của chính mình.

---

## 4.2 SCH — School Setup (Thiết lập trường)

School Admin ghi dữ liệu của module, trừ xếp lớp (Vice Principal, phân hiệu mình) và kết chuyển năm học (Nhân viên hành chính). Principal có các màn hình xem Thông tin trường, Phân hiệu, Tổ chuyên môn & Môn học, Năm học & Học kỳ, Lớp và Xếp lớp kèm thống kê cấu trúc; Ngày nghỉ và Khung giờ tiết chỉ có màn hình cho School Admin; Kết chuyển năm học chỉ có màn hình cho Nhân viên hành chính, người này xem thêm màn Xếp lớp. Vice Principal xem các màn chỉ xem của Principal: thống kê tổ, môn là toàn trường; Thông tin trường liệt kê mọi phân hiệu nhưng số liệu và các lớp chỉ có ở phân hiệu mình phụ trách; Lớp và Xếp lớp chỉ có lớp của phân hiệu mình phụ trách; giáo viên chủ nhiệm có màn hình Danh sách học sinh chỉ xem học sinh của lớp mình chủ nhiệm (4.2.29). Ngoài hai màn đó, Vice Principal và Teacher đọc dữ liệu SCH qua API ngay tại thời khóa biểu, lịch dạy và trang chủ (Vice Principal chỉ đọc dữ liệu của phân hiệu mình phụ trách; Dev_Conventions §4.7).

### SCH-01 Campus (Phân hiệu)

**4.2.1 — Xem danh sách phân hiệu / View Campus List**  
`BE + Web` · 0.5 MD · dep: 4.1.4  
Xem các phân hiệu cùng mã, tên, địa chỉ, số điện thoại và tình trạng hoạt động, kèm số lớp, học sinh, cán bộ và hiệu phó phụ trách (tính tại hôm nay, năm học hiện hành). Danh sách nằm trong khối Thông tin trường, bấm một phân hiệu để mở ngay bên dưới các lớp theo khối của năm học hiện hành. Danh sách xếp theo mã phân hiệu (số trong mã tính theo giá trị: PH2 trước PH10) nhưng mã không hiện trên thẻ. School Admin sửa, Hiệu trưởng chỉ xem toàn trường; Hiệu phó thấy mọi phân hiệu nhưng số liệu và các lớp chỉ có ở phân hiệu mình phụ trách. Thông tin nhận diện của trường làm ở SCH-07.

**4.2.2 — Tạo phân hiệu / Create Campus**  
`BE + Web` · 1 MD · dep: 4.2.1  
Khai phân hiệu mới với mã và tên duy nhất toàn trường; địa chỉ và số điện thoại không bắt buộc. Tên là thứ các file import tra cứu nên không được trùng (BR-07).

**4.2.3 — Cập nhật phân hiệu / Update Campus**  
`BE + Web` · 0.5 MD · dep: 4.2.2  
Sửa mã, tên, địa chỉ và số điện thoại của phân hiệu; mã và tên mới vẫn phải duy nhất.

**4.2.4 — Ngừng hoạt động phân hiệu / Deactivate Campus**  
`BE + Web` · 1 MD · dep: 4.2.2  
Danh mục đã có dữ liệu tham chiếu thì ngừng hoạt động, không xóa. Bị chặn nếu phân hiệu còn lớp đang hoạt động (BR-07).

### SCH-02 Department & Subject (Tổ chuyên môn & Môn học)

**4.2.5 — Xem danh mục tổ chuyên môn và môn học / View Department and Subject Catalog**  
`BE + Web` · 1 MD · dep: 4.1.4  
Xem danh sách tổ, các môn thuộc từng tổ và viết tắt của mỗi môn, kèm tổ trưởng, số giáo viên của tổ và số lớp, giáo viên đang dạy từng môn theo thời khóa biểu đã phát hành của học kỳ hiện hành.

**4.2.6 — Tạo tổ chuyên môn / Create Department**  
`BE + Web` · 0.5 MD · dep: 4.2.5  
Khai tổ chuyên môn mới với tên duy nhất và mô tả không bắt buộc.

**4.2.7 — Cập nhật tổ chuyên môn / Update Department**  
`BE + Web` · 0.5 MD · dep: 4.2.6  
Sửa tên và mô tả tổ chuyên môn.

**4.2.8 — Ngừng hoạt động tổ chuyên môn / Deactivate Department**  
`BE + Web` · 0.5 MD · dep: 4.2.6  
Ngừng dùng tổ thay vì xóa. Bị chặn nếu tổ còn môn đang hoạt động hoặc đang có tổ trưởng (BR-07).

**4.2.9 — Tạo môn học kèm viết tắt / Create Subject with Short Code**  
`BE + Web` · 1 MD · dep: 4.2.6  
Khai môn học thuộc một tổ đang hoạt động, tên môn duy nhất, kèm viết tắt duy nhất toàn trường CHỈ GỒM CHỮ VÀ SỐ — vì dấu gạch ngang là dấu tách trong ô MÔN-GV của file thời khóa biểu (BR-07, BR-12).

**4.2.10 — Cập nhật môn học / Update Subject**  
`BE + Web` · 1 MD · dep: 4.2.9  
Sửa tên môn, tổ phụ trách và viết tắt. Đổi viết tắt chỉ ảnh hưởng các lần import sau, không sửa dữ liệu đã có.

**4.2.11 — Ngừng hoạt động môn học / Deactivate Subject**  
`BE + Web` · 0.5 MD · dep: 4.2.9  
Ngừng dùng môn thay vì xóa: môn không còn xuất hiện khi khai báo và import thời khóa biểu mới, dữ liệu đã có giữ nguyên. Bật lại môn bị chặn khi tổ của môn đã ngừng hoạt động: bật lại tổ trước, hoặc chuyển môn sang tổ khác (BR-07).

### SCH-03 Academic Year, Semester & Non-teaching Days (Năm học, Học kỳ & Ngày nghỉ)

**4.2.12 — Xem danh sách năm học / View Academic Years**  
`BE + Web` · 0.5 MD · dep: 4.1.4  
Xem các năm học đã khai, khoảng thời gian, hai học kỳ và năm nào đang là năm hiện hành.

**4.2.13 — Tạo năm học / Create Academic Year**  
`BE + Web` · 1 MD · dep: 4.2.12  
Khai năm học với tên duy nhất, ngày bắt đầu và ngày kết thúc; khoảng thời gian không chồng năm học nào đã có. Năm học đầu tiên tự thành hiện hành. Sửa tên và khoảng thời gian được khi học kỳ và ngày nghỉ đã khai vẫn nằm trong khoảng mới; đổi ngày kết thúc thì bản chủ nhiệm đang kết thúc đúng ngày cuối năm cũ đi theo ngày mới, rút ngắn tới trước ngày bắt đầu của một bản chủ nhiệm thì bị chặn (BR-09); xóa được năm học nhập nhầm khi chưa có lớp, ngày nghỉ hay thời khóa biểu nào gắn vào và không phải năm hiện hành. Ngày bắt đầu là ngày hiệu lực mặc định của việc xếp lớp khi import học sinh (BR-08, BR-11).

**4.2.14 — Đặt năm học hiện hành / Set Current Academic Year**  
`BE + Web` · 0.5 MD · dep: 4.2.13  
Đúng một năm học được đánh dấu hiện hành tại một thời điểm; các màn hình vận hành mặc định lọc theo năm này (BR-08).

**4.2.15 — Khai báo hai học kỳ của năm học / Configure Two Semesters**  
`BE + Web` · 1.5 MD · dep: 4.2.13  
Mỗi năm có đúng hai học kỳ, nằm trong năm học, không chồng nhau, kỳ 1 trước kỳ 2. Mỗi học kỳ khai bằng ngày bắt đầu và ngày kết thúc; học kỳ 1 kết thúc muộn nhất ngày 18/01 và học kỳ 2 muộn nhất ngày 31/05 của năm kết thúc năm học (không quá ngày kết thúc năm học), ô chọn ngày khóa theo mốc đó và hiện mốc muộn nhất. Chưa chọn ngày bắt đầu học kỳ 2 thì gợi ý ngày liền sau ngày kết thúc học kỳ 1. Học kỳ chỉ là mốc lọc và mốc Phát hành; không có quy trình chuyển kỳ (BR-08).

**4.2.16 — Cập nhật học kỳ / Update Semester**  
`BE + Web` · 0.5 MD · dep: 4.2.15  
Sửa ngày bắt đầu và ngày kết thúc của hai học kỳ, cùng màn khai báo ở 4.2.15, trong giới hạn của năm học.

**4.2.17 — Khai báo ngày nghỉ / Declare Non-teaching Day**  
`BE + Web` · 1 MD · dep: 4.2.13  
Khai ngày nghỉ gắn năm học, nằm trong khoảng năm học, cấp toàn trường hoặc cấp một phân hiệu, mỗi phạm vi một ngày chỉ khai một lần. Khai trước khi Phát hành thì Phát hành bỏ qua ngày đó. Khai sau khi tiết đã sinh thì cùng thao tác hủy mọi tiết Đã xếp lịch hoặc Chờ xử lý chưa bị khóa của ngày đó (toàn trường hoặc đúng phân hiệu của ngày nghỉ): nguồn Chỉnh tay, giữ giáo viên trên tiết để truy vết, thông báo giáo viên và học sinh của lớp, ghi một bản Audit kèm danh sách ID tiết; tiết đã bị khóa giữ nguyên. Hộp khai ngày nghỉ báo trước số tiết sẽ bị hủy và thông báo số tiết đã hủy sau khi lưu (BR-08, BR-15, BR-26, BR-28).

**4.2.18 — Xem lịch ngày nghỉ theo phân hiệu / View Non-teaching Day Calendar**  
`BE + Web` · 1 MD · dep: 4.2.17  
Xem ngày nghỉ dạng lịch tháng, lọc theo phân hiệu và năm học.

**4.2.19 — Xóa ngày nghỉ / Delete Non-teaching Day**  
`BE + Web` · 0.5 MD · dep: 4.2.17  
Xóa ngày nghỉ khai nhầm hoặc không còn nghỉ nữa. Xóa KHÔNG khôi phục tiết đã bị hủy trước đó, kể cả tiết đã bị hủy khi khai ngày nghỉ này; muốn dạy lại thì Vice Principal thêm tiết bù (BR-15).

**4.2.20 — Xác định ngày học của phân hiệu / Resolve School Day**  
`BE` · 1 MD · dep: 4.2.15, 4.2.17  
Quy tắc dùng chung trả lời một ngày có phải ngày dạy của phân hiệu không: nằm trong một học kỳ, không phải Chủ nhật và không trùng ngày nghỉ của toàn trường hay của phân hiệu đó. Mọi chỗ sinh tiết và thêm tiết bù đều gọi quy tắc này (mục 6.2).

### SCH-04 Period Slots (Khung giờ tiết)

**4.2.21 — Xem khung giờ tiết / View Period Slots**  
`BE + Web` · 0.5 MD · dep: 4.1.4  
Xem bảng khung giờ dùng chung toàn trường theo buổi Sáng và buổi Chiều. Mọi loại tài khoản đọc được vì lịch dạy và lịch học dùng chung khung giờ này.

**4.2.22 — Tạo khung giờ tiết / Create Period Slot**  
`BE + Web` · 1 MD · dep: 4.2.21  
Khai một khung giờ, khóa là cặp (Buổi, Tiết) — Sáng tiết 1 và Chiều tiết 1 là hai khung khác nhau. Số khung mỗi buổi do trường tự khai, không cố định. Giờ kết thúc phải sau giờ bắt đầu; giờ các khung đang dùng không được chồng nhau và phải đúng thứ tự: tiết trước kết thúc trước khi tiết sau bắt đầu, buổi Sáng kết thúc trước buổi Chiều (BR-07).

**4.2.23 — Cập nhật giờ của khung tiết / Update Period Slot Times**  
`BE + Web` · 1 MD · dep: 4.2.22  
Sửa giờ bắt đầu và kết thúc của khung giờ.

**4.2.24 — Ngừng dùng khung giờ tiết / Deactivate Period Slot**  
`BE + Web` · 0.5 MD · dep: 4.2.22  
Không bỏ được khung đang có tiết học hoặc thời khóa biểu tham chiếu; mọi tiết kể cả tiết bù phải nằm đúng một khung. Bật dùng lại một khung cũng kiểm giờ không chồng như khi tạo (BR-07).

### SCH-05 Class & Enrollment (Lớp & Xếp lớp)

**4.2.25 — Xem danh sách lớp theo năm và phân hiệu / View Class List**  
`BE + Web` · 1 MD · dep: 4.2.2, 4.2.13  
Xem các lớp của một năm học tại một phân hiệu cùng khối, sĩ số hiện tại và chủ nhiệm. Màn hình dành cho School Admin (sửa), Hiệu trưởng và Vice Principal (chỉ xem; Vice Principal chỉ thấy lớp của phân hiệu mình phụ trách, bộ lọc phân hiệu chỉ hiện khi phụ trách từ hai phân hiệu trở lên). Màn hình kèm số lớp, học sinh theo khối và số lớp chưa có chủ nhiệm.

**4.2.26 — Tạo lớp / Create Class**  
`BE + Web` · 1 MD · dep: 4.2.25  
Khai lớp thuộc một phân hiệu đang hoạt động và một năm học, khối 6–9, tên lớp duy nhất trong phạm vi đó (BR-07).

**4.2.27 — Cập nhật lớp / Update Class**  
`BE + Web` · 0.5 MD · dep: 4.2.26  
Sửa tên lớp và khối trong cùng phân hiệu và năm học. Khối chỉ đổi được khi lớp chưa có tiết học, bài tập, điểm, rèn luyện hay kết quả năm học và năm học chưa kết thúc; lớp chỉ có học sinh vẫn đổi được (BR-07).

**4.2.28 — Ngừng hoạt động lớp / Deactivate Class**  
`BE + Web` · 0.5 MD · dep: 4.2.26  
Ngừng dùng lớp mà giữ nguyên dữ liệu đã phát sinh. Bị chặn nếu lớp còn học sinh đang học hoặc sắp vào lớp, còn tiết Đã xếp lịch hoặc Chờ xử lý chưa diễn ra, hoặc còn chủ nhiệm đang giữ hay đã hẹn; thông báo nêu rõ từng việc phải dọn và dọn ở đâu (BR-07).

**4.2.29 — Xem danh sách học sinh của lớp / View Class List (Pupils)**  
`BE + Web + Mobile` · 1 MD · dep: 4.2.26  
Xem học sinh đang thuộc lớp tại ngày đang xem, kèm ngày bắt đầu xếp lớp. Đọc được: School Admin, Principal, Vice Principal của phân hiệu đó và giáo viên chủ nhiệm lớp. School Admin, Principal và Vice Principal mở từ màn Xếp lớp, tab Danh sách lớp: cột trái là danh sách lớp của năm học và phân hiệu đang lọc, nhóm theo khối kèm sĩ số và chủ nhiệm (lớp ngừng hoạt động ẩn sau công tắc), bấm một lớp thì cột phải hiện học sinh của lớp đó; giáo viên chủ nhiệm mở từ màn Danh sách học sinh (chỉ xem): đầu màn có khung gồm tên lớp, phân hiệu, năm học, ngày xem, sĩ số, tỉ lệ nam nữ và học sinh có sinh nhật trong tháng; bảng đánh số thứ tự, không chia trang, cột Kết thúc chỉ hiện khi có em đã rời lớp; chủ nhiệm nhiều lớp thì chuyển lớp bằng các nút ở đầu trang; bấm tên một em mở Hồ sơ học sinh (4.3.12). Trên mobile chủ nhiệm có danh sách gọn Học sinh lớp (họ tên, mã, lớp; tìm theo tên hoặc mã, dùng chung danh sách học sinh lớp chủ nhiệm của báo cáo tuần 4.7.13), mở từ Trang chủ; bấm một em mở Hồ sơ học sinh.

**4.2.30 — Xếp học sinh vào lớp / Enroll Pupil into Class**  
`BE + Web` · 1.5 MD · dep: 4.2.29  
Thêm một hoặc nhiều học sinh Đang học vào lớp với ngày hiệu lực chọn tay, nằm trong năm học; chọn từ danh sách học sinh chưa thuộc lớp nào trong năm đó (nút Xếp bổ sung ở tab Danh sách lớp, dùng cho em chuyển đến giữa năm). Xếp bổ sung, chuyển lớp, cho rời lớp ở tab Danh sách lớp do Vice Principal (phân hiệu mình), Principal và nhân viên hành chính (toàn trường) làm; Chia lớp đầu năm chỉ Vice Principal. Đầu năm Vice Principal dùng tab **Chia lớp đầu năm**: chọn khối, mỗi lớp một thẻ tóm tắt (sĩ số, nam nữ, điểm khảo sát trung bình sau khi xếp; bấm để lọc) và bảng học sinh chờ xếp lớp (tìm kiếm, sắp theo điểm, chia trang, đủ mọi em dù hàng nghìn); bấm Chia tự động (sĩ số đều; tùy chọn chia đều học lực, cân bằng nam nữ) rồi chỉnh lớp từng em trên dòng hoặc chọn nhiều em chuyển một lượt, chưa lưu gì cho tới khi Xác nhận. Mỗi học sinh chỉ có MỘT lượt xếp lớp đang mở trong một năm học; để trống ngày kết thúc nghĩa là tới hết năm học. Một em không hợp lệ thì không xếp lớp em nào (BR-09).

**4.2.31 — Chuyển lớp giữa năm học / Transfer Pupil Between Classes**  
`BE + Web` · 2 MD · dep: 4.2.30  
Một thao tác, một transaction, cho một hoặc nhiều học sinh tới cùng một lớp đích đang hoạt động, CÙNG KHỐI và cùng năm học (lên lớp hay lưu ban làm bằng Kết chuyển năm học): đặt ngày kết thúc của lượt xếp lớp cũ là NGÀY LIỀN TRƯỚC ngày hiệu lực của lượt mới rồi mở lượt mới. Hai khoảng không chạm nhau ngày nào; dữ liệu đã phát sinh ở lớp cũ giữ nguyên; một em sai thì không chuyển em nào (BR-09).

**4.2.32 — Cho học sinh rời lớp / Close Pupil Enrollment**  
`BE + Web` · 1 MD · dep: 4.2.30  
Cho một hoặc nhiều học sinh đang ở lớp rời lớp kèm lý do chuyển lớp, chuyển trường hoặc tốt nghiệp, ngày rời lớp là ngày thao tác. Chuyển trường hoặc tốt nghiệp còn đổi trạng thái hồ sơ, khóa tài khoản học sinh (BR-05) và cho em rời mọi lớp còn lại (lượt xếp lớp chưa bắt đầu thì bỏ hẳn).

**4.2.33 — Lấy danh sách học sinh hiệu lực tại một ngày / Resolve Roster at Date**  
`BE` · 1 MD · dep: 4.2.30  
Quy tắc dùng chung trả về học sinh đang học của lớp tại một ngày cụ thể: ngày bắt đầu ≤ D và ngày kết thúc ≥ D (ngày kết thúc để trống nghĩa là tới hết năm học). Dùng cho điểm danh, giao bài và báo cáo tuần (mục 6.2).

**4.2.34 — Kiểm thử khoảng hiệu lực xếp lớp / Enrollment Validity Tests**  
`QA` · 1.5 MD · dep: 4.2.30, 4.2.31  
Không có hai lượt xếp lớp mở cùng lúc; chuyển lớp không để hở hay chồng ngày; chuyển sang lớp khác khối bị từ chối; điểm danh và báo cáo tuần của ngày cũ vẫn đọc đúng lớp cũ.

### SCH-06 Year Rollover (Kết chuyển năm học)

**4.2.35 — Xem tình hình kết chuyển từng lớp / View Rollover Overview**  
`BE + Web` · 2 MD · dep: 4.2.26, 4.10.8  
Nhân viên hành chính chọn năm học nguồn và năm học đích; hệ thống liệt kê từng lớp của năm cũ kèm số học sinh lên lớp, ở lại, hoàn thành chương trình, chưa có quyết định, tên và khối gợi ý cho lớp năm mới (khối tăng 1; lớp khối 9 không có khối 10), lớp đích đã có và trạng thái đã kết chuyển. Chỉ kết chuyển được khi năm nguồn đã duyệt kết quả (BR-33, BR-34).

**4.2.36 — Tạo lớp của năm mới / Create Next-year Class**  
`BE + Web` · 1 MD · dep: 4.2.35  
Tạo lớp đích cho năm mới với tên gợi ý, sửa được trước khi tạo. Không sao chép thời khóa biểu hay trách nhiệm — khai lại cho năm mới.

**4.2.37 — Kết chuyển lớp theo kết quả / Roll Over Class by Result**  
`BE + Web` · 2.5 MD · dep: 4.2.36  
Một lớp một lần, một transaction: học sinh lên lớp vào lớp đích khối kế tiếp cùng phân hiệu, học sinh ở lại chờ xếp lớp ở khối cũ (Vice Principal xếp, 4.2.28), học sinh hoàn thành chương trình khối 9 tốt nghiệp. Không kết chuyển khi còn học sinh chưa có quyết định. Ghi Audit (BR-34).

**4.2.38 — Hoàn tác kết chuyển theo lớp và kiểm thử / Undo Rollover and Tests**  
`BE + QA` · 1.5 MD · dep: 4.2.37  
Hoàn tác theo lớp nguồn khi năm học mới chưa bắt đầu; lớp đã kết chuyển thì báo lỗi, không chạy lại; dữ liệu năm cũ không bị đụng tới; lớp năm mới không mang theo trách nhiệm; chỉ nhân viên hành chính kết chuyển.

### SCH-07 School Profile (Thông tin trường)

**4.2.39 — Xem thông tin trường / View School Profile**  
`BE + Web` · 1 MD · dep: 4.1.4  
Xem tên, địa chỉ, điện thoại, email, website và logo của trường. Chưa lưu lần nào thì giao diện dùng tên mặc định MSMS. Tên và logo là thông tin công khai nên đọc được cả khi chưa đăng nhập (SCH-07). Dưới tên trường hiện tên hiệu trưởng, lấy từ tài khoản Principal chưa khóa (BR-01), chưa có thì ẩn; tên này không công khai, chỉ School Admin, Principal và Vice Principal đọc được.

**4.2.40 — Cập nhật thông tin trường / Update School Profile**  
`BE + Web` · 1.5 MD · dep: 4.2.39  
Chỉ School Admin sửa; Hiệu trưởng và Vice Principal xem ở chế độ chỉ đọc. Tên trường bắt buộc; email và website kiểm định dạng. Đúng một bản, lưu người sửa và thời điểm sửa ngay trên bản ghi; không ghi Audit vì không thuộc ba nhóm của BR-28.

**4.2.41 — Tải và gỡ logo trường / Upload and Remove School Logo**  
`BE + Web` · 2 MD · dep: 4.2.40  
Một ảnh JPG hoặc PNG, tối đa 2 MB, kiểm theo nội dung file chứ không tin đuôi file. Dùng chung cách lưu file với ảnh đại diện và ảnh bảng tin; đổi hoặc gỡ logo thì xóa file cũ (BR-27).

**4.2.42 — Hiển thị tên và logo trường / Show School Identity**  
`BE + Web` · 1 MD · dep: 4.2.39  
Tên trường hiện ở thanh đường dẫn đầu trang và tiêu đề tab trình duyệt; logo trường hiện ở Trang chủ. Sau đăng nhập, tiêu đề tab là `Tên trang · Tên trường` (Trang chủ chỉ có tên trường); các màn chưa đăng nhập để tiêu đề `MSMS`. Biểu tượng tab là logo MSMS, không đổi theo trường. Màn hình đăng nhập và thanh bên chỉ dùng logo chữ MSMS. Không lấy được thì dùng biểu tượng và tên mặc định, không báo lỗi.

**4.2.43 — Kiểm thử thông tin trường / School Profile Tests**  
`QA` · 1.5 MD · dep: 4.2.41  
Chỉ School Admin sửa được; file không phải ảnh hoặc quá 2 MB bị từ chối; đổi logo xóa file cũ; chưa có tên thì không tải được logo; người chưa đăng nhập đọc được tên và logo nhưng không sửa được.

---

## 4.3 PPL — People & Responsibility (Hồ sơ & Trách nhiệm)

### PPL-01 Staff Directory (Danh bạ cán bộ)

**4.3.1 — Sinh mã hồ sơ và tên đăng nhập / Generate Profile Code and Login Name**  
`BE` · 2 MD  
Hệ thống sinh mã hồ sơ khi tạo hồ sơ: tiền tố HS / CB / PH cộng 6 chữ số lấy từ MỘT bộ đếm chung cho cả ba loại, nên không hồ sơ nào trùng phần số. Tên đăng nhập = tên + chữ cái đầu họ và đệm + tiền tố + phần số, bỏ dấu, chữ thường — Trần Đức Kiên mã HS186194 thành kientdhs186194. Không nhập tay, không sửa, không cần cơ chế hậu tố (BR-03).

**4.3.2 — Xem danh bạ cán bộ / View Staff Directory**  
`BE + Web` · 1.5 MD · dep: 4.1.4  
Xem hồ sơ cán bộ cùng phân hiệu chính, tổ chuyên môn, bằng cấp và chuyên môn giảng dạy, viết tắt giáo viên, chức danh và loại tài khoản. School Admin và Principal xem toàn trường, Vice Principal chỉ cán bộ trong phạm vi phân hiệu mình phụ trách.

Bấm tên một cán bộ mở trang **Hồ sơ cán bộ** (chỉ xem): thông tin cá nhân (ngày sinh, giới tính, số định danh, điện thoại, email, địa chỉ, ngày vào làm, loại tài khoản), thẻ bằng cấp và chuyên môn (bằng cấp, nơi đào tạo, năm tốt nghiệp, các môn chuyên môn), trạng thái hồ sơ, và các trách nhiệm đang giữ rồi đã kết thúc (phụ trách phân hiệu, tổ trưởng, chủ nhiệm lớp). Kèm các cặp lớp – môn đang dạy theo thời khóa biểu đã phát hành của học kỳ hiện hành và số tiết mỗi tuần (Vice Principal chỉ lớp của phân hiệu mình phụ trách). Cán bộ ngoài phạm vi báo không tìm thấy. Sửa và ngừng hoạt động vẫn làm ở danh bạ.

**4.3.3 — Tìm kiếm và lọc cán bộ / Search and Filter Staff**  
`BE + Web` · 1 MD · dep: 4.3.2  
Lọc theo phân hiệu chính, tổ chuyên môn, loại tài khoản, tình trạng có viết tắt hay chưa và Đang hoạt động / Tất cả hồ sơ; tìm theo họ tên, mã hồ sơ hoặc viết tắt.

**4.3.4 — Tạo hồ sơ cán bộ / Create Staff Profile**  
`BE + Web` · 1.5 MD · dep: 4.3.1, 4.3.2  
Khai hồ sơ cán bộ với Họ tên, Ngày sinh (không ở tương lai), Số định danh cá nhân (12 chữ số, duy nhất, không sửa sau khi tạo) và Phân hiệu chính đang hoạt động bắt buộc; giới tính, điện thoại, email, tổ chuyên môn, viết tắt, chức danh, bằng cấp (Cao đẳng, Đại học, Thạc sĩ, Tiến sĩ), chuyên môn giảng dạy (một hoặc nhiều môn chọn từ danh mục môn học), nơi đào tạo, năm tốt nghiệp (4 chữ số, từ 1950 tới năm hiện tại) và ngày vào làm (không ở tương lai) không bắt buộc, nhưng có thì phải từ khi cán bộ đủ 18 tuổi (năm tốt nghiệp được sau ngày vào làm vì bằng cao nhất có thể học khi đã đi làm); hệ thống sinh mã hồ sơ. Số định danh là khóa nhận diện khi import (BR-10).

**4.3.5 — Cập nhật hồ sơ cán bộ / Update Staff Profile**  
`BE + Web` · 1 MD · dep: 4.3.4  
Sửa họ tên, ngày sinh, giới tính, thông tin liên hệ, tổ chuyên môn, phân hiệu chính, chức danh, ngày vào làm, bằng cấp, chuyên môn giảng dạy, nơi đào tạo và năm tốt nghiệp; số định danh không sửa được. Import không bao giờ cập nhật hồ sơ cũ, mọi sửa đổi làm ở đây (BR-11).

**4.3.6 — Gán viết tắt giáo viên / Assign Teacher Short Code**  
`BE + Web` · 1 MD · dep: 4.3.4  
Gán viết tắt duy nhất toàn trường, chỉ gồm chữ và số. Không có viết tắt thì không xuất hiện được trong file thời khóa biểu (BR-10, BR-12).

**4.3.7 — Ngừng hoạt động hồ sơ cán bộ / Deactivate Staff Profile**  
`BE + Web` · 1 MD · dep: 4.3.4  
Bị chặn nếu người đó còn giữ trách nhiệm (phụ trách phân hiệu, tổ trưởng, chủ nhiệm) hoặc còn tiết Đã xếp lịch chưa kết thúc chưa chuyển giao.

**4.3.8 — Tải file mẫu import cán bộ / Download Staff Import Template**  
`BE + Web` · 0.5 MD  
Tải mẫu Excel cố định của danh bạ cán bộ gồm 14 cột: 9 cột thông tin cá nhân và phân công, cùng 5 cột tùy chọn Bằng cấp, Chuyên môn giảng dạy, Nơi đào tạo, Năm tốt nghiệp, Ngày vào làm. Mẫu này không được thêm cột, đổi tên cột hay đổi thứ tự cột (BR-11).

**4.3.9 — Import cán bộ từ file Excel / Import Staff from Excel**  
`BE + Web` · 2 MD · dep: 4.3.4, 4.3.8  
Import một bước: gửi file, hệ thống validate TOÀN BỘ file rồi ghi, tất cả trong một transaction. Có bất kỳ lỗi nào thì không ghi gì. Số định danh là cột bắt buộc, 12 chữ số, duy nhất toàn trường. Người đã tồn tại (trùng Số định danh) thì bỏ qua cả dòng, không cập nhật hồ sơ cũ (BR-10, BR-11).

**4.3.10 — Xem bảng lỗi và kết quả import cán bộ / View Staff Import Result**  
`BE + Web` · 1.5 MD · dep: 4.3.9  
Bảng lỗi kèm số dòng, cột và giá trị gốc; mục Đã có, bỏ qua kèm mã hồ sơ đã tồn tại; số hồ sơ đã tạo khi thành công (BR-11).

**4.3.11 — Kiểm thử import cán bộ / Staff Import Tests**  
`QA` · 1.5 MD · dep: 4.3.9  
Một ô sai là không ghi gì; thiếu hoặc sai định dạng số định danh là lỗi; hai dòng trùng số định danh là lỗi; hai người trùng họ tên và ngày sinh nhưng khác số định danh vẫn thành hai hồ sơ; chạy lại cùng một file không tạo bản trùng; viết tắt trùng bị chặn.

### PPL-02 Pupil Directory (Danh bạ học sinh)

**4.3.12 — Xem danh bạ học sinh / View Pupil Directory**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.1.4  
Xem hồ sơ học sinh cùng lớp đang học, phân hiệu, phụ huynh đại diện và trạng thái Đang học / Đã chuyển trường / Đã tốt nghiệp. Principal xem toàn trường, Vice Principal chỉ học sinh của phân hiệu mình phụ trách. Lọc theo năm học, phân hiệu, khối, lớp và trạng thái, trong đó trạng thái có thêm Chờ xếp lớp (học sinh đang học chưa có lớp; khi chọn thì ẩn ô Lớp). Học sinh chờ xếp lớp khớp bộ lọc phân hiệu và khối theo phân hiệu, khối đang chờ, chỉ thuộc năm học hiện hành và không thuộc lớp nào.

Bấm tên một học sinh mở trang **Hồ sơ học sinh** (chỉ xem): thông tin cá nhân (ngày sinh, giới tính, số định danh, điện thoại, địa chỉ, ngày nhập học, ngày rời trường), ghi chú đặt nổi bật, lớp và phân hiệu hiện tại, phụ huynh đại diện kèm quan hệ và số điện thoại, và lịch sử lớp qua các năm kèm lý do rời lớp. Không có kết quả bài tập. Nhân viên hành chính, Principal và Vice Principal mở từ danh bạ; giáo viên chủ nhiệm mở từ Danh sách học sinh (4.2.29) và chỉ mở được học sinh từng học ở lớp đang chủ nhiệm. Học sinh ngoài phạm vi báo không tìm thấy. Sửa hồ sơ và đổi phụ huynh vẫn làm ở danh bạ. Danh bạ chỉ có trên web; mobile chỉ có trang Hồ sơ học sinh cho chủ nhiệm, kèm nút mở Báo cáo tuần của em (4.7.13).

**4.3.13 — Tìm kiếm và lọc học sinh / Search and Filter Pupils**  
`BE + Web` · 1 MD · dep: 4.3.12  
Lọc theo năm học, phân hiệu, lớp và trạng thái; tìm theo tên hoặc mã hồ sơ.

**4.3.14 — Tạo hồ sơ học sinh / Create Pupil Profile**  
`BE + Web` · 1.5 MD · dep: 4.3.12  
Khai hồ sơ học sinh trên giao diện với Họ tên, Ngày sinh (không ở tương lai) và Số định danh cá nhân (12 chữ số, duy nhất toàn trường, không sửa sau khi tạo) bắt buộc; giới tính, điện thoại, địa chỉ và ghi chú không bắt buộc; hệ thống sinh mã hồ sơ (BR-03, BR-10).

**4.3.15 — Cập nhật hồ sơ học sinh / Update Pupil Profile**  
`BE + Web` · 1 MD · dep: 4.3.14  
Sửa thông tin học sinh trên giao diện; số định danh không sửa được. Import không bao giờ cập nhật hồ sơ đã có (BR-10, BR-11).

**4.3.16 — Tải file mẫu import học sinh / Download Pupil Import Template**  
`BE + Web` · 0.5 MD  
Tải mẫu Excel cố định của danh bạ học sinh, gồm hai ô meta Năm học và Phân hiệu (mở từ màn Học sinh thì điền sẵn theo năm học và phân hiệu đang lọc) và cột bắt buộc Số định danh (BR-11).

**4.3.17 — Import học sinh kèm xếp lớp và phụ huynh / Import Pupils with Enrollment and Parents**  
`BE + Web` · 2.5 MD · dep: 4.3.14, 4.3.16, 4.2.30, 4.3.23  
Một dòng = một học sinh kèm phụ huynh đại diện (họ tên, quan hệ với học sinh và số điện thoại bắt buộc), nhận diện học sinh theo Số định danh (cột bắt buộc), tạo tối đa bốn thứ trong một transaction: hồ sơ học sinh, xếp lớp (chỉ khi cột Tên lớp có giá trị, hiệu lực từ ngày bắt đầu năm học), hồ sơ phụ huynh và liên kết. Các dòng cùng số điện thoại dùng chung một hồ sơ phụ huynh. Hệ thống không tự tạo lớp (BR-11).

**4.3.18 — Xem bảng lỗi và kết quả import học sinh / View Pupil Import Result**  
`BE + Web` · 1.5 MD · dep: 4.3.17  
Bảng lỗi kèm số dòng, cột, giá trị gốc — tên lớp không khớp, cùng số điện thoại mà họ tên phụ huynh khác nhau, thiếu hoặc trùng số định danh trong file; mục Đã có, bỏ qua kèm mã hồ sơ đã tồn tại; số học sinh, lượt xếp lớp và phụ huynh đã tạo (BR-11).

**4.3.19 — Chuyển trường cho học sinh / Transfer Pupil Out**  
`BE + Web` · 1.5 MD · dep: 4.3.14  
Cho học sinh rời lớp, đổi trạng thái sang Đã chuyển trường và khóa tài khoản học sinh trong cùng thao tác; làm được cho một hoặc nhiều học sinh đang ở lớp, một em không hợp lệ thì không em nào bị đổi (BR-05).

**4.3.20 — Tốt nghiệp học sinh / Graduate Pupil**  
`BE + Web` · 1 MD · dep: 4.3.19  
Giống chuyển trường nhưng đổi trạng thái sang Đã tốt nghiệp; chỉ cho học sinh khối cuối cấp (khối 9), chọn nhiều học sinh một lượt (BR-05).

**4.3.21 — Kiểm thử import học sinh / Pupil Import Tests**  
`QA` · 2 MD · dep: 4.3.17  
Lớp không tồn tại là lỗi; thiếu hoặc trùng số định danh là lỗi; học sinh đã có (trùng số định danh) bị bỏ qua cả dòng kể cả khi đổi lớp; hai học sinh trùng họ tên và ngày sinh nhưng khác số định danh thành hai hồ sơ; nhiều con cùng một số điện thoại ra một hồ sơ phụ huynh; chạy lại cùng file không tạo trùng.

### PPL-03 Parent Directory & Linking (Danh bạ phụ huynh & Liên kết)

**4.3.22 — Xem danh bạ phụ huynh / View Guardian Directory**  
`BE + Web` · 1.5 MD · dep: 4.1.4  
Xem hồ sơ phụ huynh cùng số điện thoại, email, địa chỉ và các con đang được liên kết; tìm theo họ tên, mã hồ sơ hoặc số điện thoại. Vice Principal chỉ thấy phụ huynh có con thuộc phân hiệu mình phụ trách và chỉ đếm các con đó. Tài khoản Phụ huynh do School Admin cấp ở màn Tài khoản.

**4.3.23 — Tạo hồ sơ phụ huynh / Create Guardian Profile**  
`BE + Web` · 1 MD · dep: 4.3.22  
Khai hồ sơ phụ huynh trên giao diện. Số điện thoại bắt buộc, là số di động gồm đúng 10 chữ số, đầu số 03, 05, 07, 08 hoặc 09, và duy nhất vì đó là khóa nhận diện phụ huynh khi import; email và địa chỉ không bắt buộc (BR-10, BR-11).

**4.3.24 — Cập nhật hồ sơ phụ huynh / Update Guardian Profile**  
`BE + Web` · 1 MD · dep: 4.3.23  
Sửa họ tên, nghề nghiệp, địa chỉ và số điện thoại; số mới vẫn phải duy nhất.

**4.3.25 — Xem các con được liên kết / View Linked Pupils**  
`BE + Web` · 0.5 MD · dep: 4.3.23  
Từ một phụ huynh xem danh sách con, lớp và phân hiệu của từng con. Một phụ huynh liên kết được nhiều học sinh (BR-10).

**4.3.26 — Đổi phụ huynh đại diện của học sinh / Change Representative Guardian**  
`BE + Web` · 1.5 MD · dep: 4.3.23  
Chuyển liên kết của một học sinh sang phụ huynh khác, có sẵn hoặc tạo mới, kèm quan hệ với học sinh (bỏ trống thì giữ quan hệ cũ). Liên kết cũ bị gỡ, mỗi học sinh có đúng một phụ huynh đại diện; hội thoại của phụ huynh cũ trở thành chỉ đọc (BR-10, BR-25).

### PPL-04 Responsibility (Trách nhiệm)

**4.3.27 — Xem trách nhiệm đang hiệu lực / View Active Responsibilities**  
`BE + Web` · 1.5 MD · dep: 4.1.4  
Ba nhóm: phụ trách phân hiệu, tổ trưởng và chủ nhiệm lớp (lớp đang hoạt động của năm hiện hành), kèm người sắp nhận nếu đã gán trước. Mỗi đích tối đa một bản đang hiệu lực (BR-09). Màn hình chỉ có cho Principal — loại tài khoản duy nhất được gán; Vice Principal đọc được dữ liệu trong phạm vi phân hiệu mình phụ trách.

**4.3.28 — Gán phụ trách phân hiệu / Assign Campus Responsibility**  
`BE + Web` · 1 MD · dep: 4.3.27  
Principal gán một Vice Principal phụ trách một phân hiệu, kèm ngày bắt đầu (có thể là ngày sắp tới). Chỉ gán được cho cán bộ đang hoạt động có tài khoản loại Vice Principal chưa bị khóa. Mỗi lần gán, thay người, kết thúc hay hủy lịch hẹn của cả ba loại trách nhiệm đều ghi Audit (BR-09, BR-28).

**4.3.29 — Gán tổ trưởng / Assign Department Head**  
`BE + Web` · 1 MD · dep: 4.3.27  
Gán một Teacher làm tổ trưởng của một tổ chuyên môn đang hoạt động, kèm ngày bắt đầu. Tổ trưởng là trách nhiệm, không phải loại tài khoản (BR-09).

**4.3.30 — Gán chủ nhiệm lớp / Assign Homeroom Teacher**  
`BE + Web` · 1 MD · dep: 4.3.27  
Gán một Teacher làm chủ nhiệm của một lớp đang hoạt động, kèm ngày bắt đầu không sau ngày cuối năm học của lớp. Ngày kết thúc được đặt sẵn là ngày cuối năm học của lớp, nên hết năm học thì chủ nhiệm tự hết hiệu lực; lớp năm sau được gán lại (BR-09).

**4.3.31 — Thay người đảm nhiệm trách nhiệm / Replace Responsibility Holder**  
`BE + Web` · 1.5 MD · dep: 4.3.28  
Một thao tác, một transaction, có hiệu lực NGAY HÔM NAY: bản của người cũ kết thúc hôm nay và người cũ mất quyền ngay lúc thay, bản của người mới bắt đầu từ hôm nay, nên tại mọi thời điểm chỉ một người hiệu lực. Không hẹn thay người vào ngày sau; muốn vậy thì kết thúc người hiện tại vào ngày đó rồi gán người mới từ ngày đó. Bản cũ giữ nguyên làm lịch sử (BR-09).

**4.3.32 — Kết thúc trách nhiệm / End Responsibility**  
`BE + Web` · 0.5 MD · dep: 4.3.28  
Đặt ngày kết thúc cho một trách nhiệm (mặc định là hôm nay, không trước ngày bắt đầu); với ngày kết thúc là hôm nay quyền tương ứng mất ngay tại thời điểm thao tác, không đợi hết ngày; loại tài khoản không đổi. Gán lại trong cùng ngày tạo bản mới bắt đầu từ hôm nay (BR-09). Trách nhiệm chưa tới ngày bắt đầu (Sắp hiệu lực) không kết thúc mà **Hủy lịch hẹn**: hỏi xác nhận rồi xóa hẳn bản đó, sau đó gán được người khác từ hôm nay; trách nhiệm đã bắt đầu thì không hủy được. Khóa tài khoản, đổi loại tài khoản và ngừng hoạt động hồ sơ cán bộ tự hủy lịch hẹn của người đó; hộp xác nhận khóa liệt kê các lịch hẹn sẽ bị hủy. Kiểm thử: hủy lịch hẹn rồi gán người khác hôm nay; từ chối hủy trách nhiệm đã bắt đầu; khóa và ngừng hoạt động đều hủy lịch hẹn.

**4.3.33 — Xem lịch sử trách nhiệm theo đích / View Responsibility History**  
`BE + Web` · 1 MD · dep: 4.3.28  
Xem những ai đã từng phụ trách một phân hiệu, một tổ hay một lớp và trong khoảng thời gian nào.

**4.3.34 — Cảnh báo lớp chưa có chủ nhiệm / View Classes Without Homeroom Teacher**  
`BE + Web` · 1 MD · dep: 4.3.30  
Liệt kê lớp của năm hiện hành không có trách nhiệm chủ nhiệm đang hiệu lực (và chưa có người sắp nhận) — đó là lớp mà đơn xin nghỉ nằm chờ tới khi có chủ nhiệm được gán (BR-19, mục 5.1). Hiện thành cảnh báo ở tab Chủ nhiệm của màn Trách nhiệm, có công tắc chỉ hiện các lớp đó, và thành thẻ số lớp chưa có chủ nhiệm ở màn Lớp.

**4.3.35 — Kiểm thử phạm vi theo trách nhiệm / Responsibility Scope Tests**  
`QA` · 1.5 MD · dep: 4.3.28, 4.3.30  
Hết chủ nhiệm thì mất quyền duyệt đơn và xem báo cáo lớp ngay; chủ nhiệm mới thấy đơn đang chờ; gán trách nhiệm cho sai loại tài khoản bị chặn; chủ nhiệm tự hết vào ngày cuối năm học của lớp, phụ trách phân hiệu và tổ trưởng không có ngày kết thúc.

---

## 4.4 SCD — Timetable & Teaching Schedule (Thời khóa biểu & Lịch dạy)

### SCD-01 Timetable Import & Publish (Import & Phát hành thời khóa biểu)

**4.4.1 — Tải mẫu thời khóa biểu sinh theo cấu hình / Download Generated Timetable Template**  
`BE + Web` · 2 MD · dep: 4.2.22, 4.2.26  
Vice Principal chọn phân hiệu và học kỳ, Backend dựng file ngay lúc đó: số hàng theo khung giờ đã khai, số cột theo lớp của (phân hiệu, năm học), ba ô meta điền sẵn, và NỘI DUNG ĐIỀN SẴN theo phiên bản Đã phát hành gần nhất. Nhờ vậy sửa lịch vài lớp là tải về, sửa vài ô, tải lên (BR-12).

**4.4.2 — Tải lên file thời khóa biểu / Upload Timetable File**  
`BE + Web` · 2.5 MD · dep: 4.4.1  
Một file .xlsx (tối đa 10 MB) gồm các lớp muốn đổi của phân hiệu trong một học kỳ; Vice Principal chỉ tải lên cho phân hiệu mình phụ trách. Hàng là Thứ × Buổi × Tiết (Thứ 2–7), cột là lớp đọc từ cột D sang phải tới ô tiêu đề trống đầu tiên; mỗi ô ghi MÔN-GV, ô trống là tiết trống. Mỗi lớp có trong file được ghi đè khi Phát hành, lớp không có trong file giữ nguyên (BR-12).

**4.4.3 — Đối chiếu viết tắt môn và giáo viên / Resolve Subject and Teacher Short Codes**  
`BE` · 1.5 MD · dep: 4.4.2  
Tách ô theo dấu gạch ngang ĐẦU TIÊN, đối chiếu không phân biệt hoa thường và bỏ khoảng trắng thừa. Giáo viên phải có viết tắt và tài khoản Teacher không bị khóa — Chờ đổi mật khẩu vẫn hợp lệ (BR-06, BR-12).

**4.4.4 — Xem bảng lỗi theo ô của file / View Cell-level Import Errors**  
`BE + Web` · 1.5 MD · dep: 4.4.3  
Mọi lỗi kèm địa chỉ ô và giá trị gốc: ba ô meta (phân hiệu, năm học, học kỳ) sai hoặc phân hiệu đã ngừng hoạt động, viết tắt không khớp, giáo viên không đủ điều kiện dạy, tên lớp không thuộc phạm vi, hai cột cùng tên lớp, hàng tiêu đề bị sửa, (Buổi, Tiết) không có trong khung giờ, hai hàng cùng (Thứ, Buổi, Tiết), một giáo viên ở hai lớp cùng (Thứ, Buổi, Tiết), file không có cột lớp nào. Có một lỗi là từ chối CẢ FILE; bảng lỗi hiện tối đa 300 lỗi đầu tiên kèm tổng số lỗi (BR-12).

**4.4.5 — Lưu file hợp lệ thành phiên bản nháp / Save Draft Timetable Version**  
`BE` · 1 MD · dep: 4.4.4  
File hợp lệ được lưu thành một phiên bản Nháp của (phân hiệu, học kỳ), chỉ chứa các lớp có trong file. Phiên bản Đã phát hành là hồ sơ của một lần import và được giữ lại; bản Nháp chưa phát hành thì xóa được (4.4.7) (BR-12, BR-14).

**4.4.6 — Xem và kéo thả sửa lưới bản nháp / View and Drag-edit Draft Timetable**  
`BE + Web` · 4 MD · dep: 4.4.5, 4.4.8  
Xem bản Nháp dạng lưới và sửa ngay trên lưới. Kéo một tiết sang ô khác trong cùng cột lớp: ô trống thì chuyển, ô có tiết thì đổi chỗ; không kéo sang lớp khác. Thao tác gây xung đột vẫn lưu, ô xung đột viền đỏ. Lưu ngay mỗi lần thả, đánh dấu ô khác file import, có nút khôi phục bản Nháp về nội dung file import. Chỉ sửa được phiên bản đang Nháp (BR-12, BR-13).

**4.4.7 — Xem danh sách phiên bản thời khóa biểu / View Timetable Versions**  
`BE + Web` · 1 MD · dep: 4.4.5  
Xem các phiên bản Nháp và Đã phát hành của một phân hiệu và học kỳ (kèm file nguồn, người import, thời điểm phát hành, số tiết xóa và tạo), đọc lại được như lịch sử và xem lưới của phiên bản đã phát hành; Principal xem mọi phân hiệu, Vice Principal phân hiệu mình. Phát hành phiên bản mới không đổi trạng thái phiên bản trước (BR-14). Vice Principal phụ trách phân hiệu xóa được bản Nháp không dùng nữa sau khi xác nhận: xóa phiên bản cùng các ô và danh sách lớp của nó, không đụng lịch dạy; phiên bản Đã phát hành không có nút xóa và Backend từ chối xóa. Kiểm thử: xóa bản Nháp, từ chối xóa bản đã phát hành, từ chối Vice Principal không phụ trách phân hiệu.

**4.4.8 — Kiểm xung đột lịch toàn trường / Check School-wide Schedule Conflicts**  
`BE` · 2 MD · dep: 4.4.5  
Quy tắc dùng chung: trùng lịch là cùng NGÀY và cùng KHUNG GIỜ. Mỗi lớp có tối đa một tiết Đã xếp lịch hoặc Chờ xử lý, và mỗi giáo viên có tối đa một tiết Đã xếp lịch (tiết Chờ xử lý để trống giáo viên), tại một (ngày, khung giờ), kiểm trên toàn trường vì giáo viên dạy nhiều phân hiệu (BR-13). Tính cả tiết của các lớp không có trong bản Nháp (còn nguyên lịch hiện hành). Một hàm kiểm dùng chung cho bản Nháp, mọi thao tác sửa nháp và Phát hành; tính lại sau mỗi lần sửa nháp.

**4.4.9 — Xem trước kết quả phát hành / Preview Publish Result**  
`BE + Web` · 2 MD · dep: 4.4.8  
Hộp xác nhận hiện khi bấm Phát hành: ô chọn ngày bắt đầu (mặc định hôm nay, chọn tới hết học kỳ, tính lại xem trước khi đổi ngày), số tiết sẽ xóa và sẽ tạo, nhóm theo lớp và ngày, kèm CẢNH BÁO số tiết Chỉnh tay, tiết bù và tiết Chờ xử lý sẽ bị xóa — người dùng phải xác nhận — và danh sách lớp vẫn không có tiết nào sau Phát hành (cảnh báo, không chặn). Chỉ tính các lớp có trong bản Nháp. Xem trước không được lưu lại; lúc xác nhận hệ thống tính lại (BR-14).

**4.4.10 — Xem danh sách xung đột giáo viên / View Teacher Conflicts**  
`BE + Web` · 1.5 MD · dep: 4.4.8  
Mỗi dòng xung đột ghi rõ lớp và phân hiệu đang chiếm chỗ giáo viên; Vice Principal đổi sang giáo viên khác cho ô trùng trong bản Nháp. Còn xung đột là CHẶN Phát hành (BR-14); lớp trong bản Nháp đã ngừng hoạt động hoặc giáo viên không còn đủ điều kiện dạy (BR-06) cũng chặn, kèm thông báo nêu rõ lớp hoặc giáo viên.

**4.4.11 — Phát hành thời khóa biểu / Publish Timetable**  
`BE + Web` · 2.5 MD · dep: 4.4.9, 4.4.10  
Một transaction, hai bước: xóa mọi tiết của các lớp có trong bản Nháp, trong học kỳ, TỪ NGÀY BẮT ĐẦU TRỞ ĐI — ghi đè sạch, không giữ tiết đã chỉnh tay; lớp không có trong bản Nháp không bị đụng tới — rồi sinh lại từ bản Nháp trong khoảng từ ngày bắt đầu đến hết học kỳ, bỏ qua ngày nghỉ. Ngày bắt đầu mặc định là hôm nay (học kỳ chưa bắt đầu thì là ngày đầu học kỳ), chọn được tới hết học kỳ, không chọn ngày đã qua; Backend từ chối ngày đã qua và ngày sau học kỳ. Ngày bắt đầu là hôm nay mà các lớp trong bản Nháp đã có tiết hôm nay (không tính tiết đã hủy) thì CHẶN Phát hành, thông báo nhắc chọn từ ngày mai; từ ngày mai trở đi không chặn. Ngày không có tiết (Chủ nhật, ngày nghỉ, thứ thời khóa biểu không có mục) không sinh tiết, tiết đầu tiên rơi vào ngày học kế tiếp. Phụ trách chuyên môn theo phiên bản mới ngay khi Phát hành, không chờ ngày bắt đầu (BR-14). Tiết đã qua và tiết đã có điểm danh không bao giờ bị đụng tới. Học kỳ đã kết thúc thì không còn ngày nào để sinh tiết và không Phát hành được. Phát hành lại là import file mới cho cùng (phân hiệu, học kỳ) rồi Phát hành đúng hai bước này. Nguồn sự thật của thời khóa biểu hiện hành là LỊCH DẠY, không phải phiên bản (BR-14).

**4.4.12 — Thêm, đổi giáo viên, xóa tiết trên bản nháp / Add, Reassign, Remove Lesson in Draft**  
`BE + Web` · 2.5 MD · dep: 4.4.6  
Nhấp vào ô của lưới nháp: ô trống thì chọn môn (môn đang dùng của trường) và giáo viên để thêm tiết; ô có tiết thì đổi giáo viên hoặc xóa tiết. Giáo viên phải có viết tắt và là Teacher không bị khóa. Danh sách giáo viên gồm người cùng tổ với môn và người đúng chuyên môn môn đó, đúng chuyên môn lên trước, kèm nhãn Đúng hoặc Trái chuyên môn. Thao tác gây xung đột vẫn lưu và viền đỏ ô; ô giáo viên trái chuyên môn được gạch chân cam và đếm ở cột bên, không chặn phát hành (BR-10, BR-12, BR-13).

**4.4.13 — Gửi thông báo chung sau Phát hành / Notify After Publish**  
`BE` · 0.5 MD · dep: 4.4.11  
Gửi MỘT thông báo chung "đã có thời khóa biểu mới" cho giáo viên có tiết trong bản Nháp và học sinh của các lớp trong bản Nháp. Không so sánh lịch cũ và mới. Ghi Audit kèm số tiết xóa và tạo (BR-14, BR-26, BR-28).

**4.4.14 — Xem lưới thời khóa biểu của phân hiệu / View Campus Timetable Grid**  
`BE + Web` · 2 MD · dep: 4.4.11  
Màn hình Lịch dạy của Principal (mọi phân hiệu) và Vice Principal (phân hiệu mình), chỉ đọc, đọc từ lịch dạy nên phản ánh cả các điều chỉnh tay (BR-14). Ba cách xem: theo ngày (lưới lớp × khung giờ của một ngày, ngày nghỉ hiện lý do), theo lớp và theo giáo viên (lưới tuần Thứ 2–7, chọn lớp hoặc giáo viên; xem theo giáo viên chỉ gồm tiết ở phân hiệu người xem được). Mỗi lần xem tối đa 62 ngày.

**4.4.15 — Xem lịch dạy của mình / View My Teaching Schedule**  
`BE + Web + Mobile` · 2 MD · dep: 4.4.11  
Giáo viên xem lịch dạy theo ngày và theo tuần, gồm tiết bù và tiết được phân dạy thay; tiết Chờ xử lý và Đã hủy hiện rõ trạng thái. Tổ trưởng có thêm cách xem Giáo viên trong tổ trên web: chọn một giáo viên thuộc tổ mình (theo tổ ghi trong hồ sơ) để xem lưới tuần Thứ 2–7 của người đó, gồm tiết ở mọi phân hiệu, chỉ đọc; Backend từ chối giáo viên ngoài tổ và người không còn giữ trách nhiệm tổ trưởng (BR-09).

**4.4.16 — Xem lịch học của lớp / View Class Schedule**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.4.11  
Học sinh xem lịch học của lớp mình theo ngày và theo tuần.

**4.4.17 — Xem lịch học của con / View Child Schedule**  
`BE + Web + Mobile` · 1 MD · dep: 4.4.16  
Phụ huynh xem lịch học của từng con được liên kết.

**4.4.18 — Kiểm thử phát hành và phát hành lại / Publish Tests**  
`QA` · 3.5 MD · dep: 4.4.6, 4.4.11, 4.4.12  
Tiết đã qua và tiết đã điểm danh không bị xóa; ngày bắt đầu mặc định là hôm nay, chọn được ngày tương lai, từ chối ngày đã qua và ngày sau học kỳ, chặn khi ngày bắt đầu là hôm nay mà các lớp đã có tiết hôm nay; tiết Chỉnh tay tương lai bị xóa đúng như cảnh báo; còn xung đột thì không Phát hành được; ngày nghỉ không sinh tiết; Phát hành chỉ ghi đè các lớp có trong bản Nháp, lớp ngoài file giữ nguyên; kéo thả (chuyển, đổi chỗ, không kéo sang lớp khác), thêm, đổi giáo viên, xóa tiết và khôi phục bản Nháp; xung đột với tiết của lớp ngoài file và của phân hiệu khác; thông báo chung chỉ tới đúng giáo viên và học sinh của các lớp trong bản Nháp.

### SCD-02 Schedule Adjustment (Điều chỉnh lịch dạy)

**4.4.19 — Xem lịch tuần của phân hiệu để điều chỉnh / View Weekly Campus Schedule**  
`BE + Web` · 2 MD · dep: 4.4.11  
Chế độ "Điều chỉnh" ngay trên màn hình Lịch dạy của Vice Principal, bật bằng nút Điều chỉnh ở cuối hàng điều khiển (nút đổi thành Xong để thoát; chọn lại một tab xem cũng thoát) chứ không phải một tab ngang hàng với Theo ngày, Theo lớp, Theo giáo viên: chọn một lớp, hiện lưới tuần (Thứ 2–7) theo khung giờ kèm ngày nghỉ trong tuần, mỗi tiết cho mở các thao tác điều chỉnh; tiết bù được đánh dấu. Principal xem được lưới tuần nhưng không thao tác. Tiết bị khóa hiện rõ là không thao tác được (mục 6.2).

**4.4.20 — Đổi giáo viên của tiết / Change Lesson Teacher**  
`BE + Web` · 1.5 MD · dep: 4.4.19  
Thay giáo viên của một tiết chưa bị khóa. KHÔNG đổi phụ trách chuyên môn (tính từ thời khóa biểu đã phát hành, 4.4.35) và vẫn kiểm xung đột lịch (BR-13, BR-14, BR-15). Danh sách giáo viên toàn trường đưa người đúng chuyên môn môn của tiết lên trước, kèm nhãn Đúng hoặc Trái chuyên môn; không chặn (BR-10).

**4.4.21 — Hủy tiết / Cancel Lesson**  
`BE + Web` · 1 MD · dep: 4.4.19  
Đưa tiết chưa bị khóa về Đã hủy. Tiết Đã hủy không dạy, không điểm danh, không tính chuyên cần (BR-15).

**4.4.22 — Thêm tiết bù / Add Make-up Lesson**  
`BE + Web` · 1.5 MD · dep: 4.4.19  
Tạo tiết mới ở một (ngày, khung giờ) trống của lớp, chọn môn và giáo viên; ngày phải là ngày học của phân hiệu, ≥ hôm nay và trong một học kỳ của năm học. Tiết bù là một tiết thêm mới, không liên kết với tiết đã hủy nào. Đổi giờ một tiết = hủy tiết cũ + thêm tiết bù (BR-15). Chọn môn trước thì danh sách giáo viên đưa người đúng chuyên môn lên trước, kèm nhãn Đúng hoặc Trái chuyên môn; không chặn (BR-10).

**4.4.23 — Đặt nguồn tiết thành Chỉnh tay / Mark Lesson as Manually Adjusted**  
`BE` · 0.5 MD · dep: 4.4.20, 4.4.21, 4.4.22  
Mọi thao tác tay đổi nguồn tiết từ Sinh tự động sang Chỉnh tay, tạo thông báo cho giáo viên liên quan và học sinh của lớp, và ghi Audit (BR-15, BR-26, BR-28). Ngoài thông báo trong ứng dụng, giáo viên còn nhận email ở bốn trường hợp: được phân công dạy thay (đổi giáo viên hoặc xử lý tiết Chờ xử lý, 4.4.29), được phân công dạy tiết bù, không còn dạy tiết (đổi giáo viên cho người khác) và có tiết bị hủy. Email gửi tới email trong hồ sơ giáo viên qua Gmail SMTP, nêu việc đã đổi, tiết (môn, lớp, ngày, khung giờ) và nhắc xem lịch dạy trên MSMS; chỉ gửi sau khi đã lưu thành công, gửi nền nên không chặn thao tác; hồ sơ không có email hoặc SMTP hỏng thì bỏ qua, không thử lại, thao tác xếp lịch vẫn thành công (mục 3.2). Hủy tiết do khai ngày nghỉ (4.2.17), khai báo vắng và xóa khai báo vắng không gửi email.

**4.4.24 — Kiểm thử điều chỉnh lịch / Adjustment Tests**  
`QA` · 2 MD · dep: 4.4.20, 4.4.21, 4.4.22  
Không thao tác được trên tiết bị khóa; tiết bù trùng khung giờ bị chặn; mọi thao tác đều sinh Audit và thông báo; email chỉ tới đúng giáo viên của bốn trường hợp ở 4.4.23, hồ sơ không có email thì bỏ qua và Gmail SMTP hỏng không làm thao tác thất bại; khai ngày nghỉ sau Phát hành hủy đúng các tiết chưa khóa của phạm vi ngày nghỉ (4.2.17), tiết đã khóa giữ nguyên và xóa ngày nghỉ không khôi phục tiết.

### SCD-03 Teacher Leave & Absence (Đơn nghỉ & Xử lý giáo viên vắng)

Giáo viên có menu Đơn nghỉ của tôi: danh sách đơn đã gửi kèm trạng thái, bấm một đơn đã duyệt thì mở các tiết bị ảnh hưởng và ai đang dạy. Hiệu trưởng có màn Giáo viên vắng gồm hai tab (Vice Principal không có màn này). Tab Đơn nghỉ: giáo viên, khoảng ngày, phạm vi, lý do, trạng thái, số tiết Còn chờ / Bỏ lỡ / Đã xử lý (chỉ với đơn đã duyệt), công tắc Hiện cả đơn đã qua, bấm dòng mở các tiết của đơn. mọi đơn toàn trường (số tiết tính trên mọi phân hiệu), ô lọc trạng thái mặc định Chờ duyệt (số đơn chờ hiện cạnh tên tab) và nút Duyệt, Từ chối kèm lý do trên dòng đơn chờ. Tab Tiết chờ xử lý: các tiết còn thiếu giáo viên của phân hiệu, chỉ xem, cột Người xử lý ghi Tổ trưởng hoặc Hiệu phó. Tổ trưởng có menu Giáo viên vắng của tổ: tiết Chờ xử lý của giáo viên thuộc tổ và danh sách đơn đã duyệt của tổ. Vice Principal chỉ xử lý tiết khi tổ không có tổ trưởng (BR-16).

**4.4.25 — Gửi đơn nghỉ / Submit Teacher Leave**  
`BE + Web` · 2 MD  
Giáo viên gửi đơn bằng cùng khung chọn với đơn xin nghỉ của học sinh (4.7.1): Cả ngày (từ ngày – đến ngày) · Buổi sáng · Buổi chiều · Chọn tiết (trong một ngày), lý do bắt buộc. Chỉ từ ngày mai trở đi (ô chọn ngày khóa hôm nay và các ngày đã qua), trong khoảng xin nghỉ phải có ít nhất một tiết mình dạy chưa điểm danh, tối đa 90 ngày, không chồng với đơn Chờ duyệt hoặc Đã duyệt khác của mình; Principal nhận thông báo (BR-16).

**4.4.26 — Duyệt đơn và đưa tiết về Chờ xử lý / Approve Leave and Move Lessons to Pending**  
`BE + Web` · 2 MD · dep: 4.4.25  
Principal duyệt đơn Chờ duyệt chưa qua hết ngày nghỉ: mọi tiết Đã xếp lịch chưa khóa, chưa điểm danh của giáo viên trong phạm vi đơn, ở mọi phân hiệu, chuyển Chờ xử lý (Chỉnh tay) và để trống giáo viên; tiết trống không chiếm chỗ khi kiểm xung đột. Giáo viên và tổ trưởng của tổ được báo (tổ không có tổ trưởng thì Vice Principal các phân hiệu có tiết). Ghi Audit.

**4.4.27 — Xem danh sách tiết Chờ xử lý / View Pending Lessons**  
`BE + Web` · 1.5 MD · dep: 4.4.26  
Danh sách tiết Chờ xử lý chưa kết thúc theo phân hiệu (Vice Principal, Principal) hoặc của tổ (tổ trưởng), tối đa 500 tiết, lọc theo khoảng ngày và lớp, mỗi dòng ghi nguyên nhân (giáo viên nghỉ nào) và lý do đơn. Vice Principal có hai tab: Đơn nghỉ và Tiết chờ xử lý.

**4.4.28 — Xem gợi ý giáo viên rảnh / View Free Teacher Suggestions**  
`BE + Web` · 2 MD · dep: 4.4.27  
Teacher đủ điều kiện dạy — tổ trưởng chỉ thấy và chỉ chọn được người trong tổ của giáo viên nghỉ (chọn người tổ khác bị từ chối); Vice Principal thấy người cùng tổ chuyên môn với môn của tiết hoặc có môn đó trong chuyên môn giảng dạy (kể cả khác tổ, khác phân hiệu) — không có tiết Đã xếp lịch tại (ngày, khung giờ) đó ở bất kỳ phân hiệu nào và không có đơn nghỉ đã duyệt phủ ngày và tiết đó. Tối đa 10 người, đúng chuyên môn trước, chưa khai chuyên môn ở giữa, trái chuyên môn cuối, trong cùng nhóm sắp theo tên; mỗi người gắn nhãn Đúng chuyên môn hoặc Trái chuyên môn (BR-10).

**4.4.29 — Xử lý tiết chờ bằng cách chọn giáo viên dạy thay / Resolve by Substitute Teacher**  
`BE + Web` · 2 MD · dep: 4.4.28  
Tổ trưởng của tổ giáo viên nghỉ chọn giáo viên dạy thay cho từng tiết, có hiệu lực ngay, không qua bước duyệt. Vice Principal làm tương tự trên lưới Điều chỉnh của màn Lịch dạy (màn nhắc số tiết đang chờ, ô chọn lớp đánh dấu lớp có tiết chờ, nút tới tiết gần nhất; thông báo tiết chờ mở thẳng màn Lịch dạy), chỉ khi tổ không có tổ trưởng (kể cả khi người nghỉ là tổ trưởng duy nhất của tổ) hoặc tiết trống do khóa tài khoản; tiết của đơn mà tổ có tổ trưởng bị từ chối. Giáo viên dạy thay và học sinh được báo, giáo viên dạy thay nhận email.

**4.4.30 — Xử lý tiết chờ bằng cách hủy / Resolve by Cancelling**  
`BE + Web` · 0.5 MD · dep: 4.4.27  
Lựa chọn 2: tiết chuyển sang Đã hủy; học sinh và giáo viên liên quan được báo.

**4.4.31 — Khóa tiết chờ đã kết thúc / Lock Ended Pending Lesson**  
`BE + Web` · 0.5 MD · dep: 4.4.27, 4.4.29  
Tiết Chờ xử lý đã kết thúc bị khóa (mục 6.2): không còn trong danh sách ở 4.4.27, không dạy thay, không hủy được nữa; hiện là bỏ lỡ trong danh sách tiết của đơn (BR-16).

**4.4.32 — Rút đơn nghỉ / Withdraw Leave**  
`BE + Web` · 0.5 MD · dep: 4.4.25  
Giáo viên rút đơn khi còn Chờ duyệt; đơn đã duyệt hay bị từ chối thì không rút được.

**4.4.33 — Chọn giáo viên toàn trường kèm trạng thái rảnh hoặc bận / Pick School-wide Teacher with Availability**  
`BE + Web` · 1.5 MD · dep: 4.4.14  
Màn hình Lịch dạy của Vice Principal chỉ xem phân hiệu mình. Khi chọn giáo viên cho tiết, tiết bù hoặc dạy thay, danh sách giáo viên là toàn trường, mỗi người kèm trạng thái rảnh hoặc bận (đang dạy hoặc đang vắng) tại (ngày, khung giờ) đó; người bận hoặc vắng không chọn được; kiểm trùng lịch cũng toàn trường (BR-13, mục 2.3).

**4.4.34 — Kiểm thử đơn nghỉ và xử lý giáo viên vắng / Leave and Absence Tests**  
`QA` · 2 MD · dep: 4.4.26, 4.4.29, 4.4.32  
Gửi đơn kiểm ngày, tiết, trùng đơn, tối đa 90 ngày; chỉ Principal duyệt, từ chối có lý do; duyệt đưa tiết mọi phân hiệu về Chờ xử lý và để trống giáo viên; tổ trưởng chỉ xử lý giáo viên tổ mình; Vice Principal chỉ xử lý khi tổ không có tổ trưởng khác người nghỉ; tổ trưởng nghỉ thì không tự xử lý tiết của mình; tiết đã kết thúc bị khóa; rút đơn; kiểm phân quyền từng điểm cuối.

**4.4.38 — Từ chối đơn nghỉ kèm lý do / Reject Leave with Reason**  
`BE + Web` · 1 MD · dep: 4.4.26  
Principal từ chối đơn Chờ duyệt, lý do bắt buộc tối đa 300 ký tự; giáo viên được báo và thấy lý do; lịch không đổi. Ghi Audit.

### SCD-04 Teaching Load View (Tải giảng dạy)

**4.4.35 — Tính phụ trách chuyên môn từ thời khóa biểu / Derive Subject Responsibility from Timetable**  
`BE` · 2 MD · dep: 4.4.11  
Không có bảng riêng, không nhập tay: tính mỗi khi cần. Với mỗi lớp, lấy phiên bản Đã phát hành mới nhất của lớp trong học kỳ hiện hành; lớp không có trong lần Phát hành sau vẫn theo phiên bản trước đó của nó. Giáo viên có tiết của một môn trong phiên bản ấy đang phụ trách chuyên môn môn đó ở lớp đó; số tiết mỗi tuần là số ô của (lớp, môn, giáo viên). Một (lớp, môn) có thể có nhiều giáo viên. Điều chỉnh lịch và dạy thay chỉ đổi lịch dạy nên không đổi kết quả. Là nguồn quyền cho giao bài, xem kết quả bài làm, phân tích bằng AI và hộp thư (BR-14, BR-21, BR-22, BR-23, BR-25).

**4.4.36 — Màn hình Tải giảng dạy / Teaching Load View**  
`BE + Web` · 2.5 MD · dep: 4.4.35  
Màn hình Tải giảng dạy, chỉ đọc, của Principal và Vice Principal, nằm dưới menu Thời khóa biểu: phụ trách chuyên môn và tổng tiết của từng giáo viên. Bảng ba cột: Giáo viên, Phụ trách, Tổng tiết. Mỗi giáo viên một dòng; cột Phụ trách là các hộp, mỗi hộp một mục `Môn Lớp — số tiết`, tự xuống dòng, sắp theo môn rồi lớp, không hiện phân hiệu của lớp. Tổng tiết là tổng số tiết mỗi tuần của giáo viên qua mọi phân hiệu. Bộ lọc Phân hiệu (mặc định là phân hiệu đầu tiên xem được), Môn và ô tìm theo giáo viên, môn hoặc lớp (không phân biệt hoa thường và dấu); lọc phân hiệu chỉ chọn giáo viên có tiết ở phân hiệu đó, còn mỗi dòng vẫn hiện đủ mục của giáo viên ở mọi phân hiệu. Không có cảnh báo tải, không xuất Excel (BR-14, mục 2.3).

**4.4.37 — Kiểm thử phụ trách chuyên môn / Subject Responsibility Tests**  
`QA` · 1.5 MD · dep: 4.4.35, 4.4.36  
Chưa Phát hành thì chưa có phụ trách; Phát hành đổi giáo viên của một (lớp, môn) thì người mới có quyền ngay và người cũ mất quyền ngay; lớp không có trong lần Phát hành sau vẫn theo phiên bản trước; đổi giáo viên của tiết hoặc dạy thay không đổi phụ trách chuyên môn; giáo viên dạy nhiều phân hiệu có tổng tiết đúng và Vice Principal phân hiệu khác vẫn thấy đủ mục; một (lớp, môn) nhiều giáo viên hiện đủ từng người.

---

## 4.5 ATT — Attendance (Điểm danh)

### ATT-01 Period Attendance (Điểm danh theo tiết)

**4.5.1 — Xem danh sách tiết cần điểm danh hôm nay / View Today's Lessons to Mark**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.4.15  
Giáo viên xem các tiết mình dạy trong ngày hôm nay kèm tình trạng đã điểm danh hay chưa. Ngày nghiệp vụ theo giờ Việt Nam do Backend quyết định (mục 1, nguyên tắc 5).

**4.5.2 — Mở bảng điểm danh của tiết / Open Lesson Attendance Sheet**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.5.1  
Danh sách là học sinh đang thuộc lớp VÀO NGÀY CỦA TIẾT, không phải danh sách hiện tại (BR-17), kèm bản ghi đã có, người nhập và thời điểm nhập hoặc sửa. Giáo viên mở được tiết mình dạy và tiết của lớp chủ nhiệm; Vice Principal tiết của phân hiệu mình; School Admin và Principal mọi tiết. Bảng chỉ sửa được khi người xem được phép ghi, còn lại hiện lý do chỉ xem.

**4.5.3 — Ghi điểm danh cho tiết / Save Lesson Attendance**  
`BE + Web + Mobile` · 2 MD · dep: 4.5.2  
Giáo viên của tiết gửi một trong ba giá trị Có mặt / Muộn / Vắng kèm ghi chú tùy chọn. Quyền dựa vào TIẾT chứ không dựa vào phụ trách chuyên môn, nên giáo viên dạy thay điểm danh được. Mỗi học sinh có đúng một bản ghi cho mỗi tiết, có hiệu lực ngay, không có bước chốt; lưu lại là cập nhật bản ghi đó. Một lần lưu chỉ gồm học sinh đã chọn trạng thái; có nút "Còn lại có mặt" để đặt Có mặt cho các em chưa chọn. Giáo viên chưa điểm danh được tiết chưa tới ngày, và trong ngày của tiết chỉ điểm danh được từ 10 phút trước giờ bắt đầu (BR-17).

**4.5.4 — Sửa điểm danh trong ngày của tiết / Update Attendance Same Day**  
`BE + Web + Mobile` · 1 MD · dep: 4.5.3  
Giáo viên của tiết sửa được tới 23:59 ngày của tiết; sau đó không sửa được nữa (BR-17).

**4.5.5 — Chặn điểm danh ngoài điều kiện / Block Attendance Outside Conditions**  
`BE` · 1 MD · dep: 4.5.3  
Chỉ điểm danh trên tiết Đã xếp lịch. Tiết Chờ xử lý và tiết Đã hủy không điểm danh được; giáo viên không phải giáo viên của tiết bị chặn ở Backend (BR-16, BR-17).

**4.5.6 — Xem danh sách tiết đã qua chưa điểm danh / View Lessons Missing Attendance**  
`BE + Web` · 1.5 MD · dep: 4.5.3  
Tiết Đã xếp lịch có ngày nhỏ hơn hôm nay và chưa có bản ghi điểm danh nào. School Admin (cùng Principal, Vice Principal xem) tìm tiết cần nhập bù bằng cách chọn lớp và khoảng ngày trên màn hình điểm danh, tối đa 62 ngày mỗi lần; School Admin mặc định ở chế độ "Chưa điểm danh".

**4.5.7 — School Admin nhập bù điểm danh / Backfill Attendance**  
`BE + Web` · 2 MD · dep: 4.5.6  
Sau ngày của tiết, CHỈ School Admin nhập bù, trên cùng màn hình điểm danh, cho tiết Đã xếp lịch có ngày ≤ hôm nay. Đây là việc duy nhất School Admin làm thay trên dữ liệu giảng dạy, ghi là người nhập (BR-02, BR-17).

**4.5.8 — School Admin sửa điểm danh tiết đã qua / Correct Attendance After the Day**  
`BE + Web` · 1 MD · dep: 4.5.7  
Sửa bản ghi đã có của tiết đã qua. Vice Principal thấy số liệu nhưng không sửa (mục 2.3, BR-17).

**4.5.9 — Lưu người nhập, thời điểm và cờ nhập bù / Record Attendance Trail**  
`BE` · 1 MD · dep: 4.5.7  
Mỗi bản ghi lưu người nhập, thời điểm và cờ nhập bù ngay trên bản ghi nghiệp vụ. Điểm danh của giáo viên trong ngày của tiết không vào Audit Log; School Admin nhập bù và sửa được ghi Audit kèm số bản ghi nhập bù, số bản ghi sửa và từng thay đổi trước → sau, vì bản ghi bị ghi đè khi sửa (BR-17, BR-28).

**4.5.10 — Suy nhãn có phép và không phép / Derive Excused Label**  
`BE` · 1.5 MD · dep: 4.5.3  
KHÔNG LƯU, luôn tính lúc đọc: Vắng + có đơn Đã duyệt phủ tiết đó (đơn cả ngày phủ mọi tiết trong khoảng ngày; đơn theo buổi hoặc theo tiết chỉ phủ các khung giờ đã chọn) thì là Vắng có phép, còn lại là Vắng không phép. Đơn duyệt muộn tự đổi nhãn các buổi vắng đã ghi, không cần chạy lại gì (BR-18).

**4.5.11 — Xem chuyên cần của mình / View Own Attendance**  
`BE + Web + Mobile` · 2 MD · dep: 4.5.10  
Học sinh xem chuyên cần theo tiết và theo tuần với bốn nhãn Có mặt / Muộn / Vắng có phép / Vắng không phép, kèm ghi chú của giáo viên. Chỉ tính tiết Đã xếp lịch của lớp em đang học vào ngày của tiết; tiết chưa tới ngày hiện nhưng không vào số đếm.

**4.5.12 — Xem chuyên cần của con / View Child Attendance**  
`BE + Web + Mobile` · 1 MD · dep: 4.5.11  
Phụ huynh xem chuyên cần của từng con được liên kết.

**4.5.13 — Xem chuyên cần lớp chủ nhiệm / View Homeroom Attendance**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.5.10  
Chủ nhiệm xem chuyên cần của lớp mình theo ngày và theo khoảng ngày (tối đa 62 ngày): theo ngày là lưới học sinh × tiết với nhãn từng tiết, theo khoảng ngày là số buổi theo từng nhãn. School Admin, Principal và Vice Principal (phân hiệu mình) xem cùng số liệu này ở màn hình điểm danh, không sửa.

**4.5.14 — Kiểm thử điểm danh và nhập bù / Attendance Tests**  
`QA` · 2 MD · dep: 4.5.3, 4.5.7, 4.5.10  
Giáo viên không sửa được sau ngày của tiết; School Admin nhập bù được cho tiết đã qua; danh sách học sinh lấy theo lớp tại ngày của tiết; đơn duyệt muộn đổi nhãn ngay; tiết Đã hủy không vào thống kê.

---

## 4.6 LRN — Learning (Học tập)

### LRN-01 Question Bank (Ngân hàng câu hỏi)

**4.6.1 — Xem và lọc ngân hàng câu hỏi / View and Filter Question Bank**  
`BE + Web` · 2 MD · dep: 4.2.9  
Ngân hàng dùng chung toàn trường: mọi Teacher xem và dùng câu Sẵn dùng của mọi môn (BR-20). Thu hẹp theo môn, khối (6–9), độ khó (kể cả Chưa phân loại), chủ đề, người tạo, trạng thái Nháp hay Sẵn dùng, hoặc tìm theo nội dung câu; có thể chỉ xem câu của mình hoặc các câu mình đã ẩn. Câu Nháp và câu đã ẩn chỉ người tạo thấy.

**4.6.2 — Soạn câu hỏi trắc nghiệm / Create Question**  
`BE + Web` · 2.5 MD · dep: 4.6.1  
Câu hỏi thuộc một môn trong tổ chuyên môn của giáo viên (chỉ soạn được môn của tổ mình), có khối 6–9, chủ đề và độ khó (bắt buộc; bốn mức Nhận biết, Thông hiểu, Vận dụng, Vận dụng cao, chọn bằng bốn nút), 4 lựa chọn A–D, từ 1 đến 3 đáp án đúng, giải thích tùy chọn; câu soạn tay là Sẵn dùng ngay. Giao diện báo rõ câu có một hay nhiều đáp án đúng (BR-20).

**4.6.3 — Cập nhật câu hỏi của mình / Update Own Question**  
`BE + Web` · 1 MD · dep: 4.6.2  
Chỉ người tạo sửa được. Câu đã nằm trong một bài tập thì không sửa được nữa (BR-20). Kiểm thử: người khác không sửa được câu của mình; câu trong bài đã giao bị chặn sửa kể cả với người tạo.

**4.6.4 — Ẩn và bỏ ẩn câu hỏi / Hide and Unhide Question**  
`BE + Web` · 0.5 MD · dep: 4.6.2  
Người tạo ẩn câu Sẵn dùng khỏi ngân hàng chung; ẩn không ảnh hưởng bài cũ, giáo viên khác không đưa câu đã ẩn vào bài mới được. Người tạo xem lại các câu đã ẩn của mình ở tab Đã ẩn và bỏ ẩn để đưa câu trở lại ngân hàng chung. Muốn phiên bản khác thì soạn câu mới (BR-20).

**4.6.5 — Yêu cầu MSMS AI sinh nháp câu hỏi / Request AI Question Drafts**  
`BE + Web` · 3 MD · dep: 4.6.2  
Giáo viên chọn môn thuộc tổ chuyên môn của mình, khối, **bài trong sách giáo khoa** và số câu ở từng độ khó (tổng 1 đến 10 câu mỗi lần, mỗi mức một ô cộng trừ), có thể ghi thêm một gợi ý ngắn để thu hẹp trong bài. Bộ sách cố định là Kết nối tri thức với cuộc sống (bộ dùng thống nhất toàn quốc) nên không phải lựa chọn; danh sách bài lấy từ mục lục sách đã nạp theo môn và khối. Backend gửi AI ảnh các trang của bài (tối đa 10 trang mỗi lần; bài dài hơn thì soạn thủ công) cùng yêu cầu, để AI chỉ soạn từ nội dung trang sách. AI trả về các câu ở trạng thái Nháp gắn cờ AI kèm độ khó từng câu (Backend giữ mức AI ghi nếu hợp lệ, kể cả khi lệch số câu đã yêu cầu cho mức đó, vì nhãn phải đúng với câu, không ép câu cơ bản thành Vận dụng cao cho đủ số lượng; chỉ câu AI ghi thiếu hoặc sai mới lấy mức còn thiếu trong số đã yêu cầu), câu lưu bài nguồn (chủ đề của câu là tên bài); Backend loại câu không đủ 4 lựa chọn hoặc không có đáp án đúng. Sách được nạp trước bằng công cụ `tools/textbook-import` từ file PDF: tải ảnh từng trang lên kho ảnh, dò độ lệch giữa số trang PDF và số in của từng cuốn, đọc trang mục lục để lập bảng bài với trang bắt đầu và kết thúc (theo số in) rồi ghi thành file JSON trong mã nguồn; khi API khởi động, mục lục được nạp vào CSDL (bảng TextbookBook, TextbookLesson). Trang hiển thị theo số in trên sách ("trang 27" khi bài một trang, "trang 9–12" khi nhiều trang). AI hỏng thì giáo viên soạn thủ công, không ảnh hưởng luồng nào khác (mục 3.1, BR-20).

**4.6.6 — Xem và sửa nháp AI / Review and Edit AI Drafts**  
`BE + Web` · 1.5 MD · dep: 4.6.5  
Giáo viên sửa nội dung, lựa chọn, đáp án, giải thích, chủ đề và độ khó của câu nháp trước khi xác nhận. Câu nháp do AI soạn từ sách hiện dòng nguồn (sách, bài, trang) và nút xem ảnh các trang của bài để đối chiếu; môn và khối của câu này theo bài trong sách nên không đổi được (Backend từ chối, giao diện khóa hai ô), muốn môn hoặc khối khác thì soạn câu mới.

**4.6.7 — Xác nhận nháp AI thành câu Sẵn dùng / Confirm AI Draft**  
`BE + Web` · 1 MD · dep: 4.6.6  
Câu do AI sinh là nháp cho tới khi giáo viên xác nhận, từng câu hoặc nhiều câu một lượt (tick chọn, kể cả chọn tất cả, rồi duyệt; câu nào không đạt thì báo lý do và bỏ qua, không chặn các câu còn lại, mỗi lần tối đa 200 câu); câu nháp chưa có độ khó thì không xác nhận được; chỉ câu Sẵn dùng mới đưa vào bài tập được (BR-20).

**4.6.8 — Xóa nháp AI / Delete AI Draft**  
`BE + Web` · 0.5 MD · dep: 4.6.6  
Bỏ các câu nháp không dùng.

### LRN-02 Assignment & Attempt (Giao bài & Làm bài)

**4.6.9 — Giao bài tập / Assign Practice**  
`BE + Web` · 4 MD · dep: 4.6.2, 4.4.35  
Teacher ĐANG PHỤ TRÁCH CHUYÊN MÔN ở (lớp, môn) đặt tên bài (bắt buộc, tối đa 200 ký tự) và lời dặn tùy chọn (tối đa 500 ký tự), chọn từ 1 đến 50 câu Sẵn dùng CÙNG MỘT MÔN, CÙNG KHỐI với lớp và đã có độ khó từ ngân hàng (chọn tay, lọc được theo độ khó, hoặc dựng theo ma trận đề, 4.6.26), đặt thứ tự các câu và **thang điểm theo phần**: mỗi độ khó trong bài là một phần, giáo viên đặt tổng điểm cho từng phần (có sẵn gợi ý theo độ khó hoặc chia đều theo số câu), các phần cộng lại đúng 10 điểm, Backend chia đều tổng điểm của phần cho các câu trong phần theo đơn vị 0,01 (phần dư chia mỗi câu thêm 0,01 từ câu đầu) và lưu điểm từng câu lúc giao; màn Soạn đề dựng đề một lần qua bốn bước (thông tin, chọn câu, điểm và xem đề, hoàn tất), lớp, giờ mở và hạn nộp chỉ hỏi ở bước cuối khi giao, chọn được nhiều lớp cùng môn một lần (mỗi lớp là một bài giao riêng); thời điểm mở (mặc định ngay), hạn nộp lớn hơn hiện tại và sau thời điểm mở, và thời lượng làm bài tùy chọn (1 đến 600 phút). Lớp phải có học sinh đang học. Bài giao ngay, không có bước nháp; lưu danh sách học sinh đang thuộc lớp lúc đó làm DANH SÁCH ĐƯỢC GIAO, không đổi khi học sinh chuyển lớp về sau; tạo thông báo cho học sinh của lớp. Bài đã giao không sửa, không xóa, không gia hạn (BR-21, BR-26, mục 7.8).

**4.6.10 — Xem danh sách bài đã giao theo lớp / View Assignments by Class**  
`BE + Web` · 1.5 MD · dep: 4.6.9  
Giáo viên xem bài của lớp và môn mình phụ trách kèm hạn nộp và số lượt đã nộp.

**4.6.11 — Xem danh sách bài của mình / View My Assignments**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.6.9  
Học sinh xem bài được giao kèm hạn nộp và thời lượng ở mục Bài tập được giao (bài chưa nộp, bấm vào là làm bài ngay) và các bài đã nộp hoặc quá hạn ở mục Danh sách bài tập (bấm vào để xem kết quả). Trên mobile danh sách chỉ để theo dõi hạn nộp: bài chưa nộp hiện thông tin bài và nhắc làm trên web, bài đã nộp hoặc quá hạn mở kết quả.

**4.6.12 — Bắt đầu và làm bài / Start and Take Practice**  
`BE + Web` · 2.5 MD · dep: 4.6.11  
Học sinh trong danh sách được giao (4.6.9) mở bài từ thời điểm mở tới hạn nộp. Bài có thời lượng: học sinh bấm Bắt đầu, đồng hồ tính từ lúc đó theo giờ Backend và vẫn chạy khi thoát ra rồi vào lại; hạn thực tế là mốc sớm hơn giữa hạn nộp và (giờ bắt đầu + thời lượng). Câu có nhiều đáp án đúng cho chọn nhiều lựa chọn (BR-21). Mỗi câu hiện điểm của câu.

**4.6.13 — Tự lưu nháp bài làm / Autosave Attempt**  
`BE + Web` · 1.5 MD · dep: 4.6.12  
Bài làm tự lưu nháp trong lúc làm; Backend từ chối lưu sau hạn thực tế (BR-21).

**4.6.14 — Nộp bài một lượt và tự nộp khi hết hạn / Submit and Auto-submit Attempt**  
`BE + Web` · 2 MD · dep: 4.6.13  
Tối đa MỘT lần nộp. Backend từ chối nộp sau hạn thực tế (có dung sai 10 giây cho độ trễ mạng) và nộp lại. Hết hạn thực tế mà chưa nộp: bản nháp có ít nhất một câu trả lời được Backend tự nộp và chấm lúc bài được mở sau hạn thực tế hoặc ở lượt quét định kỳ kế tiếp (job nền, mặc định 2 phút, cấu hình `Lrn:ExpiredDraftSweepMinutes`), tùy việc nào tới trước; bản nháp rỗng hoặc chưa từng mở thì Không nộp. Không kiểm lại lớp khi nộp nên chuyển lớp giữa chừng không làm mất bài (BR-21, mục 7.8). Kiểm thử: nộp sau hạn thực tế bị chặn; nộp lần hai bị chặn; học sinh ngoài danh sách được giao không mở được bài; đóng trình duyệt giữa chừng rồi hết giờ vẫn được chấm bản nháp; chuyển lớp sau khi giao không đổi người nhận, mẫu số và bài đã nộp.

### LRN-03 Practice Results (Kết quả bài làm)

**4.6.15 — Chấm tự động khi nộp / Auto-grade on Submission**  
`BE` · 2 MD · dep: 4.6.14  
Backend chấm ngay khi nộp. Một câu chỉ được điểm khi học sinh chọn ĐÚNG VÀ ĐỦ các đáp án đúng, không chọn thừa. Điểm = tổng điểm các câu đúng / tổng điểm tối đa của bài × 10 (tổng tối đa luôn là 10), làm tròn 2 chữ số thập phân; bài giao trước khi có thang điểm theo phần được chia đều 10 điểm cho các câu nên cách chấm cũ không đổi. Chưa nộp KHÔNG phải 0 điểm — hiển thị Không nộp, chỉ áp dụng cho học sinh trong danh sách được giao; mẫu số tỉ lệ nộp là số học sinh của danh sách đó (BR-21).

**4.6.16 — Xem kết quả bài làm (học sinh và phụ huynh) / View Practice Result**  
`BE + Web + Mobile` · 2 MD · dep: 4.6.15  
Ngay khi nộp, học sinh thấy điểm, lựa chọn của mình, đáp án đúng, giải thích, độ khó và điểm của từng câu, kèm khung phân tích AI (4.6.20). Phụ huynh xem cùng nội dung của từng con được liên kết. Không có bước công bố. Học sinh chưa nộp hiện Không nộp chứ không phải 0, không xem được đáp án (BR-22).

**4.6.17 — Xem kết quả bài theo lớp / View Class Results**  
`BE + Web` · 1.5 MD · dep: 4.6.15  
Teacher đang phụ trách chuyên môn xem điểm và kết quả từng học sinh, ai chưa nộp, kèm phân tích AI của từng bài nộp (BR-22). Tổ trưởng không phụ trách (lớp, môn) của bài thì báo không tìm thấy bài.

### LRN-04 AI Result Analysis (Phân tích bài làm bằng AI)

**4.6.18 — Dựng dữ liệu gửi AI không kèm danh tính / Build Anonymous Analysis Input**  
`BE` · 1.5 MD · dep: 4.6.15  
Backend dựng dữ liệu của một bài nộp: nội dung câu hỏi, độ khó, các lựa chọn, đáp án đúng, lựa chọn của học sinh ở từng câu và điểm. KHÔNG BAO GIỜ gửi tên, mã học sinh, ngày sinh, tên lớp, tên trường (mục 3.1, BR-23).

**4.6.19 — Gọi AI phân tích khi nộp bài / Analyze on Submission**  
`BE` · 2.5 MD · dep: 4.6.18  
Mỗi bài nộp (kể cả bị tự nộp) được gửi AI MỘT LẦN, tự động, không qua giáo viên duyệt, chạy nền sau khi bài đã chấm nên học sinh thấy điểm ngay mà không chờ AI. Kết quả gồm điểm mạnh, điểm yếu, giải thích lỗi sai và gợi ý kiến thức; Backend kiểm kết quả không rỗng rồi lưu kèm bài nộp, sai hoặc AI lỗi thì ghi Lỗi, để trống phân tích và KHÔNG thử lại. AI không chấm điểm, không quyết định đúng sai (mục 3.1, BR-23). Kiểm thử: dữ liệu gửi đi không chứa thông tin định danh; AI hỏng không chặn chấm và xem kết quả.

**4.6.20 — Xem phân tích bài làm / View Analysis**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.6.19  
Khung phân tích AI nằm dưới kết quả từng bài, hiện cho Pupil, Parent và Teacher đang phụ trách chuyên môn. Khi phân tích xong, Backend ghép thêm mục "Xem lại trong sách" từ bài nguồn của các câu sai (tên bài, trang theo số in, số thứ tự các câu sai), không do AI sinh và không gửi thêm gì cho AI; câu không có bài nguồn (soạn tay) thì không có dòng nào. Mỗi dòng có nút xem ảnh các trang của bài: giáo viên xem qua đường của giáo viên, Pupil và Parent (của con được liên kết) chỉ xem được trang của bài là nguồn của các câu trong bài mình đã nộp; chưa nộp hoặc bài không thuộc bài đã nộp thì báo không tìm thấy, để không duyệt được cả cuốn sách. Kiểm thử: học sinh chưa nộp, học sinh khác, bài ngoài bài đã nộp đều bị từ chối. Đang phân tích hiện avatar MSMS AI chờ; Lỗi để trống. Phân tích kẹt ở trạng thái đang chạy quá 5 phút kể từ lúc gửi phân tích (tiến trình dừng giữa chừng) được coi là Lỗi; bài tự nộp sau hạn không bị coi là kẹt chỉ vì giờ nộp đã lùi về hạn.

**4.6.21 — Giao diện MSMS AI / MSMS AI Presence**  
`Web + Mobile` · 2 MD · dep: 4.6.5, 4.6.12, 4.6.20  
Avatar MSMS AI (logo/chatbot.png) kèm bong bóng chat ở bốn chỗ: tạo câu hỏi (đang soạn, xong), làm bài (đồng hồ đếm ngược trong bong bóng, lời động viên, nhắc còn 1 phút, báo hết giờ), phân tích (đang phân tích, xong) và nút MSMS AI trên màn Tình hình của Hiệu trưởng, Hiệu phó (mục 4.9.3). Mobile chỉ có chỗ phân tích, vì làm bài và soạn câu hỏi chỉ có trên web. Lời nhắn soạn sẵn ở frontend, không gọi AI; animation CSS đơn giản.

**4.6.22 — Kiểm thử giao bài, hạn thực tế và phân tích / Practice Flow Tests**  
`QA` · 2 MD · dep: 4.6.14, 4.6.19  
Hạn thực tế là mốc sớm hơn giữa hạn nộp và giờ bắt đầu cộng thời lượng; bài không có thời lượng theo hạn nộp; tự nộp bản nháp khi hết hạn thực tế; học sinh chỉ xem kết quả bài mình đã nộp; phụ huynh chỉ xem con của mình; AI lỗi vẫn xem được điểm và đáp án.

### LRN-06 Exam Building & Print (Dựng đề và bản in đề)

**4.6.25 — Phân loại độ khó cho câu cũ / Classify Existing Questions**  
`BE + Web` · 1 MD · dep: 4.6.2  
Câu có từ trước khi có độ khó ở trạng thái Chưa phân loại và chưa đưa vào bài mới được. Người tạo chọn độ khó ngay ở dòng câu trong Kho câu hỏi, kể cả câu đã nằm trong bài đã giao (điểm các bài đó đã chốt theo từng câu nên không đổi); câu đã có độ khó chỉ đổi được khi sửa câu chưa nằm trong bài tập nào. Người khác không phân loại được câu của mình.

**4.6.26 — Dựng đề theo ma trận bài × độ khó / Build Practice from Matrix**  
`BE + Web` · 3 MD · dep: 4.6.9, 4.6.25  
Ở bước chọn câu của màn Giao bài, giáo viên chuyển sang Theo ma trận đề: bảng có hàng là chủ đề (bài) của môn và khối đang chọn, cột là bốn độ khó, mỗi ô là số câu cần lấy kèm số câu Sẵn dùng đang có trong ngân hàng (câu chưa phân loại, câu Nháp và câu đã ẩn không tính); hàng cuối là cơ cấu đề theo từng độ khó (số câu và phần trăm). Bấm Chọn câu ngẫu nhiên thì Backend bốc ngẫu nhiên đúng số câu ở từng ô, không trùng câu, đưa vào phiếu Bài sẽ giao để giáo viên đổi câu; ô ngân hàng không đủ câu thì lấy hết số có và báo thiếu bao nhiêu. Chỉ đọc ngân hàng, không lưu ma trận; không tách nhỏ hơn chủ đề trong một bài.

**4.6.27 — Tạo bản in đề / Create Printable Paper**  
`BE + Web` · 5 MD · dep: 4.6.10  
Từ đề đang soạn ở bước Hoàn tất của màn Soạn đề (chưa giao, không cần lớp hay hạn nộp; môn phải là môn giáo viên đang phụ trách ở ít nhất một lớp, đề theo cùng quy tắc với giao bài) hoặc từ một bài đã giao (giáo viên đang phụ trách chuyên môn ở (lớp, môn) của bài), tạo file PDF khổ A4 hoặc Word (.docx) và tải về để tự in hoặc chỉnh sửa (hệ thống không điều khiển máy in): tên bài, môn, lớp, số câu, tổng điểm, thời gian làm, lời dặn, chỗ ghi họ tên, các câu theo thứ tự kèm điểm từng câu và bốn lựa chọn. Hộp tick Kèm đáp án thêm trang riêng cuối file gồm đáp án đúng và giải thích của từng câu để tách ra khi phát đề. Bản PDF lấy phông tiếng Việt từ hệ điều hành, thiếu phông thì báo lỗi thay vì in chữ sai; bản Word chỉ ghi tên phông nên hiển thị theo máy giáo viên.

**4.6.28 — Kiểm thử độ khó, thang điểm, ma trận và bản in đề / Difficulty, Scoring and Print Tests**  
`QA` · 2 MD · dep: 4.6.26, 4.6.27, 4.6.15  
Tổng điểm các phần đúng 10 và chia câu không dư thiếu; phần có câu mà không có điểm, điểm cho phần không có câu, quá 2 chữ số thập phân, tổng khác 10 đều bị từ chối; câu chưa phân loại không vào được bài; chấm theo trọng số và câu nhiều đáp án vẫn đúng và đủ; bài cũ giữ cách chấm; AI ghi sai độ khó thì lấy mức còn thiếu; ma trận bốc đủ số câu, không trùng, báo thiếu đúng, chỉ lấy câu Sẵn dùng cùng môn và khối; bản in đề tạo được file PDF và Word có và không có đáp án, file Word hợp lệ theo lược đồ Open XML.

---

## 4.7 PAR — Parent Services (Dịch vụ phụ huynh)

### PAR-01 Leave Request (Đơn xin nghỉ)

**4.7.1 — Gửi đơn xin nghỉ / Submit Leave Request**  
`BE + Web + Mobile` · 2 MD · dep: 4.3.25, 4.3.30  
Chỉ Parent gửi, chỉ cho con được liên kết đang học ở một lớp. Dùng chung khung chọn phạm vi với đơn nghỉ của giáo viên (4.4.25): Cả ngày (từ ngày – đến ngày) · Buổi sáng · Buổi chiều · Chọn tiết (ba kiểu sau chỉ trong một ngày, lưu là các khung giờ đã chọn), lý do bắt buộc; ngày bắt đầu phải ≥ hôm nay và ngày kết thúc không trước ngày bắt đầu. Danh sách đơn ghi phạm vi bằng cùng một nhãn ("Cả ngày", "Buổi sáng", "Tiết 2, 3 chiều"). Khi gửi, đơn ghi lại lớp học sinh đang học (BR-19).

**4.7.2 — Kiểm xung đột đơn theo ngày và buổi / Check Leave Request Overlap**  
`BE` · 1.5 MD · dep: 4.7.1  
Hai đơn Chờ duyệt hoặc Đã duyệt của cùng một học sinh xung đột khi chồng ngày VÀ (một bên nghỉ cả ngày hoặc có tiết chung) — cùng quy tắc với đơn nghỉ của giáo viên. Nhờ vậy xin nghỉ sáng và chiều cùng một ngày bằng hai đơn riêng là hợp lệ (BR-19).

**4.7.3 — Xem danh sách đơn đã gửi / View Submitted Leave Requests**  
`BE + Web + Mobile` · 1 MD · dep: 4.7.1  
Phụ huynh xem đơn của từng con cùng trạng thái Chờ duyệt / Đã duyệt / Đã từ chối / Đã rút.

**4.7.4 — Rút đơn đang chờ / Withdraw Pending Request**  
`BE + Web + Mobile` · 0.5 MD · dep: 4.7.1  
Parent rút được khi đơn còn ở Chờ duyệt (BR-19).

**4.7.5 — Xem hộp đơn của lớp chủ nhiệm / View Homeroom Leave Inbox**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.7.1  
Người duyệt là chủ nhiệm ĐANG HIỆU LỰC của lớp ghi trên đơn tại lúc duyệt, nên đổi chủ nhiệm khi đơn còn chờ thì người mới thấy đơn (BR-09, BR-19).

**4.7.6 — Duyệt đơn xin nghỉ / Approve Leave Request**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.7.5  
Quyết định là cuối cùng. Đơn duyệt KHÔNG tự sinh vắng — nó chỉ quyết định nhãn có phép khi học sinh bị ghi vắng; học sinh có đơn mà vẫn đi học thì ghi Có mặt (BR-18, BR-19).

**4.7.7 — Từ chối đơn xin nghỉ / Reject Leave Request**  
`BE + Web + Mobile` · 0.5 MD · dep: 4.7.5  
Từ chối bắt buộc kèm lý do, lý do hiện cho phụ huynh; bị từ chối thì phụ huynh gửi đơn mới (BR-19).

**4.7.8 — Kiểm thử đơn xin nghỉ / Leave Request Tests**  
`QA` · 2 MD · dep: 4.7.2, 4.7.6  
Ngày bắt đầu trong quá khứ bị chặn; hai đơn chồng ngày và chồng buổi bị chặn còn sáng/chiều riêng thì không; đổi chủ nhiệm giữa chừng vẫn đúng một người duyệt; đơn duyệt muộn đổi nhãn vắng đã ghi.

### PAR-02 Weekly Pupil Report (Báo cáo tuần)

**4.7.9 — Tính báo cáo tuần khi mở / Compute Weekly Report on Read**  
`BE` · 2.5 MD · dep: 4.5.10, 4.6.15  
TÍNH TRỰC TIẾP khi mở, không lưu, không có job sinh báo cáo, không ai viết tay. Một báo cáo = một học sinh + một tuần (thứ Hai – Chủ nhật) của năm học hiện hành mà học sinh học ở một lớp (BR-24).

**4.7.10 — Xem báo cáo tuần của con / View Child's Weekly Report**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.7.9  
Gồm chuyên cần theo tiết Đã xếp lịch đã diễn ra; bài tập có hạn nộp trong tuần với số được giao, đã nộp, chưa nộp (còn hạn), không nộp (đã quá hạn mà chưa nộp); điểm của các bài đó (phân tích AI xem ở kết quả bài tập, không nằm trong báo cáo tuần). Không xếp hạng, không điểm trung bình lớp, không hạnh kiểm. School Admin không xem báo cáo (BR-24).

**4.7.11 — Xem báo cáo tuần của mình / View Own Weekly Report**  
`BE + Web + Mobile` · 1 MD · dep: 4.7.9  
Học sinh xem báo cáo của chính mình, cùng nội dung như phụ huynh xem.

**4.7.12 — Chọn tuần để xem / Select Report Week**  
`BE + Web + Mobile` · 1 MD · dep: 4.7.9  
Xem được mọi tuần của năm học hiện hành mà học sinh học ở một lớp; mục không có dữ liệu để trống.

**4.7.13 — Chủ nhiệm xem báo cáo của học sinh lớp mình / View Class Weekly Reports**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.7.9  
Chủ nhiệm mở báo cáo của từng học sinh trong lớp chủ nhiệm.

**4.7.14 — Kiểm thử báo cáo tuần / Weekly Report Tests**  
`QA` · 1 MD · dep: 4.7.9  
Nhập bù điểm danh và đơn duyệt muộn được phản ánh ngay lần mở sau; tiết Đã hủy không vào thống kê; bài chưa nộp không hiện điểm.

### PAR-03 Parent–Teacher Messaging (Hộp thư phụ huynh – giáo viên)

**4.7.15 — Tạo hội thoại giữa phụ huynh và giáo viên / Create Conversation**  
`BE + Web + Mobile` · 2 MD · dep: 4.4.35, 4.3.30  
Cả Parent và Teacher đều có thể TẠO hội thoại: Phụ huynh tạo về một con được liên kết với chủ nhiệm lớp con đang học hoặc giáo viên đang phụ trách chuyên môn ở lớp đó; Giáo viên (chủ nhiệm hoặc đang phụ trách chuyên môn) tạo với phụ huynh của học sinh thuộc lớp mình đang dạy. Mỗi bộ (phụ huynh, cán bộ, học sinh) có đúng một hội thoại duy nhất (BR-25).

**4.7.16 — Xem danh sách hội thoại / View Conversation List**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.7.15  
Hai bên xem danh sách hội thoại của mình kèm tin nhắn gần nhất.

**4.7.17 — Gửi tin nhắn / Send Message**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.7.15  
Chỉ văn bản, tối đa 2.000 ký tự. Không file, không gọi, không nhóm. Tin nhắn mới tạo thông báo cho người nhận (BR-25, BR-26).

**4.7.18 — Kiểm quan hệ mỗi lần gửi / Verify Relationship on Each Send**  
`BE` · 1 MD · dep: 4.7.17  
Quan hệ được kiểm MỖI LẦN GỬI; quan hệ đã kết thúc thì hội thoại thành chỉ đọc, lịch sử giữ nguyên (BR-25).

**4.7.19 — Đánh dấu đã đọc và đếm tin chưa đọc / Mark Read and Count Unread**  
`BE + Web + Mobile` · 1 MD · dep: 4.7.17  
Tin của bên kia được đánh dấu đã xem khi mở hội thoại. Đếm tin chưa đọc theo từng hội thoại và tổng trên thanh điều hướng.

**4.7.20 — Xem hội thoại chỉ đọc khi quan hệ kết thúc / View Read-only Conversation**  
`BE + Web + Mobile` · 1 MD · dep: 4.7.18  
Hội thoại chỉ đọc vẫn mở xem được, nút gửi bị tắt và Backend từ chối gửi (BR-25).

**4.7.21 — Kiểm thử hộp thư / Messaging Tests**  
`QA` · 1.5 MD · dep: 4.7.18  
Phụ huynh không tạo được hội thoại với giáo viên không dạy con mình; giáo viên không tạo được hội thoại với phụ huynh của học sinh ngoài lớp mình phụ trách; hết phụ trách chuyên môn thì hội thoại thành chỉ đọc; School Admin không đọc được hội thoại và không có đường gửi tin.

---

## 4.8 COM — Communication (Truyền thông)

### COM-01 Notification Center (Trung tâm thông báo)

**4.8.1 — Phát thông báo theo danh sách sự kiện đóng / Dispatch Event Notifications**  
`BE` · 2 MD · dep: 4.1.4  
Thông báo chỉ trong ứng dụng; email báo giáo viên khi lịch dạy của họ đổi là việc riêng ở 4.4.23, không thuộc danh sách này. Danh sách sự kiện là DANH SÁCH ĐÓNG: phát hành thời khóa biểu, tiết bị đổi — hủy — thêm bù — có giáo viên dạy thay — trả lại giáo viên khi xóa khai báo vắng, tiết chuyển Chờ xử lý, bài mới được giao, tin nhắn mới, và các thông báo của luồng điểm ở 4.10.12 (BR-26).

**4.8.2 — Xem trung tâm thông báo / View Notification Center**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.8.1  
Danh sách thông báo của chính mình, mới nhất trước, phân biệt đã đọc và chưa đọc, kèm số chưa đọc trên chuông. Tin nhắn phụ huynh – giáo viên vẫn tạo thông báo nhưng có hộp thư riêng nên không liệt kê ở chuông.

**4.8.3 — Mở thông báo và kiểm quyền khi mở / Open Notification with Re-check**  
`BE + Web + Mobile` · 1 MD · dep: 4.8.2  
Có thông báo KHÔNG đồng nghĩa có quyền — Backend kiểm lại quyền khi người dùng bấm vào, rồi mới đưa tới bản ghi nguồn (BR-26). Riêng thông báo đổi lịch chỉ đưa tới màn lịch của chính người nhận, nên giáo viên nhận thông báo (kể cả giáo viên cũ của tiết vừa đổi người dạy) luôn mở được; thông báo trả tiết sau khi xóa khai báo vắng trỏ vào tiết học, không trỏ vào khai báo đã xóa.

**4.8.4 — Đánh dấu đã đọc / Mark Notification Read**  
`BE + Web + Mobile` · 0.5 MD · dep: 4.8.2  
Đánh dấu một hoặc tất cả thông báo là đã đọc.

**4.8.5 — Kiểm thử thông báo / Notification Tests**  
`QA` · 1 MD · dep: 4.8.1, 4.8.3  
Chỉ đúng nhóm người nhận được thông báo; mở thông báo của dữ liệu ngoài phạm vi bị từ chối; bảng tin không sinh thông báo; sự kiện realtime chỉ tới đúng người nhận và chỉ sau khi lưu thành công; kết nối bị ngắt khi tài khoản bị khóa; nối lại thì không mất tin; đang nhập và online chỉ hiện cho bên kia trong cùng hội thoại; hub không cho gửi tin vượt BR-25.

**4.8.6 — Hub SignalR và xác thực kết nối / SignalR Hub and Connection Auth**  
`BE` · 2 MD · dep: 4.8.1, 4.1.6  
Một hub SignalR cho cả thông báo và tin nhắn. Kết nối xác thực bằng access token qua query string `access_token`, đi qua cùng kiểm tài khoản và phiên như REST: tài khoản bị khóa hoặc phiên bị thu hồi thì kết nối bị ngắt; access token đổi thì client dựng lại kết nối. Mỗi tài khoản vào một nhóm riêng để đẩy đúng người. Không thêm bảng CSDL; chạy một instance nên không cần backplane.

**4.8.7 — Đẩy thông báo và tin nhắn mới sau khi lưu / Push After Commit**  
`BE` · 1.5 MD · dep: 4.8.6, 4.7.17  
Sự kiện `NotificationCreated` và `MessageReceived` chỉ được đẩy **sau khi** `SaveChanges` thành công, để giao dịch bị hoàn tác không sinh thông báo ảo. Chữ ký `NotificationSender` giữ nguyên, module khác không đổi. Gửi tin vẫn qua REST và kiểm quan hệ mỗi lần gửi (BR-25); hub không nhận lệnh gửi tin. Quyền vẫn do Backend kiểm khi mở (BR-26).

**4.8.8 — Đang nhập, đã xem và online/offline / Typing, Seen and Presence**  
`BE` · 1.5 MD · dep: 4.8.6, 4.7.19  
Hub nhận thêm lệnh `SendTyping(conversationId, isTyping)` và `JoinConversation(conversationId)`; mỗi lệnh kiểm người gọi thuộc hội thoại. `SendTyping` chuyển sự kiện `UserTyping` cho bên kia; `JoinConversation` đưa kết nối vào nhóm hội thoại và trả trạng thái online hiện tại của bên kia. Đang nhập không lưu CSDL, tự tắt sau vài giây. Đã xem tính khi người nhận mở hội thoại: ghi `Message.ReadAt` và đẩy `MessagesRead` cho người gửi. Online khi tài khoản còn ít nhất một kết nối, offline khi mất hết (nhiều tab, nhiều thiết bị), báo bên kia bằng sự kiện `PresenceChanged`; trạng thái chỉ hiện cho bên kia trong cùng hội thoại. School Admin không tham gia hội thoại nên không hiện online và không gửi đang nhập.

**4.8.9 — Realtime trên Web / Web Realtime Client**  
`Web` · 2 MD · dep: 4.8.7, 4.8.8  
Dùng `@microsoft/signalr`, kết nối một lần ở lớp xác thực. Chuông thông báo và hộp thư cập nhật ngay khi có sự kiện; hiện chỉ báo đang nhập, đã xem, chấm online. Khi nối lại sau khi mất kết nối thì tải lại phần đã lỡ qua REST.

**4.8.10 — Realtime trên Mobile / Mobile Realtime Client**  
`Mobile` · 3 MD · dep: 4.8.7, 4.8.8  
Dùng `signalr_netcore` trong dịch vụ Riverpod; chỉ giữ kết nối khi app đang mở, ra nền thì ngắt và tính là offline. Khi quay lại hoặc nối lại thì tải phần đã lỡ qua REST. Giữ polling chậm làm dự phòng nếu kết nối không dựng được. Cùng chức năng như Web: chuông, hộp thư, đang nhập, đã xem, online.

### COM-02 News Feed (Bảng tin)

**4.8.11 — Xem bảng tin theo phạm vi người đọc / View News Feed**  
`BE + Web + Mobile` · 2 MD · dep: 4.1.4  
Bài Nội bộ chỉ cán bộ đọc; bài Toàn trường mọi người đọc, gồm học sinh và phụ huynh. Danh sách phân trang, lọc theo phạm vi; cán bộ xem thêm bài Đã ẩn (chỉ tác giả, người ẩn và Principal thấy bài đã ẩn). Ảnh đầu là ảnh bìa hiện trên danh sách (BR-27).

**4.8.12 — Soạn bài đăng và chọn phạm vi / Create Post with Scope**  
`BE + Web` · 1.5 MD · dep: 4.8.11  
Principal, Vice Principal và Teacher đăng được, School Admin chỉ đọc, và chọn một trong hai phạm vi Nội bộ hoặc Toàn trường. Soạn bài chỉ có trên web (BR-27, mục 8.1).

**4.8.13 — Đính kèm ảnh cho bài đăng / Attach Post Images**  
`BE + Web` · 2 MD · dep: 4.8.12  
Tối đa 5 ảnh JPG hoặc PNG, mỗi ảnh ≤ 2 MB. Dùng chung cách lưu file với ảnh đại diện người dùng (BR-27).

**4.8.14 — Cập nhật bài đăng của mình / Update Own Post**  
`BE + Web` · 1 MD · dep: 4.8.12  
Người đăng sửa tiêu đề (tối đa 200 ký tự), nội dung (tối đa 5000 ký tự), phạm vi và ảnh của bài mình.

**4.8.15 — Ẩn và hiện lại bài / Hide and Unhide Post**  
`BE + Web` · 1 MD · dep: 4.8.12  
Trạng thái Đã đăng ↔ Đã ẩn, không có trạng thái nháp. Người đăng ẩn bài của mình; Chỉ Principal ẩn bài của người khác (kể cả bài cũ của School Admin), bắt buộc nhập lý do, lưu người ẩn, thời điểm, lý do; tác giả và nội dung giữ nguyên. Chỉ người đã ẩn bài mới hiện lại được bài đó. Ẩn bài giữ ảnh (BR-27).

**4.8.16 — Xóa bài và xóa file ảnh kèm theo / Delete Post and Its Images**  
`BE + Web` · 0.5 MD · dep: 4.8.15  
Người đăng xóa bài của mình; xóa bài thì xóa luôn file ảnh, khác với ẩn bài (BR-27).

**4.8.17 — Kiểm thử phạm vi bảng tin / News Feed Scope Tests**  
`QA` · 1 MD · dep: 4.8.11, 4.8.12  
Học sinh và phụ huynh không thấy bài Nội bộ; giáo viên đăng được không cần trách nhiệm; School Admin không đăng và không ẩn được bài; chỉ Principal ẩn được bài của người khác và phải nhập lý do, Vice Principal và Teacher chỉ ẩn bài của mình; bảng tin không tạo thông báo.

---

## 4.9 ADM — Administration & Oversight (Quản trị & Giám sát)

### ADM-01 Bảng điều khiển / Control Board

**4.9.1 — Tính chỉ số theo phạm vi / Compute Board Metrics**  
`BE` · 3 MD · dep: —  
Chỉ số so 4 tuần gần nhất với 4 tuần liền trước, kèm 8 giá trị theo tuần: chuyên cần (có mặt + muộn trên tổng lượt cần điểm danh của các tiết đã diễn ra; có mặt, muộn, vắng có phép, vắng không phép theo BR-18, dùng chung AttendanceRules với màn Điểm danh; cơ cấu điểm danh có thêm phần chưa điểm danh), tỷ lệ vắng không phép, tiết bị ảnh hưởng (tiết của giáo viên vắng đã dạy thay, đã hủy hoặc còn Chờ xử lý, cộng tiết đã hủy, không tính tiết hủy vì ngày nghỉ), tỷ lệ nộp bài rèn luyện (bài đã hết hạn, theo tuần hết hạn). Cơ cấu điểm danh 4 tuần; học sinh vắng liên tiếp (vắng mọi tiết đã điểm danh trong ngày, từ 3 ngày học liên tiếp tính tới hôm qua), tiết chưa có người dạy, tiết chưa điểm danh; chuyên cần 4 tuần theo phân hiệu, khối, thứ; tiết bị ảnh hưởng theo tuần; bài đang mở, hết hạn trong 7 ngày, nộp dưới 50%; tỷ lệ nộp theo khối hoặc môn. Số liệu theo lớp, tổ, giáo viên được tính sẵn cho phân tích sâu (MSMS AI). Tuần ghi theo tuần của năm học. Lọc được theo phân hiệu và khối. Một tiết, đơn hay bài thuộc phân hiệu nào là theo PHÂN HIỆU CỦA LỚP liên quan; thầy cô theo phân hiệu chính (mục 5.1). Chỉ đọc, không lưu số liệu suy ra.

**4.9.2 — Tình hình toàn trường, phân hiệu, tổ và lớp / View Situation Boards**  
`BE + Web` · 5 MD · dep: 4.9.1  
Mỗi vai trò một màn tổng quan, cùng một khung: bốn thẻ số (việc tồn đọng hiện trên thẻ liên quan), nhóm Chuyên cần (Giảng dạy ở màn tổ) và nhóm Học tập; bài tập về nhà còn một thẻ; không có danh sách hay bảng so sánh chi tiết (mục 5.1). Biểu đồ theo tuần chỉ một đường (màn lớp thêm đường xám trung bình khối); so sánh nhiều nhóm dùng thanh ngang một màu. Principal và Vice Principal dùng chung một màn: thẻ chuyên cần (kèm vắng không phép), tiết bị ảnh hưởng, nhập điểm, bài tập về nhà; dải cuối năm (duyệt kết quả năm → xét hè → kết chuyển); đường chuyên cần, cơ cấu điểm danh, chuyên cần theo phân hiệu hoặc theo khối; sổ điểm nhập chậm và học sinh cần chú ý trong học kỳ, hết hạn nhập thì phân bố mức học tập, rèn luyện theo khối; Vice Principal thêm số học sinh chờ xếp lớp và tiết chờ xử lý. Chuyên cần chỉ tính tiết hôm nay khi đã điểm danh. Tổ trưởng: tiết bị ảnh hưởng theo tuần, tải dạy; nhập điểm của tổ theo giáo viên và tỷ lệ dưới 5,0 theo lớp từng môn (trong số em đã có điểm giữa kỳ), hết hạn nhập thì phân bố điểm trung bình môn. Chủ nhiệm: lớp so với khối, cơ cấu điểm danh; môn chưa đủ điểm, số em chưa xếp rèn luyện, em cần chú ý có tên, hết hạn nhập thì phân bố học lực, rèn luyện của lớp; dải việc hè khi chưa duyệt sau hè. Thiếu dữ liệu thì ẩn mức thay đổi hoặc đường xu hướng. Giáo viên không giữ trách nhiệm nào không có Bảng điều khiển; Trang chủ tách riêng, không hiển thị số liệu.

**4.9.3 — Hỏi đáp số liệu với MSMS AI / Ask MSMS AI About Figures**  
`BE + Web` · 4 MD · dep: 4.9.1, 4.9.2  
Principal, Vice Principal hỏi bằng câu tự do để báo cáo, so sánh, xếp hạng chuyên cần, giáo viên vắng và tải dạy, bài tập về nhà, điểm và xếp loại, học sinh (BR-29). Backend khai báo cho AI năm truy vấn chỉ đọc: **attendance** (tỷ lệ chuyên cần theo phân hiệu, khối, lớp, tuần, thứ, tiết, tính trên tổng lượt cần điểm danh của những ngày trước hôm nay cộng tiết hôm nay đã điểm danh, kèm số lượt chưa điểm danh, vắng có phép, vắng không phép; hoặc học sinh vắng nhiều, vắng không phép, vắng liền); **teaching** (giáo viên vắng và tiết bị ảnh hưởng theo tổ, giáo viên, tuần; hoặc tải dạy theo thời khóa biểu hiện hành, so với trung bình tổ); **homework** (bài tập về nhà theo phân hiệu, khối, lớp, môn, giáo viên giao bài, tuần, mức nhận thức, chủ đề, kèm số bài đã giao và đang mở); **grades** (tiến độ nhập điểm theo lớp, môn, giáo viên, tổ; điểm trung bình môn và số em dưới 5,0, tạm tính giữa học kỳ; số em theo mức học lực, rèn luyện sau hạn nhập điểm, cả năm thêm danh hiệu và lên lớp, ở lại khi năm đã duyệt); **students** (xếp hạng theo một tiêu chí, không có hạng tổng hợp; em cần chú ý kèm lý do; hồ sơ một em với thứ hạng trong lớp ở từng chỉ số) cùng một lệnh vẽ biểu đồ từ kết quả truy vấn. Mỗi truy vấn chặn phạm vi, lọc phân hiệu, khối, lớp, tổ, môn, giáo viên, học sinh; chọn năm học (năm cũ chỉ có số tổng hợp) và kỳ (hôm nay, tuần, 4 tuần, tháng, học kỳ, năm học, tự chọn; điểm theo học kỳ I, II, cả năm), so với kỳ trước. Danh mục năm học, phân hiệu, lớp, tổ, môn đi kèm lời nhắc hệ thống. Câu hỏi chưa rõ chỉ số, đối tượng, tiêu chí xếp hạng hay môn thì AI hỏi lại một câu ngắn thay vì đoán; truy vấn thiếu tham số bắt buộc trả lỗi nói rõ cần hỏi lại điều gì; thiếu kỳ thì dùng mặc định và kỳ đã dùng hiện ở nhãn phạm vi; số trống nói là chưa có số liệu, không viết thành 0; số tạm tính ghi rõ tạm tính; mỗi câu hỏi số liệu gọi lại truy vấn, không dùng số của lượt trước. Người chỉ đi ra dưới dạng mã HS#, GV#; tên hoặc mã thật trong câu hỏi đổi thành mã trước khi gửi, mã trong câu trả lời đổi lại thành tên. Vòng gọi truy vấn tối đa 4, vòng cuối buộc AI trả lời; mỗi tài khoản tối đa 6 câu một phút; model chat cấu hình riêng (Ai:ChatModel). Web: bấm avatar trên màn Tình hình thì màn chat chiếm vùng nội dung, câu trả lời dùng hết bề ngang cột chat, theo bố cục cố định (nhãn phạm vi và kỳ do Backend ghi từ đúng các truy vấn đã chạy, không do AI viết, nên người đọc luôn thấy điều đã được hỏi; câu hỏi lại không có nhãn này; câu kết luận, thẻ số chính, bảng xếp hạng đánh số, khung gợi ý) kèm biểu đồ thanh hoặc đường (không vẽ khi chỉ một dòng hay mọi dòng cùng số), không có dòng liệt kê truy vấn đã dùng; gõ @ để chọn học sinh, giáo viên trong phạm vi, tên đã chọn hiện thành nhãn xanh dương ngay trong ô nhập và trong câu đã gửi; hội thoại chỉ nằm trong tab, gửi kèm 20 lượt gần nhất.

**4.9.4 — Thống kê hệ thống / System Statistics**  
`BE + Web` · 2 MD · dep: —  
School Admin xem quy mô trường, tài khoản theo loại, dữ liệu cần bổ sung (cán bộ chưa có tài khoản, học sinh đang học chưa có tài khoản, phụ huynh của học sinh đang học chưa có tài khoản, giáo viên chưa thuộc tổ chuyên môn; chỉ hiện mục lớn hơn 0 và mỗi dòng mở màn hình sửa; không có mục về trách nhiệm vì School Admin không gán trách nhiệm), hoạt động nhật ký 7 ngày gần nhất và tiến độ phát hành thời khóa biểu theo phân hiệu.

**4.9.5 — Trang chủ / Home**  
`Web + Mobile` · 2 MD · dep: 4.2.15, 4.2.17, 4.2.21, 4.2.42, 4.4.15  
Màn đầu tiên của mọi loại tài khoản. Trên web cùng một nội dung cho mọi loại; chỉ chào và hiện thông tin chung, không có số liệu thống kê, lối tắt hay bảng tin (mục 5.1). Lời chào theo buổi kèm logo trường và đồng hồ của ngày; **Hôm nay**: khung giờ tiết của trường, đánh dấu tiết đang diễn ra theo giờ thực, giáo viên thấy thêm lớp và môn mình dạy ở từng tiết, ngày nghỉ cấp trường hoặc Chủ nhật thì báo trường nghỉ; **Năm học**: học kỳ hiện tại và tuần thứ mấy; **Ngày nghỉ sắp tới**: ba ngày gần nhất, ngày đầu có đếm ngược và lịch tháng. Trên mobile Trang chủ là điểm vào các việc trong ngày nên khác theo loại tài khoản (Design_Mobile §4): Teacher có tiết sắp tới kèm nút Điểm danh, bốn ô số (tiết hôm nay, chưa điểm danh, đơn nghỉ chờ duyệt hoặc tiết tuần này, tin nhắn chưa đọc), lối vào Chuyên cần lớp và Học sinh lớp khi chủ nhiệm, và các tiết hôm nay; Pupil có tiết đang hoặc sắp học và bốn ô bài chưa nộp, sắp hết hạn, điểm mới, chuyên cần tuần; Parent có bộ chọn con, báo cáo tuần này và bốn ô xin nghỉ, đơn đang chờ, điểm mới, nhắn giáo viên. Các con số chỉ là việc cần làm của chính người dùng, không phải số liệu của Bảng điều khiển. Dùng lại dữ liệu đã có của SCH, lịch, điểm danh, bài tập, đơn nghỉ và hộp thư, không có API riêng.

**4.9.6 — Kiểm thử phạm vi Bảng điều khiển / Board Scope Tests**  
`QA` · 1.5 MD · dep: 4.9.2, 4.9.3  
Vice Principal không xem được số liệu phân hiệu khác (gọi kèm phân hiệu khác bị từ chối) và không có mục lớp chưa có chủ nhiệm; chủ nhiệm chỉ thấy lớp mình, tổ trưởng chỉ thấy tổ mình, người không giữ trách nhiệm bị từ chối; vắng có phép không tính vào vắng không phép; vắng liên tiếp đứt khi có một ngày có mặt; tỷ lệ nộp chỉ tính bài đã hết hạn; tiết bị ảnh hưởng gồm dạy thay, hủy và Chờ xử lý, không gồm tiết hủy vì ngày nghỉ; màn tổ tính tỷ lệ nộp kỳ trước trên đủ 4 tuần. MSMS AI (dùng AI giả): truy vấn phân hiệu khác của Vice Principal bị từ chối; kết quả truy vấn chỉ có mã, không có tên hay mã thật; tên trong câu hỏi và lịch sử đổi thành mã trước khi gửi; mã ngoài phạm vi không đổi thành tên; vòng gọi dừng ở giới hạn; xếp hạng bỏ em dưới 3 bài; xếp hạng không nói tiêu chí và điểm trung bình môn không nói môn trả lỗi để hỏi lại; tiết hôm nay chưa điểm danh không tính vào chuyên cần; mức học lực trước hạn nhập điểm báo chưa có; điểm giữa học kỳ ghi tạm tính; năm học cũ đọc đúng năm đó và kết quả đã duyệt; em dưới 5,0 có trong danh sách cần chú ý kèm môn, em chưa có điểm giữa kỳ thì chưa xét; tải dạy không so với trung bình tổ khi tổ dưới 3 người; tình hình một em chuyển lớp giữa kỳ vẫn tính phần ở lớp cũ; danh sách vắng không có em đã rời lớp; số tiết chờ người dạy theo đúng giáo viên được hỏi; kỳ chưa tới báo chưa có số liệu; bài tập theo giáo viên tính theo người giao, đếm cả bài chưa tới hạn; biểu đồ lấy đúng số của truy vấn, không vẽ khi mọi dòng cùng số; AI lỗi trả thông báo đọc được; Teacher bị từ chối.

### ADM-02 Audit Log (Nhật ký kiểm toán)

**4.9.7 — Ghi nhật ký cho năm nhóm sự kiện / Record Audit Entry**  
`BE` · 2 MD · dep: 4.1.12, 4.3.28, 4.4.11, 4.5.7  
Đúng năm nhóm: tài khoản (tạo đơn lẻ và hàng loạt, khóa, mở, đổi loại tài khoản, School Admin reset mật khẩu — không ghi mật khẩu); phát hành thời khóa biểu (phiên bản, số tiết xóa và tạo); điều chỉnh lịch (đổi giáo viên, hủy, tiết bù, khai báo, xóa khai báo, xử lý giáo viên vắng và hủy tiết do khai ngày nghỉ); trách nhiệm (gán, thay người, kết thúc, hủy lịch hẹn kèm loại, đối tượng, người đảm nhiệm và ngày hiệu lực); điểm danh (chỉ khi School Admin nhập bù hoặc sửa, kèm giá trị trước và sau). Nhóm, hành động, tên trường nội dung và giá trị đều ghi bằng tiếng Việt. Thao tác hàng loạt ghi MỘT bản ghi kèm danh sách ID (BR-28).

**4.9.8 — Tra cứu nhật ký kiểm toán / Browse Audit Log**  
`BE + Web` · 1.5 MD · dep: 4.9.7  
School Admin xem nhật ký theo thứ tự thời gian.

**4.9.9 — Lọc nhật ký theo nhóm, người và thời gian / Filter Audit Log**  
`BE + Web` · 1 MD · dep: 4.9.8  
Lọc theo năm nhóm sự kiện, người thực hiện và khoảng thời gian (BR-28).

**4.9.10 — Xem chi tiết một bản ghi nhật ký / View Audit Entry Detail**  
`BE + Web` · 1 MD · dep: 4.9.8  
Xem nội dung đầy đủ của một bản ghi, gồm danh sách ID của thao tác hàng loạt.

**4.9.11 — Kiểm thử tính chỉ ghi thêm / Append-only Tests**  
`QA` · 1 MD · dep: 4.9.7  
Không có API sửa hay xóa nhật ký; quyền CSDL chặn UPDATE và DELETE; việc ngoài năm nhóm (đăng nhập, nộp bài, điểm danh của giáo viên, kết chuyển) không vào nhật ký.

---

**Tổng:** 242 task · 349.5 MD

---

## 4.10 GRD — Grades & Year Results (Điểm & đánh giá)

### GRD-01 Gradebook (Sổ điểm)

**4.10.1 — Cấu hình cách đánh giá của môn / Configure Subject Assessment**  
`BE + Web` · 1 MD · dep: 4.2.9  
School Admin đặt môn chấm điểm hoặc chỉ nhận xét và số cột điểm thường xuyên (2 đến 4, mặc định 4) trên màn Môn học (BR-30).

**4.10.2 — Đặt thời hạn nhập điểm của học kỳ / Set Grade Entry Window**  
`BE + Web` · 1 MD · dep: 4.2.15  
Màn Thời hạn nhập điểm (menu Điểm & đánh giá): Principal đặt, Vice Principal chỉ xem; School Admin và nhân viên hành chính không có quyền điểm. Mỗi học kỳ một thẻ: khoảng được nhập điểm, trạng thái (Đang mở · còn N ngày / Chưa tới hạn / Đã hết hạn / Khóa hẳn), dải thời gian gồm học kỳ, khoảng nhập điểm và mốc hôm nay; nút Đổi hạn sửa ngay trên thẻ, nút Về theo ngày học kỳ khi đã đặt riêng. Chưa đặt thì theo ngày đầu và cuối học kỳ; bắt đầu không trước ngày đầu học kỳ, kết thúc muộn nhất 30 ngày sau ngày cuối (BR-31). Hạn này khóa cả sổ điểm và rèn luyện của học kỳ.

**4.10.3 — Nhập điểm trên sổ điểm / Enter Scores in Gradebook**  
`BE + Web` · 3 MD · dep: 4.10.1, 4.10.2  
Sổ điểm (lớp, môn, học kỳ) dạng lưới: chỉ giáo viên đang dạy (theo thời khóa biểu đã phát hành) nhập đủ thường xuyên, giữa kỳ, cuối kỳ (môn nhận xét: Đạt / Chưa đạt); điểm 0–10 một chữ số thập phân; tính ĐTBmhk và ĐTBmcn theo công thức chung (BR-30). Principal, Vice Principal (phân hiệu mình) và chủ nhiệm (mọi môn của lớp mình) chỉ xem. Mở thẳng một sổ qua liên kết từ màn Kết quả học tập.

**4.10.4 — Khóa sổ và mở lại sổ điểm / Lock and Reopen Gradebook**  
`BE + Web` · 2 MD · dep: 4.10.3  
Ngoài thời hạn hoặc khi năm học đã duyệt kết quả thì sổ tự khóa, chỉ xem; không có bước chốt tay. Principal mở lại một (lớp, môn, học kỳ) tới một ngày, tối đa 30 ngày, kèm lý do, ghi Audit: trên màn Thời hạn nhập điểm (chọn học kỳ, lớp theo khối, môn có trong thời khóa biểu đã phát hành, ngày tự khóa với lối tắt 3 / 7 / 14 / 30 ngày) hoặc ngay trên sổ điểm. Màn Thời hạn nhập điểm liệt kê sổ đang mở (lớp, môn, học kỳ, mở đến, lý do, người mở) và cho đóng sớm; Vice Principal chỉ thấy sổ của phân hiệu mình (BR-31).

### GRD-02 Conduct and Academic Results (Rèn luyện và Kết quả học tập)

**4.10.5 — Rèn luyện / Conduct**  
`BE + Web` · 2 MD · dep: 4.10.2  
Màn Rèn luyện: chủ nhiệm xếp mức Tốt / Khá / Đạt / Chưa đạt (nút bấm một chạm) và nhận xét cho học kỳ I, học kỳ II, cả năm (cả năm hiện kèm mức hai học kỳ để đối chiếu); điền nhanh cho em chưa xếp (Tốt, hoặc cả năm lấy theo học kỳ II). Mở theo thời hạn nhập của học kỳ (cả năm theo học kỳ II), khóa hẳn khi năm học đã duyệt. Principal, Vice Principal (phân hiệu mình) xem (BR-32).

**4.10.6 — Kết quả học tập / Academic Results**  
`BE + Web` · 2 MD · dep: 4.10.3, 4.10.5  
Màn Kết quả học tập: chọn học kỳ I, II hoặc cả năm và lớp; mỗi học sinh một dòng gồm điểm trung bình hoặc Đ/CĐ từng môn, mức học tập, rèn luyện, số ngày nghỉ, danh hiệu (cả năm); thanh phân bố mức học tập của lớp ở trên. Chỉ xem, tính thẳng từ sổ điểm và rèn luyện; bấm tên môn để mở sổ điểm môn đó; xuất Excel mỗi lớp một sheet. Principal toàn trường, Vice Principal phân hiệu mình, chủ nhiệm lớp mình (BR-32).

### GRD-03 Year-End Review (Xét duyệt cuối năm)

**4.10.7 — Duyệt kết quả năm học / Approve Year Results**  
`BE + Web` · 3 MD · dep: 4.10.6  
Màn Xét duyệt cuối năm: trước khi duyệt hiện kết quả dự kiến của từng học sinh và các ô đếm Lên lớp / Kiểm tra lại / Rèn luyện hè / Ở lại lớp / Chưa đủ dữ liệu (bấm ô để lọc danh sách); lọc thêm theo phân hiệu (chỉ hiện khi danh sách có từ hai phân hiệu, tức Principal), khối, lớp và tìm học sinh. Principal duyệt khi mọi học sinh đủ điểm và rèn luyện cả năm: chụp mức học tập, rèn luyện, số ngày nghỉ, danh hiệu Xuất sắc hoặc Giỏi và quyết định lên lớp, ở lại, kiểm tra lại, rèn luyện hè vào kết quả năm học; nghỉ quá 45 ngày thì ở lại lớp; sổ điểm và rèn luyện khóa hẳn. Hủy duyệt chỉ khi chưa duyệt sau hè và chưa kết chuyển (BR-33).

**4.10.8 — Xét sau hè / Summer Review**  
`BE + Web` · 2 MD · dep: 4.10.7  
Giáo viên đã dạy môn của lớp trong năm (theo thời khóa biểu đã phát hành của học kỳ cuối có xếp môn) nhập điểm kiểm tra lại môn mình, chủ nhiệm đánh giá rèn luyện hè, Principal nhập thay được cả hai rồi duyệt sau hè, chỉ khi đã nhập đủ cho mọi em xét hè; điểm kiểm tra lại thay kết quả cả năm của môn, ai vẫn chưa đạt thì ở lại lớp. Kết quả đã duyệt hiện ở hồ sơ học sinh (người có quyền điểm) và là đầu vào của kết chuyển; nhân viên hành chính kết chuyển chỉ thấy lên lớp / ở lại / hoàn thành chương trình (BR-33, BR-34).

### GRD-04 Gradebook Excel (Excel của sổ điểm)

**4.10.9 — Tải và nhập file Excel của sổ / Gradebook Excel**  
`BE + Web` · 2.5 MD · dep: 4.10.3  
Mỗi sổ một file: Tải file mẫu điền sẵn học sinh, các cột của sổ và điểm đã có (ô được nhập nền trắng, ô khóa nền xám, ĐTB học kỳ tự tính trong file); người chỉ xem dùng cùng file làm bản xuất. Nhập từ Excel (chỉ giáo viên dạy sổ, khi sổ đang mở): kiểm toàn file (đúng sổ, đủ cột, mã học sinh thuộc lớp, không trùng, điểm 0–10 một chữ số thập phân hoặc Đ/CĐ), có lỗi thì không nhận gì và trả bảng lỗi theo dòng; hợp lệ thì các ô có giá trị khác sổ điền vào sổ, tô màu để giáo viên soát rồi bấm Lưu. Ô trống luôn bỏ qua nên nhập từng cột được, dùng lại file cũ không xóa điểm (BR-11, BR-30).

**4.10.10 — Kiểm thử sổ điểm và kết quả năm học / Grading Tests**  
`QA` · 3 MD · dep: 4.10.4, 4.10.8, 4.10.9  
Công thức ĐTBmhk, ĐTBmcn, mức học tập, danh hiệu, quyết định cuối năm và sau hè; khóa sổ theo hạn, mở lại, kết quả dự kiến, duyệt và hủy duyệt; phân quyền từng điểm cuối (School Admin, nhân viên hành chính bị từ chối); file Excel của sổ đọc lại một bước.

### GRD-05 Pupil Results (Kết quả học tập của em)

**4.10.11 — Học sinh, phụ huynh xem kết quả học tập / Pupil and Parent Results**  
`BE + Web` · 2 MD · dep: 4.10.6, 4.10.8  
Màn Kết quả học tập (mục menu cấp 1 của học sinh và phụ huynh): phụ huynh có từ hai con thì chọn con; chọn năm học khi em học nhiều năm; Học kỳ I · Học kỳ II · Cả năm. Đầu phiếu là con dấu Học tập, Rèn luyện và số ngày nghỉ, lời nhận xét của chủ nhiệm, rồi bảng điểm từng môn (thường xuyên, giữa kỳ, cuối kỳ, trung bình môn); cả năm là trung bình hai học kỳ, cả năm, điểm kiểm tra lại, kèm danh hiệu và quyết định. Điểm hiện ngay; mức và nhận xét học kỳ hiện khi học kỳ đã khóa; kết quả năm hiện sau khi Principal duyệt (BR-35). Kiểm thử: học sinh chỉ xem của mình, phụ huynh chỉ con đã liên kết, giáo viên bị từ chối; mức ẩn khi học kỳ còn mở, hiện khi hết hạn; kết quả năm và kiểm tra lại sau duyệt.

**4.10.12 — Thông báo của luồng điểm / Grading Notifications**  
`BE + Web + Mobile` · 1.5 MD · dep: 4.8.1, 4.10.7, 4.10.11  
Năm loại thông báo (BR-26). Gắn với bước duyệt, lưu cùng transaction: duyệt kết quả năm báo từng học sinh và phụ huynh kết quả của em, báo giáo viên đã dạy môn có em phải kiểm tra lại (môn, lớp, số em); duyệt sau hè báo kết quả cuối cùng cho em xét hè và phụ huynh. Theo lịch, tác vụ nền quét mỗi giờ: còn 3 ngày tới hạn nhập điểm thì nhắc giáo viên dạy sổ còn thiếu điểm và chủ nhiệm lớp còn em chưa xếp rèn luyện; học kỳ vừa hết hạn (trong 14 ngày) thì báo học sinh và phụ huynh đã có kết quả học kỳ; mỗi người một lần cho mỗi học kỳ. Mở thông báo: học sinh, phụ huynh tới Kết quả học tập; giáo viên tới Sổ điểm, Rèn luyện hoặc Xét duyệt cuối năm. Mobile hiện nhãn và biểu tượng; chưa có màn điểm nên báo xem trên web. Kiểm thử: đúng người nhận, nội dung kết quả, không gửi trùng khi quét lại, đường mở.
