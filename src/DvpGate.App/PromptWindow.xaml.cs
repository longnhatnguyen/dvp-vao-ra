using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using DvpGate.Core;

namespace DvpGate.App
{
    public partial class PromptWindow : Window
    {
        public PromptWindow(string title, string label, string value, IEnumerable<string>? choices, string ok)
        {
            InitializeComponent();
            Title = title;
            Label.Text = label;
            Input.ItemsSource = choices?.ToList();
            Input.Text = Free.Text = value;
            _free = choices == null;
            if (_free)
            {
                Input.Visibility = Visibility.Collapsed;
                Free.Visibility = Visibility.Visible;
            }
            Ok.Content = ok;
            Loaded += (s, e) =>
            {
                var box = _free ? Free : Input.Template.FindName("PART_EditableTextBox", Input) as TextBox;
                box?.Focus();
                box?.SelectAll();
            };
        }

        private readonly bool _free;

        public string Value => Rules.Clean(_free ? Free.Text : Input.Text);

        // Bấm đúp hay Enter lặp có thể gọi lại khi hộp đã đóng; gán DialogResult lúc đó là lỗi.
        private void OkClick(object sender, RoutedEventArgs e)
        {
            if (IsVisible) DialogResult = true;
        }
    }
}
