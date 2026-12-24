using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DvpGate.Core;

namespace DvpGate.App
{
    /// <summary>Xe ra: tìm trong những xe đang trong cảng rồi bấm Ra cổng; không thấy thì nhập mới.</summary>
    public partial class ExitWindow : Window
    {
        // Vài dòng là đủ, gõ thêm thì lọc hẹp lại; hộp không cao quá màn hình.
        private const int Shown = 5;
        private readonly MainWindow _main;
        // MaxValue: chưa vẽ xong thì mọi cú bấm đều coi là bấm đúp.
        private DateTime _opened = DateTime.MaxValue;

        public ExitWindow(MainWindow main)
        {
            _main = main;
            InitializeComponent();
            // Màn thấp hoặc phóng chữ to: danh sách cuộn, hàng nút dưới vẫn còn.
            Scroller.MaxHeight = Math.Max(160, SystemParameters.WorkArea.Height - 340);
            Show("");
            Loaded += (s, e) => Search.Focus();
            ContentRendered += (s, e) => _opened = DateTime.UtcNow;
        }

        /// <summary>Xe đã cho ra; null nếu chưa.</summary>
        public Visit? CheckedOut { get; private set; }

        /// <summary>Người trực chọn nhập mới; giá trị là chữ đã gõ ở ô tìm.</summary>
        public string? NewEntry { get; private set; }

        private void Show(string term)
        {
            var now = _main.Store.UtcNow;
            var found = _main.Store.Inside().Where(v => Rules.Matches(v, term)).ToList();
            Hits.ItemsSource = found.Take(Shown).Select((v, i) => new Row(v, i + 1, now, _main.Store.OverstayHours)).ToList();
            Info.Text = found.Count == 0 ? "Không có xe nào đang trong cảng khớp." : "";
        }

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Show(Search.Text);
        }

        private void CheckOutClick(object sender, RoutedEventArgs e)
        {
            // Bấm đúp nút RA: cú thứ hai có thể rơi đúng nút "Ra cổng" của hộp vừa mở.
            if (!IsVisible || DoubleClick.Within(_opened)) return;
            var v = ((Row)((FrameworkElement)sender).DataContext).Visit;
            var who = string.Join(" · ", new[] { v.Plates, v.FullName, v.Company }.Where(x => x.Length > 0));
            if (!MessageWindow.AskWithNote(this, "Xác nhận ra cổng?", $"{who}\nVào lúc {VnTime.ToLocal(v.TimeInUtc!.Value):HH:mm dd/MM}", "Ra cổng", "Quay lại",
                    "Ghi chú khi ra (nếu có)", out var note)) return;
            if (_main.Store.CheckOut(v.Id, _main.Guard, note)) CheckedOut = v;
            else MessageWindow.Tell(this, "Không ghi được", "Lượt này đã được ghi ra hoặc đã xoá.", true);
            DialogResult = true;
        }

        private void NewClick(object sender, RoutedEventArgs e)
        {
            NewEntry = Search.Text.Trim();
            DialogResult = true;
        }
    }
}
