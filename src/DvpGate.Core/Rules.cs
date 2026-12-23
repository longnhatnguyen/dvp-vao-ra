using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DvpGate.Core
{
    /// <summary>Giờ Việt Nam cố định UTC+7, không phụ thuộc múi giờ đặt trên máy.</summary>
    public static class VnTime
    {
        private static readonly TimeSpan Offset = TimeSpan.FromHours(7);

        public static DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc + Offset, DateTimeKind.Unspecified);

        public static DateTime ToUtc(DateTime local) => DateTime.SpecifyKind(local - Offset, DateTimeKind.Utc);

        /// <summary>Đọc "7:45", "07:45", "0745", "7h45".</summary>
        public static bool TryParseTime(string? text, out TimeSpan time)
        {
            time = default;
            var m = Regex.Match((text ?? "").Trim(), @"^(\d{1,2})\s*[:hH.]?\s*(\d{2})$");
            if (!m.Success) return false;
            var hour = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var minute = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
            if (hour > 23 || minute > 59) return false;
            time = new TimeSpan(hour, minute, 0);
            return true;
        }
    }

    public static class Rules
    {
        /// <summary>Bỏ khoảng trắng thừa ở một dòng.</summary>
        public static string Clean(string? value) => Regex.Replace((value ?? "").Trim(), @"\s+", " ");

        /// <summary>Như Clean nhưng giữ các dòng.</summary>
        public static string CleanLines(string? value) =>
            string.Join("\n", (value ?? "").Split('\n').Select(Clean).Where(x => x.Length > 0));

        /// <summary>Chữ thường, bỏ dấu tiếng Việt, để tìm kiếm.</summary>
        public static string Fold(string? value)
        {
            var result = new StringBuilder();
            foreach (var c in Clean(value).ToLowerInvariant().Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                result.Append(c == 'đ' ? 'd' : c);
            }
            return result.ToString();
        }

        public static string Digits(string? value) => new string((value ?? "").Where(char.IsDigit).ToArray());

        public static List<string> PlateList(string? plates) =>
            (plates ?? "").Split(new[] { ',', ';', '/', '+', '(', ')' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => new string(p.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant())
                .Where(p => p.Length > 0).ToList();

        public static bool Matches(Visit v, string? term)
        {
            var text = Fold(term);
            if (text.Length == 0) return true;
            if (Fold(v.FullName + " " + v.Company).Contains(text)) return true;
            var plate = string.Concat(PlateList(term));
            if (plate.Length > 0 && PlateList(v.Plates).Any(p => p.Contains(plate))) return true;
            var digits = Digits(term);
            return digits.Length >= 3 && Digits(v.Phone).Contains(digits);
        }

        public static bool IsOverstay(Visit v, DateTime nowUtc, int hours) =>
            v.IsInside && nowUtc - v.TimeInUtc!.Value > TimeSpan.FromHours(hours);

        /// <summary>Lượt có thuộc khoảng ngày và ca đang lọc không. Ca qua đêm tính theo ngày bắt đầu ca.</summary>
        public static bool InLog(Visit v, DateTime from, DateTime to, ShiftPlan plan, int shift)
        {
            var at = v.TimeInUtc ?? v.TimeOutUtc;
            if (at == null) return false;
            var local = VnTime.ToLocal(at.Value);
            if (shift >= 0 && plan.IndexAt(local) != shift) return false;
            var date = shift >= 0 ? plan.DateOf(local) : local.Date;
            return date >= from.Date && date <= to.Date;
        }

        public static string Changes(Visit a, Visit b)
        {
            var list = new List<string>();
            void Add(string name, object? x, object? y)
            {
                if (!Equals(x, y)) list.Add($"{name}: '{x}' → '{y}'");
            }
            string? Time(DateTime? t) => t == null ? "" : VnTime.ToLocal(t.Value).ToString("dd/MM HH:mm", CultureInfo.InvariantCulture);
            Add("Loại", a.Type, b.Type);
            Add("Họ tên", a.FullName, b.FullName);
            Add("SĐT", a.Phone, b.Phone);
            Add("Đơn vị", a.Company, b.Company);
            Add("Biển số", a.Plates, b.Plates);
            Add("Số người", a.HeadCount, b.HeadCount);
            Add("Thành viên", a.Members, b.Members);
            Add("Mục đích", a.Purpose, b.Purpose);
            Add("Ghi chú xe", a.VehicleNote, b.VehicleNote);
            Add("Ghi chú", a.Note, b.Note);
            Add("Số CMND", a.IdNo, b.IdNo);
            Add("Số thẻ", a.CardNo, b.CardNo);
            Add("Container", a.ContainerNo, b.ContainerNo);
            Add("Giờ vào", Time(a.TimeInUtc), Time(b.TimeInUtc));
            Add("Giờ ra", Time(a.TimeOutUtc), Time(b.TimeOutUtc));
            return string.Join("; ", list);
        }
    }

    public sealed class GateValidationException : Exception
    {
        public GateValidationException(IEnumerable<string> errors) : base(string.Join(Environment.NewLine, errors)) { }
    }
}
