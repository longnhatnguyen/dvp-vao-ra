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

        private void OkClick(object sender, RoutedEventArgs e)
        {
            if (!IsVisible) return;
            var user = _store.Login(Account.Text.Trim(), Password.Password);
            if (user == null)
            {
                Error.Text = "Sai tài khoản hoặc mật khẩu. Kiểm tra phím Caps Lock và bộ gõ tiếng Việt.";
                Error.Visibility = Visibility.Visible;
                Password.Clear();
                Password.Focus();
                return;
            }
            if (NewPanel.Visibility == Visibility.Visible)
            {
                // Enter theo thói quen khi chưa gõ mật khẩu mới không được biến nó thành trống.
                if (NewPassword.Password.Length == 0)
                {
                    Error.Text = "Gõ mật khẩu mới.";
                    Error.Visibility = Visibility.Visible;
                    NewPassword.Focus();
                    return;
                }
                _store.SaveUser(user, NewPassword.Password);
            }
            _store.SetSetting("lastuser", user.UserName);
            User = user;
            DialogResult = true;
        }

    }
}
