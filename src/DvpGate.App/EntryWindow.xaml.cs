using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using DvpGate.Core;

namespace DvpGate.App
{
    public enum EntryMode { Person, Group, ExitOnly, Edit }

    public partial class EntryWindow : Window
    {
        private readonly MainWindow _main;
        private readonly Visit? _editing;
        private readonly EntryMode _mode;
        private Visit? _used;

        /// <summary>Lượt đang mở vừa được cho ra thay vì ghi lượt mới; null nếu không.</summary>
        public Visit? CheckedOut { get; private set; }
        private VisitType _type;
        private bool _ready;
        private string _opened;

        public EntryWindow(MainWindow main, EntryMode mode, Visit? source, string plate = "")
        {
            _main = main;
            _mode = mode;
            _editing = mode == EntryMode.Edit ? source : null;
            InitializeComponent();
            // Màn thấp thì cuộn bên trong, nút Lưu luôn thấy.
            MaxHeight = SystemParameters.WorkArea.Height;
            // Form cao thêm thì chỉ nới xuống dưới: kéo lên để hàng nút không chui dưới thanh taskbar.
            SizeChanged += (s, e) =>
            {
                var work = SystemParameters.WorkArea;
                if (Top + ActualHeight > work.Bottom) Top = Math.Max(work.Top, work.Bottom - ActualHeight);
            };

            var purposes = main.Store.Items(Catalog.Purposes, true).Select(x => x.Name).ToList();
            if (source != null && source.Purpose.Length > 0 && !purposes.Contains(source.Purpose)) purposes.Add(source.Purpose);
            Purpose.ItemsSource = purposes;
            var companies = main.Store.Companies();
            SuggestList.Attach(Company, term => Rules.Suggestions(companies, term));

            if (source != null) Fill(source);
            if (Heads.Text.Length == 0) Heads.Text = "1";
            // Gõ dở ở hộp RA mà không thấy xe: nếu là biển số thì điền sẵn.
            if (Regex.IsMatch(plate, @"^\d{2}[A-Za-z][-.A-Za-z0-9]*$")) Plates.Text = plate;
            OldPanel.Visibility = mode == EntryMode.Person || mode == EntryMode.Group ? Visibility.Visible : Visibility.Collapsed;
            SetType(source?.Type ?? (mode == EntryMode.Group ? VisitType.Group : VisitType.Person));

            Title = Heading.Text = _editing != null ? "Sửa lượt" : mode == EntryMode.ExitOnly ? "Ghi ra (không có lượt vào)" : "Ghi vào cổng";
            var edit = _editing != null ? Visibility.Visible : Visibility.Collapsed;
            ReasonPanel.Visibility = DeleteButton.Visibility = edit;
            InPanel.Visibility = mode == EntryMode.ExitOnly ? Visibility.Collapsed : Visibility.Visible;
            OutPanel.Visibility = HasOutTime ? Visibility.Visible : Visibility.Collapsed;
            if (mode == EntryMode.ExitOnly) Grid.SetColumn(OutPanel, 0);
            InLabel.Text = _editing != null ? "Giờ vào (ngày, giờ:phút)" : "Giờ vào (để trống giờ = bây giờ)";
            OutLabel.Text = _editing != null ? "Giờ ra (trống = chưa ra)" : "Giờ ra (trống = bây giờ)";
            var today = VnTime.ToLocal(main.Store.UtcNow).Date;
            InDate.SelectedDate = OutDate.SelectedDate = today;
            if (_editing != null)
            {
                ShowTime(_editing.TimeInUtc, InDate, InTime);
                ShowTime(_editing.TimeOutUtc, OutDate, OutTime);
                History.Text = string.Join("\n", main.Store.Edits(_editing.Id).Select(x =>
                    $"{VnTime.ToLocal(x.EditedAtUtc):dd/MM HH:mm} · {x.EditedBy} · {x.Reason}: {x.Changes}"));
            }

            // Gõ sửa là ẩn thông báo lỗi cũ.
            AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent, new TextChangedEventHandler((s, e) => ErrorBox.Visibility = Visibility.Collapsed));
            WatchFields();
            _ready = true;
            CheckDuplicate();
            _opened = Snapshot();
            Loaded += (s, e) => { if (OldPanel.Visibility == Visibility.Visible) Old.Focus(); else Phone.Focus(); };
        }

