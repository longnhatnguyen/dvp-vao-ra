using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DvpGate.Core;

namespace DvpGate.App
{
    public partial class SetupView : UserControl
    {
        private MainWindow? _main;

        public SetupView() => InitializeComponent();

        public void Init(MainWindow main) => _main = main;

        public string? BackupWarning
        {
            set => Warning.Text = value ?? "";
        }

        public void Reload()
        {
            if (_main == null) return;
            var store = _main.Store;
            Input.Error(GateName, null);
            Input.Error(Hours, null);
            GateName.Text = store.GateName;
            Hours.Text = store.OverstayHours.ToString();
            Backup2.Text = store.Setting("backup2", "");
            Info.Text = "Dữ liệu: " + store.DbPath + "\nSao lưu hằng ngày: " + store.BackupDir;
            ShiftRows.Children.Clear();
            foreach (var shift in store.Shifts.Shifts) AddShiftRow(shift.Name, shift.Start.ToString("hh\\:mm"), shift.End.ToString("hh\\:mm"));
            ShiftError.Visibility = Visibility.Collapsed;
            FillAccounts();
            Fill(Purposes, Catalog.Purposes);
        }

        private sealed class ShiftInput
        {
            public ShiftInput(TextBox name, TimeBox from, TimeBox to) { Name = name; From = from; To = to; }
            public TextBox Name { get; }
            public TimeBox From { get; }
            public TimeBox To { get; }
        }

        // Một ca một dòng: tên, từ, đến, Bỏ.
        private void AddShiftRow(string name, string start, string end)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var remove = new Button { Content = "Bỏ", Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 6, 10, 6) };
            remove.Click += (s, e) => { ShiftRows.Children.Remove(row); ShowShiftNotes(); };

            TimeBox Time(string value, string caption)
            {
                var box = new TimeBox { Caption = caption, Text = value, Width = 76, Margin = new Thickness(6, 0, 0, 0) };
                box.Changed += (s, e) => ShowShiftNotes();
                return box;
            }

            var from = Time(start, "Giờ từ");
            var to = Time(end, "Giờ đến");
            var title = new TextBox { Text = name, MaxLength = 30, ToolTip = "Tên ca" };
            DockPanel.SetDock(remove, Dock.Right);
            DockPanel.SetDock(to, Dock.Right);
            DockPanel.SetDock(from, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(to);
            row.Children.Add(from);
            row.Children.Add(title);
            row.Tag = new ShiftInput(title, from, to);
            ShiftRows.Children.Add(row);
            ShowShiftNotes();
        }

        private IEnumerable<ShiftInput> ShiftInputs => ShiftRows.Children.OfType<DockPanel>().Select(x => (ShiftInput)x.Tag);

