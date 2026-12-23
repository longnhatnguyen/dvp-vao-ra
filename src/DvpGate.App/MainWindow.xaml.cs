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
                Title = "Vào ra cổng · Cảng Đình Vũ" + (warning == null ? "" : " · CHƯA SAO LƯU ĐƯỢC (xem Cài đặt)");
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
            else Setup.Reload();
        }

        /// <summary>Cửa sổ hẹp: thanh bên chỉ còn biểu tượng.</summary>
        private void Arrange()
        {
            var narrow = ActualWidth < 1180;
            SideColumn.Width = new GridLength(narrow ? 72 : 224);
            var full = narrow ? Visibility.Collapsed : Visibility.Visible;
            LogoText.Visibility = NavGateText.Visibility = NavLogText.Visibility = NavSetupText.Visibility = full;
            Ship.Visibility = narrow || ActualHeight < 600 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void Show(int page)
        {
            if (page == 1 && _page != 1) Log.ResetDates();
            _page = page;
            PageTitle.Text = page == 0 ? "Cổng" : page == 1 ? "Sổ theo dõi khách ra vào" : "Cài đặt";
            var views = new FrameworkElement[] { Gate, Log, Setup };
            var buttons = new[] { NavGate, NavLog, NavSetup };
            for (var i = 0; i < 3; i++)
            {
                views[i].Visibility = i == page ? Visibility.Visible : Visibility.Collapsed;
                buttons[i].Background = i == page ? new SolidColorBrush(Color.FromRgb(0x3b, 0x2d, 0x7d)) : Brushes.Transparent;
                buttons[i].BorderBrush = i == page ? (Brush)FindResource("Accent") : Brushes.Transparent;
                buttons[i].BorderThickness = new Thickness(4, 0, 0, 0);
                buttons[i].Foreground = i == page ? Brushes.White : new SolidColorBrush(Color.FromRgb(0xd6, 0xd3, 0xea));
                buttons[i].HorizontalContentAlignment = HorizontalAlignment.Left;
                buttons[i].Padding = new Thickness(12);
                buttons[i].Margin = new Thickness(0, 0, 0, 4);
            }
            Refresh();
        }

        private void Navigate(object sender, RoutedEventArgs e) => Show(int.Parse((string)((Button)sender).Tag));

        private void LogoutClick(object sender, RoutedEventArgs e) => Logout();

        private void Logout()
        {
            // Người đăng nhập sau không được "Hoàn tác" lượt của người trước.
            Gate.HideToast();
            CurrentUser = null;
            if (!SignIn()) Close();
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (CurrentUser == null) return;
            var mode = e.Key == Key.F2 ? EntryMode.Person : e.Key == Key.F3 ? EntryMode.Group : e.Key == Key.F4 ? EntryMode.ExitOnly : (EntryMode?)null;
            if (mode == null) return;
            e.Handled = true;
            Show(0);
            OpenEntry(mode.Value, null);
        }

        public void OpenEntry(EntryMode mode, Visit? source)
        {
            Veil.Visibility = Visibility.Visible;
            try
            {
                if (new EntryWindow(this, mode, source) { Owner = this }.ShowDialog() != true) return;
                if (mode != EntryMode.Edit && _page == 0) Gate.ShowSaved(mode == EntryMode.ExitOnly);
                Refresh();
            }
            finally
            {
                Veil.Visibility = Visibility.Collapsed;
            }
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            _timer.Stop();
            base.OnClosing(e);
            Store.BackupIfDue(true);
        }
    }
}
