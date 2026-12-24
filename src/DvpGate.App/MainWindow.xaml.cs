using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DvpGate.Core;

namespace DvpGate.App
{
    public partial class MainWindow : Window
    {
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        private int _page;

        public MainWindow(GateStore store)
        {
            Store = store;
            InitializeComponent();
            Gate.Init(this);
            Log.Init(this);
            Setup.Init(this);
            Removed.Init(this);
            Show(0);
            SizeChanged += (s, e) => Arrange();
            Loaded += (s, e) =>
            {
                Backup();
                if (!SignIn()) Close();
            };
            // Máy ở cổng mở cả ngày đêm: làm mới giờ và sao lưu khi sang ngày.
            _timer.Tick += (s, e) => { Backup(); if (_page == 0) Gate.Reload(); };
            _timer.Start();
        }

        public GateStore Store { get; }
        public User? CurrentUser { get; private set; }
        /// <summary>Tên người trực ghi vào sổ.</summary>
        public string Guard => CurrentUser?.FullName ?? "";

        private bool _backingUp;

        private async void Backup()
        {
            if (_backingUp) return;
            _backingUp = true;
            // Chạy nền: ổ mạng hỏng không được làm đơ màn hình.
            try
            {
                var warning = await System.Threading.Tasks.Task.Run(() => Store.BackupIfDue());
                Title = "Ghi nhận vào ra · Cảng Đình Vũ" + (warning == null ? "" : " · CHƯA SAO LƯU ĐƯỢC (xem Cài đặt)");
                Setup.BackupWarning = warning;
            }
            finally
            {
                // Lỗi ngoài dự kiến vẫn không được làm dừng việc sao lưu về sau.
                _backingUp = false;
            }
        }

        /// <summary>Che màn hình rồi hỏi đăng nhập; false là người dùng chọn thoát.</summary>
        private bool SignIn()
        {
            Lock.Visibility = Visibility.Visible;
            var dialog = new LoginWindow(Store) { Owner = this };
            if (dialog.ShowDialog() != true) return false;
            CurrentUser = dialog.User;
            // Nạp sẵn danh sách đơn vị ở nền để lần mở form đầu tiên khỏi chờ.
            System.Threading.Tasks.Task.Run(() => Store.Companies());
            NavSetup.Visibility = CurrentUser!.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
            Lock.Visibility = Visibility.Collapsed;
            Show(0);
            return true;
        }

        /// <summary>Vừa sửa tài khoản: người đang đăng nhập có thể đã đổi tên, mất quyền hoặc bị khoá.</summary>
        public void ReloadUser()
        {
            var fresh = Store.Users().FirstOrDefault(x => x.Id == CurrentUser?.Id);
            if (fresh == null || !fresh.Active) { Logout(); return; }
            CurrentUser = fresh;
            NavSetup.Visibility = fresh.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
            if (!fresh.IsAdmin) Show(0);
            else ShowGuard();
        }

        private void ShowGuard()
        {
            GuardLabel.Text = Guard.Length == 0 ? "—" : Guard;
            var words = Guard.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Initials.Text = words.Length == 0 ? "?" : (words[0].Substring(0, 1) + (words.Length > 1 ? words[words.Length - 1].Substring(0, 1) : "")).ToUpper();
        }

        public void Refresh()
        {
            GateLabel.Text = Store.GateName;
            ShowGuard();
            if (_page == 0) Gate.Reload();
            else if (_page == 1) Log.Reload();
            else if (_page == 2) Setup.Reload();
            else Removed.Reload();
        }

