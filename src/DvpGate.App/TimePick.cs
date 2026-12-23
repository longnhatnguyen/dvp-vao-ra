using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DvpGate.Core;

namespace DvpGate.App
{
    /// <summary>Chọn giờ, phút (24 giờ) và nút đồng hồ lấy giờ hiện tại. "--" là để trống.</summary>
    public sealed class TimePick : UserControl
    {
        private const string Blank = "--";
        private readonly ComboBox _hour = Box(24);
        private readonly ComboBox _minute = Box(60);
        private readonly Button _clear;
        private bool _setting;

        public TimePick()
        {
            // Focus() khi có lỗi được chuyển vào ô giờ; Tab thì đi thẳng vào hai ô.
            IsTabStop = false;
            var now = new Button
            {
                Width = 36, IsTabStop = false, Focusable = false, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), ToolTip = "Lấy giờ hiện tại",
                Content = new Path
                {
                    Data = Geometry.Parse("M9,1 A8,8 0 1 1 8.99,1 M9,5 V9 L12,11"), StrokeThickness = 1.7, Width = 18, Height = 18,
                    Stroke = (Brush)Application.Current.FindResource("Brand"),
                },
            };
            AutomationProperties.SetName(now, "Lấy giờ hiện tại");
            now.Click += (s, e) => NowClicked?.Invoke(this, EventArgs.Empty);

            _clear = new Button
            {
                Width = 36, IsTabStop = false, Focusable = false, Padding = new Thickness(0), Margin = new Thickness(4, 0, 0, 0),
                Content = "✕", ToolTip = "Xoá giờ (để trống)", Visibility = Visibility.Collapsed,
            };
            AutomationProperties.SetName(_clear, "Xoá giờ");
            _clear.Click += (s, e) => ClearClicked?.Invoke(this, EventArgs.Empty);
            Changed += (s, e) => ShowClear();

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(_hour);
            row.Children.Add(new TextBlock { Text = ":", FontWeight = FontWeights.Bold, Margin = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(_minute);
            row.Children.Add(now);
            row.Children.Add(_clear);
            Content = row;

            _hour.SelectionChanged += (s, e) => Picked(_hour, _minute);
            _minute.SelectionChanged += (s, e) => Picked(_minute, _hour);
            Loaded += (s, e) =>
            {
                AutomationProperties.SetName(_hour, Name + " giờ");
                AutomationProperties.SetName(_minute, Name + " phút");
            };
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            if (e.NewFocus == this) _hour.Focus();
        }

        /// <summary>Viền đỏ báo lỗi đặt lên TimePick thì tô cả hai ô.</summary>
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != BorderBrushProperty || _hour == null) return;
            foreach (var box in new[] { _hour, _minute })
            {
                if (ReadLocalValue(BorderBrushProperty) == DependencyProperty.UnsetValue) box.ClearValue(BorderBrushProperty);
                else box.BorderBrush = BorderBrush;
            }
        }

        public event EventHandler? NowClicked;
        public event EventHandler? ClearClicked;

        private bool _clearable;

        /// <summary>Có nút ✕ cạnh đồng hồ; chỉ hiện khi đã có giờ nhưng vẫn giữ chỗ.</summary>
        public bool Clearable
        {
            get => _clearable;
            set { _clearable = value; ShowClear(); }
        }

        private void ShowClear() =>
            _clear.Visibility = !Clearable ? Visibility.Collapsed : Text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        public event EventHandler? Changed;

        /// <summary>"HH:mm", hoặc rỗng khi chưa chọn.</summary>
        public string Text
        {
            get => _hour.SelectedIndex > 0 && _minute.SelectedIndex > 0 ? $"{_hour.SelectedItem}:{_minute.SelectedItem}" : "";
            set
            {
                var known = VnTime.TryParseTime(value, out var time);
                _setting = true;
                _hour.SelectedIndex = known ? time.Hours + 1 : 0;
                _minute.SelectedIndex = known ? time.Minutes + 1 : 0;
                _setting = false;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>Chọn một ô thì ô kia tự là 00; bỏ một ô thì bỏ cả hai.</summary>
        private void Picked(ComboBox from, ComboBox other)
        {
            if (_setting) return;
            _setting = true;
            if (from.SelectedIndex > 0 && other.SelectedIndex <= 0) other.SelectedIndex = 1;
            else if (from.SelectedIndex == 0) other.SelectedIndex = 0;
            _setting = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private static ComboBox Box(int count)
        {
            var box = new ComboBox
            {
                Width = 66, SelectedIndex = 0, IsTextSearchEnabled = false,
                ItemsSource = new[] { Blank }.Concat(Enumerable.Range(0, count).Select(i => i.ToString("00"))).ToList(),
            };

            // Gõ "7" là 07; gõ tiếp trong 1,5 giây thì ghép thành hai chữ số.
            var typed = "";
            var at = DateTime.MinValue;
            box.PreviewTextInput += (s, e) =>
            {
                if (e.Text.Length != 1 || !char.IsDigit(e.Text[0])) return;
                var joined = DateTime.UtcNow - at < TimeSpan.FromSeconds(1.5) ? typed + e.Text : e.Text;
                typed = joined.Length <= 2 && int.Parse(joined) < count ? joined : e.Text;
                at = DateTime.UtcNow;
                box.SelectedIndex = int.Parse(typed) + 1;
                e.Handled = true;
            };

            // Lăn chuột trên ô đang đóng thì cuộn form, không lặng lẽ đổi giờ.
            box.PreviewMouseWheel += (s, e) =>
            {
                if (box.IsDropDownOpen) return;
                e.Handled = true;
                (box.Parent as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
            };
            return box;
        }
    }
}
