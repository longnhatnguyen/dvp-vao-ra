using System.Linq;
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
            var users = store.Users().Where(x => x.Active).ToList();
            Account.ItemsSource = users.Select(x => new Choice(x)).ToList();
            var last = store.Setting("lastuser", "");
            Account.SelectedIndex = System.Math.Max(0, users.FindIndex(x => x.UserName == last));
            Loaded += (s, e) => Password.Focus();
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
            var user = Account.SelectedItem is Choice choice ? _store.Login(choice.User.UserName, Password.Password) : null;
            if (user == null)
            {
                Error.Text = "Sai mật khẩu. Gõ lại (kiểm tra phím Caps Lock và bộ gõ tiếng Việt).";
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

        private sealed class Choice
        {
            public Choice(User user) => User = user;
            public User User { get; }
            public override string ToString() => $"{User.FullName} ({User.UserName})";
        }
    }
}
