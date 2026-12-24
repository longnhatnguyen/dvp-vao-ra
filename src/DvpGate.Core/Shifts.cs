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
        /// <summary>Nhỏ hơn hoặc bằng giờ bắt đầu nghĩa là ca kéo sang hôm sau.</summary>
        public TimeSpan End { get; }

        public bool Contains(TimeSpan time) => End > Start ? time >= Start && time < End : time >= Start || time < End;

        /// <summary>Ngày ca bắt đầu của một giờ nằm trong ca (phần sau 0h của ca đêm tính cho hôm trước).</summary>
        public DateTime DateOf(DateTime local) => local.TimeOfDay >= Start ? local.Date : local.Date.AddDays(-1);

        /// <summary>"07–19h", hoặc "07:30–19:00" khi có phút lẻ.</summary>
        public string Hours => Start.Minutes == 0 && End.Minutes == 0
            ? $"{Start.Hours:00}–{End.Hours:00}h"
            : $"{Start:hh\\:mm}–{End:hh\\:mm}";

        public string Label => Name + " " + Hours;
    }

    /// <summary>
    /// Các ca trong ngày, mỗi ca khai giờ từ và giờ đến riêng. Các ca được phép chồng nhau (giao ca)
    /// hoặc hở giờ; lượt rơi vào giờ hở chỉ thấy khi xem cả ngày.
    /// </summary>
    public sealed class ShiftPlan
    {
        private ShiftPlan(List<ShiftDef> shifts) => Shifts = shifts;

        public IReadOnlyList<ShiftDef> Shifts { get; }

        public static ShiftPlan Default { get; } = Create(new[] { ("Ca ngày", TimeSpan.FromHours(7)), ("Ca đêm", TimeSpan.FromHours(19)) });

        public static readonly TimeSpan MaxLength = TimeSpan.FromHours(12);

        /// <summary>Độ dài ca; giờ đến không lớn hơn giờ từ là kéo sang hôm sau.</summary>
        public static TimeSpan Length(TimeSpan start, TimeSpan end) => end > start ? end - start : end - start + TimeSpan.FromDays(1);

        /// <summary>Lỗi của danh sách ca người dùng nhập; null là dùng được.</summary>
        public static string? Problem(IReadOnlyList<(string Name, TimeSpan Start, TimeSpan End)> shifts)
        {
            var broken = Broken(shifts);
            if (broken != null) return broken;
            var tooLong = shifts.FirstOrDefault(x => Length(x.Start, x.End) > MaxLength);
            return tooLong.Name == null ? null : $"{Rules.Clean(tooLong.Name)} dài quá 12 tiếng.";
        }

        // Lỗi không đọc được. Cấu hình cũ có ca dài hơn 12 tiếng vẫn đọc, chỉ khi lưu lại mới đòi sửa.
        private static string? Broken(IReadOnlyList<(string Name, TimeSpan Start, TimeSpan End)> shifts)
        {
            if (shifts.Count == 0) return "Cần ít nhất một ca.";
            if (shifts.Any(x => Rules.Clean(x.Name).Length == 0)) return "Đặt tên cho từng ca.";
            var day = TimeSpan.FromDays(1);
            if (shifts.Any(x => x.Start < TimeSpan.Zero || x.Start >= day || x.End < TimeSpan.Zero || x.End >= day)) return "Giờ của ca chưa đúng.";
            if (shifts.Select(x => (x.Start, x.End)).Distinct().Count() != shifts.Count) return "Hai ca không được trùng cả giờ từ và giờ đến.";
            return null;
        }

        public static ShiftPlan Create(IReadOnlyList<(string Name, TimeSpan Start, TimeSpan End)> shifts) =>
            new ShiftPlan(shifts.OrderBy(x => x.Start).Select(x =>
                new ShiftDef(Rules.Clean(x.Name).Replace("|", "/").Replace(";", ","), x.Start, x.End)).ToList());

        /// <summary>Chỉ biết giờ bắt đầu: mỗi ca kéo dài tới ca kế tiếp (cách lưu của bản cũ).</summary>
        public static ShiftPlan Create(IReadOnlyList<(string Name, TimeSpan Start)> shifts)
        {
            var sorted = shifts.OrderBy(x => x.Start).ToList();
            return Create(sorted.Select((x, i) => (x.Name, x.Start, sorted[(i + 1) % sorted.Count].Start)).ToList());
        }

        /// <summary>Những khoảng giờ không thuộc ca nào, dạng "19:00–21:00"; rỗng là phủ kín ngày.</summary>
        public static List<string> Gaps(IReadOnlyList<(TimeSpan Start, TimeSpan End)> shifts)
        {
            var covered = new bool[24 * 60];
            foreach (var (start, end) in shifts)
            {
                var from = (int)start.TotalMinutes;
                var length = ((int)end.TotalMinutes - from + covered.Length) % covered.Length;
                if (length == 0) length = covered.Length;
                for (var i = 0; i < length; i++) covered[(from + i) % covered.Length] = true;
            }
            var gaps = new List<string>();
            if (shifts.Count == 0 || covered.All(x => x)) return gaps;
            string At(int minute) => TimeSpan.FromMinutes(minute % covered.Length).ToString("hh\\:mm", CultureInfo.InvariantCulture);
            // Bắt đầu quét từ một phút có ca để khoảng hở vắt qua nửa đêm không bị cắt đôi.
            var first = Array.IndexOf(covered, true);
            for (var i = first; i < first + covered.Length; i++)
            {
                if (covered[i % covered.Length]) continue;
                var j = i;
                while (!covered[j % covered.Length]) j++;
                gaps.Add(At(i) + "–" + At(j));
                i = j;
            }
            return gaps;
        }

        public string Serialize() => string.Join(";", Shifts.Select(x =>
            x.Name + "|" + x.Start.ToString("hh\\:mm", CultureInfo.InvariantCulture) + "|" + x.End.ToString("hh\\:mm", CultureInfo.InvariantCulture)));

        /// <summary>Chuỗi trống hoặc hỏng thì dùng hai ca mặc định.</summary>
        public static ShiftPlan Parse(string? text)
        {
            var list = new List<(string Name, TimeSpan Start, TimeSpan End)>();
            var old = new List<(string, TimeSpan)>();
            foreach (var part in (text ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var pieces = part.Split('|');
                if (pieces.Length < 2 || pieces.Length > 3 || !VnTime.TryParseTime(pieces[1], out var start)) return Default;
                if (pieces.Length == 2) old.Add((pieces[0], start));
                else if (VnTime.TryParseTime(pieces[2], out var end)) list.Add((pieces[0], start, end));
                else return Default;
            }
            if (old.Count > 0) list = Create(old).Shifts.Select(x => (x.Name, x.Start, x.End)).Concat(list).ToList();
            return Broken(list) == null ? Create(list) : Default;
        }

        /// <summary>Ca đang diễn ra ở giờ này (nhiều ca chồng nhau thì ca mới bắt đầu nhất); -1 nếu giờ hở.</summary>
        public int IndexAt(DateTime local)
        {
            var best = -1;
            var since = TimeSpan.MaxValue;
            for (var i = 0; i < Shifts.Count; i++)
            {
                if (!Shifts[i].Contains(local.TimeOfDay)) continue;
                var elapsed = local - (Shifts[i].DateOf(local) + Shifts[i].Start);
                if (elapsed >= since) continue;
                best = i;
                since = elapsed;
            }
            return best;
        }

        /// <summary>Ngày ca đang diễn ra bắt đầu; giờ hở thì là ngày lịch.</summary>
        public DateTime DateOf(DateTime local)
        {
            var i = IndexAt(local);
            return i < 0 ? local.Date : Shifts[i].DateOf(local);
        }

        /// <summary>
        /// "Từ ngày" mặc định của Sổ: ngày sớm nhất trong các ca đang trực (lúc giao ca thì còn cả ca đêm),
        /// đang giờ hở thì theo ca vừa kết thúc.
        /// </summary>
        public DateTime FirstDate(DateTime local)
        {
            var on = Shifts.Where(x => x.Contains(local.TimeOfDay)).ToList();
            if (on.Count > 0) return on.Min(x => x.DateOf(local));
            DateTime LastEnd(ShiftDef x) => local.Date + x.End <= local ? local.Date + x.End : local.Date.AddDays(-1) + x.End;
            var ended = Shifts.OrderByDescending(LastEnd).First();
            return ended.DateOf(LastEnd(ended).AddMinutes(-1));
        }

        /// <summary>Đầu ca đang diễn ra; giờ hở thì là đầu ngày.</summary>
        public DateTime StartUtc(DateTime nowUtc)
        {
            var now = VnTime.ToLocal(nowUtc);
            var i = IndexAt(now);
            return VnTime.ToUtc(i < 0 ? now.Date : Shifts[i].DateOf(now) + Shifts[i].Start);
        }
    }
}
