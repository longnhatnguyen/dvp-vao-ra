using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DvpGate.Core;

namespace DvpGate.App
{
    public partial class GateView : UserControl
    {
        private readonly DispatcherTimer _toast = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
        private MainWindow? _main;
        private string _undoId = "";
        private DateTime _lastCheckOut;
        private bool _showAll;

        public GateView()
        {
            InitializeComponent();
            _toast.Tick += (s, e) => HideToast();
        }

        public void Init(MainWindow main) => _main = main;

        public void Reload()
        {
            if (_main == null) return;
            var store = _main.Store;
            var now = store.UtcNow;
            var inside = store.Inside();
            var hours = store.OverstayHours;
            var late = inside.Count(v => Rules.IsOverstay(v, now, hours));
            Count.Text = inside.Count.ToString();
            Late.Text = $"{late} lượt ở quá {hours} giờ";
            LateChip.Visibility = late > 0 ? Visibility.Visible : Visibility.Collapsed;

            // Chỉ hiện danh sách khi đang tìm xe ra, hoặc đã bấm "Xem tất cả".
            var listing = _showAll || Search.Text.Trim().Length > 0;
            var visits = listing ? inside.Where(v => Rules.Matches(v, Search.Text)).ToList() : new List<Visit>();
            Idle.Visibility = listing ? Visibility.Collapsed : Visibility.Visible;
            ShowAll.Content = _showAll ? "Ẩn danh sách" : "Xem tất cả";
            List.ItemsSource = visits.Select((v, i) => new Row(v, i + 1, now, hours)).ToList();
            Empty.Text = !listing || visits.Count > 0 ? ""
                : Search.Text.Length > 0 ? "Không tìm thấy xe nào đang trong cảng khớp. Lượt đã ra thì tìm ở Sổ theo dõi."
                : "Chưa có ai trong cảng.";
        }

        private static Visit VisitOf(object sender) => ((Row)((FrameworkElement)sender).DataContext).Visit;

        // Máy đặt bấm đúp chậm thì chờ theo máy.
        private bool JustCheckedOut => DateTime.UtcNow - _lastCheckOut < TimeSpan.FromMilliseconds(Math.Max(900u, GetDoubleClickTime()));

        [DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();

        /// <summary>Vừa ghi một lượt: danh sách không bày sẵn nên phải báo, kẻo tưởng chưa lưu.</summary>
        public void ShowSaved()
        {
            Search.Text = "";
            ShowToast("Đã ghi vào cổng.", false);
        }

        private void ShowAllClick(object sender, RoutedEventArgs e)
        {
            _showAll = !_showAll;
            Reload();
        }

        private void ShowToast(string text, bool canUndo)
        {
            ToastText.Text = text;
            Undo.Visibility = canUndo ? Visibility.Visible : Visibility.Collapsed;
            Toast.Visibility = Visibility.Visible;
            _toast.Stop();
            _toast.Start();
        }

        /// <summary>Xe ra: đưa con trỏ vào ô tìm, gõ biển số mới luôn.</summary>
        public void StartExit()
        {
            Search.Focus();
            Search.SelectAll();
        }

        private void CheckOutClick(object sender, RoutedEventArgs e)
        {
            // Bấm đúp: dòng dưới dồn lên đúng chỗ chuột, bỏ qua cú bấm thứ hai.
            if (JustCheckedOut) return;
            _lastCheckOut = DateTime.UtcNow;
            var v = VisitOf(sender);
            if (_main!.Store.CheckOut(v.Id, _main.Guard))
            {
                _undoId = v.Id;
                ShowToast("Đã cho ra: " + (v.Plates.Length > 0 ? v.Plates : v.FullName), true);
                Search.Text = "";
            }
            Reload();
        }

        private void UndoClick(object sender, RoutedEventArgs e)
        {
            _main!.Store.UndoCheckOut(_undoId, _main.Guard);
            HideToast();
            Reload();
        }

        public void HideToast()
        {
            if (_main?.CurrentUser == null) _showAll = false;
            _toast.Stop();
            Toast.Visibility = Visibility.Collapsed;
        }

        private void RowClick(object sender, MouseButtonEventArgs e)
        {
            // Bấm đúp "Cho ra": cú thứ hai rơi vào thân dòng dưới, không được mở form sửa.
            if (JustCheckedOut) return;
            if (ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) is ListBoxItem card && card.DataContext is Row item)
                _main!.OpenEntry(EntryMode.Edit, item.Visit);
        }

        private void RowKey(object sender, KeyEventArgs e)
        {
            // Enter trên nút "Cho ra" vẫn là cho ra, không mở form.
            if (e.Key != Key.Enter || e.OriginalSource is Button || !(List.SelectedItem is Row item)) return;
            e.Handled = true;
            _main!.OpenEntry(EntryMode.Edit, item.Visit);
        }

        private void NewPersonClick(object sender, RoutedEventArgs e) => _main!.OpenEntry(EntryMode.Person, null);

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Reload();
        }
    }
}
