using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DvpGate.App
{
    /// <summary>Chặn ký tự sai ngay khi gõ, và báo lỗi ngay dưới ô.</summary>
    public static class Input
    {
        /// <summary>Lớp ký tự được phép, viết kiểu regex: "0-9" hoặc "0-9:".</summary>
        public static readonly DependencyProperty AllowProperty = DependencyProperty.RegisterAttached(
            "Allow", typeof(string), typeof(Input), new PropertyMetadata(null, AllowChanged));

        public static string? GetAllow(DependencyObject o) => (string?)o.GetValue(AllowProperty);
        public static void SetAllow(DependencyObject o, string? value) => o.SetValue(AllowProperty, value);

        private static readonly DependencyProperty NoteProperty = DependencyProperty.RegisterAttached(
            "Note", typeof(TextBlock), typeof(Input));

        private static void AllowChanged(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            if (!(o is TextBox box) || e.OldValue != null) return;
            box.PreviewTextInput += (s, a) => a.Handled = !Allowed(box, a.Text);
            // Dấu cách không đi qua PreviewTextInput.
            box.PreviewKeyDown += (s, a) => { if (a.Key == Key.Space && !Allowed(box, " ")) a.Handled = true; };
            // Số chép từ danh bạ, Zalo hay kèm ký tự ẩn: lọc bỏ thay vì không dán gì.
            DataObject.AddPastingHandler(box, (s, a) =>
            {
                var text = a.DataObject.GetData(DataFormats.UnicodeText) as string ?? "";
                var kept = Regex.Replace(text.Replace('\u00A0', ' '), "[^" + GetAllow(box) + "]", "").Trim();
                if (kept.Length == 0) a.CancelCommand();
                else if (kept != text) a.DataObject = new DataObject(DataFormats.UnicodeText, kept);
            });
        }

        private static bool Allowed(TextBox box, string text) => Regex.IsMatch(text, "^[" + GetAllow(box) + "]*$");

        /// <summary>Tô đỏ ô và ghi lỗi ngay dưới; message null thì gỡ lỗi.</summary>
        public static void Error(Control control, string? message)
        {
            var note = (TextBlock?)control.GetValue(NoteProperty);
            if (message == null)
            {
                if (note != null) note.Visibility = Visibility.Collapsed;
                control.ClearValue(Control.BorderBrushProperty);
                return;
            }
            if (note == null)
            {
                // Ô giờ nằm trong hàng ngang: ghi lỗi ở khung dọc bao ngoài hàng đó.
                FrameworkElement line = control;
                while (line.Parent is FrameworkElement parent && !(parent is StackPanel p && p.Orientation == Orientation.Vertical))
                    line = parent;
                if (!(line.Parent is StackPanel panel)) return;
                note = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 3, 0, 0) };
                note.SetResourceReference(TextBlock.ForegroundProperty, "Bad");
                panel.Children.Insert(panel.Children.IndexOf(line) + 1, note);
                control.SetValue(NoteProperty, note);
            }
            note.Text = message;
            note.Visibility = Visibility.Visible;
            control.BorderBrush = (Brush)control.FindResource("Bad");
        }
    }
}
