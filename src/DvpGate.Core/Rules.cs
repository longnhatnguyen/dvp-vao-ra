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
            // Tìm trên sổ lớn gọi hàm này hàng triệu lần: một lượt qua chuỗi, tra bảng từng ký tự.
            if (string.IsNullOrEmpty(value)) return "";
            var result = new StringBuilder(value!.Length);
            var space = false;
            foreach (var c in value)
            {
                if (char.IsWhiteSpace(c)) { space = result.Length > 0; continue; }
                if (space) { result.Append(' '); space = false; }
                if (c < 128) result.Append(c >= 'A' && c <= 'Z' ? (char)(c + 32) : c);
                else result.Append(Folded[c] ??= FoldChar(c));
            }
            return result.ToString();
        }

        // Ghi trùng từ nhiều luồng thì cũng ra cùng một giá trị, không cần khoá.
        private static readonly string?[] Folded = new string?[char.MaxValue + 1];

        private static string FoldChar(char c)
        {
            var text = char.ToLowerInvariant(c).ToString();
            // Nửa cặp ký tự (emoji) và mã không hợp lệ thì để nguyên.
            if (char.IsSurrogate(c) || c >= '\uFFFE' || (c >= '\uFDD0' && c <= '\uFDEF')) return text;
            var result = new StringBuilder();
            foreach (var part in text.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark)
                    result.Append(part == 'đ' ? 'd' : part);
            return result.ToString();
        }

        public static string Digits(string? value) => new string((value ?? "").Where(char.IsDigit).ToArray());

        public static List<string> PlateList(string? plates) =>
            (plates ?? "").Split(new[] { ',', ';', '/', '+', '(', ')' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => new string(p.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant())
                .Where(p => p.Length > 0).ToList();

        /// <summary>
        /// Tìm trên mọi thông tin của lượt, gõ nhiều từ thì phải có đủ. Các từ trúng vào tên phải cùng một người:
        /// không ghép tên trưởng đoàn với tên thành viên. Trong tên chỉ khớp đầu từ.
        /// </summary>
        public static bool Matches(Visit v, string? term, string extra = "") => Matcher(term)(v, extra);

        /// <summary>Như Matches nhưng chuẩn bị chữ cần tìm một lần, dùng khi lọc nhiều lượt.</summary>
        public static Func<Visit, string, bool> Matcher(string? term)
        {
            var text = Fold(term);
            if (text.Length == 0) return (v, extra) => true;

            var words = text.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            var timed = words.Select(x => x.IndexOfAny(new[] { '/', ':' }) >= 0).ToArray();
            var plate = string.Concat(PlateList(term));
            var digits = text.Any(char.IsLetter) ? "" : Digits(term);

            return (v, extra) =>
            {
                // Phần chữ không phải tên người và phần ngày giờ chỉ dựng khi thật sự cần.
                string? other = null, dated = null;
                string Other() => other ??= Fold(string.Join(" ", v.Phone, v.Company, v.Plates, v.Purpose, v.FullNote,
                    v.CardNo, v.IdNo, v.ContainerNo, v.GuardIn, v.GuardOut, extra));
                // Ngày giờ chỉ so với từ có "/" hoặc ":", không thì gõ số thẻ "12" ra cả tháng 12.
                string Dated() => dated ??= Other() + " " + When(v.TimeInUtc) + " " + When(v.TimeOutUtc);
                bool Person(string name)
                {
                    var person = Fold(name);
                    for (var i = 0; i < words.Length; i++)
                        if (!StartsAWord(person, words[i])
                            && (timed[i] ? Dated() : Other()).IndexOf(words[i], StringComparison.Ordinal) < 0) return false;
                    return true;
                }

                if (Person(v.FullName)) return true;
                if (v.Members.Length == 0) { if (Person("")) return true; }
                else if (v.Members.Split(',', ';', '\n').Any(Person)) return true;

                // Biển số, số điện thoại, CMND gõ liền hay gõ cách đều ra.
                if (plate.Length > 0 && v.Plates.Length >= plate.Length && PlateList(v.Plates).Any(p => p.Contains(plate))) return true;
                return digits.Length >= 3 && (Digits(v.Phone).Contains(digits) || Digits(v.IdNo).Contains(digits));
            };
        }

        // Đầu từ là đầu chuỗi hoặc sau ký tự không phải chữ số: "2.Trần", "(lái xe)" vẫn tìm ra.
        private static bool StartsAWord(string text, string word)
        {
            for (var at = text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
                if (at == 0 || !char.IsLetterOrDigit(text[at - 1])) return true;
            return false;
        }

        /// <summary>Gợi ý khi gõ: đủ mọi từ (không cần dấu); tên bắt đầu bằng chữ đã gõ lên trước.</summary>
        public static List<string> Suggestions(IEnumerable<string> names, string? term)
        {
            var text = Fold(term);
            var words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return names.Select(name => (Name: name, Folded: Fold(name)))
                .Where(x => words.All(x.Folded.Contains))
                .OrderByDescending(x => x.Folded.StartsWith(text, StringComparison.Ordinal))
                .Select(x => x.Name).ToList();
        }

        private static string When(DateTime? utc) =>
            utc == null ? "" : VnTime.ToLocal(utc.Value).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

        public static bool IsOverstay(Visit v, DateTime nowUtc, int hours) =>
            v.IsInside && nowUtc - v.TimeInUtc!.Value > TimeSpan.FromHours(hours);

        /// <summary>Lượt có thuộc khoảng ngày và ca đang lọc không. Ca qua đêm tính theo ngày bắt đầu ca.</summary>
        public static bool InLog(Visit v, DateTime from, DateTime to, ShiftPlan plan, int shift) =>
            InLog(v, from, to, plan, shift < 0 ? Array.Empty<int>() : new[] { shift });

        /// <summary>Nhiều ca cùng lúc; không chọn ca nào là cả ngày (tính theo ngày lịch).</summary>
        public static bool InLog(Visit v, DateTime from, DateTime to, ShiftPlan plan, IReadOnlyCollection<int> shifts)
        {
            var at = v.TimeInUtc ?? v.TimeOutUtc;
            if (at == null) return false;
            var local = VnTime.ToLocal(at.Value);
            bool Within(DateTime date) => date >= from.Date && date <= to.Date;
            if (shifts.Count == 0) return Within(local.Date);
            // Ca chồng nhau: khớp bất kỳ ca nào đã chọn là hiện.
            return shifts.Any(i => plan.Shifts[i].Contains(local.TimeOfDay) && Within(plan.Shifts[i].DateOf(local)));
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
