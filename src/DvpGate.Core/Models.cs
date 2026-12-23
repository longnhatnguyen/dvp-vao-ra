using System;

namespace DvpGate.Core
{
    public enum VisitType { Person = 0, Group = 1 }

    /// <summary>Một lượt vào ra (một dòng trong sổ). Giờ lưu UTC.</summary>
    public sealed class Visit
    {
        public string Id { get; set; } = "";
        public VisitType Type { get; set; }
        public string FullName { get; set; } = "";
        public string Phone { get; set; } = "";
        public string Company { get; set; } = "";
        public string Plates { get; set; } = "";
        public int HeadCount { get; set; } = 1;
        public string Members { get; set; } = "";
        public string Purpose { get; set; } = "";

        /// <summary>Ghi chú tự do về xe, chuyến (vd "6xe+6+6"). App không tính toán trên trường này.</summary>
        public string VehicleNote { get; set; } = "";
        public string Note { get; set; } = "";

        /// <summary>Form chỉ có một ô ghi chú; lượt cũ còn tách hai cột thì nối lại.</summary>
        public string FullNote => VehicleNote.Length == 0 ? Note : Note.Length == 0 ? VehicleNote : VehicleNote + " · " + Note;
        public string CardNo { get; set; } = "";
        /// <summary>Số CMND / CCCD / hộ chiếu, không bắt buộc.</summary>
        public string IdNo { get; set; } = "";
        public string ContainerNo { get; set; } = "";
        public DateTime? TimeInUtc { get; set; }
        public DateTime? TimeOutUtc { get; set; }
        public string GuardIn { get; set; } = "";
        public string GuardOut { get; set; } = "";

        /// <summary>Số lần sửa, để phát hiện hai nơi cùng sửa một lượt.</summary>
        public long Rev { get; set; }

        public bool IsInside => TimeInUtc.HasValue && !TimeOutUtc.HasValue;

        public Visit Clone() => (Visit)MemberwiseClone();
    }

    public sealed class VisitEdit
    {
        public string EditedBy { get; set; } = "";
        public DateTime EditedAtUtc { get; set; }
        public string Reason { get; set; } = "";
        public string Changes { get; set; } = "";
    }

    /// <summary>Một mục trong danh mục (bảo vệ hoặc mục đích).</summary>
    public sealed class CatalogItem
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public bool Active { get; set; } = true;
    }

    public enum Catalog { Guards, Purposes }
}
