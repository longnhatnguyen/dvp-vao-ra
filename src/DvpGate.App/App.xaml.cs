using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using DvpGate.Core;

namespace DvpGate.App
{
    public partial class App : Application
    {
        private Mutex? _single;

        public static bool SessionIsEnding { get; private set; }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            SessionIsEnding = true;
            base.OnSessionEnding(e);
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            // DVPGATE_DATA cho phép chạy thử trên thư mục riêng, không đụng sổ thật.
            var dir = Environment.GetEnvironmentVariable("DVPGATE_DATA");
            if (string.IsNullOrWhiteSpace(dir))
                dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DvpGate");
            var folder = dir!;

            bool first;
            try
            {
                // Global\: có hiệu lực cả khi nhiều tài khoản Windows đang đăng nhập.
                _single = new Mutex(true, "Global\\DvpGate." + folder.ToLowerInvariant().Replace('\\', '_'), out first);
            }
            catch (UnauthorizedAccessException)
            {
                first = false;
            }
            if (!first)
            {
                MessageBox.Show("Phần mềm vào ra đang mở rồi. Hãy dùng cửa sổ đang mở. Nếu không thấy, app đang mở ở tài khoản Windows khác: chuyển sang tài khoản đó để đóng.", "Kiểm soát vào ra");
                Shutdown();
                return;
            }

            DispatcherUnhandledException += (s, a) =>
            {
                try { File.AppendAllText(Path.Combine(folder, "loi.log"), $"{DateTime.Now:s} {a.Exception}{Environment.NewLine}"); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                MessageBox.Show("Có lỗi: " + a.Exception.Message, "Kiểm soát vào ra", MessageBoxButton.OK, MessageBoxImage.Error);
                a.Handled = true;
            };

            // Ngày giờ hiển thị kiểu Việt Nam (dd/MM/yyyy) ở mọi ô ngày.
            var culture = new System.Globalization.CultureInfo("vi-VN");
            // Lịch: "Tháng 12, 2026" và CN, T2…T7 thay cho "Tháng Mười Hai" và H, B, T, N, S.
            culture.DateTimeFormat.YearMonthPattern = "'Tháng' M, yyyy";
            culture.DateTimeFormat.ShortestDayNames = new[] { "CN", "T2", "T3", "T4", "T5", "T6", "T7" };
            culture.DateTimeFormat.AbbreviatedMonthNames = culture.DateTimeFormat.AbbreviatedMonthGenitiveNames =
                new[] { "Thg 1", "Thg 2", "Thg 3", "Thg 4", "Thg 5", "Thg 6", "Thg 7", "Thg 8", "Thg 9", "Thg 10", "Thg 11", "Thg 12", "" };
            Thread.CurrentThread.CurrentCulture = culture;
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("vi-VN")));

            try
            {
                var store = new GateStore(folder);
                new MainWindow(store).Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Không mở được dữ liệu tại " + folder + Environment.NewLine + ex.Message, "Kiểm soát vào ra", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
        }
    }
}
