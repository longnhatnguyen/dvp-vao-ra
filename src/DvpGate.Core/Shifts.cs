using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DvpGate.Core
{
    public sealed class ShiftDef
    {
        public ShiftDef(string name, TimeSpan start, TimeSpan end) { Name = name; Start = start; End = end; }
        public string Name { get; }
        public TimeSpan Start { get; }
        /// <summary>Giờ kết thúc = giờ bắt đầu ca kế tiếp.</summary>
        public TimeSpan End { get; }

        /// <summary>"07–19h", hoặc "07:30–19:00" khi có phút lẻ.</summary>
        public string Hours => Start.Minutes == 0 && End.Minutes == 0
            ? $"{Start.Hours:00}–{End.Hours:00}h"
            : $"{Start:hh\\:mm}–{End:hh\\:mm}";

        public string Label => Name + " " + Hours;
    }

    /// <summary>
    /// Các ca trong ngày. Mỗi ca chỉ khai giờ bắt đầu và kéo dài tới ca kế tiếp,
    /// nên luôn phủ kín 24 giờ và không chồng nhau.
    /// </summary>
    public sealed class ShiftPlan
    {
        private ShiftPlan(List<ShiftDef> shifts) => Shifts = shifts;

        public IReadOnlyList<ShiftDef> Shifts { get; }

        public static ShiftPlan Default { get; } = Create(new[] { ("Ca ngày", TimeSpan.FromHours(7)), ("Ca đêm", TimeSpan.FromHours(19)) });

        /// <summary>Lỗi của danh sách ca người dùng nhập; null là dùng được.</summary>
        public static string? Problem(IReadOnlyList<(string Name, TimeSpan Start)> shifts)
        {
            if (shifts.Count == 0) return "Cần ít nhất một ca.";
            if (shifts.Any(x => Rules.Clean(x.Name).Length == 0)) return "Đặt tên cho từng ca.";
            if (shifts.Any(x => x.Start < TimeSpan.Zero || x.Start >= TimeSpan.FromDays(1))) return "Giờ bắt đầu ca chưa đúng.";
            if (shifts.Select(x => x.Start).Distinct().Count() != shifts.Count) return "Hai ca không được cùng giờ bắt đầu.";
            return null;
        }

        public static ShiftPlan Create(IReadOnlyList<(string Name, TimeSpan Start)> shifts)
        {
            var sorted = shifts.OrderBy(x => x.Start).ToList();
            return new ShiftPlan(sorted.Select((x, i) =>
                new ShiftDef(Rules.Clean(x.Name).Replace("|", "/").Replace(";", ","), x.Start, sorted[(i + 1) % sorted.Count].Start)).ToList());
        }

        public string Serialize() => string.Join(";", Shifts.Select(x => x.Name + "|" + x.Start.ToString("hh\\:mm", CultureInfo.InvariantCulture)));

        /// <summary>Chuỗi trống hoặc hỏng thì dùng hai ca mặc định.</summary>
        public static ShiftPlan Parse(string? text)
        {
            var list = new List<(string, TimeSpan)>();
            foreach (var part in (text ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var pieces = part.Split('|');
                if (pieces.Length != 2 || !VnTime.TryParseTime(pieces[1], out var start)) return Default;
                list.Add((pieces[0], start));
            }
            return Problem(list) == null ? Create(list) : Default;
        }

        /// <summary>Vị trí ca chứa giờ này. Trước ca đầu tiên trong ngày là ca cuối của hôm trước.</summary>
        public int IndexAt(DateTime local)
        {
            for (var i = Shifts.Count - 1; i >= 0; i--)
                if (local.TimeOfDay >= Shifts[i].Start) return i;
            return Shifts.Count - 1;
        }

        public ShiftDef At(DateTime local) => Shifts[IndexAt(local)];

        /// <summary>Ngày ca bắt đầu (ca qua đêm tính cho ngày hôm trước).</summary>
        public DateTime DateOf(DateTime local) => local.TimeOfDay >= At(local).Start ? local.Date : local.Date.AddDays(-1);

        /// <summary>Đầu ca đang diễn ra.</summary>
        public DateTime StartUtc(DateTime nowUtc)
        {
            var now = VnTime.ToLocal(nowUtc);
            return VnTime.ToUtc(DateOf(now) + At(now).Start);
        }
    }
}
