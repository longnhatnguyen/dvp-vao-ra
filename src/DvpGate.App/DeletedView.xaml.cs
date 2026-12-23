using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DvpGate.Core;

namespace DvpGate.App
{
    /// <summary>Các lượt đã xoá khỏi sổ: ai xoá, lúc nào, vì sao. Chỉ để xem.</summary>
    public partial class DeletedView : UserControl
    {
        private MainWindow? _main;
        // Đọc một lần khi mở trang; gõ tìm chỉ lọc trong bộ nhớ.
        private List<(Visit Visit, List<VisitEdit> History)> _deleted = new List<(Visit, List<VisitEdit>)>();

        public DeletedView()
        {
            InitializeComponent();
            Scroller.SizeChanged += (s, e) => Sheet.Width = Math.Max(1290, Scroller.ActualWidth);
        }

        public void Init(MainWindow main) => _main = main;

        public void Reload()
        {
            if (_main == null) return;
            var visits = _main.Store.Deleted();
            var edits = _main.Store.EditsFor(visits.Select(x => x.Id).ToList());
            _deleted = visits.Select(v => (v, edits.TryGetValue(v.Id, out var h) ? h : new List<VisitEdit>())).ToList();
            ShowList();
        }

        private void ShowList()
        {
            var lines = _deleted
                // Lần mới nhất trong lịch sử chính là lần xoá: tìm được cả theo người xoá, lý do.
                .Where(x => Rules.Matches(x.Visit, Search.Text, x.History.Count > 0 ? x.History[0].EditedBy + " " + x.History[0].Reason : ""))
                .Select((x, i) => new BookLine(x.Visit, i + 1, x.History, true))
                .ToList();

            TableHead.Content = BookTable.Header(13, true, true);
            List.ItemsSource = lines;
            Count.Text = $"{lines.Count} lượt đã xoá" + (_deleted.Count == GateStore.DeletedLimit ? $" (chỉ hiện {GateStore.DeletedLimit} lượt xoá gần nhất)" : "");
            Empty.Text = Search.Text.Length > 0 ? "Không tìm thấy lượt nào khớp." : "Chưa có lượt nào bị xoá.";
            Empty.Visibility = lines.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowList();
        }

        private void ListScrolled(object sender, ScrollChangedEventArgs e)
        {
            if (e.ViewportWidth > 0) TableHead.Width = e.ViewportWidth;
        }
    }
}