        /// <summary>Cửa sổ hẹp: thanh bên chỉ còn biểu tượng.</summary>
        private void Arrange()
        {
            var narrow = ActualWidth < 1180;
            SideColumn.Width = new GridLength(narrow ? 72 : 224);
            var full = narrow ? Visibility.Collapsed : Visibility.Visible;
            LogoText.Visibility = NavGateText.Visibility = NavLogText.Visibility = NavDeletedText.Visibility = NavSetupText.Visibility = full;
            // Đã có chữ thì không bật chú thích nổi: nó che mất mục bên dưới.
            foreach (var button in new[] { NavGate, NavLog, NavDeleted, NavSetup }) ToolTipService.SetIsEnabled(button, narrow);
            Ship.Visibility = narrow || ActualHeight < 600 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Show(int page)
        {
            if (page == 1 && _page != 1) Log.ResetDates();
            _page = page;
            PageTitle.Text = page == 0 ? "Cổng" : page == 1 ? "Sổ theo dõi khách ra vào" : page == 2 ? "Cài đặt" : "Danh sách đã xoá";
            var views = new FrameworkElement[] { Gate, Log, Setup, Removed };
            var buttons = new[] { NavGate, NavLog, NavSetup, NavDeleted };
            for (var i = 0; i < 4; i++)
            {
                views[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
                buttons[i].Background = i == page ? new SolidColorBrush(Color.FromRgb(0xdf, 0xe9, 0xf8)) : Brushes.Transparent;
                buttons[i].BorderBrush = Brushes.Transparent;
                buttons[i].Foreground = (Brush)FindResource("Text");
                buttons[i].HorizontalContentAlignment = HorizontalAlignment.Left;
                buttons[i].Padding = new Thickness(12);
                buttons[i].Margin = new Thickness(0, 0, 0, 4);
            }
            Refresh();
        }

        private void Navigate(object sender, RoutedEventArgs e) => Show(int.Parse((string)((Button)sender).Tag));

        // Chỉ hỏi khi người trực tự bấm; tài khoản bị khoá thì Logout chạy thẳng.
        private void LogoutClick(object sender, RoutedEventArgs e)
        {
            if (MessageWindow.Confirm(this, "Đăng xuất?", "Sổ đã được lưu. Bạn muốn ghi tiếp hay đăng xuất?", "Đăng xuất", "Ghi tiếp")) Logout();
        }

        private void Logout()
        {
            // Người đăng nhập sau không được "Hoàn tác" lượt của người trước.
            CurrentUser = null;
            Gate.HideToast();
            if (!SignIn()) Close();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            // Đang che màn chờ thoát: nuốt cả Enter, Tab để không bấm được nút nằm dưới.
            if (Working.Visibility == Visibility.Visible) { e.Handled = true; return; }
            if (CurrentUser == null) return;
            if (e.Key == Key.F3)
            {
                e.Handled = true;
                Show(0);
                OpenExit();
                return;
            }
            var mode = e.Key == Key.F2 ? EntryMode.Person : (EntryMode?)null;
            if (mode == null) return;
            e.Handled = true;
            Show(0);
            OpenEntry(mode.Value, null);
        }

        public void OpenExit()
        {
            var dialog = new ExitWindow(this) { Owner = this };
            Veil.Visibility = Visibility.Visible;
            try
            {
                if (dialog.ShowDialog() != true) return;
            }
            finally
            {
                Veil.Visibility = Visibility.Collapsed;
            }
            if (dialog.NewEntry != null) OpenEntry(EntryMode.ExitOnly, null, dialog.NewEntry);
            else
            {
                if (dialog.CheckedOut != null) Gate.ShowCheckedOut(dialog.CheckedOut);
                Refresh();
            }
        }

        public void OpenEntry(EntryMode mode, Visit? source, string plate = "")
        {
            Veil.Visibility = Visibility.Visible;
            try
            {
                var entry = new EntryWindow(this, mode, source, plate) { Owner = this };
                if (entry.ShowDialog() != true) return;
                if (entry.CheckedOut != null) Gate.ShowCheckedOut(entry.CheckedOut);
                else if (mode != EntryMode.Edit && _page == 0) Gate.ShowSaved(mode == EntryMode.ExitOnly);
                Refresh();
            }
            finally
            {
                Veil.Visibility = Visibility.Collapsed;
            }
        }

        private bool _backedUp;

        /// <summary>Sao lưu lần cuối ở nền, hiện vòng xoay rồi mới đóng.</summary>
        private async void BackupThenClose()
        {
            WorkingText.Text = "Đang sao lưu trước khi thoát…";
            Working.Visibility = Visibility.Visible;
            _timer.Stop();
            try
            {
                var backup = System.Threading.Tasks.Task.Run(() => Store.BackupIfDue(true));
                await System.Threading.Tasks.Task.Delay(400);
                // Ổ mạng treo thì không được quay mãi. Bỏ ngang không hỏng bản cũ vì ghi ra file tạm trước.
                var done = await System.Threading.Tasks.Task.WhenAny(backup, System.Threading.Tasks.Task.Delay(TimeSpan.FromMinutes(3))) == backup;
                var warning = done ? await backup : "Sao lưu quá lâu nên đã bỏ qua.";
                if (warning != null && !App.SessionIsEnding) MessageWindow.Tell(this, "Chưa sao lưu được", warning, true);
            }
            finally
            {
                // Sao lưu lỗi cũng phải thoát được.
                _backedUp = true;
                Close();
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (_backedUp) return;
            // Đang sao lưu mà bấm ✕ nữa thì chờ. Windows tắt máy giữa chừng thì xuống dưới sao lưu tại chỗ.
            if (Working.Visibility == Visibility.Visible && !App.SessionIsEnding) { e.Cancel = true; return; }
            // Thoát giữa lúc đang xuất thì không có file mà cũng không ai báo.
            if (Log.Exporting && !App.SessionIsEnding)
            {
                e.Cancel = true;
                MessageWindow.Tell(this, "Đang xuất file", "Chờ xuất xong rồi hãy thoát.");
                return;
            }
            // Đã đăng nhập mà bấm ✕ thì hỏi lại. Thoát từ hộp đăng nhập hay Windows tắt máy thì đóng luôn.
            if (CurrentUser != null && !App.SessionIsEnding)
            {
                if (!MessageWindow.Confirm(this, "Thoát phần mềm?", "Sổ đã được lưu. Bạn muốn ghi tiếp hay thoát?", "Thoát", "Ghi tiếp"))
                {
                    e.Cancel = true;
                    return;
                }
            }
            // Windows đang tắt máy thì không được hoãn: sao lưu ngay tại chỗ.
            if (App.SessionIsEnding)
            {
                _timer.Stop();
                Store.BackupIfDue(true);
                return;
            }
            e.Cancel = true;
            // Không gọi Close lại ngay trong lúc đang đóng.
            Dispatcher.BeginInvoke(new Action(BackupThenClose));
        }
    }
}