        /// <summary>Ô giờ ra chỉ có khi sửa lượt đã ra, hoặc ghi ra cho khách không có lượt vào.</summary>
        private bool HasOutTime => _mode == EntryMode.ExitOnly || _editing != null && !_editing.IsInside;

        private string Snapshot() => string.Join("\u0001", _type, Phone.Text, Plates.Text, FullName.Text, Company.Text, Purpose.SelectedItem,
            IdNo.Text, CardNo.Text, Heads.Text, Members.Text, Note.Text, Reason.Text, InDate.SelectedDate, InTime.Text, OutDate.SelectedDate, OutTime.Text);

        /// <summary>Thu nhỏ form là thu nhỏ cả phần mềm: nếu chỉ form thu lại thì cửa sổ chính đứng im như bị treo.</summary>
        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState != WindowState.Minimized || Owner == null) return;
            WindowState = WindowState.Normal;
            Owner.WindowState = WindowState.Minimized;
        }

        /// <summary>Nút ✕, Huỷ, Esc: đã gõ gì thì hỏi lại kẻo mất.</summary>
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (DialogResult == true || Snapshot() == _opened) return;
            // Phần mềm đang thu nhỏ: WPF không cho hiện lại cửa sổ giữa lúc đang đóng, nên khôi phục xong rồi đóng lại.
            if (Owner != null && MessageWindow.IsMinimized(Owner))
            {
                e.Cancel = true;
                Dispatcher.BeginInvoke(new Action(() => { MessageWindow.Restore(this); Close(); }));
                return;
            }
            e.Cancel = !MessageWindow.Confirm(this, "Chưa lưu thông tin", "Thông tin chưa được lưu lại.", "Bỏ, không lưu", "Nhập tiếp");
        }

        /// <summary>Rời ô là kiểm tra ô đó; gõ lại thì tạm ẩn lỗi.</summary>
        private void WatchFields()
        {
            void Watch(TextBox box, Func<string, string?> check)
            {
                box.TextChanged += (s, e) => Input.Error(box, null);
                box.LostKeyboardFocus += (s, e) =>
                {
                    // Lượt cũ: chỉ báo lỗi khi ô bị sửa.
                    if (_editing == null || box.IsUndoEnabled && box.CanUndo) Input.Error(box, check(box.Text));
                };
            }
            Watch(Phone, VisitRules.Phone);
            Watch(Plates, VisitRules.Plates);
            Watch(IdNo, VisitRules.IdNo);
            Watch(FullName, VisitRules.Name);
            foreach (var pair in new[] { (Time: InTime, Date: InDate), (Time: OutTime, Date: OutDate) })
            {
                pair.Time.NowClicked += (s, e) =>
                {
                    var now = VnTime.ToLocal(_main.Store.UtcNow);
                    pair.Date.SelectedDate = now.Date;
                    pair.Time.Text = now.ToString("HH:mm");
                };
            }
            Purpose.SelectionChanged += (s, e) => Input.Error(Purpose, null);
            // Sửa được một ô thì lỗi chung của nó với ô khác cũng phải tắt.
            FullName.TextChanged += (s, e) => Input.Error(FullName, null);
            Plates.TextChanged += (s, e) => Input.Error(FullName, null);
            Heads.TextChanged += (s, e) => Input.Error(Heads, null);
            void ClearTimes()
            {
                Input.Error(InTime, null);
                Input.Error(OutTime, null);
                ErrorBox.Visibility = Visibility.Collapsed;
            }
            InTime.Changed += (s, e) => ClearTimes();
            OutTime.Changed += (s, e) => ClearTimes();
            OutTime.ClearClicked += ClearOutClick;
            InDate.SelectedDateChanged += (s, e) => ClearTimes();
            OutDate.SelectedDateChanged += (s, e) => ClearTimes();
        }

        // Lỡ bấm lấy giờ ra: trả cả ngày về như lúc mở form để không bị đòi nhập giờ.
        private void ClearOutClick(object? sender, EventArgs e)
        {
            OutDate.SelectedDate = VnTime.ToLocal(_editing?.TimeOutUtc ?? _main.Store.UtcNow).Date;
            OutTime.Text = "";
        }

        private Control FieldControl(string field) =>
            field == nameof(Visit.FullName) ? FullName
            : field == nameof(Visit.Phone) ? Phone
            : field == nameof(Visit.Plates) ? Plates
            : field == nameof(Visit.Purpose) ? Purpose
            : field == nameof(Visit.IdNo) ? IdNo
            : field == nameof(Visit.HeadCount) ? Heads
            : field == nameof(Visit.TimeInUtc) ? InTime : (Control)OutTime;

        /// <summary>Đánh dấu từng ô sai, đưa con trỏ về ô đầu tiên.</summary>
        private void ShowErrors(List<FieldError> errors)
        {
            foreach (var control in new Control[] { FullName, Phone, Plates, IdNo, Purpose, Heads, InTime, OutTime })
                Input.Error(control, null);
            var first = true;
            foreach (var group in errors.GroupBy(x => x.Field))
            {
                var control = FieldControl(group.Key);
                Input.Error(control, string.Join(" ", group.Select(x => x.Message)));
                if (!first) continue;
                first = false;
                control.Focus();
                control.BringIntoView();
            }
            ShowError(errors.Count == 1 ? errors[0].Message : $"Còn {errors.Count} chỗ cần sửa, xem các ô tô đỏ.");
        }

        private static void ShowTime(DateTime? utc, DatePicker date, TimePick time)
        {
            if (utc == null) return;
            var local = VnTime.ToLocal(utc.Value);
            date.SelectedDate = local.Date;
            time.Text = local.ToString("HH:mm");
        }

        /// <summary>Shift+Enter xuống dòng; Enter vẫn là Lưu.</summary>
        private void NewLineKey(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter || (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) == 0) return;
            var box = (TextBox)sender;
            var at = box.SelectionStart;
            box.SelectedText = "\n";
            box.Select(at + 1, 0);
            e.Handled = true;
        }

        private void Fill(Visit v)
        {
            Phone.Text = v.Phone;
            Plates.Text = v.Plates;
            FullName.Text = v.FullName;
            Company.Text = v.Company;
            Purpose.SelectedItem = v.Purpose;
            Note.Text = v.FullNote;
            CardNo.Text = v.CardNo;
            IdNo.Text = v.IdNo;
            Members.Text = v.Members;
            Heads.Text = v.HeadCount.ToString();
        }

        private void SetType(VisitType type)
        {
            _type = type;
            var group = type == VisitType.Group;
            AsGroup.Style = (Style)FindResource(group ? "Primary" : "Btn");
            AsPerson.Style = (Style)FindResource(group ? "Btn" : "Primary");
            HeadsPanel.Visibility = MembersPanel.Visibility = group ? Visibility.Visible : Visibility.Collapsed;
            NameLabel.Text = group ? "Họ tên trưởng đoàn" : "Họ và tên";
        }

        private void TypeClick(object sender, RoutedEventArgs e) => SetType(sender == AsGroup ? VisitType.Group : VisitType.Person);

        private void LookupChanged(object sender, TextChangedEventArgs e)
        {
            if (!_ready) return;
            CheckDuplicate();
            Suggestions.Children.Clear();
            if (_editing != null) return;
            foreach (var v in _main.Store.Suggest(Phone.Text, Plates.Text))
            {
                Suggestions.Children.Add(OldButton(v));
            }
        }

        private Button OldButton(Visit v)
        {
            var button = new Button
            {
                Content = string.Join(" · ", new[] { v.FullName, v.Phone, v.Plates, v.Company }.Where(x => x.Length > 0)).Replace("_", "__"),
                FontWeight = FontWeights.Normal, FontSize = 14, Margin = new Thickness(0, 8, 8, 0), Padding = new Thickness(10, 5, 10, 5), Focusable = false,
            };
            button.Click += (s, a) => Use(v);
            return button;
        }

        private void Use(Visit v)
        {
            _ready = false;
            var last = _used;
            Fill(Phone, v.Phone, last?.Phone);
            Fill(Plates, v.Plates, last?.Plates);
            Fill(FullName, v.FullName, last?.FullName);
            Company.Text = v.Company.Length > 0 || last == null || Company.Text != last.Company ? (v.Company.Length > 0 ? v.Company : Company.Text) : "";
            Fill(IdNo, v.IdNo, last?.IdNo);
            if (Purpose.Items.Contains(v.Purpose)) Purpose.SelectedItem = v.Purpose;
            else if (last != null && Purpose.SelectedItem as string == last.Purpose) Purpose.SelectedItem = null;
            Fill(Members, v.Members, last?.Members);
            Heads.Text = v.HeadCount.ToString();
            _used = v;
            SetType(v.Type);
            Suggestions.Children.Clear();
            Old.Text = "";
            _ready = true;
            CheckDuplicate();
        }

        /// <summary>Ô khách cũ để trống thì giữ chữ đang gõ, trừ khi chữ đó là của khách vừa chọn nhầm trước đó.</summary>
        private static void Fill(TextBox box, string value, string? fromLast)
        {
            if (value.Length > 0) box.Text = value;
            else if (fromLast != null && box.Text == fromLast) box.Text = "";
        }

        private void OldChanged(object sender, TextChangedEventArgs e)
        {
            OldHint.Visibility = Old.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Olds.Children.Clear();
            foreach (var v in _main.Store.FindPeople(Old.Text, 3)) Olds.Children.Add(OldButton(v));
        }

        /// <summary>Enter ở ô tìm không lưu form; chỉ tự chọn khi khớp đúng một người, nhiều người thì phải bấm.</summary>
        private void OldKey(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter || Old.Text.Length == 0) return;
            e.Handled = true;
            var found = _main.Store.FindPeople(Old.Text, 2);
            if (found.Count == 1) Use(found[0]);
        }

        private void CheckDuplicate()
        {
            var hit = _editing == null ? _main.Store.InsideWithPlate(Plates.Text) : null;
            DupBox.Visibility = hit == null ? Visibility.Collapsed : Visibility.Visible;
            if (hit != null)
                DupText.Text = $"Xe {hit.Plates} đang ở trong cảng (vào {VnTime.ToLocal(hit.TimeInUtc!.Value):dd/MM HH:mm}). " + (_mode == EntryMode.ExitOnly ? "Bấm Lưu để ghi ra." : "Vẫn lưu được nếu đúng.");
        }

        /// <summary>Giờ trên form. Để trống = null; không đổi so với lượt cũ thì giữ nguyên cả giây.</summary>
        private DateTime? ReadTime(DatePicker date, TimePick time, DateTime? old, List<string> errors)
        {
            if (string.IsNullOrWhiteSpace(time.Text))
            {
                var expected = VnTime.ToLocal(old ?? _main.Store.UtcNow).Date;
                if (date.SelectedDate != null && date.SelectedDate.Value.Date != expected) errors.Add("Đã chọn ngày thì nhập cả giờ.");
                return null;
            }
            if (!VnTime.TryParseTime(time.Text, out var clock) || date.SelectedDate == null)
            {
                errors.Add("Chọn lại ngày.");
                return null;
            }
            var utc = VnTime.ToUtc(date.SelectedDate.Value.Date + clock);
            return old != null && Math.Abs((utc - old.Value).TotalMinutes) < 1 && VnTime.ToLocal(old.Value).Minute == clock.Minutes ? old : utc;
        }

        private void SaveClick(object sender, RoutedEventArgs e)
        {
            // Mở ra xem rồi nhấn Enter: không sửa gì thì đóng, khỏi đòi lý do.
            if (_editing != null && Snapshot() == _opened) { DialogResult = false; return; }
            var errors = new List<string>();
            var v = _editing?.Clone() ?? new Visit();
            v.Type = _type;
            v.Phone = Phone.Text;
            v.Plates = Plates.Text;
            v.FullName = FullName.Text;
            v.Company = Company.Text;
            v.Purpose = Purpose.SelectedItem as string ?? "";
            v.VehicleNote = "";
            v.Note = Note.Text;
            v.CardNo = CardNo.Text;
            v.IdNo = IdNo.Text;
            v.Members = Members.Text;
            v.HeadCount = int.TryParse(Heads.Text.Trim(), out var heads) ? heads : _type == VisitType.Group ? 0 : 1;

            var timeIn = _mode == EntryMode.ExitOnly ? null : ReadTime(InDate, InTime, _editing?.TimeInUtc, errors);
            var timeOut = HasOutTime ? ReadTime(OutDate, OutTime, _editing?.TimeOutUtc, errors) : null;
            if (errors.Count > 0) { ShowError(string.Join("\n", errors)); return; }
            v.TimeInUtc = timeIn;
            v.TimeOutUtc = _mode == EntryMode.ExitOnly ? timeOut ?? _main.Store.UtcNow : timeOut;
            var future = _main.Store.UtcNow.AddMinutes(5);
            if (v.TimeInUtc > future || v.TimeOutUtc > future) { ShowError("Giờ không được ở tương lai."); return; }

            // Lượt mới chưa ghi giờ vào thì kho tự lấy giờ hiện tại.
            var check = v.Clone();
            if (check.TimeInUtc == null && check.TimeOutUtc == null) check.TimeInUtc = _main.Store.UtcNow;
            // Nhập mới ở hộp RA mà xe vẫn đang trong cảng: cho ra lượt đó, kẻo nó nằm lại mãi.
            var open = _mode == EntryMode.ExitOnly ? _main.Store.InsideWithPlate(Plates.Text) : null;
            if (open != null)
            {
                // Enter và Esc đều là "Quay lại": không ghi gì khi chưa bấm rõ ràng.
                if (!MessageWindow.Confirm(this, "Xe đang trong cảng",
                        $"Xe {open.Plates} của {open.FullName} vào lúc {VnTime.ToLocal(open.TimeInUtc!.Value):HH:mm dd/MM}. Ghi giờ ra cho lượt này? Thông tin lúc vào giữ nguyên, thêm giờ ra và ghi chú, số giấy tờ vừa nhập.",
                        "Ghi giờ ra", "Quay lại")) return;
                var closing = open.Clone();
                closing.TimeOutUtc = v.TimeOutUtc;
                closing.Note = string.Join("; ", new[] { open.Note, v.Note.Trim() }.Where(x => x.Length > 0));
                if (v.CardNo.Trim().Length > 0) closing.CardNo = v.CardNo;
                if (v.IdNo.Trim().Length > 0) closing.IdNo = v.IdNo;
                try { _main.Store.Update(closing, _main.Guard, "Cho ra từ hộp RA"); }
                catch (GateValidationException ex) { ShowError(ex.Message); return; }
                CheckedOut = open;
                _opened = Snapshot();
                DialogResult = true;
                return;
            }
            var invalid = VisitRules.Check(check, _editing);
            if (invalid.Count > 0) { ShowErrors(invalid); return; }

            try
            {
                // Chỉ thêm ghi chú (ví dụ 6xe+6) thì khỏi bắt gõ lý do.
                if (_editing != null) _main.Store.Update(v, _main.Guard, Reason.Text.Trim().Length == 0 && OnlyNoteChanged(v) ? "Cập nhật ghi chú" : Reason.Text);
                else _main.Store.Add(v, _main.Guard);
                DialogResult = true;
            }
            catch (GateValidationException ex)
            {
                ShowError(ex.Message);
            }
        }

        private bool OnlyNoteChanged(Visit v)
        {
            var rest = v.Clone();
            rest.Note = _editing!.Note;
            rest.VehicleNote = _editing.VehicleNote;
            // Chỉ viết thêm: xoá hay viết đè ghi chú cũ vẫn phải có lý do.
            var old = Rules.Clean(_editing.FullNote);
            var now = Rules.Clean(v.FullNote);
            return now != old && now.Contains(old) && Rules.Changes(_editing, rest).Length == 0;
        }

        private void DeleteClick(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Reason.Text)) { ShowError("Ghi lý do xoá."); Reason.Focus(); return; }
            var who = _editing!.FullName.Length > 0 ? _editing.FullName : _editing.Plates;
            if (!MessageWindow.Confirm(this, "Xoá lượt này?", $"Lượt của {who} sẽ bị bỏ khỏi sổ. Vẫn xem lại được ở mục Đã xoá.", "Xoá lượt", "Không xoá")) return;
            _main.Store.Delete(_editing!.Id, _main.Guard, Reason.Text);
            DialogResult = true;
        }

        private void ShowError(string text)
        {
            ErrorText.Text = text;
            ErrorBox.Visibility = Visibility.Visible;
            ErrorBox.BringIntoView();
        }
    }
}
