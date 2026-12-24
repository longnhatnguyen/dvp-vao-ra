using System.Windows.Input;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using DvpGate.Core;

namespace DvpGate.App
{
    /// <summary>Hộp in kiểu trình duyệt: xem trước, chọn máy in, trang, số bản. Hộp in của Windows 11 không xem trước được.</summary>
    public partial class PreviewWindow : Window
    {
        private const string PdfPrinter = "Microsoft Print to PDF";
        private readonly GateStore _store;
        private readonly Func<ICollection<int>?, bool, bool, FixedDocument> _build;
        private readonly string _job;
        // Đợi gõ xong số trang rồi mới dựng lại bản xem trước.
        private readonly DispatcherTimer _typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        private FixedDocument? _document;
        private string _shown = "";
        private int _total;

        /// <param name="build">Dựng bản in: các trang được chọn (null là tất cả), khổ dọc, đen trắng.</param>
        public PreviewWindow(GateStore store, Func<ICollection<int>?, bool, bool, FixedDocument> build, string job)
        {
            _store = store;
            _build = build;
            _job = job;
            InitializeComponent();
            Input.SetAllow(Range, "0-9,; \\-");
            Input.SetAllow(Copies, "0-9");
            FillPrinters();
            Rebuild();

            _typing.Tick += (s, e) => Apply();
            Range.TextChanged += (s, e) => { _typing.Stop(); _typing.Start(); };
            PagesMode.SelectionChanged += (s, e) =>
            {
                RangePanel.Visibility = Custom ? Visibility.Visible : Visibility.Collapsed;
                Apply();
                if (Custom) Range.Focus();
            };
            Printer.SelectionChanged += (s, e) => { ShowOptions(); Rebuild(); };
            Orientation.SelectionChanged += (s, e) => Rebuild();
            ColorMode.SelectionChanged += (s, e) => Rebuild();
            MoreToggle.Checked += (s, e) => MorePanel.Visibility = Visibility.Visible;
            MoreToggle.Unchecked += (s, e) => MorePanel.Visibility = Visibility.Collapsed;
            Copies.TextChanged += (s, e) => ShowSheets();
            TwoSided.Checked += (s, e) => ShowSheets();
            TwoSided.Unchecked += (s, e) => ShowSheets();
            PrintButton.Click += PrintClick;
            Viewer.SizeChanged += (s, e) => FitPage();
            Loaded += (s, e) => FitPage();
            Closed += (s, e) => _typing.Stop();
            ShowOptions();
            ShowSheets();
        }

        private bool Custom => PagesMode.SelectedIndex == 1;
        private bool Portrait => Orientation.SelectedIndex == 1;
        private bool Gray => Picked?.IsPdf != true && ColorMode.SelectedIndex == 0;

        /// <summary>Đổi khổ hoặc màu thì số trang có thể đổi: dựng lại từ đầu.</summary>
        private void Rebuild()
        {
            // Dựng trang chạy trên luồng giao diện nên vòng xoay sẽ đứng im: dùng con trỏ chờ.
            var cursor = Mouse.OverrideCursor;
            Mouse.OverrideCursor = Cursors.Wait;
            try { BuildPages(); }
            finally { Mouse.OverrideCursor = cursor; }
        }

        private void BuildPages()
        {
            var all = _build(null, Portrait, Gray);
            _total = all.Pages.Count;
            _shown = "";
            var pages = Selection;
            if (pages != null) _shown = string.Join(",", pages);
            Show(pages == null || pages.Count == _total ? all : _build(pages, Portrait, Gray));
            ShowSheets();
        }

        private void Show(FixedDocument document)
        {
            _document = document;
            Viewer.Document = document;
            FitPage();
        }

        // Như trình duyệt: thấy trọn một trang. Đợi dựng xong bố cục thì lệnh mới có tác dụng.
        private void FitPage() =>
            Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(() => Viewer.FitToMaxPagesAcross(1)));

        private sealed class Target
        {
            public Target(PrintQueue queue) => Queue = queue;
            public PrintQueue Queue { get; }
            public bool IsPdf => Queue.Name == PdfPrinter;
            public string Title => IsPdf ? "Lưu thành PDF" : Queue.Name;
        }

