# Phase 1: Khung app và bản dùng thử

## Bối cảnh
Cần người dùng thật góp ý trước khi làm phần dữ liệu. Đây cũng là lúc thử hai rủi ro kỹ thuật: một file `.exe` và tốc độ trên máy cũ.

## Yêu cầu
- Chạy được ở độ phân giải 1366×768, dùng chuột và bàn phím.
- Chữ và nút to. Phông Segoe UI. Không đổ bóng, không hiệu ứng.
- Màu: sidebar `#221660`, thương hiệu `#2a1a6f`, nền `#f3f5f9`, viền `#e2e6ed`, chữ `#14161a`.
- Phím tắt: F2 khách cá nhân, F3 đoàn, Enter lưu, Esc huỷ.

## Cấu trúc
| Project | Nội dung |
|---|---|
| `src/DvpGate.App` (net472) | Giao diện WPF, MVVM |
| `src/DvpGate.Core` (netstandard2.0) | Mô hình, luật, truy cập dữ liệu |
| `tests/DvpGate.Tests` (net472) | xUnit |

## Màn hình
| Màn | Nội dung |
|---|---|
| Nhận ca | Chọn tên người trực |
| Cổng (màn chính) | Số đang trong cảng, ô tìm (tên, SĐT, biển số), danh sách, nút **Cho ra**, "Hoàn tác" sau khi bấm |
| Form vào | Chuyển Cá nhân / Đoàn. Họ tên (trưởng đoàn), SĐT, đơn vị, biển số, mục đích, ghi chú, số thẻ. Đoàn thêm số người và ghi chú thành viên. Mục phụ thu gọn: số container, số xe chở |

## Các bước
1. `git init`, `.gitignore`, solution ba project.
2. Thử đóng gói: `Costura.Fody` + `Microsoft.Data.Sqlite`, chép riêng file `.exe` sang thư mục trống, mở và ghi một dòng. Gói cả bản x86 và x64 cho máy 32-bit.
3. Dùng skill UI, rồi làm bộ màu và kiểu chữ chung.
4. Ba màn trên, chạy với dữ liệu giả (không lấy tên, SĐT từ ảnh sổ).
5. Chỉ cho mở một cửa sổ app tại một thời điểm.
6. Gửi file `.exe` cho một bác dùng thử trên máy ở bốt.

## Gói
`CommunityToolkit.Mvvm`, `Microsoft.Data.Sqlite`, `Costura.Fody`, `Fody`, `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`.

## Xong khi
- Build 0 warning.
- File `.exe` chạy một mình trong thư mục trống, ghi được SQLite.
- Ghi một lượt cá nhân và một đoàn, cho ra được.
- Có góp ý của người dùng: thiếu trường nào, chỗ nào chậm.
