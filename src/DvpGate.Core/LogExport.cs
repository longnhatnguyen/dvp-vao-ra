using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DvpGate.Core
{
    public static class LogExport
    {
        public static readonly string[] Headers =
        {
            "STT", "Ngày", "Họ và tên", "Số CMND", "Số người", "Số điện thoại", "Đơn vị công tác", "Biển số", "Vào", "Ra",
            "Nội dung", "Ghi chú", "Thành viên", "Số thẻ", "Container", "Người ghi vào", "Người ghi ra",
        };

        public static IEnumerable<string[]> Rows(IEnumerable<Visit> visits) => visits.Select((v, i) =>
        {
            var at = v.TimeInUtc ?? v.TimeOutUtc;
            return new[]
            {
                (i + 1).ToString(CultureInfo.InvariantCulture),
                at == null ? "" : VnTime.ToLocal(at.Value).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
                v.FullName, v.IdNo, v.HeadCount.ToString(CultureInfo.InvariantCulture), v.Phone, v.Company, v.Plates,
                Clock(v.TimeInUtc), Clock(v.TimeOutUtc), v.Purpose, v.FullNote, v.Members, v.CardNo, v.ContainerNo, v.GuardIn, v.GuardOut,
            };
        });

        public static void Excel(string path, IEnumerable<Visit> visits) => Xlsx.Write(path, Headers, Rows(visits));

        public static string Clock(System.DateTime? utc) => utc == null ? "" : VnTime.ToLocal(utc.Value).ToString("HH:mm", CultureInfo.InvariantCulture);
    }
}
