using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace DvpGate.App
{
    /// <summary>Hộp hỏi và báo theo phong cách của app, thay MessageBox của Windows.</summary>
    public partial class MessageWindow : Window
    {
        private MessageWindow(Window owner, string title, string body, bool warning)
        {
            InitializeComponent();
            // Cửa sổ cha đang thu nhỏ thì hộp hỏi hiện ngoài màn hình: khôi phục ngay (9 = SW_RESTORE,
            // gán WindowState chỉ đưa về Normal, mất trạng thái phóng to).
            Restore(owner);
            Owner = owner;
            Title = Caption.Text = title;
            Body.Text = body;
            // Cảnh báo: tam giác chấm than; báo xong việc: dấu tích.
            MarkShape.Data = Geometry.Parse(warning ? "M14,2 L27,25 H1 Z M14,10 V17 M14,21 V21.2" : "M3,14 L11,22 L26,6");
            Mark.Background = (Brush)FindResource(warning ? "BadSoft" : "BrandSoft");
            MarkShape.Stroke = (Brush)FindResource(warning ? "Bad" : "Brand");
            SourceInitialized += (s, e) => Cover(owner);
        }

        // Khôi phục từ cửa sổ ngoài cùng vào trong (form đang mở nằm trên cửa sổ chính).
        internal static void Restore(Window window)
        {
            if (window.Owner != null) Restore(window.Owner);
            if (IsMinimized(window)) ShowWindow(new WindowInteropHelper(window).Handle, 9);
        }

        internal static bool IsMinimized(Window window) => IsIconic(new WindowInteropHelper(window).Handle);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);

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

        // Với hộp hỏi việc thường ngày: chưa vẽ xong hoặc còn trong khoảng bấm đúp thì không nhận "đồng ý".
        private DateTime _shown = DateTime.MinValue;

        /// <summary>Xác nhận việc thường ngày (hoàn tác được): nút màu chính, Enter là "đồng ý", Esc là "không".</summary>
        public static bool Ask(Window owner, string title, string body, string yes, string no) =>
            Question(new MessageWindow(owner, title, body, false), yes, no);

        /// <summary>Như Ask, thêm một ô ghi chú không bắt buộc; Enter vẫn là "đồng ý".</summary>
        public static bool AskWithNote(Window owner, string title, string body, string yes, string no, string label, out string note)
        {
            var dialog = new MessageWindow(owner, title, body, false);
            dialog.NoteLabel.Text = label;
            dialog.NotePanel.Visibility = Visibility.Visible;
            // Cao thêm cho ô ghi chú; đặt trước khi hộp hiện để phần phủ nền tính đúng.
            dialog.Height = NoteHeight;
            var ok = Question(dialog, yes, no);
            note = dialog.NoteBox.Text;
            return ok;
        }

        private const double NoteHeight = 460;

        private static bool Question(MessageWindow dialog, string yes, string no)
        {
            dialog._shown = DateTime.MaxValue;
            dialog.Yes.Content = yes;
            dialog.No.Content = no;
            dialog.Yes.IsDefault = true;
            dialog.ContentRendered += (s, e) => dialog._shown = DateTime.UtcNow;
            dialog.Loaded += (s, e) => dialog.Yes.Focus();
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
            if (source?.CompositionTarget == null || content.ActualWidth < 540 || content.ActualHeight < (NotePanel.Visibility == Visibility.Visible ? NoteHeight : 320)) return;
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
            if (IsVisible && !DoubleClick.Within(_shown)) DialogResult = true;
        }
    }
}
