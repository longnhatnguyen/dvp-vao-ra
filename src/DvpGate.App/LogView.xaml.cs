using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DvpGate.Core;
using Microsoft.Win32;

namespace DvpGate.App
{
    public partial class LogView : UserControl
    {
        private MainWindow? _main;
        private List<Visit> _visits = new List<Visit>();
        private int _pageSize = 20;
        private int _page;
        private readonly HashSet<string> _purposes = new HashSet<string>();

        public LogView()
        {
            InitializeComponent();
            // Bảng co theo cửa sổ; hẹp quá thì cuộn ngang chứ không bóp cột.
            Scroller.SizeChanged += (s, e) => FitSheet();
            // Màn thấp thì bỏ đầu sổ để còn chỗ cho danh sách.
            SizeChanged += (s, e) => BookHead.Visibility = e.NewSize.Height < 480 ? Visibility.Collapsed : Visibility.Visible;
        }

        private bool _picked, _setting;

        public void Init(MainWindow main)
        {
            _main = main;
            // Số dòng mỗi trang được nhớ cho lần sau.
            var saved = main.Store.Setting("pagesize", "20");
            var item = PageSizeBox.Items.Cast<ComboBoxItem>().FirstOrDefault(x => (string)x.Tag == saved);
            if (item == null) return;
            _pageSize = int.Parse(saved);
            item.IsSelected = true;
        }

        /// <summary>Mở lại trang Sổ: bỏ ngày đã chọn, về ca hiện tại.</summary>
        public void ResetDates()
        {
            _picked = false;
            _page = 0;
            // Bỏ lọc khi mở lại trang, để không tưởng nhầm là mất lượt.
            _purposes.Clear();
            ShowPurposeText();
            _shifts.Clear();
            ShowShiftText();
            _setting = true;
            OnlyIn.IsChecked = OnlyOut.IsChecked = false;
            _setting = false;
            ShowDirectionText();
        }

        private void ApplyDefaultDates()
        {
            if (_picked) return;
            var now = _main!.Store.UtcNow;
            _setting = true;
            // Ca đêm sau 0h vẫn thuộc ngày hôm trước.
            From.SelectedDate = _main.Store.Shifts.FirstDate(VnTime.ToLocal(now));
            To.SelectedDate = VnTime.ToLocal(now).Date;
            _setting = false;
        }

