using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DvpGate.App
{
    /// <summary>Gõ giờ : phút, dấu ":" đứng sẵn ở giữa. Gõ đủ hai số giờ thì tự sang phút.</summary>
    public partial class TimeBox : UserControl
    {
        public TimeBox()
        {
            InitializeComponent();
            Wire(Hour, 23);
            Wire(Minute, 59);
            Hour.TextChanged += (s, e) => { if (Hour.IsKeyboardFocused && Hour.Text.Length == 2) Minute.Focus(); };
            // Xoá lùi ở ô phút đang trống thì quay về ô giờ.
            Minute.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Back || Minute.Text.Length > 0) return;
                Hour.Focus();
                e.Handled = true;
            };
            IsKeyboardFocusWithinChanged += (s, e) =>
                Frame.BorderBrush = (Brush)FindResource(IsKeyboardFocusWithin ? "Accent" : "Border2");
        }

        public event EventHandler? Changed;

        /// <summary>Tên cho trình đọc màn hình và kiểm thử, ví dụ "Giờ từ".</summary>
        public string Caption
        {
            set
            {
                AutomationProperties.SetName(Hour, value + " giờ");
                AutomationProperties.SetName(Minute, value + " phút");
                ToolTip = value;
            }
        }

        /// <summary>"HH:mm"; rỗng khi chưa gõ giờ. Bỏ trống phút là 00.</summary>
        public string Text
        {
            get => Hour.Text.Length == 0 ? "" : Hour.Text.PadLeft(2, '0') + ":" + (Minute.Text.Length == 0 ? "00" : Minute.Text.PadLeft(2, '0'));
            set
            {
                var parts = (value ?? "").Split(':');
                Hour.Text = parts.Length == 2 ? parts[0] : "";
                Minute.Text = parts.Length == 2 ? parts[1] : "";
            }
        }

        private void Wire(TextBox box, int max)
        {
            // Chỉ nhận số, và không cho gõ quá 23 giờ hay 59 phút.
            box.PreviewTextInput += (s, e) =>
            {
                var next = box.Text.Remove(box.SelectionStart, box.SelectionLength).Insert(box.SelectionStart, e.Text);
                e.Handled = !e.Text.All(char.IsDigit) || next.Length > 2 || int.Parse(next) > max;
            };
            DataObject.AddPastingHandler(box, (s, e) => e.CancelCommand());
            box.GotKeyboardFocus += (s, e) => box.SelectAll();
            box.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (box.IsKeyboardFocused) return;
                box.Focus();
                e.Handled = true;
            };
            box.LostKeyboardFocus += (s, e) => { if (box.Text.Length == 1) box.Text = "0" + box.Text; };
            box.TextChanged += (s, e) => Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
