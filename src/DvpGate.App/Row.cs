using System;
using System.Linq;
using DvpGate.Core;

namespace DvpGate.App
{
    /// <summary>Một dòng hiển thị trên danh sách.</summary>
    public sealed class Row
    {
        public Row(Visit v, int number, DateTime nowUtc, int overstayHours)
        {
            Visit = v;
            Number = number;
            Overstay = Rules.IsOverstay(v, nowUtc, overstayHours);
            InFull = WithDay(v.TimeInUtc, nowUtc);
            var until = v.TimeOutUtc ?? nowUtc;
            Stay = v.TimeInUtc == null ? ""
                : until - v.TimeInUtc.Value < TimeSpan.FromMinutes(1) ? (v.TimeOutUtc == null ? "vừa vào" : "dưới 1 phút")
                : (v.TimeOutUtc == null ? "đã " : "ở ") + Span(until - v.TimeInUtc.Value);
            OutFull = WithDay(v.TimeOutUtc, nowUtc);
        }

        public Visit Visit { get; }
        public int Number { get; }
        public bool Overstay { get; }
        public string InFull { get; }
        public string OutFull { get; }
        public string Stay { get; }
        public string[] PlateChips => Visit.Plates.Length == 0
            ? new[] { "—" }
            : Visit.Plates.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToArray();
        public string Name => Visit.FullName.Length == 0 ? "(chỉ ghi biển số)" : Visit.FullName;
        public string Group => Visit.Type == VisitType.Group ? $"Đoàn {Visit.HeadCount} người" : "";
        public string Sub => Join(Visit.Company, Visit.Phone);
        public string Purpose => Visit.Purpose;
        public string Note => Visit.FullNote;

        private static string Join(params string[] parts) => string.Join(" · ", parts.Where(x => x.Length > 0));


        private static string Span(TimeSpan span) =>
            span.TotalHours >= 24 ? $"{(int)span.TotalHours} giờ"
            : span.TotalHours >= 1 ? $"{(int)span.TotalHours} giờ {span.Minutes} phút"
            : $"{Math.Max(0, (int)span.TotalMinutes)} phút";

        private static string WithDay(DateTime? utc, DateTime now)
        {
            if (utc == null) return "—";
            var t = VnTime.ToLocal(utc.Value);
            return t.ToString(t.Date == VnTime.ToLocal(now).Date ? "HH:mm" : "dd/MM HH:mm");
        }
    }
}
