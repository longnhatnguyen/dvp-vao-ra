---
title: App desktop vào ra cổng, Cảng Đình Vũ
status: built
---

## Mục tiêu
Thay sổ giấy ghi khách ra vào ở cổng. Ghi không chậm hơn viết tay, biết ngay ai đang trong cảng.

## Đã chốt (23/12/2026)
- App desktop Windows, độc lập. Phong cách tham khảo DVP ONE (logo, màu).
- WPF trên .NET Framework 4.7.2, nhẹ, chạy được máy đời thấp.
- Một file `.exe` bấm là chạy. `Setup.exe` tự tải .NET nếu máy thiếu. Các giới hạn về bản Windows đã chấp nhận.
- SQLite trước, thiết kế sẵn để đồng bộ lên SQL Server sau.
- Vào theo cá nhân hoặc đoàn (chỉ lấy trưởng đoàn, thành viên khác ghi chú). Mục đích: droplist mock + ghi chú.

## Phương án đã xét
| Chọn | Bỏ | Lý do |
|---|---|---|
| Desktop độc lập | Web, hoặc ghép vào hệ thống sẵn có | Yêu cầu của người dùng |
| .NET Framework 4.7.2 | .NET 6 đến 10 | Có sẵn trên Windows, không phải đóng kèm runtime. .NET 6 đến 9 đã hết hỗ trợ |
| WPF | WinForms | Dễ làm giao diện theo mẫu. WinForms là phương án lùi nếu máy ì |
| Dapper | EF Core | Bản EF Core còn hỗ trợ không chạy trên .NET Framework |
| Một dòng một lượt | Một dòng mỗi lần vào hoặc ra | Khớp sổ giấy, tìm người đang trong cảng đơn giản |

## Các phase
| Phase | Việc | Xong khi | Trạng thái |
|---|---|---|---|
| 0 | [Bản HTML dùng thử](../../mockup/vao-ra.html), dữ liệu giả | Người dùng chốt giao diện, rồi mới làm app | Chờ góp ý |
| [1](phase-01-khung-app.md) | Khung app, màn cổng, form vào, dữ liệu giả, thử đóng gói một file | Một bác bảo vệ dùng thử trên máy ở bốt | Chờ duyệt |
| [2](phase-02-du-lieu.md) | SQLite, luật vào ra, khách quen, "Vào lại", test | Build 0 warning, test xanh, tắt mở lại còn dữ liệu | Chưa |
| [3](phase-03-so-va-bo-cai.md) | Màn Sổ, sửa, xuất Excel, cài đặt, sao lưu, `Setup.exe` | Cài và chạy được trên máy ở bốt | Chưa |
| Sau | Đồng bộ SQL Server, đăng ký trước, quét CCCD, thống kê | Cần kế hoạch riêng | |

Hết mỗi phase có một lượt review độc lập, rồi mới sang phase sau.

## Chỉnh sau góp ý (23/12, thay các phase nếu mâu thuẫn)
- Đã dựng app (23/12). Lệch kế hoạch: build x86; không dùng CommunityToolkit, Dapper, MiniExcel, Costura, Inno Setup; thêm ghim `System.Memory`.
- Giao cả thư mục, tạo lối tắt ngoài màn hình. Bỏ `Costura.Fody`, bỏ nhúng một file và Inno Setup.
- `6xe+6+6` là ghi chú tự do, app không tính toán. Bỏ trường "số xe chở" và đếm chuyến.
- Không cần khảo sát máy ở bốt trước khi làm.
- Góc dưới phải danh sách có hình cẩu và tàu mờ (`ket-luan.svg` của DVP ONE). WPF không đọc SVG, khi làm app phải xuất sang PNG.
- Màn Sổ xuất cả Excel và PDF. PDF theo mẫu sổ giấy, A4 ngang, có cột ký nhận. Trong app dùng máy in "Microsoft Print to PDF" có sẵn của Windows 10/11, không thêm gói.

## Câu còn mở (đang dùng mặc định, sai thì báo)
| Câu hỏi | Mặc định | Ảnh hưởng |
|---|---|---|
| Cảng còn giữ giấy tờ, phát thẻ khách không? | Có ô "Số thẻ", không bắt buộc | Phase 1 |
| Danh sách mục đích và bảo vệ thật? | Dữ liệu giả, sửa được trong Cài đặt | Phase 3 |
| Máy ở bốt: Windows mấy, RAM, độ phân giải? | Windows 10, 1366×768 | Phase 1 |

## Nếu plan này sai, khả năng cao nhất ở đâu?
- **Nhập chậm hơn viết tay** (giờ cao điểm, xe nối đuôi): các bác quay lại dùng sổ. Vì vậy phase 1 phải đưa cho người dùng thật trước khi làm tiếp.
- **Nhúng SQLite vào một file `.exe`**: thư viện gốc của SQLite hay lỗi khi nhúng. Thử ngay ở phase 1; nếu không được thì giao một thư mục qua `Setup.exe`.
- **Có cổng thứ hai** mà vào cổng này, ra cổng kia: đồng bộ định kỳ không đủ, có thể phải ghi thẳng vào SQL Server.
