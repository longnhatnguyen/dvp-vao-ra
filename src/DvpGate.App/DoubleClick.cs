using System;
using System.Runtime.InteropServices;

namespace DvpGate.App
{
    /// <summary>Người lớn tuổi hay bấm đúp: ngay sau khi màn hình đổi thì bỏ qua cú bấm tiếp theo.</summary>
    internal static class DoubleClick
    {
        // Máy đặt bấm đúp chậm thì chờ theo máy.
        public static bool Within(DateTime since) => DateTime.UtcNow - since < TimeSpan.FromMilliseconds(Math.Max(900u, GetDoubleClickTime()));

        [DllImport("user32.dll")]
        private static extern uint GetDoubleClickTime();
    }
}
