using System;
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
            foreach (var shift in store.Shifts.Shifts) AddShiftRow(shift.Name, shift.Start.ToString("hh\\:mm"));
            ShiftError.Visibility = Visibility.Collapsed;
            FillAccounts();
            Fill(Purposes, Catalog.Purposes);
        }

        private void AddShiftRow(string name, string start)
        {
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var remove = new Button { Content = "Bỏ", Margin = new Thickness(6, 0, 0, 0) };
            var time = new TextBox { Text = start, Width = 80, MaxLength = 5, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Giờ bắt đầu, ví dụ 07:00" };
            Input.SetAllow(time, "0-9:h");
            remove.Click += (s, e) => ShiftRows.Children.Remove(row);
            DockPanel.SetDock(remove, Dock.Right);
            DockPanel.SetDock(time, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(time);
            row.Children.Add(new TextBox { Text = name, MaxLength = 30, ToolTip = "Tên ca" });
            ShiftRows.Children.Add(row);
        }

        private void AddShiftClick(object sender, RoutedEventArgs e) => AddShiftRow("", "");

        /// <summary>Danh sách ca đang gõ; null khi còn chỗ sai (đã báo).</summary>
        private ShiftPlan? ReadShifts()
        {
            var list = new List<(string, TimeSpan)>();
            string? problem = null;
            foreach (var row in ShiftRows.Children.OfType<DockPanel>())
            {
                var boxes = row.Children.OfType<TextBox>().ToList();
                if (VnTime.TryParseTime(boxes[0].Text, out var start)) list.Add((boxes[1].Text, start));
                else problem = "Giờ bắt đầu ca ghi dạng 07:00.";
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

        private void SaveClick(object sender, RoutedEventArgs e)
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
            BackupWarning = store.BackupIfDue();
            _main.Refresh();
        }

        private void BackupClick(object sender, RoutedEventArgs e)
        {
            try
            {
                var path = _main!.Store.Backup(_main.Store.BackupDir);
                var second = _main.Store.Setting("backup2", "");
                if (second.Length > 0) _main.Store.Backup(second);
                BackupWarning = null;
                MessageBox.Show(_main, "Đã sao lưu: " + path, "Sao lưu");
            }
            catch (Exception ex)
            {
                MessageBox.Show(_main!, "Sao lưu lỗi: " + ex.Message, "Sao lưu", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }
}