        private void DateChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_setting || _main == null) return;
            _picked = true;
            _page = 0;
            Reload();
        }

        private DateTime FromDate => From.SelectedDate ?? DateTime.Today;
        private DateTime ToDate => To.SelectedDate ?? DateTime.Today;

        private static string Clock(TimeSpan t) => t.Minutes == 0 ? $"{t.Hours:00}h" : $"{t:hh\\:mm}";

        private readonly HashSet<int> _shifts = new HashSet<int>();
        private List<string> _shiftNames = new List<string>();

        /// <summary>Danh sách ca theo Cài đặt; đổi ca trong Cài đặt thì bỏ lựa chọn cũ.</summary>
        private void SyncShifts(ShiftPlan plan)
        {
            var names = plan.Shifts.Select(x => x.Label).ToList();
            if (names.SequenceEqual(_shiftNames)) return;
            _shiftNames = names;
            _allIsWholeDay = names.Count > 1 && ShiftPlan.Gaps(plan.Shifts.Select(x => (x.Start, x.End)).ToList()).Count == 0;
            _shifts.Clear();
            ShowShiftText();
        }

        private bool _allIsWholeDay;

        // Không tích ca nào là cả ngày. Tích hết cũng vậy, trừ khi các ca hở giờ hoặc chỉ có một ca: lúc đó vẫn phải lọc.
        private List<int> PickedShifts => _allIsWholeDay && _shifts.Count == _shiftNames.Count ? new List<int>() : _shifts.OrderBy(x => x).ToList();

        private void ShowShiftText()
        {
            var picked = PickedShifts;
            ShiftText.Text = picked.Count == 0 ? "Cả ngày" : picked.Count == 1 ? _shiftNames[picked[0]] : $"{picked.Count} ca đã chọn";
        }

        private void ShiftOpened(object sender, EventArgs e)
        {
            SyncShifts(_main!.Store.Shifts);
            ShiftList.Children.Clear();
            for (var i = 0; i < _shiftNames.Count; i++)
            {
                var at = i;
                var box = new CheckBox { Content = _shiftNames[i].Replace("_", "__"), IsChecked = _shifts.Contains(i), Style = (Style)FindResource("Tick") };
                box.Checked += (s, a) => { _shifts.Add(at); ApplyShifts(); };
                box.Unchecked += (s, a) => { _shifts.Remove(at); ApplyShifts(); };
                ShiftList.Children.Add(box);
            }
        }

        private void ApplyShifts()
        {
            ShowShiftText();
            _page = 0;
            Reload();
        }

        private int _load;
        private readonly SemaphoreSlim _oneAtATime = new SemaphoreSlim(1);
        private DispatcherTimer? _typing;

        public async void Reload() => await LoadAsync();

        /// <summary>Đọc sổ ở nền để màn hình không đứng; chỉ kết quả của lần yêu cầu mới nhất được hiện (trả về true).</summary>
        private async Task<bool> LoadAsync()
        {
            _typing?.Stop();
            if (_main == null || _setting) return false;
            ApplyDefaultDates();
            var plan = _main.Store.Shifts;
            SyncShifts(plan);
            var shifts = PickedShifts;
            var ticket = ++_load;
            var store = _main.Store;
            DateTime from = FromDate, to = ToDate;
            var search = Search.Text;
            var purposes = _purposes.ToList();
            var direction = Direction;
            // Mỗi lúc chỉ một lượt đọc: sổ lớn mà đọc chồng nhau thì máy 32-bit hết bộ nhớ.
            var work = Read();

            async Task<List<Visit>?> Read()
            {
                await _oneAtATime.WaitAsync();
                try
                {
                    // Trong lúc chờ đã có yêu cầu mới hơn thì bỏ lượt này.
                    if (ticket != _load) return null;
                    return await Task.Run(() =>
                    {
                        var list = store.Log(from, to, shifts, search);
                        // Lọc cả danh sách (không chỉ trang đang xem) để Excel và bản in đúng như đang xem.
                        if (purposes.Count > 0) list = list.Where(x => purposes.Contains(x.Purpose)).ToList();
                        if (direction != null) list = list.Where(x => direction == "Vào" ? x.IsInside : x.TimeOutUtc != null).ToList();
                        return list;
                    });
                }
                finally { _oneAtATime.Release(); }
            }

            // Nhanh thì khỏi hiện vòng chờ cho đỡ chớp.
            if (await Task.WhenAny(work, Task.Delay(200)) != work && ticket == _load) ShowLoading(true);
            List<Visit>? found;
            try { found = await work; }
            catch
            {
                if (ticket == _load) ShowLoading(false);
                throw;
            }
            if (found == null || ticket != _load) return false;
            _visits = found;
            ShowLoading(false);
            ShowPage();
            BookTitle.Text = "SỔ THEO DÕI KHÁCH RA VÀO CẢNG QUA " + _main.Store.GateName.ToUpper();
            BookShift.Text = "Ca trực từ: " + (shifts.Count == 0 ? "00h đến 24h"
                : string.Join(", ", shifts.Select(i => $"{Clock(plan.Shifts[i].Start)} đến {Clock(plan.Shifts[i].End)}")));
            BookPosition.Text = "Vị trí: " + LogPrint.Position;
            Empty.Visibility = _visits.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            return true;
        }

        private void ShowLoading(bool on)
        {
            Loading.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            ExportExcel.IsEnabled = ExportPdf.IsEnabled = !on && !_exporting;
            if (on) EditButton.IsEnabled = false;
        }

        private int PageCount => Math.Max(1, (_visits.Count + _pageSize - 1) / _pageSize);

        /// <summary>Chỉ dựng dòng của trang đang xem, sổ nhiều lượt vẫn hiện nhanh.</summary>
        private void ShowPage()
        {
            _page = Math.Max(0, Math.Min(_page, PageCount - 1));
            var start = _page * _pageSize;
            // Trên màn: mới nhất trước. _visits giữ cũ trước để bản in, Excel vẫn theo thứ tự ghi sổ; STT khớp giữa hai nơi.
            var page = Enumerable.Reverse(_visits).Skip(start).Take(_pageSize).ToList();
            var edits = ShowHistory.IsChecked == true ? _main!.Store.EditsFor(page.Select(x => x.Id).ToList()) : new Dictionary<string, List<VisitEdit>>();
            var lines = page.Select((v, i) => new BookLine(v, _visits.Count - start - i, ShowHistory.IsChecked != true ? null : edits.TryGetValue(v.Id, out var history) ? history : new List<VisitEdit>())).ToList();
            TableHead.Content = BookTable.Header(13, ShowHistory.IsChecked == true);
            FitSheet();
            List.ItemsSource = lines;
            if (lines.Count > 0) List.ScrollIntoView(lines[0]);
            PageText.Text = $"Trang {_page + 1} / {PageCount} · {_visits.Count} lượt";
            FirstPage.IsEnabled = PrevPage.IsEnabled = _page > 0;
            NextPage.IsEnabled = LastPage.IsEnabled = _page < PageCount - 1;
            EditButton.IsEnabled = false;
        }

        private void PageClick(object sender, RoutedEventArgs e)
        {
            _page = sender == FirstPage ? 0 : sender == PrevPage ? _page - 1 : sender == NextPage ? _page + 1 : PageCount - 1;
            ShowPage();
        }

        /// <summary>"Vào" là còn trong cảng, "Ra" là đã ra. Không tích hoặc tích cả hai thì xem tất cả (null).</summary>
        private string? Direction => (OnlyIn.IsChecked == true) == (OnlyOut.IsChecked == true) ? null : OnlyIn.IsChecked == true ? "Vào" : "Ra";

        private void ShowDirectionText() => DirectionText.Text = Direction ?? "Tất cả";

        private void DirectionChanged(object sender, RoutedEventArgs e)
        {
            if (_setting) return;
            ShowDirectionText();
            _page = 0;
            Reload();
        }

        private void PurposeOpened(object sender, EventArgs e)
        {
            // Dựng lại mỗi lần mở vì danh mục có thể vừa sửa ở Cài đặt.
            PurposeList.Children.Clear();
            var names = _main!.Store.Items(Catalog.Purposes).Select(x => x.Name).Concat(_purposes).Distinct();
            foreach (var name in names)
            {
                var box = new CheckBox { Content = name.Replace("_", "__"), IsChecked = _purposes.Contains(name), Style = (Style)FindResource("Tick") };
                box.Checked += (s, a) => { _purposes.Add(name); ApplyPurposes(); };
                box.Unchecked += (s, a) => { _purposes.Remove(name); ApplyPurposes(); };
                PurposeList.Children.Add(box);
            }
        }

        private void ClearPurposesClick(object sender, RoutedEventArgs e)
        {
            _purposes.Clear();
            PurposePopup.IsOpen = false;
            ApplyPurposes();
        }

        private void ApplyPurposes()
        {
            ShowPurposeText();
            _page = 0;
            Reload();
        }

        private void ShowPurposeText() =>
            PurposeText.Text = _purposes.Count == 0 ? "Tất cả"
                : _purposes.Count == 1 ? _purposes.First()
                : $"{_purposes.Count} mục đã chọn";

        // Có cột lịch sử thì bảng cần rộng hơn mới không bóp số CMND, số điện thoại.
        private void FitSheet() => Sheet.Width = Math.Max(ShowHistory.IsChecked == true ? 1290 : 1110, Scroller.ActualWidth);

        private void HistoryChanged(object sender, RoutedEventArgs e)
        {
            if (_main != null) ShowPage();
        }

        private void PageSizeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_main == null) return;
            var size = int.Parse((string)((ComboBoxItem)PageSizeBox.SelectedItem).Tag);
            if (size == _pageSize) return;
            _pageSize = size;
            _main.Store.SetSetting("pagesize", size.ToString());
            _page = 0;
            ShowPage();
        }

        // Đang xuất thì không nhận thêm lượt bấm nào (bấm đúp ra hai cửa sổ in, hai lượt ghi cùng một file).
        private bool _exporting;
        public bool Exporting => _exporting;

        private async void Export(Func<Task> work)
        {
            if (_exporting) return;
            _exporting = true;
            ExportExcel.IsEnabled = ExportPdf.IsEnabled = false;
            try { await work(); }
            finally
            {
                _exporting = false;
                ExportExcel.IsEnabled = ExportPdf.IsEnabled = Loading.Visibility != Visibility.Visible;
            }
        }

        /// <summary>Đọc lại cho khớp ô tìm rồi mới xuất. False: kết quả đã cũ, hoặc người trực đã sang việc khác.</summary>
        private async Task<bool> ReadyToExport() =>
            await LoadAsync() && IsVisible && _main!.CurrentUser != null && !_main.OwnedWindows.Cast<Window>().Any(x => x.IsVisible);

        private void ExcelClick(object sender, RoutedEventArgs e) => Export(async () =>
        {
            if (!await ReadyToExport()) return;
            // Chụp đúng danh sách đang hiện, trước khi mở hộp chọn file.
            var visits = _visits.ToList();
            var dialog = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = $"so-ra-vao-{FromDate:yyyy-MM-dd}.xlsx" };
            if (dialog.ShowDialog(_main) != true) return;
            try
            {
                var file = dialog.FileName;
                await Busy.Run(ExportExcel, "Đang xuất…", () => { LogExport.Excel(file, visits); return true; });
                MessageWindow.Tell(_main!, "Đã xuất Excel", file);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                MessageWindow.Tell(_main!, "Không ghi được file", "File đang mở trong Excel?\n" + ex.Message, true);
            }
        });

        private void PdfClick(object sender, RoutedEventArgs e) => Export(async () =>
        {
            if (!await ReadyToExport()) return;
            var visits = _visits.ToList();
            var header = new PrintHeader(_main!.Store.GateName,
                $"Từ ngày {FromDate:dd/MM/yyyy} đến ngày {ToDate:dd/MM/yyyy} · {(PickedShifts.Count == 0 ? "Cả ngày" : string.Join(", ", PickedShifts.Select(i => _shiftNames[i])))}" + (Direction != null ? " · " + Direction : "") + (_purposes.Count > 0 ? " · Mục đích: " + string.Join(", ", _purposes) : ""));
            // Dựng trang phải chạy trên luồng giao diện, vòng xoay sẽ đứng im: dùng con trỏ chờ của Windows.
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                var preview = new PreviewWindow(_main.Store, (pages, portrait, gray) => LogPrint.Build(visits, header, pages, portrait, gray), $"so-ra-vao-{FromDate:yyyy-MM-dd}")
                {
                    // Phủ lên cửa sổ app như hộp in của trình duyệt.
                    Owner = _main, Width = _main.ActualWidth - 48, Height = _main.ActualHeight - 64,
                };
                preview.ContentRendered += (s, a) => Mouse.OverrideCursor = null;
                preview.ShowDialog();
            }
            finally { Mouse.OverrideCursor = null; }
        });

        private Visit? Picked => (List.SelectedItem as BookLine)?.Visit;

        private void EditClick(object sender, RoutedEventArgs e)
        {
            if (Picked is Visit v) _main!.OpenEntry(EntryMode.Edit, v);
        }

        private void RowDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // Bấm đúp lên thanh cuộn thì không mở gì.
            if (ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) != null) EditClick(sender, e);
        }

        private void PickChanged(object sender, SelectionChangedEventArgs e) => EditButton.IsEnabled = Picked != null;

        /// <summary>Tiêu đề rộng đúng bằng phần chứa dòng (trừ thanh cuộn dọc) để các nét kẻ thẳng nhau.</summary>
        private void ListScrolled(object sender, ScrollChangedEventArgs e)
        {
            if (e.ViewportWidth > 0) TableHead.Width = e.ViewportWidth;
        }

        private void SearchChanged(object sender, TextChangedEventArgs e)
        {
            Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            _page = 0;
            // Gõ xong (ngừng một nhịp) mới tìm, không đọc sổ sau mỗi phím.
            if (_typing == null)
            {
                _typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                _typing.Tick += (s, a) => Reload();
            }
            _typing.Stop();
            _typing.Start();
        }
    }
}
