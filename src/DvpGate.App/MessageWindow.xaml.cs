using System.Windows;
using System.Windows.Media;

namespace DvpGate.App
{
    /// <summary>Hộp hỏi và báo theo phong cách của app, thay MessageBox của Windows.</summary>
    public partial class MessageWindow : Window
    {
        private MessageWindow(Window owner, string title, string body, bool warning)
        {
            InitializeComponent();
            Owner = owner;
            Title = Caption.Text = title;
            Body.Text = body;
            // Cảnh báo: tam giác chấm than; báo xong việc: dấu tích.
            MarkShape.Data = Geometry.Parse(warning ? "M14,2 L27,25 H1 Z M14,10 V17 M14,21 V21.2" : "M3,14 L11,22 L26,6");
            Mark.Background = (Brush)FindResource(warning ? "BadSoft" : "BrandSoft");
            MarkShape.Stroke = (Brush)FindResource(warning ? "Bad" : "Brand");
            SourceInitialized += (s, e) => Cover(owner);
        }

        /// <summary>Việc không làm lại được: nút đỏ, Enter và Esc đều là "không".</summary>
        public static bool Confirm(Window owner, string title, string body, string yes, string no)
        {
            var dialog = new MessageWindow(owner, title, body, true);
            dialog.Yes.Content = yes;
            dialog.Yes.Background = dialog.Yes.BorderBrush = (Brush)dialog.FindResource("Bad");
            dialog.No.Content = no;
            dialog.No.IsDefault = true;
            dialog.Loaded += (s, e) => dialog.No.Focus();
            return dialog.ShowDialog() == true;
        }

        public static void Tell(Window owner, string title, string body, bool warning = false)
        {
            var dialog = new MessageWindow(owner, title, body, warning);
            dialog.Yes.Content = "Đóng";
            dialog.Yes.IsDefault = dialog.Yes.IsCancel = true;
            dialog.No.IsCancel = false;
            dialog.No.Visibility = Visibility.Collapsed;
            dialog.Loaded += (s, e) => dialog.Yes.Focus();
            dialog.ShowDialog();
        }

        /// <summary>Phủ đúng vùng nội dung cửa sổ cha để làm tối nền, hộp nằm giữa.</summary>
        private void Cover(Window owner)
        {
            if (!(owner.Content is FrameworkElement content)) return;
            var source = PresentationSource.FromVisual(owner);
            if (source?.CompositionTarget == null || content.ActualWidth < 540 || content.ActualHeight < 320) return;
            var corner = source.CompositionTarget.TransformFromDevice.Transform(content.PointToScreen(new Point()));
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = corner.X;
            Top = corner.Y;
            Width = content.ActualWidth;
            Height = content.ActualHeight;
        }

        private void CrossClick(object sender, RoutedEventArgs e) => Close();

        private void YesClick(object sender, RoutedEventArgs e)
        {
            if (IsVisible) DialogResult = true;
        }
    }
}