        private Target? Picked => Printer.SelectedItem as Target;

        private void FillPrinters()
        {
            var targets = new List<Target>();
            var preferred = _store.Setting("printer", "");
            try
            {
                var server = new LocalPrintServer();
                targets = server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections })
                    .Select(x => new Target(x)).OrderByDescending(x => x.IsPdf).ThenBy(x => x.Queue.Name).ToList();
                if (preferred.Length == 0) preferred = server.DefaultPrintQueue?.Name ?? "";
            }
            catch (PrintSystemException)
            {
                // Máy không có dịch vụ in: danh sách trống, nút In tắt.
            }
            Printer.ItemsSource = targets;
            Printer.SelectedIndex = targets.Count == 0 ? -1 : Math.Max(0, targets.FindIndex(x => x.Queue.Name == preferred));
        }

        // Lưu file thì không có số bản, màu hay in hai mặt.
        private void ShowOptions()
        {
            var pdf = Picked?.IsPdf == true;
            CopiesRow.Visibility = ColorRow.Visibility = More.Visibility = pdf ? Visibility.Collapsed : Visibility.Visible;
            PrintButton.Content = pdf ? "Lưu" : "In";
        }

        private List<int>? Selection => Custom ? DvpGate.Core.PageRange.Parse(Range.Text, _total) : Enumerable.Range(1, _total).ToList();

        private int CopyCount => int.TryParse(Copies.Text, out var n) && n > 0 ? n : 1;

        private void Apply()
        {
            _typing.Stop();
            var pages = Selection;
            if (pages != null && string.Join(",", pages) != _shown)
            {
                _shown = string.Join(",", pages);
                Show(_build(pages, Portrait, Gray));
            }
            ShowSheets();
        }

        private void ShowSheets()
        {
            var pages = Selection;
            RangeError.Text = $"Gõ số trang từ 1 đến {_total}, ví dụ 1-3, 5.";
            RangeError.Visibility = pages == null ? Visibility.Visible : Visibility.Collapsed;
            PrintButton.IsEnabled = pages != null && Picked != null;
            if (pages == null) { Sheets.Text = ""; return; }
            if (Picked?.IsPdf == true) { Sheets.Text = $"{pages.Count} trang"; return; }
            var sheets = (TwoSided.IsChecked == true ? (pages.Count + 1) / 2 : pages.Count) * CopyCount;
            Sheets.Text = $"{sheets} tờ giấy";
        }

        private void PrintClick(object sender, RoutedEventArgs e)
        {
            Apply();
            var target = Picked;
            if (target == null || Selection == null || _document == null) return;
            try
            {
                var dialog = new PrintDialog { PrintQueue = target.Queue };
                var ticket = dialog.PrintTicket;
                ticket.PageOrientation = Portrait ? PageOrientation.Portrait : PageOrientation.Landscape;
                ticket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4);
                if (!target.IsPdf)
                {
                    ticket.CopyCount = CopyCount;
                    ticket.OutputColor = Gray ? OutputColor.Monochrome : OutputColor.Color;
                    ticket.Duplexing = TwoSided.IsChecked == true ? (Portrait ? Duplexing.TwoSidedLongEdge : Duplexing.TwoSidedShortEdge) : Duplexing.OneSided;
                }
                // Với PDF, Windows tự hỏi nơi lưu file.
                dialog.PrintDocument(_document.DocumentPaginator, _job);
                _store.SetSetting("printer", target.Queue.Name);
                Close();
            }
            catch (PrintingCanceledException)
            {
                // Người dùng đóng hộp lưu file: ở lại màn in.
            }
            catch (Exception ex) when (ex is PrintSystemException || ex is System.IO.IOException || ex is System.Runtime.InteropServices.COMException)
            {
                MessageWindow.Tell(this, "Không in được", "Kiểm tra máy in, hoặc đóng file PDF cùng tên đang mở.\n" + ex.Message, true);
            }
        }
    }
}