        /// <summary>Nhắc ngay khi gõ: ca quá 12 tiếng, khoảng giờ không thuộc ca nào.</summary>
        private void ShowShiftNotes()
        {
            var spans = new List<(TimeSpan, TimeSpan)>();
            var notes = new List<string>();
            var complete = true;
            foreach (var row in ShiftInputs)
            {
                if (!VnTime.TryParseTime(row.From.Text, out var from) || !VnTime.TryParseTime(row.To.Text, out var to)) { complete = false; continue; }
                spans.Add((from, to));
                if (ShiftPlan.Length(from, to) > ShiftPlan.MaxLength) notes.Add($"{row.Name.Text.Trim()} dài quá 12 tiếng.");
            }
            // Còn ô chưa gõ xong hoặc còn ca sai thì chưa nhắc giờ hở.
            var gaps = complete && notes.Count == 0 ? ShiftPlan.Gaps(spans) : new List<string>();
            if (gaps.Count > 0) notes.Add("Lưu ý: " + string.Join(", ", gaps) + " không thuộc ca nào, lượt trong giờ đó chỉ thấy khi xem Cả ngày.");
            ShiftGaps.Text = string.Join("\n", notes);
            ShiftGaps.Visibility = notes.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void AddShiftClick(object sender, RoutedEventArgs e) => AddShiftRow("", "", "");

        /// <summary>Danh sách ca đang gõ; null khi còn chỗ sai (đã báo).</summary>
        private ShiftPlan? ReadShifts()
        {
            var list = new List<(string, TimeSpan, TimeSpan)>();
            string? problem = null;
            foreach (var row in ShiftInputs)
            {
                if (VnTime.TryParseTime(row.From.Text, out var from) && VnTime.TryParseTime(row.To.Text, out var to)) list.Add((row.Name.Text, from, to));
                else problem = "Gõ giờ từ và giờ đến cho mỗi ca, ví dụ 07:00.";
            }
            problem = problem ?? ShiftPlan.Problem(list);
            ShiftError.Text = problem ?? "";
            ShiftError.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
            return problem == null ? ShiftPlan.Create(list) : null;
        }

        private void FillAccounts()
        {
            Accounts.Children.Clear();
            foreach (var user in _main!.Store.Users())
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 4, 0) };
                var button = new Button { Content = "Sửa", Padding = new Thickness(10, 3, 10, 3), MinHeight = 34, MinWidth = 56 };
                button.Click += (s, e) => EditAccount(user);
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = user.FullName, TextTrimming = TextTrimming.CharacterEllipsis, TextDecorations = user.Active ? null : TextDecorations.Strikethrough });
                text.Children.Add(new TextBlock
                {
                    Text = user.UserName + (user.IsAdmin ? " · Admin" : " · Bảo vệ") + (user.Active ? "" : " · đã khoá"),
                    FontSize = 13, Foreground = (Brush)FindResource("Muted"), TextTrimming = TextTrimming.CharacterEllipsis,
                });
                row.Children.Add(text);
                Accounts.Children.Add(new Border { Child = row, Padding = new Thickness(0, 4, 0, 4), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = (Brush)FindResource("Border") });
            }
        }

        private void AddAccountClick(object sender, RoutedEventArgs e) => EditAccount(null);

        private void EditAccount(User? user)
        {
            // Chỉ dựng lại danh sách tài khoản, giữ các ô đang gõ dở bên trái.
            if (new AccountWindow(_main!.Store, user) { Owner = _main }.ShowDialog() != true) return;
            FillAccounts();
            _main.ReloadUser();
        }

        private void Fill(Panel panel, Catalog catalog)
        {
            panel.Children.Clear();
            foreach (var item in _main!.Store.Items(catalog))
            {
                var row = new DockPanel { Margin = new Thickness(0, 0, 4, 0) };
                var button = new Button { Content = item.Active ? "Ẩn" : "Hiện", Padding = new Thickness(10, 3, 10, 3), MinHeight = 30, MinWidth = 56 };
                button.Click += (s, e) => { _main.Store.SetItemActive(catalog, item.Id, !item.Active); Fill(panel, catalog); };
                DockPanel.SetDock(button, Dock.Right);
                row.Children.Add(button);
                row.Children.Add(new TextBlock
                {
                    Text = item.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = item.Active ? (Brush)FindResource("Text") : (Brush)FindResource("Muted"),
                    TextDecorations = item.Active ? null : TextDecorations.Strikethrough,
                });
                panel.Children.Add(new Border { Child = row, Padding = new Thickness(0, 4, 0, 4), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = (Brush)FindResource("Border") });
            }
        }

        private void AddClick(object sender, RoutedEventArgs e)
        {
            _main!.Store.AddItem(Catalog.Purposes, NewPurpose.Text);
            NewPurpose.Text = "";
            // Không Reload cả trang: sẽ mất tên cổng, ca trực đang gõ chưa lưu.
            Fill(Purposes, Catalog.Purposes);
        }

        private async void SaveClick(object sender, RoutedEventArgs e)
        {
            var store = _main!.Store;
            var gate = Rules.Clean(GateName.Text);
            var valid = int.TryParse(Hours.Text.Trim(), out var h) && h >= 1 && h <= 168;
            Input.Error(GateName, gate.Length > 0 ? null : "Nhập tên cổng.");
            Input.Error(Hours, valid ? null : "Số giờ từ 1 đến 168.");
            var plan = ReadShifts();
            if (gate.Length == 0 || !valid || plan == null) return;
            store.SetSetting("shifts", plan.Serialize());
            store.SetSetting("gate", gate);
            store.SetSetting("hours", h.ToString());
            store.SetSetting("backup2", Backup2.Text.Trim());
            // USB, ổ mạng chậm: sao lưu ở nền, nút hiện vòng xoay.
            BackupWarning = await Busy.Run(SaveSettings, "Đang lưu…", () => store.BackupIfDue());
            _main.Refresh();
        }

        private void PickBackupClick(object sender, RoutedEventArgs e)
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Chọn ổ USB, ổ mạng hoặc thư mục để giữ thêm một bản sao lưu.",
                // Mở ra là thấy ngay các ổ đĩa.
                RootFolder = Environment.SpecialFolder.MyComputer,
                SelectedPath = Backup2.Text.Trim(),
            };
            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            var path = dialog.SelectedPath;
            // Chọn cả ổ thì gom vào một thư mục, không để file nằm lẫn ở gốc ổ.
            Backup2.Text = string.Equals(path, Path.GetPathRoot(path), StringComparison.OrdinalIgnoreCase) ? Path.Combine(path, "SaoLuuVaoRa") : path;
        }

        private async void BackupClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var store = _main!.Store;
                var path = await Busy.Run(BackupNow, "Đang sao lưu…", () =>
                {
                    var saved = store.Backup(store.BackupDir);
                    var second = store.Setting("backup2", "");
                    if (second.Length > 0) store.Backup(second);
                    return saved;
                });
                BackupWarning = null;
                MessageWindow.Tell(_main, "Đã sao lưu", path);
            }
            catch (Exception ex)
            {
                MessageWindow.Tell(_main!, "Sao lưu lỗi", ex.Message, true);
            }
        }
    }
}
