using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DvpGate.Core;
using Microsoft.Win32;

namespace DvpGate.App
{
    public partial class LogView : UserControl
    {
        private MainWindow? _main;
        private List<Visit> _visits = new List<Visit>();
        private int _pageSize = 20;
        private int _page;
        private readonly HashSet<string> _purposes = new HashSet<string>();

        public LogView()
        {
            InitializeComponent();
            // Bảng co theo cửa sổ; hẹp quá thì cuộn ngang chứ không bóp cột.
            Scroller.SizeChanged += (s, e) => FitSheet();
            // Màn thấp thì bỏ đầu sổ để còn chỗ cho danh sách.
            SizeChanged += (s, e) => BookHead.Visibility = e.NewSize.Height < 480 ? Visibility.Collapsed : Visibility.Visible;
        }

        private bool _picked, _setting;

        public void Init(MainWindow main)
        {
            _main = main;
            // Số dòng mỗi trang được nhớ cho lần sau.
            var saved = main.Store.Setting("pagesize", "20");
            var item = PageSizeBox.Items.Cast<ComboBoxItem>().FirstOrDefault(x => (string)x.Tag == saved);
            if (item == null) return;
            _pageSize = int.Parse(saved);
            item.IsSelected = true;
        }

        /// <summary>Mở lại trang Sổ: bỏ ngày đã chọn, về ca hiện tại.</summary>
        public void ResetDates()
        {
            _picked = false;
            _page = 0;
            // Bỏ lọc khi mở lại trang, để không tưởng nhầm là mất lượt.
            _purposes.Clear();
            ShowPurposeText();
        }

        private void ApplyDefaultDates()
        {
            if (_picked) return;
            var now = _main!.Store.UtcNow;
            _setting = true;
            // Ca đêm sau 0h vẫn thuộc ngày hôm trước.
            From.SelectedDate = VnTime.ToLocal(_main.Store.Shifts.StartUtc(now)).Date;
            To.SelectedDate = VnTime.ToLocal(now).Date;
            _setting = false;
        }

