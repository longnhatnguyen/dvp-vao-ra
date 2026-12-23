using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DvpGate.Core;

namespace DvpGate.App
{
    public sealed class PrintHeader
    {
        public PrintHeader(string gate, string period) { Gate = gate; Period = period; }
        public string Gate { get; }
        public string Period { get; }
    }

    /// <summary>Bản in theo mẫu sổ giấy, A4 ngang, lặp tiêu đề cột ở mỗi trang.</summary>
    public static class LogPrint
    {
        /// <summary>Mã vị trí in ở góc sổ giấy.</summary>
        public const string Position = "B2";
        private const double LongSide = 1122, ShortSide = 794, Margin = 36;
        public static FixedDocument Build(IReadOnlyList<Visit> visits, PrintHeader header, ICollection<int>? pages = null, bool portrait = false, bool gray = false)
        {
            double pageWidth = portrait ? ShortSide : LongSide, pageHeight = portrait ? LongSide : ShortSide;
            var width = pageWidth - 2 * Margin;
            var rows = visits.Select((v, i) => Printable(BookTable.Line(new BookLine(v, i + 1), portrait ? 9 : 11), width)).ToList();

            var document = new FixedDocument();
            document.DocumentPaginator.PageSize = new Size(pageWidth, pageHeight);
            var next = 0;
            var page = 1;
            do
            {
                var body = new StackPanel { Width = width };
                body.Children.Add(Heading(header, visits.Count, page, gray));
                body.Children.Add(Printable(BookTable.Header(portrait ? 7.5 : 10.5), width));
                var used = Height(body, width);
                var added = 0;
                while (next < rows.Count)
                {
                    var height = Height(rows[next], width);
                    // Luôn đặt ít nhất một dòng mỗi trang để không lặp vô hạn.
                    if (added > 0 && used + height > pageHeight - 2 * Margin) break;
                    body.Children.Add(rows[next++]);
                    used += height;
                    added++;
                }
                var fixedPage = new FixedPage { Width = pageWidth, Height = pageHeight, Background = Brushes.White };
                FixedPage.SetLeft(body, Margin);
                FixedPage.SetTop(body, Margin);
                fixedPage.Children.Add(body);
                var content = new PageContent();
                ((System.Windows.Markup.IAddChild)content).AddChild(fixedPage);
                // Chỉ lấy trang được chọn; số trang trên giấy vẫn là số thật.
                if (pages == null || pages.Contains(page)) document.Pages.Add(content);
                page++;
            } while (next < rows.Count);
            return document;
        }

        private static double Height(FrameworkElement element, double width)
        {
            element.Measure(new Size(width, double.PositiveInfinity));
            return element.DesiredSize.Height;
        }

        private static FrameworkElement Heading(PrintHeader header, int count, int page, bool gray)
        {
            var panel = new StackPanel();
            var top = new DockPanel();
            BitmapSource picture = new BitmapImage(new Uri("pack://application:,,,/DvpVaoRa;component/Assets/logo.png"));
            if (gray) picture = new FormatConvertedBitmap(picture, PixelFormats.Gray8, null, 0);
            var logo = new Image { Source = picture, Width = 46, Height = 46 };
            DockPanel.SetDock(logo, Dock.Left);
            var company = Text("CÔNG TY CP ĐẦU TƯ VÀ PHÁT TRIỂN\nCẢNG ĐÌNH VŨ", 12, true);
            company.TextAlignment = TextAlignment.Center;
            company.VerticalAlignment = VerticalAlignment.Center;
            company.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(company, Dock.Left);
            var title = Text("SỔ THEO DÕI KHÁCH RA VÀO CẢNG QUA " + header.Gate.ToUpperInvariant(), 17, true);
            title.TextAlignment = TextAlignment.Center;
            title.VerticalAlignment = VerticalAlignment.Center;
            top.Children.Add(logo);
            top.Children.Add(company);
            top.Children.Add(title);
            panel.Children.Add(top);
            var meta = Text($"{header.Period}      Số lượt: {count}      Vị trí: {Position}      Trang {page}", 12, false);
            meta.Margin = new Thickness(0, 8, 0, 8);
            panel.Children.Add(meta);
            return panel;
        }

        private static TextBlock Text(string text, double size, bool bold) => new TextBlock
        {
            Text = text, FontSize = size, FontFamily = new FontFamily("Segoe UI"), Foreground = Brushes.Black,
            TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        };

        private static FrameworkElement Printable(Grid table, double width)
        {
            table.Width = width;
            TextElement.SetFontFamily(table, new FontFamily("Segoe UI"));
            TextElement.SetForeground(table, Brushes.Black);
            return table;
        }
    }
}
