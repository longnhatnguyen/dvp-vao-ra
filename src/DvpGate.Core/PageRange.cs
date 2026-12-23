using System.Collections.Generic;
using System.Linq;

namespace DvpGate.Core
{
    public static class PageRange
    {
        /// <summary>Đọc "1-3, 5" thành danh sách trang tăng dần; null khi gõ sai hoặc ngoài 1..total.</summary>
        public static List<int>? Parse(string text, int total)
        {
            var pages = new SortedSet<int>();
            foreach (var part in (text ?? "").Split(',', ';').Select(x => x.Trim()).Where(x => x.Length > 0))
            {
                var ends = part.Split('-');
                if (ends.Length > 2 || !int.TryParse(ends[0].Trim(), out var first) || !int.TryParse(ends[ends.Length - 1].Trim(), out var last))
                    return null;
                if (first < 1 || last > total || first > last) return null;
                for (var page = first; page <= last; page++) pages.Add(page);
            }
            return pages.Count == 0 ? null : pages.ToList();
        }
    }
}
