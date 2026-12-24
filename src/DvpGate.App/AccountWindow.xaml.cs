using System.Windows;
using DvpGate.Core;

namespace DvpGate.App
{
    public partial class AccountWindow : Window
    {
        private readonly GateStore _store;
        private readonly User _user;

        public AccountWindow(GateStore store, User? editing)
        {
            _store = store;
            _user = editing?.Clone() ?? new User();
            InitializeComponent();
            Title = editing == null ? "Thêm tài khoản" : "Sửa tài khoản";
            PasswordLabel.Text = editing == null ? "Mật khẩu" : "Mật khẩu mới (để trống = giữ nguyên)";
            FullName.Text = _user.FullName;
            UserName.Text = _user.UserName;
            IsAdmin.IsChecked = _user.IsAdmin;
            InUse.IsChecked = _user.Active;
            Loaded += (s, e) => FullName.Focus();
        }

        private bool _saving;

        // Đang ghi mà đóng thì tài khoản vẫn lưu nhưng màn Cài đặt không biết để nạp lại.
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (_saving) e.Cancel = true;
        }

        private async void OkClick(object sender, RoutedEventArgs e)
        {
            if (!IsVisible || !Ok.IsEnabled) return;
            var draft = _user.Clone();
            draft.FullName = FullName.Text;
            draft.UserName = UserName.Text;
            draft.IsAdmin = IsAdmin.IsChecked == true;
            draft.Active = InUse.IsChecked == true;
            var keep = draft.Id.Length > 0 && Password.Password.Length == 0;
            try
            {
                var password = keep ? null : Password.Password;
                _saving = true;
                try { await Busy.Run(Ok, "Đang lưu…", () => { _store.SaveUser(draft, password); return true; }); }
                finally { _saving = false; }
                // Cửa sổ chính đóng thì hộp này đóng theo, không đặt kết quả được nữa.
                if (IsVisible) DialogResult = true;
            }
            catch (GateValidationException ex)
            {
                Error.Text = ex.Message;
                Error.Visibility = Visibility.Visible;
            }
        }
    }
}
