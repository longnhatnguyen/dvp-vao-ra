# Phase 2: Dữ liệu và luật vào ra

## Bối cảnh
Thay dữ liệu giả bằng SQLite tại `C:\ProgramData\DvpGate\`. Cấu trúc phải đồng bộ được lên SQL Server mà không đổi khoá.

## Bảng
| Bảng | Cột |
|---|---|
| `Visits` | `Id`, `Type` (Person/Group), `FullName`, `NameSearch`, `Phone`, `Company`, `Plates`, `PlateSearch`, `HeadCount`, `MemberNote`, `PurposeCode`, `Note`, `CardNo`, `ContainerNo`, `CargoCount`, `TimeInUtc`, `TimeOutUtc`, `GuardIn`, `GuardOut` |
| `VisitEdits` | `Id`, `VisitId`, `EditedBy`, `EditedAtUtc`, `Reason`, `Changes` |
| `Purposes` | `Code`, `Name`, `SortOrder`, `Active` |
| `Guards` | `Id`, `Name`, `Active` |
| `Settings` | mã máy, tên cổng, số giờ cảnh báo ở lâu |

Cột đồng bộ ở `Visits`, `VisitEdits`, `Guards`, `Purposes`: `MachineId`, `UpdatedAtUtc`, `IsDeleted`, `Rev`, `SyncedRev`.

## Luật
| Luật | Chi tiết |
|---|---|
| Bắt buộc | Mục đích, và ít nhất một trong họ tên hoặc biển số (sổ có dòng chỉ ghi biển số) |
| Đoàn | Số người từ 1 trở lên, gồm cả trưởng đoàn |
| Giờ | Có ít nhất giờ vào hoặc giờ ra. Giờ ra không trước giờ vào. Lưu UTC |
| Đang trong cảng | Có giờ vào, chưa có giờ ra, chưa xoá |
| Cho ra | Lượt đã ra thì bấm lại không đổi giờ |
| Ra không có lượt vào | Cho ghi, để trống giờ vào |
| Trùng biển số | Biển đang trong cảng thì cảnh báo, vẫn cho lưu |
| Ở lâu | Quá số giờ cài đặt (mặc định 12) thì tô nổi |
| Vào lại | Chép thông tin lượt cũ, giờ vào mới, cộng số chuyến theo biển số trong ca |
| Khách quen | Gõ SĐT hoặc biển số thì gợi ý, chọn là tự điền |

Tìm không dấu: `NameSearch` là tên viết thường, bỏ dấu, `đ` thành `d`. `PlateSearch` bỏ khoảng trắng, chấm, gạch, hai chấm và viết hoa.

## Đồng bộ (chỉ chuẩn bị)
- `Id` là GUID sinh tại máy. Trên SQL Server sau này đặt khoá chính dạng nonclustered.
- Mỗi lần sửa tăng `Rev`. `Rev > SyncedRev` là chưa đồng bộ.
- Không xoá cứng.

## Các bước
1. Script tạo bảng đánh số, nâng cấp theo `PRAGMA user_version`. Bật WAL.
2. Kho dữ liệu bằng Dapper, sau một interface.
3. Luật trong `Core`, viết test trước.
4. Nối ba màn vào dữ liệu thật.

## Gói
Thêm `Dapper`.

## Xong khi
- Test cho từng luật ở bảng trên, chạy xanh, build 0 warning.
- Test kho dữ liệu chạy trên file SQLite tạm.
- Tắt app giữa chừng, mở lại không mất lượt đã lưu.
