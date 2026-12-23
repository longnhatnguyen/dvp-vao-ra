# DVP Vào Ra

App desktop ghi khách và xe ra vào cổng, thay sổ giấy.

- Windows, WPF trên .NET Framework 4.7.2.
- Dữ liệu lưu SQLite, chuẩn bị sẵn để đồng bộ lên SQL Server.

## Build và đóng gói

```powershell
dotnet test tests/DvpGate.Tests
powershell -ExecutionPolicy Bypass -File scripts/dong-goi.ps1
```

Giao `artifacts/DvpVaoRa.zip`, giải nén trên máy ở cổng rồi chạy `CaiDat.cmd`.

Bản HTML dùng thử: `mockup/vao-ra.html`. Kế hoạch: `plans/`.

Không đưa dữ liệu thật (ảnh sổ, file `.db`, file xuất) lên repo.
