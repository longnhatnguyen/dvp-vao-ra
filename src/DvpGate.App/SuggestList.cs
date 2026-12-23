using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace DvpGate.App
{
    /// <summary>
    /// Danh sách gợi ý xổ dưới ô gõ. Con trỏ luôn ở trong ô (bộ gõ tiếng Việt không bị ngắt),
    /// gõ mới hoàn toàn vẫn được.
    /// </summary>
    public static class SuggestList
    {
        public static void Attach(TextBox box, Func<string, List<string>> find)
        {
            var list = new ListBox { Focusable = false, BorderThickness = new Thickness(0), MaxHeight = 260 };
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            list.ItemContainerStyle = (Style)box.FindResource("SuggestItem");

            var frame = new Border
            {
                Background = Brushes.White, BorderBrush = (Brush)box.FindResource("Border2"), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Padding = new Thickness(4), Margin = new Thickness(0, 4, 0, 0), Child = list,
            };
            var popup = new Popup { PlacementTarget = box, Placement = PlacementMode.Bottom, AllowsTransparency = true, Child = frame };

            void Show(string term)
            {
                var found = find(term);
                list.ItemsSource = found;
                list.SelectedIndex = -1;
                frame.Width = box.ActualWidth;
                TextElement.SetFontFamily(frame, box.FontFamily);
                TextElement.SetFontSize(frame, box.FontSize);
                // Đã gõ đúng y một tên duy nhất thì không còn gì để gợi ý.
                popup.IsOpen = found.Count > 0 && !(found.Count == 1 && found[0] == box.Text);
            }

            // Đang gõ dở thì lọc theo chữ đã gõ; ô trống hay đã đủ một tên thì xổ cả danh sách để đổi.
            void Open() => Show(find(box.Text).Contains(box.Text) ? "" : box.Text);

            void Take(string value)
            {
                box.Text = value;
                box.CaretIndex = value.Length;
                popup.IsOpen = false;
            }

            box.TextChanged += (s, e) => { if (box.IsKeyboardFocused) Show(box.Text); };
            // Bấm chuột vào ô: xổ cả danh sách để chọn luôn, khỏi gõ.
            box.PreviewMouseLeftButtonUp += (s, e) => Open();
            box.LostKeyboardFocus += (s, e) => popup.IsOpen = false;
            box.Loaded += (s, e) =>
            {
                var window = Window.GetWindow(box);
                if (window == null) return;
                window.LocationChanged += (a, b) => popup.IsOpen = false;
                window.Deactivated += (a, b) => popup.IsOpen = false;
                // Cuộn form hay bấm chỗ khác thì đóng, kẻo danh sách đứng che ô bên dưới.
                window.PreviewMouseWheel += (a, b) => popup.IsOpen = false;
                window.PreviewMouseDown += (a, b) => { if (!box.IsMouseOver) popup.IsOpen = false; };
            };

            box.PreviewKeyDown += (s, e) =>
            {
                if (!popup.IsOpen)
                {
                    if (e.Key == Key.Down) { Open(); e.Handled = true; }
                    return;
                }
                if (e.Key == Key.Down || e.Key == Key.Up)
                {
                    var next = list.SelectedIndex + (e.Key == Key.Down ? 1 : -1);
                    list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, next));
                    list.ScrollIntoView(list.SelectedItem);
                    e.Handled = true;
                }
                else if ((e.Key == Key.Enter || e.Key == Key.Tab) && list.SelectedItem is string chosen)
                {
                    Take(chosen);
                    e.Handled = e.Key == Key.Enter; // Enter lúc đang chọn thì chưa lưu form.
                }
                else if (e.Key == Key.Escape)
                {
                    popup.IsOpen = false; // Đóng danh sách, không đóng cả form.
                    e.Handled = true;
                }
                else if (e.Key == Key.Tab || e.Key == Key.Enter)
                {
                    popup.IsOpen = false;
                }
            };

            list.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (ItemsControl.ContainerFromElement(list, (DependencyObject)e.OriginalSource) is ListBoxItem row && row.Content is string value)
                {
                    Take(value);
                    e.Handled = true;
                }
            };
        }

    }
}
