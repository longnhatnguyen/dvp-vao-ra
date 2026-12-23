using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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

        public GateView()
        {
            InitializeComponent();
            _toast.Tick += (s, e) => HideToast();
            SizeChanged += (s, e) => Arrange(e.NewSize.Width);
        }

        public void Init(MainWindow main) => _main = main;

        /// <summary>Hẹp: các nút xuống dòng dưới ô tìm, ô số liệu xếp 2×2.</summary>
        private void Arrange(double width)
        {
            var narrow = width < 960;
            Tag = narrow ? "narrow" : null;
            Grid.SetRow(NewButtons, narrow ? 1 : 0);
            Grid.SetColumn(NewButtons, narrow ? 0 : 1);
            Grid.SetColumnSpan(NewButtons, narrow ? 2 : 1);
            NewButtons.Margin = narrow ? new Thickness(0, 10, 0, 0) : new Thickness(12, 0, 0, 0);
            Tiles.Columns = width < 620 ? 2 : 4;
        }

        public void Reload()
        {
            if (_main == null) return;
            var store = _main.Store;
            var now = store.UtcNow;
            var inside = store.Inside();
            var shift = store.Shifts.StartUtc(now);
            var hours = store.OverstayHours;
            var left = store.LeftSince(shift);
            // Người vào trong ca này thì hoặc còn trong cảng, hoặc đã ra cũng trong ca này.
            var all = inside.Concat(left).Where(v => v.TimeInUtc >= shift).OrderByDescending(v => v.TimeInUtc).ToList();
            var late = inside.Where(v => Rules.IsOverstay(v, now, hours)).ToList();

            Count.Text = inside.Count.ToString();
            CountAll.Text = all.Count.ToString();
            CountLeft.Text = left.Count.ToString();
            CountLate.Text = late.Count.ToString();
            CountLate.Foreground = (Brush)FindResource(late.Count > 0 ? "Warn" : "Text");
            LateText.Text = $"Ở quá {hours} giờ";

            var source = TabLeft.IsChecked == true ? left : TabAll.IsChecked == true ? all : TabLate.IsChecked == true ? late : inside;
            var visits = source.Where(v => Rules.Matches(v, Search.Text)).ToList();
            OutColumn.Visibility = TabLeft.IsChecked == true || TabAll.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            List.ItemsSource = visits.Select((v, i) => new Row(v, i + 1, now, hours)).ToList();
            Empty.Text = visits.Count > 0 ? ""
                : Search.Text.Length > 0 ? "Không tìm thấy lượt nào khớp."
                : TabLeft.IsChecked == true ? "Ca này chưa có ai ra."
                : TabAll.IsChecked == true ? "Ca này chưa có ai vào."
                : TabLate.IsChecked == true ? "Không có ai ở quá lâu."
                : "Chưa có ai trong cảng. Bấm F2 hoặc F3 để ghi lượt vào.";
        }

        private static Visit VisitOf(object sender) => ((Row)((FrameworkElement)sender).DataContext).Visit;

        private bool JustCheckedOut => DateTime.UtcNow - _lastCheckOut < TimeSpan.FromMilliseconds(900);

        /// <summary>Vừa ghi một lượt: chuyển tới danh sách có lượt đó, để khỏi tưởng chưa lưu.</summary>
        public void ShowSaved(bool exit)
        {
            Search.Text = "";
            (exit ? TabLeft : TabInside).IsChecked = true;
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
                ToastText.Text = "Đã cho ra: " + (v.Plates.Length > 0 ? v.Plates : v.FullName);
                Toast.Visibility = Visibility.Visible;
                _toast.Stop();
                _toast.Start();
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
            _toast.Stop();
            Toast.Visibility = Visibility.Collapsed;
        }

        private void NoteClick(object sender, RoutedEventArgs e)
        {
            var v = VisitOf(sender);
            var dialog = new PromptWindow("Ghi chú: " + (v.Plates.Length > 0 ? v.Plates : v.FullName), "Ghi chú", v.FullNote, null, "Lưu") { Owner = _main };
            dialog.Free.MaxLength = 500;
            if (dialog.ShowDialog() != true) return;
            // Đọc lại để không ghi đè thay đổi vừa có.
            var current = _main!.Store.Get(v.Id);
            if (current != null && Rules.Clean(current.FullNote) != dialog.Value)
            {
                current.VehicleNote = "";
                current.Note = dialog.Value;
                _main.Store.Update(current, _main.Guard, "Cập nhật ghi chú");
            }
            Reload();
        }

        private void EditClick(object sender, RoutedEventArgs e) => _main!.OpenEntry(EntryMode.Edit, VisitOf(sender));
        private void AgainClick(object sender, RoutedEventArgs e)
        {
            if (JustCheckedOut) return;
            _main!.OpenEntry(EntryMode.Again, VisitOf(sender));
        }
        private void NewPersonClick(object sender, RoutedEventArgs e) => _main!.OpenEntry(EntryMode.Person, null);
        private void NewGroupClick(object sender, RoutedEventArgs e) => _main!.OpenEntry(EntryMode.Group, null);
        private void NewExitClick(object sender, RoutedEventArgs e) => _main!.OpenEntry(EntryMode.ExitOnly, null);
        private void TabChanged(object sender, RoutedEventArgs e) => Reload();

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Reload();
        }
    }
}
