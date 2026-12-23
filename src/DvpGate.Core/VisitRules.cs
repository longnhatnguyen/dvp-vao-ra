using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DvpGate.Core
{
    /// <summary>Lỗi của một ô. Field là tên thuộc tính của Visit để màn hình tô đúng ô.</summary>
    public sealed class FieldError
    {
        public FieldError(string field, string message)
        {
            Field = field;
            Message = message;
        }

        public string Field { get; }
        public string Message { get; }
    }

    public static class VisitRules
    {
        public const int MaxHeads = 999;

        /// <summary>
        /// Kiểm tra một lượt. Sửa lượt cũ (old khác null) thì chỉ bắt lỗi định dạng ở ô vừa đổi,
        /// để dữ liệu đã lưu từ trước không chặn việc cho ra hay ghi chú.
        /// </summary>
        public static List<FieldError> Check(Visit v, Visit? old = null)
        {
            var errors = new List<FieldError>();
            void Add(string field, string? message)
            {
                if (message != null) errors.Add(new FieldError(field, message));
            }

            if (Rules.Clean(v.FullName).Length == 0 && Rules.PlateList(v.Plates).Count == 0)
                Add(nameof(Visit.FullName), "Cần họ tên hoặc biển số xe.");
            if (Rules.Clean(v.Purpose).Length == 0) Add(nameof(Visit.Purpose), "Chọn mục đích ra vào.");
            if (v.Type == VisitType.Group && (v.HeadCount < 1 || v.HeadCount > MaxHeads))
                Add(nameof(Visit.HeadCount), $"Số người trong đoàn từ 1 đến {MaxHeads}.");
            if (v.TimeInUtc == null && v.TimeOutUtc == null) Add(nameof(Visit.TimeInUtc), "Cần giờ vào hoặc giờ ra.");
            // So theo phút: giờ vào giữ cả giây, giờ ra chọn tay thì không.
            if (v.TimeOutUtc < v.TimeInUtc?.AddSeconds(-v.TimeInUtc.Value.Second).AddMilliseconds(-v.TimeInUtc.Value.Millisecond)) Add(nameof(Visit.TimeOutUtc), "Giờ ra không được trước giờ vào.");

            if (Changed(old?.FullName, v.FullName)) Add(nameof(Visit.FullName), Name(v.FullName));
            if (Changed(old?.Phone, v.Phone)) Add(nameof(Visit.Phone), Phone(v.Phone));
            if (Changed(old?.IdNo, v.IdNo)) Add(nameof(Visit.IdNo), IdNo(v.IdNo));
            if (Changed(old?.Plates, v.Plates)) Add(nameof(Visit.Plates), Plates(v.Plates));
            return errors;
        }

        private static bool Changed(string? before, string now) =>
            before == null || !string.Equals(Rules.Clean(before), Rules.Clean(now), StringComparison.OrdinalIgnoreCase);

        private static IEnumerable<string> Parts(string? value, params char[] separators) =>
            (value ?? "").Split(separators).Select(Rules.Clean).Where(x => x.Length > 0);

        public static string? Name(string? value)
        {
            var name = Rules.Clean(value);
            // \p{M}: dấu tiếng Việt khi bộ gõ để dạng tổ hợp.
            return name.Length == 0 || Regex.IsMatch(name, @"^[\p{L}\p{M} .'’\-(),/]+$")
                ? null : "Họ tên chỉ gồm chữ cái, không có số hay ký hiệu.";
        }

        public static string? Phone(string? value) =>
            Parts(value, ',', ';', '/').All(p =>
            {
                if (!Regex.IsMatch(p, @"^\(?\+?[0-9 .\-()]+$")) return false;
                var digits = Rules.Digits(p);
                var domestic = digits.StartsWith("0", StringComparison.Ordinal) && !digits.StartsWith("00", StringComparison.Ordinal);
                return digits.Length >= (domestic ? 10 : 8) && digits.Length <= (domestic ? 11 : 15);
            })
                ? null : "Số điện thoại chưa đúng (trong nước 10-11 số). Nhiều số thì cách nhau dấu phẩy.";

        /// <summary>Biển số: chữ không dấu (riêng Đ được dùng) và số, có ít nhất một chữ số.</summary>
        /// <summary>CMND 9 số, CCCD 12 số, hoặc hộ chiếu (chữ và số).</summary>
        public static string? IdNo(string? value)
        {
            var id = Rules.Clean(value).Replace(" ", "").ToUpperInvariant();
            return id.Length == 0 || Regex.IsMatch(id, "^[A-Z0-9]{6,15}$") && id.Any(char.IsDigit)
                ? null : "Số CMND / CCCD chưa đúng (6-15 chữ số hoặc số hộ chiếu).";
        }

        public static string? Plates(string? value) =>
            Parts(value, ',', ';', '/', '+', '(', ')').All(p =>
            {
                var plate = Regex.Replace(p.ToUpperInvariant(), @"[ .\-]", "");
                return Regex.IsMatch(plate, "^[A-ZĐ0-9]{4,12}$") && plate.Any(char.IsDigit);
            })
                ? null : "Biển số chưa đúng, ví dụ 15H-123.45. Nhiều xe cách nhau dấu phẩy; kiểm tra bộ gõ tiếng Việt.";
    }
}
