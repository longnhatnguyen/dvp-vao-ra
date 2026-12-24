using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DvpGate.Core;

namespace DvpGate.App
{
    public partial class GateView : UserControl
    {
        private const int Latest = 10;
        private readonly DispatcherTimer _toast = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        private MainWindow? _main;
        private string _undoId = "";
        private DateTime _lastCheckOut;

        public GateView()
        {
            InitializeComponent();
            _toast.Tick += (s, e) => HideToast();
        }

        public void Init(MainWindow main) => _main = main;

        public void Reload()
        {
            // Checked chạy ngay trong InitializeComponent, lúc các phần tử sau chưa có.
            if (_main == null) return;
            var store = _main.Store;
            var leaving = TabOut.IsChecked == true;
            var visits = leaving ? store.LatestOut(Latest) : store.LatestIn(Latest);

            // Đúng mẫu sổ như màn Sổ; lượt mới nhất trên cùng, STT đếm ngược.
            var lines = visits.Select((v, i) => new BookLine(v, visits.Count - i)).ToList();
            BookTitle.Text = "SỔ THEO DÕI KHÁCH RA VÀO CẢNG QUA " + store.GateName.ToUpper();
            BookPosition.Text = "Vị trí: " + LogPrint.Position;
            TableHead.Content = BookTable.Header(13);
            List.ItemsSource = lines;
            if (lines.Count > 0) List.ScrollIntoView(lines[0]);
            Empty.Text = visits.Count > 0 ? "" : leaving ? "Chưa có xe nào ra." : "Chưa có xe nào vào.";
        }

        /// <summary>Vừa ghi một lượt: chuyển sang đúng tab và báo, để khỏi tưởng chưa lưu.</summary>
        public void ShowSaved(bool exit)
        {
            (exit ? TabOut : TabIn).IsChecked = true;
            ShowToast(exit ? "Đã ghi ra." : "Đã ghi vào cổng.", false);
        }

        /// <summary>Vừa cho một xe ra ở hộp RA.</summary>
        public void ShowCheckedOut(Visit v)
        {
            _lastCheckOut = DateTime.UtcNow;
            _undoId = v.Id;
            TabOut.IsChecked = true;
            ShowToast("Đã ghi ra cổng: " + (v.Plates.Length > 0 ? v.Plates : v.FullName), true);
        }

        private void ShowToast(string text, bool canUndo)
        {
            ToastText.Text = text;
            Undo.Visibility = canUndo ? Visibility.Visible : Visibility.Collapsed;
            Toast.Visibility = Visibility.Visible;
            _toast.Stop();
            _toast.Start();
        }

        private void UndoClick(object sender, RoutedEventArgs e)
        {
            _main!.Store.UndoCheckOut(_undoId, _main.Guard);
            HideToast();
            Reload();
        }

        public void HideToast()
        {
            _toast.Stop();
            Toast.Visibility = Visibility.Collapsed;
        }

        private bool JustCheckedOut => DoubleClick.Within(_lastCheckOut);

        private void RowClick(object sender, MouseButtonEventArgs e)
        {
            // Bấm đúp "Ra cổng": hộp đã đóng, cú thứ hai rơi xuống bảng, không được mở form sửa.
            if (JustCheckedOut) return;
            if (ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) is ListBoxItem item && item.DataContext is BookLine line)
                _main!.OpenEntry(EntryMode.Edit, line.Visit);
        }

        private void ListScrolled(object sender, ScrollChangedEventArgs e)
        {
            if (e.ViewportWidth > 0) TableHead.Width = e.ViewportWidth;
        }

        // Cửa sổ hẹp thì cuộn ngang như màn Sổ, không bóp số CMND, số điện thoại.
        private void SheetResized(object sender, SizeChangedEventArgs e) => Sheet.Width = Math.Max(1110, Scroller.ActualWidth);

        private void RowKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter || !(List.SelectedItem is BookLine line)) return;
            e.Handled = true;
            _main!.OpenEntry(EntryMode.Edit, line.Visit);
        }

        private void NewPersonClick(object sender, RoutedEventArgs e)
        {
            if (!JustCheckedOut) _main!.OpenEntry(EntryMode.Person, null);
        }

        private void ExitClick(object sender, RoutedEventArgs e)
        {
            if (!JustCheckedOut) _main!.OpenExit();
        }
        private void TabChanged(object sender, RoutedEventArgs e) => Reload();
    }
}
