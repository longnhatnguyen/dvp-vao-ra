using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace DvpGate.App
{
    /// <summary>Việc phải chờ: chạy nền, nút hiện vòng xoay và không bấm thêm được.</summary>
    internal static class Busy
    {
        public static async Task<T> Run<T>(Button button, string text, Func<T> work)
        {
            var content = button.Content;
            var ring = new Spinner { Width = 22, Height = 22, Margin = new Thickness(0, 0, 10, 0) };
            ring.SetBinding(Spinner.BrushProperty, new Binding(nameof(Control.Foreground)) { Source = button });
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(ring);
            panel.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            button.Content = panel;
            button.IsEnabled = false;
            try
            {
                // Giữ tối thiểu một nhịp, máy nhanh thì vòng xoay khỏi chớp một cái rồi mất.
                var task = Task.Run(work);
                await Task.WhenAll(task, Task.Delay(400));
                return await task;
            }
            finally
            {
                button.Content = content;
                button.IsEnabled = true;
            }
        }
    }
}
