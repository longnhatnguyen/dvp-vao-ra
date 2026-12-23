using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DvpGate.Core;

namespace DvpGate.App
{
    /// <summary>Một dòng trong sổ.</summary>
    public sealed class BookLine
    {
        public BookLine(Visit visit, int number, IReadOnlyList<VisitEdit>? edits = null, bool deleted = false) { Visit = visit; Number = number; Edits = edits; Deleted = deleted; }
        /// <summary>Lượt đã xoá: cột cuối ghi ai xoá, vì sao.</summary>
        public bool Deleted { get; }
        /// <summary>null: không có cột lịch sử sửa; rỗng: có cột nhưng lượt này chưa sửa lần nào.</summary>
        public IReadOnlyList<VisitEdit>? Edits { get; }
        public Visit Visit { get; }
        public int Number { get; }
    }

    /// <summary>Bảng đúng mẫu sổ giấy, dùng chung cho màn Sổ và bản in để hai nơi không lệch nhau.</summary>
    public static class BookTable
    {
        private const int Name = 3, In = 7, Out = 8, Card = 10;

        // Tỉ lệ bề ngang theo sổ giấy.
        private static readonly double[] Weights = { 36, 58, 84, 176, 112, 108, 110, 50, 50, 178, 54, 96 };

        private static readonly string[] Titles =
            { "STT", "NGÀY THÁNG", "NHÂN VIÊN TRỰC", "HỌ VÀ TÊN", "SỐ CMND", "SỐ ĐIỆN THOẠI", "ĐƠN VỊ CÔNG TÁC", "VÀO", "RA", "NỘI DUNG LIÊN HỆ LÀM VIỆC", "SỐ THẺ KHÁCH", "KHÁCH KÝ NHẬN LẠI CMND" };

