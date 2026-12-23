using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace DvpGate.Core
{
    public sealed class User
    {
        public string Id { get; set; } = "";
        public string UserName { get; set; } = "";
        public string FullName { get; set; } = "";
        public bool IsAdmin { get; set; }
        public bool Active { get; set; } = true;

        public User Clone() => (User)MemberwiseClone();
    }

    /// <summary>
    /// Tài khoản đăng nhập. Chỉ chặn thao tác trong app: file sổ không mã hoá nên ai dùng được máy vẫn đọc được.
    /// </summary>
    public sealed partial class GateStore
    {
        private const string AdminId = "user-admin";
        private const int HashRounds = 50000;

        /// <summary>Đặt file này vào thư mục dữ liệu rồi mở app: tài khoản admin về mật khẩu admin.</summary>
        public const string ResetFileName = "reset-admin.txt";

        public List<User> Users()
        {
            using var c = Open();
            return ReadUsers(c, "IsDeleted=0 ORDER BY IsAdmin DESC,FullName");
        }

        /// <summary>Đúng tên và mật khẩu, tài khoản còn dùng thì trả về; không thì null.</summary>
        public User? Login(string userName, string password)
        {
            using var c = Open();
            var user = ReadUsers(c, "IsDeleted=0 AND Active=1").FirstOrDefault(x => SameName(x.UserName, userName));
            if (user == null) return null;
            using var cmd = Command(c, null, "SELECT Salt,Hash FROM Users WHERE Id=@id", ("@id", user.Id));
            using var r = cmd.ExecuteReader();
            return r.Read() && Hash(password, Convert.FromBase64String(r.GetString(0))) == r.GetString(1) ? user : null;
        }

        /// <summary>Thêm hoặc sửa tài khoản. <paramref name="password"/> null là giữ mật khẩu cũ.</summary>
        public User SaveUser(User draft, string? password)
        {
            var user = draft.Clone();
            user.UserName = Rules.Clean(user.UserName);
            user.FullName = Rules.Clean(user.FullName);
            if (user.UserName.Length == 0) throw Problem("Nhập tên đăng nhập.");
            if (user.FullName.Length == 0) throw Problem("Nhập họ tên.");

            var all = Users();
            if (all.Any(x => x.Id != user.Id && SameName(x.UserName, user.UserName))) throw Problem("Tên đăng nhập này đã có.");
            if (!all.Any(x => x.Id != user.Id && x.IsAdmin && x.Active) && !(user.IsAdmin && user.Active))
                throw Problem("Phải còn ít nhất một tài khoản Admin đang dùng.");

            using var c = Open();
            if (user.Id.Length == 0)
            {
                if (password == null) throw Problem("Nhập mật khẩu.");
                user.Id = Guid.NewGuid().ToString("D");
                InsertUser(c, null, user, password);
                return user;
            }
            Execute(c, null, "UPDATE Users SET UserName=@u,FullName=@f,IsAdmin=@a,Active=@on,UpdatedAtUtc=@now,Rev=Rev+1 WHERE Id=@id",
                ("@u", user.UserName), ("@f", user.FullName), ("@a", user.IsAdmin ? 1 : 0), ("@on", user.Active ? 1 : 0), ("@now", Format(_now())), ("@id", user.Id));
            if (password != null) SetPassword(c, user.Id, password);
            return user;
        }

        private void SetPassword(SqliteConnection c, string id, string password)
        {
            var salt = NewSalt();
            Execute(c, null, "UPDATE Users SET Salt=@s,Hash=@h,UpdatedAtUtc=@now,Rev=Rev+1 WHERE Id=@id",
                ("@s", Convert.ToBase64String(salt)), ("@h", Hash(password, salt)), ("@now", Format(_now())), ("@id", id));
        }

        private void InsertUser(SqliteConnection c, SqliteTransaction? t, User user, string password)
        {
            var salt = NewSalt();
            Execute(c, t, "INSERT OR IGNORE INTO Users(Id,UserName,FullName,IsAdmin,Active,Salt,Hash,MachineId,UpdatedAtUtc,IsDeleted,Rev,SyncedRev) VALUES(@id,@u,@f,@a,@on,@s,@h,@m,@now,0,1,0)",
                ("@id", user.Id), ("@u", user.UserName), ("@f", user.FullName), ("@a", user.IsAdmin ? 1 : 0), ("@on", user.Active ? 1 : 0),
                ("@s", Convert.ToBase64String(salt)), ("@h", Hash(password, salt)), ("@m", _machineId), ("@now", Format(_now())));
        }

        private static User DefaultAdmin() => new User { Id = AdminId, UserName = "admin", FullName = "Quản trị", IsAdmin = true };

        private void AddUsers(SqliteConnection c)
        {
            _machineId = Setting("machine", "");
            using var t = c.BeginTransaction();
            Execute(c, t, "CREATE TABLE IF NOT EXISTS Users(Id TEXT PRIMARY KEY,UserName TEXT NOT NULL,FullName TEXT NOT NULL,IsAdmin INTEGER NOT NULL,Active INTEGER NOT NULL,"
                + "Salt TEXT NOT NULL,Hash TEXT NOT NULL,MachineId TEXT NOT NULL,UpdatedAtUtc TEXT NOT NULL,IsDeleted INTEGER NOT NULL,Rev INTEGER NOT NULL,SyncedRev INTEGER NOT NULL)");
            InsertUser(c, t, DefaultAdmin(), "admin");
            Execute(c, t, "PRAGMA user_version=3");
            t.Commit();
        }

        /// <summary>Lối vào lại khi quên mật khẩu admin.</summary>
        private void ResetAdminIfAsked(SqliteConnection c)
        {
            // Windows ẩn đuôi file nên tạo tay rất dễ thành "reset-admin.txt.txt".
            var flags = new[] { ResetFileName, ResetFileName + ".txt" }.Select(x => Path.Combine(DataDir, x)).Where(File.Exists).ToList();
            if (flags.Count == 0) return;
            InsertUser(c, null, DefaultAdmin(), "admin");
            Execute(c, null, "UPDATE Users SET UserName='admin',IsAdmin=1,Active=1,IsDeleted=0 WHERE Id=@id", ("@id", AdminId));
            // Tên "admin" đã bị tài khoản khác lấy thì khoá tên đó lại cho admin gốc.
            Execute(c, null, "UPDATE Users SET UserName=UserName||'-cu' WHERE Id<>@id AND lower(UserName)='admin'", ("@id", AdminId));
            SetPassword(c, AdminId, "admin");
            flags.ForEach(File.Delete);
        }

        private static List<User> ReadUsers(SqliteConnection c, string where)
        {
            var list = new List<User>();
            using var cmd = Command(c, null, "SELECT Id,UserName,FullName,IsAdmin,Active FROM Users WHERE " + where);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new User { Id = r.GetString(0), UserName = r.GetString(1), FullName = r.GetString(2), IsAdmin = r.GetInt64(3) == 1, Active = r.GetInt64(4) == 1 });
            return list;
        }

        private static bool SameName(string a, string b) => string.Equals(a, Rules.Clean(b), StringComparison.OrdinalIgnoreCase);

        private static GateValidationException Problem(string message) => new GateValidationException(new[] { message });

        private static byte[] NewSalt()
        {
            var salt = new byte[16];
            using var random = RandomNumberGenerator.Create();
            random.GetBytes(salt);
            return salt;
        }

        // netstandard2.0 chỉ có PBKDF2-SHA1; đủ cho mật khẩu chặn thao tác trên máy cổng.
        private static string Hash(string password, byte[] salt)
        {
            using var derive = new Rfc2898DeriveBytes(password, salt, HashRounds);
            return Convert.ToBase64String(derive.GetBytes(32));
        }
    }
}