        private void DateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_setting || _main == null) return;
            _picked = true;
            _page = 0;
            Reload();
        }

        private DateTime FromDate => From.SelectedDate ?? DateTime.Today;
        private DateTime ToDate => To.SelectedDate ?? DateTime.Today;
        private string ShiftName => (string)Shift.SelectedItem;

        private static string Clock(TimeSpan t) => t.Minutes == 0 ? $"{t.Hours:00}h" : $"{t:hh\\:mm}";

        /// <summary>Danh sách ca theo Cài đặt; chỉ dựng lại khi có đổi để không mất lựa chọn.</summary>
        private void FillShifts(ShiftPlan plan)
        {
            var names = new[] { "Cả ngày" }.Concat(plan.Shifts.Select(x => x.Label)).ToList();
            if (Shift.ItemsSource is List<string> old && old.SequenceEqual(names)) return;
            var at = Shift.SelectedIndex;
            _setting = true;
            Shift.ItemsSource = names;
            Shift.SelectedIndex = at >= 0 && at < names.Count ? at : 0;
            _setting = false;
        }

        public void Reload()
        {
            if (_main == null || _setting) return;
            ApplyDefaultDates();
            var plan = _main.Store.Shifts;
            FillShifts(plan);
            // Vị trí 0 là "Cả ngày", còn lại là thứ tự ca.
            var shift = Shift.SelectedIndex - 1;
            _visits = _main.Store.Log(FromDate, ToDate, shift, Search.Text);
            // Lọc cả danh sách (không chỉ trang đang xem) để Excel và bản in đúng như đang xem.
            if (_purposes.Count > 0) _visits = _visits.Where(x => _purposes.Contains(x.Purpose)).ToList();
            ShowPage();
            BookTitle.Text = "SỔ THEO DÕI KHÁCH RA VÀO CẢNG QUA " + _main.Store.GateName.ToUpper();
            BookShift.Text = "Ca trực từ: " + (shift < 0 ? "00h đến 24h" : $"{Clock(plan.Shifts[shift].Start)} đến {Clock(plan.Shifts[shift].End)}");
            BookPosition.Text = "Vị trí: " + LogPrint.Position;
            Empty.Visibility = _visits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private int PageCount => Math.Max(1, (_visits.Count + _pageSize - 1) / _pageSize);

        /// <summary>Chỉ dựng dòng của trang đang xem, sổ nhiều lượt vẫn hiện nhanh.</summary>
        private void ShowPage()
        {
            _page = Math.Max(0, Math.Min(_page, PageCount - 1));
            var start = _page * _pageSize;
            // Trên màn: mới nhất trước. _visits giữ cũ trước để bản in, Excel vẫn theo thứ tự ghi sổ; STT khớp giữa hai nơi.
            var page = Enumerable.Reverse(_visits).Skip(start).Take(_pageSize).ToList();
            var edits = ShowHistory.IsChecked == true ? _main!.Store.EditsFor(page.Select(x => x.Id).ToList()) : new Dictionary<string, List<VisitEdit>>();
            var lines = page.Select((v, i) => new BookLine(v, _visits.Count - start - i, ShowHistory.IsChecked != true ? null : edits.TryGetValue(v.Id, out var history) ? history : new List<VisitEdit>())).ToList();
            TableHead.Content = BookTable.Header(13, ShowHistory.IsChecked == true);
            FitSheet();
            List.ItemsSource = lines;
            if (lines.Count > 0) List.ScrollIntoView(lines[0]);
            PageText.Text = $"Trang {_page + 1} / {PageCount} · {_visits.Count} lượt";
            FirstPage.IsEnabled = PrevPage.IsEnabled = _page > 0;
            NextPage.IsEnabled = LastPage.IsEnabled = _page < PageCount - 1;
            EditButton.IsEnabled = AgainButton.IsEnabled = false;
        }

        private void PageClick(object sender, RoutedEventArgs e)
        {
            _page = sender == FirstPage ? 0 : sender == PrevPage ? _page - 1 : sender == NextPage ? _page + 1 : PageCount - 1;
            ShowPage();
        }

        private void PurposeOpened(object sender, EventArgs e)
        {
            // Dựng lại mỗi lần mở vì danh mục có thể vừa sửa ở Cài đặt.
            PurposeList.Children.Clear();
            var names = _main!.Store.Items(Catalog.Purposes).Select(x => x.Name).Concat(_purposes).Distinct();
            foreach (var name in names)
            {
                var box = new CheckBox { Content = name.Replace("_", "__"), IsChecked = _purposes.Contains(name), Style = (Style)FindResource("Tick") };
                box.Checked += (s, a) => { _purposes.Add(name); ApplyPurposes(); };
                box.Unchecked += (s, a) => { _purposes.Remove(name); ApplyPurposes(); };
                PurposeList.Children.Add(box);
            }
        }

        private void ClearPurposesClick(object sender, RoutedEventArgs e)
        {
            _purposes.Clear();
            PurposePopup.IsOpen = false;
            ApplyPurposes();
        }

        private void ApplyPurposes()
        {
            ShowPurposeText();
            _page = 0;
            Reload();
        }

        private void ShowPurposeText() =>
            PurposeText.Text = _purposes.Count == 0 ? "Mục đích: tất cả"
                : _purposes.Count == 1 ? _purposes.First()
                : $"Mục đích: {_purposes.Count} đã chọn";

        // Có cột lịch sử thì bảng cần rộng hơn mới không bóp số CMND, số điện thoại.
        private void FitSheet() => Sheet.Width = Math.Max(ShowHistory.IsChecked == true ? 1290 : 1110, Scroller.ActualWidth);

        private void HistoryChanged(object sender, RoutedEventArgs e)
        {
            if (_main != null) ShowPage();
        }

        private void PageSizeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_main == null) return;
            var size = int.Parse((string)((ComboBoxItem)PageSizeBox.SelectedItem).Tag);
            if (size == _pageSize) return;
            _pageSize = size;
            _main.Store.SetSetting("pagesize", size.ToString());
            _page = 0;
            ShowPage();
        }

        private void ExcelClick(object sender, RoutedEventArgs e)
        {
            Reload();
            var dialog = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"so-ra-vao-{FromDate:yyyy-MM-dd}.xlsx" };
            if (dialog.ShowDialog(_main) != true) return;
            try
            {
                LogExport.Excel(dialog.FileName, _visits);
                MessageWindow.Tell(_main!, "Đã xuất Excel", dialog.FileName);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                MessageWindow.Tell(_main!, "Không ghi được file", "File đang mở trong Excel?\n" + ex.Message, true);
            }
        }

        private void PdfClick(object sender, RoutedEventArgs e)
        {
            Reload();
            var header = new PrintHeader(_main!.Store.GateName,
                $"Từ ngày {FromDate:dd/MM/yyyy} đến ngày {ToDate:dd/MM/yyyy} · {ShiftName}" + (_purposes.Count > 0 ? " · Mục đích: " + string.Join(", ", _purposes) : ""));
            new PreviewWindow(_main.Store, (pages, portrait, gray) => LogPrint.Build(_visits, header, pages, portrait, gray), $"so-ra-vao-{FromDate:yyyy-MM-dd}")
            {
                // Phủ lên cửa sổ app như hộp in của trình duyệt.
                Owner = _main, Width = _main.ActualWidth - 48, Height = _main.ActualHeight - 64,
            }.ShowDialog();
        }

        private Visit? Picked => (List.SelectedItem as BookLine)?.Visit;

        private void EditClick(object sender, RoutedEventArgs e)
        {
            if (Picked is Visit v) _main!.OpenEntry(EntryMode.Edit, v);
        }

        private void AgainClick(object sender, RoutedEventArgs e)
        {
            if (Picked is Visit v) _main!.OpenEntry(EntryMode.Again, v);
        }

        private void RowDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // Bấm đúp lên thanh cuộn thì không mở gì.
            if (ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) != null) EditClick(sender, e);
        }

        private void PickChanged(object sender, SelectionChangedEventArgs e) => EditButton.IsEnabled = AgainButton.IsEnabled = Picked != null;

        /// <summary>Tiêu đề rộng đúng bằng phần chứa dòng (trừ thanh cuộn dọc) để các nét kẻ thẳng nhau.</summary>
        private void ListScrolled(object sender, ScrollChangedEventArgs e)
        {
            if (e.ViewportWidth > 0) TableHead.Width = e.ViewportWidth;
        }

        private void FilterChanged(object sender, EventArgs e)
        {
            _page = 0;
            Reload();
        }

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _page = 0;
            Reload();
        }
    }
}