        private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0x4a, 0x4f, 0x5a));

        private static readonly Brush Edited = new SolidColorBrush(Color.FromRgb(0x8a, 0x3b, 0x06));
        private static readonly Brush EditedBack = new SolidColorBrush(Color.FromRgb(0xff, 0xf7, 0xe8));

        /// <summary>Tiêu đề cột, "Thời gian" gộp hai cột Vào, Ra. Cột lịch sử sửa chỉ có trên màn hình.</summary>
        public static Grid Header(double size, bool history = false, bool deleted = false)
        {
            var grid = Columns(history);
            for (var i = 0; i < 2; i++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var i = 0; i < Titles.Length; i++)
            {
                var time = i == In || i == Out;
                Put(grid, Caption(Titles[i], size, true), time ? 1 : 0, i, time ? 1 : 2, 1, true);
            }
            Put(grid, Caption("THỜI GIAN", size, true), 0, In, 1, 2, true);
            if (history)
            {
                Put(grid, Caption(deleted ? "THÔNG TIN XOÁ" : "LỊCH SỬ CHỈNH SỬA", size, true), 0, Titles.Length, 2, 1, true);
            }
            return grid;
        }

        public static Grid Line(BookLine line, double size)
        {
            var v = line.Visit;
            var at = v.TimeInUtc ?? v.TimeOutUtc;
            var cells = new[]
            {
                line.Number.ToString(), at == null ? "" : VnTime.ToLocal(at.Value).ToString("dd/MM"),
                // Ca này ghi vào, ca khác cho ra thì ghi cả hai người.
                string.Join("\n", new[] { v.GuardIn, v.GuardOut }.Where(x => x.Length > 0).Distinct()), "", v.IdNo, v.Phone, v.Company,
                Time(v.TimeInUtc), Time(v.TimeOutUtc),
                string.Join(" · ", new[] { v.Purpose, v.FullNote, v.ContainerNo }.Where(x => x.Length > 0)), v.CardNo, "",
            };
            var grid = Columns(line.Edits != null);
            for (var i = 0; i < cells.Length; i++)
            {
                var text = Cell(cells[i], size);
                if (i == Name) FillName(text, v);
                else if (i < Name || i == In || i == Out || i == Card) text.TextAlignment = TextAlignment.Center;
                Put(grid, text, 0, i, 1, 1, false);
            }
            if (line.Edits != null) AddHistory(grid, line.Edits, size - 2, line.Deleted);
            return grid;
        }

        // Ghi kèm buổi cho người trực đọc khỏi nhầm; giờ vẫn theo 24 giờ.
        private static string Time(DateTime? utc)
        {
            if (utc == null) return "";
            var local = VnTime.ToLocal(utc.Value);
            return $"{local:HH:mm}\n{(local.Hour < 12 ? "sáng" : local.Hour < 18 ? "chiều" : "tối")}";
        }

        /// <summary>Ô chỉ ghi lần sửa gần nhất cho đỡ rối; rê chuột vào thì hiện đủ đổi gì.</summary>
        private static void AddHistory(Grid grid, IReadOnlyList<VisitEdit> edits, double size, bool deleted)
        {
            var last = edits.Count == 0 ? null : edits[0];
            var text = Cell(last == null ? "" :
                $"{(deleted ? "Đã xoá" : "Chỉnh sửa lần cuối")}:\n✎ {VnTime.ToLocal(last.EditedAtUtc):dd/MM HH:mm} · {last.EditedBy}\n{last.Reason}", size);
            Put(grid, text, 0, Titles.Length, 1, 1, false);
            if (last == null) return;
            text.Foreground = Edited;
            var cell = (Border)grid.Children[grid.Children.Count - 1];
            cell.Background = EditedBack;
            var detail = string.Join("\n\n", edits.Select(x =>
                $"{VnTime.ToLocal(x.EditedAtUtc):dd/MM HH:mm} · {x.EditedBy} · {x.Reason}" + (x.Changes.Length > 0 ? "\n" + x.Changes.Replace("; ", "\n") : "")));
            cell.ToolTip = new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, MaxWidth = 460, FontSize = 14 };
            ToolTipService.SetShowDuration(cell, 60000);
        }

        /// <summary>Họ tên, thành viên đoàn và biển số ghi chung một ô như trong sổ.</summary>
        private static void FillName(TextBlock text, Visit v)
        {
            text.Inlines.Add(new Run(v.FullName) { FontWeight = FontWeights.SemiBold });
            var extra = new[]
            {
                v.Type == VisitType.Group ? $"Đoàn {v.HeadCount} người" + (v.Members.Length > 0 ? ": " + v.Members : "") : "",
                v.Plates,
            }.Where(x => x.Length > 0).ToArray();
            if (extra.Length == 0) return;
            if (v.FullName.Length > 0) text.Inlines.Add(new LineBreak());
            text.Inlines.Add(new Run(string.Join("\n", extra)));
        }

        private static Grid Columns(bool history)
        {
            var grid = new Grid();
            foreach (var weight in history ? Weights.Concat(new[] { 170.0 }) : Weights)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(weight, GridUnitType.Star) });
            return grid;
        }

        private static TextBlock Cell(string text, double size) => new TextBlock
        {
            Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        };

        private static TextBlock Caption(string text, double size, bool bold)
        {
            var block = Cell(text, size);
            block.TextAlignment = TextAlignment.Center;
            if (bold) block.FontWeight = FontWeights.Bold;
            return block;
        }

        private static void Put(Grid grid, TextBlock text, int row, int column, int rows, int columns, bool top)
        {
            var border = new Border
            {
                BorderBrush = Ink, Child = text, Padding = new Thickness(3, 4, 3, 4),
                // Chỉ kẻ phải và dưới, thêm trái ở cột đầu và trên ở hàng đầu để nét không bị đôi.
                BorderThickness = new Thickness(column == 0 ? 1 : 0, top && row == 0 ? 1 : 0, 1, 1),
            };
            Grid.SetRow(border, row);
            Grid.SetColumn(border, column);
            Grid.SetRowSpan(border, rows);
            Grid.SetColumnSpan(border, columns);
            grid.Children.Add(border);
        }
    }

    /// <summary>Dòng sổ trên màn hình: tự dựng ô từ <see cref="BookLine"/>, vẫn dùng được cuộn ảo.</summary>
    public sealed class BookRow : ContentControl
    {
        public BookRow()
        {
            Focusable = false;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            DataContextChanged += (s, e) => Content = e.NewValue is BookLine line ? BookTable.Line(line, 15) : null;
        }
    }
}
