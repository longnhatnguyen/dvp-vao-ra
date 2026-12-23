# Đăng nhập, phân quyền, ca trực (đã làm)

## Mục tiêu
Thay hộp "Nhận ca" (gõ tên) bằng đăng nhập. Chỉ Admin vào được Cài đặt. Admin tạo tài khoản, đặt tên, cấu hình ca.

## Quyền
| Việc | Bảo vệ | Admin |
|---|---|---|
| Ghi vào/ra, xem sổ, in, xuất Excel | Có | Có |
| Sửa / xoá lượt (bắt lý do, có lịch sử) | Có (như hiện nay) | Có |
| Cài đặt: tài khoản, ca, tên cổng, mục đích, sao lưu | Không | Có |

## Đăng nhập
- Lần đầu chưa có tài khoản: bắt tạo tài khoản Admin. Không có mật khẩu mặc định.
- Chọn tên trong danh sách rồi gõ mật khẩu (không phải gõ tên đăng nhập).
- Mật khẩu từ 4 ký tự, cho phép toàn số. Sai nhiều lần thì phải chờ.
- Nút góc phải "bấm để đổi ca" thành "Đăng xuất". Tự đổi được mật khẩu của mình.
- Quên mật khẩu: Admin đặt lại cho bảo vệ. Admin quên: dùng mã khôi phục hiện một lần lúc tạo Admin.
- Không xoá tài khoản, chỉ khoá. Luôn còn ít nhất một Admin.
- Lượt cũ giữ nguyên tên người trực đã ghi.

## Ca trực
- Admin đặt danh sách ca: tên, giờ bắt đầu, giờ kết thúc (mặc định 07–19, 19–07). Các ca phải phủ kín 24 giờ, không chồng.
- Thay mọi chỗ đang ghi cứng 07/19: đầu trang, bộ lọc Sổ, "Ca trực từ… đến…", số liệu trong ca, bản in.
- KHÔNG gồm xếp lịch ai trực ngày nào.

## Các bước
| # | Việc | Xong khi |
|---|---|---|
| 1 | Bảng Users, băm mật khẩu (PBKDF2 có muối), tự sao lưu trước khi nâng cấp dữ liệu | Test: nâng cấp từ sổ cũ, đăng nhập đúng/sai, khoá, Admin cuối cùng |
| 2 | Màn tạo Admin, đăng nhập, đăng xuất; ẩn Cài đặt với bảo vệ | Chạy thử bằng dữ liệu tạm |
| 3 | Phần quản lý tài khoản trong Cài đặt | Tạo, đổi tên, đặt lại mật khẩu, khoá |
| 4 | Ca cấu hình được | Test ca qua đêm và 3 ca |
| 5 | Rà soát độc lập, build đè | 0 cảnh báo, test đạt |

Đánh đổi: thêm một bước gõ mật khẩu mỗi lần đổi ca, đổi lại biết chắc ai ghi và ai được sửa cấu hình.

## Giới hạn
Đăng nhập chỉ chặn thao tác trong app. File sổ ở C:\ProgramData\DvpGate không mã hoá: ai dùng được máy vẫn chép hoặc xoá được.

## Nếu plan này sai, khả năng cao nhất ở đâu?
"Ca kíp" có thể là xếp lịch trực theo người chứ không chỉ khung giờ. Và bảo vệ lớn tuổi có thể quên mật khẩu thường xuyên, khiến ca bị kẹt khi không có Admin ở cổng.

## Chốt khi duyệt (thay cho mục Đăng nhập ở trên)
- Tài khoản mặc định `admin` / `admin`. Không có quy tắc mật khẩu, không khoá khi sai nhiều lần.
- Quên mật khẩu admin: tạo file `reset-admin.txt` trong thư mục dữ liệu rồi mở lại app. Không dùng mã khôi phục.
- Ca trực chỉ gồm tên và giờ bắt đầu; mỗi ca kéo dài tới giờ bắt đầu ca kế.
