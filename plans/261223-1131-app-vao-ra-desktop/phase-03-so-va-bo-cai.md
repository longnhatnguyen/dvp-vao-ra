# Phase 3: Sổ, cài đặt và bộ cài

## Bối cảnh
Đủ để bỏ sổ giấy: tra lại được, sửa sai được, không mất dữ liệu, cài được trên máy ở bốt.

## Màn hình
| Màn | Nội dung |
|---|---|
| Sổ | Lọc ngày, ca (7h đến 19h, 19h đến 7h), tìm kiếm. Cột theo sổ giấy. Xuất Excel |
| Sửa lượt | Sửa hoặc xoá, bắt buộc ghi lý do, xem lịch sử sửa |
| Cài đặt | Tên cổng, danh sách bảo vệ, mục đích, số giờ cảnh báo, thư mục sao lưu thứ hai |

## Sao lưu
- Mỗi ngày một bản trong `C:\ProgramData\DvpGate\backup\`, giữ 30 bản. Sao lưu cả trước khi nâng cấp bảng.
- Cho chọn thêm thư mục thứ hai (USB, ổ mạng), vì bản sao cùng ổ đĩa không cứu được khi hỏng ổ.

## Bộ cài (`Setup.exe`, Inno Setup)
| Việc | Chi tiết |
|---|---|
| Kiểm tra .NET | Đọc registry `NDP\v4\Full\Release`, từ 461808 trở lên là đủ |
| Thiếu | Chạy bộ cài web .NET Framework 4.8 của Microsoft đi kèm, máy cần mạng |
| Quyền thư mục dữ liệu | Cấp quyền ghi cho mọi người dùng Windows, nếu không tài khoản khác chỉ đọc được |
| Lối tắt | Biểu tượng ngoài màn hình, tuỳ chọn mở cùng Windows |
| Gỡ cài | Giữ lại dữ liệu |

## Các bước
1. Màn Sổ và xuất Excel (SĐT là chữ, giữ số 0 đầu).
2. Sửa, xoá mềm, lịch sử sửa.
3. Cài đặt và sao lưu.
4. Cài Inno Setup trên máy phát triển (xin phép trước), viết script.
5. Thử trên máy sạch và máy ở bốt, gồm mất mạng giữa lúc tải .NET.
6. Viết hướng dẫn một trang cho các bác.

## Gói
Thêm `MiniExcel`. Công cụ: Inno Setup (máy này chưa có).

## Xong khi
- Cài trên máy ở bốt, đăng nhập Windows bằng tài khoản khác vẫn ghi được.
- Khôi phục được dữ liệu từ bản sao lưu.
- Chạy song song với sổ giấy vài ngày, số lượt hai bên khớp.
