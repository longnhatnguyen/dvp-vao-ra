using System.Windows;
using DvpGate.Core;

namespace DvpGate.App
{
    public partial class LoginWindow : Window
    {
        private readonly GateStore _store;

        public LoginWindow(GateStore store)
        {
            _store = store;
            InitializeComponent();
            // Điền sẵn người đăng nhập lần trước; người khác gõ đè lên.
            Account.Text = store.Setting("lastuser", "");
            Account.GotKeyboardFocus += (s, e) => Account.SelectAll();
            // Bấm chuột lần đầu cũng phải bôi đen, không thì chỗ bấm đặt lại con trỏ và tên mới bị nối vào tên cũ.
            Account.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (Account.IsKeyboardFocused) return;
                Account.Focus();
                e.Handled = true;
            };
            Loaded += (s, e) => { if (Account.Text.Length == 0) Account.Focus(); else Password.Focus(); };
        }

        public User? User { get; private set; }

        private void ChangeClick(object sender, RoutedEventArgs e)
        {
            var changing = NewPanel.Visibility != Visibility.Visible;
            NewPanel.Visibility = changing ? Visibility.Visible : Visibility.Collapsed;
            Ok.Content = changing ? "Đổi mật khẩu và đăng nhập" : "Đăng nhập";
            ChangeLink.Content = changing ? "Thôi không đổi" : "Đổi mật khẩu";
            Password.Focus();
        }

        private async void OkClick(object sender, RoutedEventArgs e)
        {
            if (!IsVisible || !Ok.IsEnabled) return;
            var name = Account.Text.Trim();
            var password = Password.Password;
            Error.Visibility = Visibility.Collapsed;
            // Chốt theo lúc bấm; trong lúc chờ không cho chuyển qua lại chế độ đổi mật khẩu.
            var changing = NewPanel.Visibility == Visibility.Visible;
            var changed = NewPassword.Password;
            ChangeLink.IsEnabled = false;
            User? user;
            try { user = await Busy.Run(Ok, "Đang đăng nhập…", () => _store.Login(name, password)); }
            finally { ChangeLink.IsEnabled = true; }
            // Bấm Thoát trong lúc chờ thì thôi.
            if (!IsVisible) return;
            if (user == null)
            {
                Error.Text = "Sai tài khoản hoặc mật khẩu. Kiểm tra phím Caps Lock và bộ gõ tiếng Việt.";
                Error.Visibility = Visibility.Visible;
                Password.Clear();
                Password.Focus();
                return;
            }
            if (changing)
            {
                // Enter theo thói quen khi chưa gõ mật khẩu mới không được biến nó thành trống.
                if (changed.Length == 0)
                {
                    Error.Text = "Gõ mật khẩu mới.";
                    Error.Visibility = Visibility.Visible;
                    NewPassword.Focus();
                    return;
                }
                ChangeLink.IsEnabled = false;
                try { await Busy.Run(Ok, "Đang đổi mật khẩu…", () => { _store.SaveUser(user, changed); return true; }); }
                finally { ChangeLink.IsEnabled = true; }
                if (!IsVisible) return;
            }
            _store.SetSetting("lastuser", user.UserName);
            User = user;
            DialogResult = true;
        }

    }
}
