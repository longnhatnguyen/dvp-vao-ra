using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace DvpGate.Core
{
    /// <summary>
    /// Kho SQLite. Chuẩn bị cho đồng bộ: khoá GUID sinh tại máy, mã máy, UpdatedAtUtc, Rev/SyncedRev, xoá mềm.
    /// </summary>
    public sealed partial class GateStore
    {
        private const int SchemaVersion = 3;
        private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
        private const int BackupKeep = 30;

        private const string Columns = "Id,Type,FullName,Phone,Company,Plates,HeadCount,Members,Purpose,VehicleNote,Note,CardNo,ContainerNo,TimeInUtc,TimeOutUtc,GuardIn,GuardOut,IdNo";

        private readonly Func<DateTime> _now;
        private string _machineId = "";
        private readonly object _backupLock = new object();
        private readonly object _companiesLock = new object();
        private List<string>? _companies;

        public GateStore(string dataDir, Func<DateTime>? utcNow = null)
        {
            DataDir = dataDir;
            _now = utcNow ?? (() => DateTime.UtcNow);
            Initialize();
        }

        public string DataDir { get; }
        public string DbPath => Path.Combine(DataDir, "vaora.db");
        public string BackupDir => Path.Combine(DataDir, "backup");
        public DateTime UtcNow => _now();

        // ---------- lượt vào ra ----------

        /// <summary>Ghi lượt mới. Không có giờ nào thì lấy giờ hiện tại làm giờ vào.</summary>
        public Visit Add(Visit draft, string guard)
        {
            var v = Normalize(draft);
            v.Id = Guid.NewGuid().ToString("D");
            v.Rev = 1;
            if (v.TimeInUtc == null && v.TimeOutUtc == null) v.TimeInUtc = _now();
            v.GuardIn = v.TimeInUtc == null ? "" : guard;
            v.GuardOut = v.TimeOutUtc == null ? "" : guard;
            Check(v);
            using var c = Open();
            var p = Parameters(v);
            p.AddRange(new (string, object?)[] { ("@machine", _machineId), ("@now", Format(_now())) });
            Execute(c, null, $"INSERT INTO Visits({Columns},MachineId,UpdatedAtUtc,IsDeleted,Rev,SyncedRev) VALUES({string.Join(",", Columns.Split(',').Select(x => "@" + x))},@machine,@now,0,1,0)", p.ToArray());
            Remember(v.Company);
            return v;
        }

        public Visit? Get(string id)
        {
            using var c = Open();
            return Read(c, null, "Id=@id AND IsDeleted=0", ("@id", id)).FirstOrDefault();
        }

        public List<Visit> Inside()
        {
            using var c = Open();
            return Read(c, null, "IsDeleted=0 AND TimeInUtc IS NOT NULL AND TimeOutUtc IS NULL ORDER BY TimeInUtc DESC");
        }

        public List<Visit> LeftSince(DateTime fromUtc)
        {
            using var c = Open();
            return Read(c, null, "IsDeleted=0 AND TimeOutUtc>=@from ORDER BY TimeOutUtc DESC", ("@from", Format(fromUtc)));
        }

        /// <summary>Các lượt vào mới nhất, mới trước.</summary>
        public List<Visit> LatestIn(int count)
        {
            using var c = Open();
            return Read(c, null, "IsDeleted=0 AND TimeInUtc IS NOT NULL ORDER BY TimeInUtc DESC LIMIT " + count);
        }

        /// <summary>Các lượt ra mới nhất, mới trước.</summary>
        public List<Visit> LatestOut(int count)
        {
            using var c = Open();
            return Read(c, null, "IsDeleted=0 AND TimeOutUtc IS NOT NULL ORDER BY TimeOutUtc DESC LIMIT " + count);
        }

        public ShiftPlan Shifts => ShiftPlan.Parse(Setting("shifts", ""));

        /// <summary><paramref name="shift"/> là vị trí ca trong <see cref="Shifts"/>, -1 là cả ngày.</summary>
        public List<Visit> Log(DateTime from, DateTime to, int shift, string? search) =>
            Log(from, to, shift < 0 ? Array.Empty<int>() : new[] { shift }, search);

        /// <summary>Sổ theo khoảng ngày và các ca đã chọn (không chọn ca nào là cả ngày).</summary>
        public List<Visit> Log(DateTime from, DateTime to, IReadOnlyCollection<int> shifts, string? search)
        {
            var plan = Shifts;
            using var c = Open();
            var matches = Rules.Matcher(search);
            // Lấy rộng thêm 1 ngày cho ca đêm, lọc chính xác ở Rules.InLog. Đọc tới đâu lọc tới đó cho đỡ tốn bộ nhớ.
            return Rows(c, null, "IsDeleted=0 AND COALESCE(TimeInUtc,TimeOutUtc)>=@a AND COALESCE(TimeInUtc,TimeOutUtc)<@b ORDER BY COALESCE(TimeInUtc,TimeOutUtc)",
                    ("@a", Format(VnTime.ToUtc(from.Date))), ("@b", Format(VnTime.ToUtc(to.Date.AddDays(2)))))
                .Where(v => Rules.InLog(v, from, to, plan, shifts) && matches(v, "")).ToList();
        }

        private List<Visit> Recent()
        {
            using var c = Open();
            return Read(c, null, "IsDeleted=0 ORDER BY UpdatedAtUtc DESC LIMIT 3000");
        }

        /// <summary>Khách đã từng vào, khớp số điện thoại hoặc biển số (từ 4 ký tự).</summary>
        public List<Visit> Suggest(string? phone, string? plates)
        {
            var digits = Rules.Digits(phone);
            var plate = Rules.PlateList(plates).LastOrDefault() ?? "";
            if (digits.Length < 4 && plate.Length < 4) return new List<Visit>();
            return Recent()
                .Where(v => digits.Length >= 4 && Rules.Digits(v.Phone).StartsWith(digits, StringComparison.Ordinal)
                         || plate.Length >= 4 && Rules.PlateList(v.Plates).Any(p => p.Contains(plate)))
                .GroupBy(v => v.FullName + "|" + v.Phone + "|" + v.Plates).Select(g => g.First()).Take(3).ToList();
        }

        /// <summary>Khách quen khớp chữ đang gõ (biển số, tên, số điện thoại, đơn vị…), mỗi người một dòng.</summary>
        public List<Visit> FindPeople(string? term, int count)
        {
            if (Rules.Clean(term).Length == 0) return new List<Visit>();
            var matches = Rules.Matcher(term);
            return Recent().Where(v => matches(v, ""))
                .GroupBy(v => v.FullName + "|" + v.Phone + "|" + v.Plates).Select(g => g.First()).Take(count).ToList();
        }

        /// <summary>Đơn vị đã từng ghi trong sổ. Khác nhau chỉ hoa thường, dấu thì lấy cách viết mới nhất.</summary>
        public List<string> Companies()
        {
            // Đọc cả sổ một lần rồi nhớ: sổ lớn mà quét lại ở mỗi lượt thì form mở bị khựng.
            lock (_companiesLock) return new List<string>(_companies ??= ReadCompanies());
        }

        private void Remember(string company)
        {
            if (company.Length == 0) return;
            lock (_companiesLock)
            {
                if (_companies == null || _companies.Any(x => Rules.Fold(x) == Rules.Fold(company))) return;
                _companies.Add(company);
                _companies.Sort(StringComparer.CurrentCultureIgnoreCase);
            }
        }

        // Sửa hoặc xoá thì đọc lại từ sổ, để tên gõ sai đã sửa không còn nằm trong gợi ý.
        private void Forget()
        {
            lock (_companiesLock) _companies = null;
        }

        private List<string> ReadCompanies()
        {
            using var c = Open();
            // Chỉ đọc cột đơn vị: form mở mỗi lượt, sổ vài năm vẫn phải nhanh.
            using var command = c.CreateCommand();
            command.CommandText = "SELECT Company FROM Visits WHERE IsDeleted=0 AND Company<>'' GROUP BY Company ORDER BY MAX(UpdatedAtUtc) DESC";
            var names = new List<string>();
            using (var r = command.ExecuteReader())
                while (r.Read()) names.Add(r.GetString(0));
            return names.GroupBy(Rules.Fold).Select(g => g.First()).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Lượt đang trong cảng trùng ít nhất một biển số.</summary>
        public Visit? InsideWithPlate(string? plates)
        {
            var mine = Rules.PlateList(plates);
            return mine.Count == 0 ? null : Inside().FirstOrDefault(v => Rules.PlateList(v.Plates).Intersect(mine).Any());
        }

        /// <summary>Cho ra; ghi chú lúc ra (nếu có) nối sau ghi chú cũ. Lượt đã ra thì không đổi gì, trả false.</summary>
        public bool CheckOut(string id, string guard, string note = "")
        {
            using var c = Open();
            return Execute(c, null, "UPDATE Visits SET Note=CASE WHEN @note='' THEN Note WHEN Note='' THEN @note ELSE Note||'; '||@note END,TimeOutUtc=@now,GuardOut=@g,UpdatedAtUtc=@now,Rev=Rev+1 WHERE Id=@id AND IsDeleted=0 AND TimeInUtc IS NOT NULL AND TimeOutUtc IS NULL",
                ("@now", Format(_now())), ("@g", guard), ("@id", id), ("@note", Rules.Clean(note))) == 1;
        }

        public void UndoCheckOut(string id, string guard)
        {
            var v = Get(id);
            if (v?.TimeOutUtc == null) return;
            v.TimeOutUtc = null;
            v.GuardOut = "";
            Update(v, guard, "Hoàn tác cho ra");
        }

        /// <summary>Sửa một lượt, bắt buộc lý do; ghi lại lịch sử trong cùng giao dịch.</summary>
        public void Update(Visit changed, string guard, string reason)
        {
            if (Rules.Clean(reason).Length == 0) throw new GateValidationException(new[] { "Ghi lý do sửa." });
            var v = Normalize(changed);
            if (v.TimeInUtc != null && v.GuardIn.Length == 0) v.GuardIn = guard;
            if (v.TimeOutUtc != null && v.GuardOut.Length == 0) v.GuardOut = guard;
            if (v.TimeOutUtc == null) v.GuardOut = "";
            using var c = Open();
            using var t = c.BeginTransaction();
            var old = Read(c, t, "Id=@id AND IsDeleted=0", ("@id", v.Id)).FirstOrDefault()
                      ?? throw new GateValidationException(new[] { "Lượt này không còn trong sổ." });
            if (old.Rev != v.Rev) throw new GateValidationException(new[] { "Lượt này vừa được thay đổi ở nơi khác. Đóng lại rồi mở lại để sửa." });
            Check(v, old);
            var p = Parameters(v);
            p.Add(("@now", Format(_now())));
            Execute(c, t, $"UPDATE Visits SET {string.Join(",", Columns.Split(',').Skip(1).Select(x => x + "=@" + x))},UpdatedAtUtc=@now,Rev=Rev+1 WHERE Id=@Id", p.ToArray());
            AddEdit(c, t, v.Id, guard, reason, Rules.Changes(old, v));
            t.Commit();
            Forget();
        }

        public void Delete(string id, string guard, string reason)
        {
            if (Rules.Clean(reason).Length == 0) throw new GateValidationException(new[] { "Ghi lý do xoá." });
            using var c = Open();
            using var t = c.BeginTransaction();
            if (Execute(c, t, "UPDATE Visits SET IsDeleted=1,UpdatedAtUtc=@now,Rev=Rev+1 WHERE Id=@id AND IsDeleted=0", ("@now", Format(_now())), ("@id", id)) == 1)
                AddEdit(c, t, id, guard, reason, "Xoá");
            t.Commit();
            Forget();
        }

        public const int DeletedLimit = 500;

        /// <summary>Lượt đã xoá, xoá gần nhất đứng trước.</summary>
        public List<Visit> Deleted()
        {
            using var c = Open();
            return Read(c, null, "IsDeleted=1 ORDER BY UpdatedAtUtc DESC LIMIT " + DeletedLimit);
        }

        public List<VisitEdit> Edits(string visitId)
        {
            var list = new List<VisitEdit>();
            using var c = Open();
            using var cmd = Command(c, null, "SELECT EditedBy,EditedAtUtc,Reason,Changes FROM VisitEdits WHERE VisitId=@id ORDER BY EditedAtUtc DESC", ("@id", visitId));
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new VisitEdit { EditedBy = r.GetString(0), EditedAtUtc = Parse(r.GetString(1)), Reason = r.GetString(2), Changes = r.GetString(3) });
            return list;
        }

        /// <summary>Lịch sử sửa của nhiều lượt trong một lần hỏi, mới nhất trước.</summary>
        public Dictionary<string, List<VisitEdit>> EditsFor(IReadOnlyList<string> visitIds)
        {
            var result = new Dictionary<string, List<VisitEdit>>();
            if (visitIds.Count == 0) return result;
            var parameters = visitIds.Select((id, i) => ("@p" + i, (object?)id)).ToArray();
            using var c = Open();
            using var cmd = Command(c, null, $"SELECT VisitId,EditedBy,EditedAtUtc,Reason,Changes FROM VisitEdits WHERE VisitId IN ({string.Join(",", parameters.Select(x => x.Item1))}) ORDER BY EditedAtUtc DESC", parameters);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                if (!result.TryGetValue(r.GetString(0), out var list)) result[r.GetString(0)] = list = new List<VisitEdit>();
                list.Add(new VisitEdit { EditedBy = r.GetString(1), EditedAtUtc = Parse(r.GetString(2)), Reason = r.GetString(3), Changes = r.GetString(4) });
            }
            return result;
        }

        private void AddEdit(SqliteConnection c, SqliteTransaction t, string visitId, string guard, string reason, string changes) =>
            Execute(c, t, "INSERT INTO VisitEdits(Id,VisitId,EditedBy,EditedAtUtc,Reason,Changes,MachineId,Rev,SyncedRev) VALUES(@id,@v,@g,@now,@r,@c,@m,1,0)",
                ("@id", Guid.NewGuid().ToString("D")), ("@v", visitId), ("@g", guard), ("@now", Format(_now())), ("@r", Rules.Clean(reason)), ("@c", changes), ("@m", _machineId));

        // ---------- danh mục và cài đặt ----------

        public List<CatalogItem> Items(Catalog catalog, bool activeOnly = false)
        {
            var list = new List<CatalogItem>();
            using var c = Open();
            using var cmd = Command(c, null, $"SELECT Id,Name,Active FROM {catalog} WHERE IsDeleted=0 {(activeOnly ? "AND Active=1" : "")} ORDER BY SortOrder,Name");
            using var r = cmd.ExecuteReader();
            while (r.Read()) list.Add(new CatalogItem { Id = r.GetString(0), Name = r.GetString(1), Active = r.GetInt64(2) == 1 });
            return list;
        }

        /// <summary>Thêm mục mới; trùng tên thì chỉ bật lại.</summary>
        public void AddItem(Catalog catalog, string name)
        {
            name = Rules.Clean(name);
            if (name.Length == 0) return;
            var same = Items(catalog).FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.CurrentCultureIgnoreCase));
            if (same != null) { SetItemActive(catalog, same.Id, true); return; }
            using var c = Open();
            InsertItem(c, null, catalog, Guid.NewGuid().ToString("D"), name, 1000);
        }

        public void SetItemActive(Catalog catalog, string id, bool active)
        {
            using var c = Open();
            Execute(c, null, $"UPDATE {catalog} SET Active=@a,UpdatedAtUtc=@now,Rev=Rev+1 WHERE Id=@id", ("@a", active ? 1 : 0), ("@now", Format(_now())), ("@id", id));
        }

        private void InsertItem(SqliteConnection c, SqliteTransaction? t, Catalog catalog, string id, string name, int order) =>
            Execute(c, t, $"INSERT INTO {catalog}(Id,Name,SortOrder,Active,MachineId,UpdatedAtUtc,IsDeleted,Rev,SyncedRev) VALUES(@id,@n,@o,1,@m,@now,0,1,0)",
                ("@id", id), ("@n", name), ("@o", order), ("@m", _machineId), ("@now", Format(_now())));

        public string Setting(string key, string fallback)
        {
            using var c = Open();
            using var cmd = Command(c, null, "SELECT Value FROM Settings WHERE Key=@k", ("@k", key));
            return cmd.ExecuteScalar() as string ?? fallback;
        }

        public void SetSetting(string key, string value)
        {
            using var c = Open();
            Execute(c, null, "INSERT OR REPLACE INTO Settings(Key,Value) VALUES(@k,@v)", ("@k", key), ("@v", value));
        }

        public string GateName => Setting("gate", "Cổng số 1");

        public int OverstayHours => int.TryParse(Setting("hours", "12"), out var h) && h > 0 ? h : 12;

        // ---------- sao lưu ----------

        /// <summary>
        /// Ghi bản sao của hôm nay trong <paramref name="folder"/>, giữ 30 bản mới nhất.
        /// Bản đang có nhiều lượt hơn sổ hiện tại (sổ chỉ tăng, ít đi là dữ liệu đã mất hoặc vừa khôi phục)
        /// được cất sang tên khác rồi mới ghi bản mới.
        /// </summary>
        public string Backup(string folder)
        {
            lock (_backupLock)
            {
                Directory.CreateDirectory(folder);
                var path = BackupPath(folder);
                if (File.Exists(path) && CountVisits(path) > CountVisits(DbPath))
                    File.Move(path, path.Substring(0, path.Length - 3) + "-truoc-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".db");
                var temp = path + ".tmp";
                if (File.Exists(temp)) File.Delete(temp);
                using (var source = Open())
                using (var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = temp, Pooling = false }.ToString()))
                {
                    target.Open();
                    source.BackupDatabase(target);
                    // Bản sao là một file độc lập, không để WAL (không chạy được trên ổ mạng).
                    Execute(target, null, "PRAGMA journal_mode=DELETE");
                }
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
                foreach (var old in Directory.GetFiles(folder, "vaora-????????.db").OrderByDescending(x => x, StringComparer.Ordinal).Skip(BackupKeep))
                    if (!string.Equals(old, path, StringComparison.OrdinalIgnoreCase)) File.Delete(old);
                return path;
            }
        }

        private static long CountVisits(string dbPath)
        {
            using var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString());
            c.Open();
            using var cmd = Command(c, null, "SELECT COUNT(*) FROM Visits");
            return (long)cmd.ExecuteScalar()!;
        }

        /// <summary>Sao lưu khi chưa có bản hôm nay hoặc bản đó cũ hơn 1 giờ. Trả cảnh báo khi một nơi bị lỗi.</summary>
        public string? BackupIfDue(bool force = false)
        {
            var errors = new List<string>();
            foreach (var folder in new[] { BackupDir, Setting("backup2", "") }.Where(x => x.Length > 0))
            {
                try
                {
                    var path = BackupPath(folder);
                    if (force || !File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TimeSpan.FromHours(1)) Backup(folder);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is SqliteException || e is ArgumentException || e is NotSupportedException || e is InvalidOperationException)
                {
                    errors.Add($"Không sao lưu được vào {folder}: {e.Message}");
                }
            }
            return errors.Count == 0 ? null : string.Join(Environment.NewLine, errors);
        }

        private string BackupPath(string folder) =>
            Path.Combine(folder, "vaora-" + VnTime.ToLocal(_now()).ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".db");

        // ---------- hạ tầng ----------

        private void Initialize()
        {
            Directory.CreateDirectory(DataDir);
            using var c = Open();
            Execute(c, null, "PRAGMA journal_mode=WAL");
            long version;
            using (var cmd = Command(c, null, "PRAGMA user_version")) version = (long)cmd.ExecuteScalar()!;
            if (version > SchemaVersion)
                throw new InvalidOperationException("Dữ liệu được tạo bởi bản app mới hơn. Hãy dùng bản mới nhất.");
            if (version < 1) CreateSchema(c);
            if (version >= 1 && version < SchemaVersion) BackupBeforeUpgrade(c);
            if (version < 2) AddIdNo(c);
            if (version < 3) AddUsers(c);
            ResetAdminIfAsked(c);
            Execute(c, null, "CREATE INDEX IF NOT EXISTS IX_Visits_Updated ON Visits(UpdatedAtUtc)");
            // Màn Sổ lọc và xếp theo mốc này: có chỉ mục thì xem một ngày không phải quét cả sổ.
            Execute(c, null, "CREATE INDEX IF NOT EXISTS IX_Visits_At ON Visits(COALESCE(TimeInUtc,TimeOutUtc))");
            // Tab Đã xoá: chỉ vài lượt trong cả sổ, không có chỉ mục riêng thì phải quét hết.
            Execute(c, null, "CREATE INDEX IF NOT EXISTS IX_Visits_Deleted ON Visits(UpdatedAtUtc) WHERE IsDeleted=1");
            _machineId = Setting("machine", "");
        }

        /// <summary>Giữ một bản sổ nguyên trạng trước khi đổi cấu trúc. Đã có bản đó thì không ghi đè.</summary>
        private void BackupBeforeUpgrade(SqliteConnection source)
        {
            Directory.CreateDirectory(BackupDir);
            var path = Path.Combine(BackupDir, $"truoc-nang-cap-v{SchemaVersion}.db");
            if (File.Exists(path)) return;
            var temp = path + ".tmp";
            if (File.Exists(temp)) File.Delete(temp);
            using (var target = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = temp, Pooling = false }.ToString()))
            {
                target.Open();
                source.BackupDatabase(target);
                Execute(target, null, "PRAGMA journal_mode=DELETE");
            }
            File.Move(temp, path);
        }

        private static void AddIdNo(SqliteConnection c)
        {
            using var t = c.BeginTransaction();
            Execute(c, t, "ALTER TABLE Visits ADD COLUMN IdNo TEXT NOT NULL DEFAULT ''");
            Execute(c, t, "PRAGMA user_version=2");
            t.Commit();
        }

        private void CreateSchema(SqliteConnection c)
        {
            using var t = c.BeginTransaction();
            const string sync = "MachineId TEXT NOT NULL,UpdatedAtUtc TEXT NOT NULL,IsDeleted INTEGER NOT NULL,Rev INTEGER NOT NULL,SyncedRev INTEGER NOT NULL";
            Execute(c, t, $@"
CREATE TABLE Visits(Id TEXT PRIMARY KEY,Type INTEGER NOT NULL,FullName TEXT NOT NULL,Phone TEXT NOT NULL,Company TEXT NOT NULL,Plates TEXT NOT NULL,
  HeadCount INTEGER NOT NULL,Members TEXT NOT NULL,Purpose TEXT NOT NULL,VehicleNote TEXT NOT NULL,Note TEXT NOT NULL,CardNo TEXT NOT NULL,ContainerNo TEXT NOT NULL,
  TimeInUtc TEXT,TimeOutUtc TEXT,GuardIn TEXT NOT NULL,GuardOut TEXT NOT NULL,{sync});
CREATE INDEX IX_Visits_In ON Visits(TimeInUtc);
CREATE INDEX IX_Visits_Out ON Visits(TimeOutUtc);
CREATE TABLE VisitEdits(Id TEXT PRIMARY KEY,VisitId TEXT NOT NULL,EditedBy TEXT NOT NULL,EditedAtUtc TEXT NOT NULL,Reason TEXT NOT NULL,Changes TEXT NOT NULL,
  MachineId TEXT NOT NULL,Rev INTEGER NOT NULL,SyncedRev INTEGER NOT NULL);
CREATE INDEX IX_VisitEdits_Visit ON VisitEdits(VisitId);
CREATE TABLE Guards(Id TEXT PRIMARY KEY,Name TEXT NOT NULL,SortOrder INTEGER NOT NULL,Active INTEGER NOT NULL,{sync});
CREATE TABLE Purposes(Id TEXT PRIMARY KEY,Name TEXT NOT NULL,SortOrder INTEGER NOT NULL,Active INTEGER NOT NULL,{sync});
CREATE TABLE Settings(Key TEXT PRIMARY KEY,Value TEXT NOT NULL);");
            _machineId = Guid.NewGuid().ToString("D");
            Execute(c, t, "INSERT INTO Settings(Key,Value) VALUES('machine',@m)", ("@m", _machineId));
            var purposes = new[] { "Lấy hàng", "Chở hàng vào", "Kiểm hoá", "Giám định", "Rút / đóng hàng container", "Chở container ra",
                "Chở ô tô (RoRo)", "Sửa chữa, khảo sát", "Liên hệ công tác", "Khác" };
            // Mã cố định để nhiều máy không sinh ra các mục trùng nhau khi đồng bộ.
            for (var i = 0; i < purposes.Length; i++)
                InsertItem(c, t, Catalog.Purposes, "purpose-" + (i + 1).ToString("00", CultureInfo.InvariantCulture), purposes[i], i);
            Execute(c, t, "PRAGMA user_version=1");
            t.Commit();
        }

        private SqliteConnection Open()
        {
            var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DbPath }.ToString());
            c.Open();
            Execute(c, null, "PRAGMA busy_timeout=5000");
            return c;
        }

        private static SqliteCommand Command(SqliteConnection c, SqliteTransaction? t, string sql, params (string, object?)[] parameters)
        {
            var cmd = c.CreateCommand();
            cmd.Transaction = t;
            cmd.CommandText = sql;
            foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
            return cmd;
        }

        private static int Execute(SqliteConnection c, SqliteTransaction? t, string sql, params (string, object?)[] parameters)
        {
            using var cmd = Command(c, t, sql, parameters);
            return cmd.ExecuteNonQuery();
        }

        private static List<Visit> Read(SqliteConnection c, SqliteTransaction? t, string where, params (string, object?)[] parameters) =>
            Rows(c, t, where, parameters).ToList();

        private static IEnumerable<Visit> Rows(SqliteConnection c, SqliteTransaction? t, string where, params (string, object?)[] parameters)
        {
            using var cmd = Command(c, t, $"SELECT {Columns},Rev FROM Visits WHERE {where}", parameters);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                yield return new Visit
                {
                    Id = r.GetString(0), Type = (VisitType)r.GetInt32(1), FullName = r.GetString(2), Phone = r.GetString(3),
                    Company = r.GetString(4), Plates = r.GetString(5), HeadCount = r.GetInt32(6), Members = r.GetString(7),
                    Purpose = r.GetString(8), VehicleNote = r.GetString(9), Note = r.GetString(10), CardNo = r.GetString(11), ContainerNo = r.GetString(12),
                    TimeInUtc = r.IsDBNull(13) ? (DateTime?)null : Parse(r.GetString(13)),
                    TimeOutUtc = r.IsDBNull(14) ? (DateTime?)null : Parse(r.GetString(14)),
                    GuardIn = r.GetString(15), GuardOut = r.GetString(16), IdNo = r.GetString(17), Rev = r.GetInt64(18),
                };
        }

        private static List<(string, object?)> Parameters(Visit v) => new List<(string, object?)>
        {
            ("@Id", v.Id), ("@Type", (int)v.Type), ("@FullName", v.FullName), ("@Phone", v.Phone), ("@Company", v.Company), ("@Plates", v.Plates),
            ("@HeadCount", v.HeadCount), ("@Members", v.Members), ("@Purpose", v.Purpose), ("@VehicleNote", v.VehicleNote), ("@Note", v.Note),
            ("@CardNo", v.CardNo), ("@ContainerNo", v.ContainerNo),
            ("@TimeInUtc", v.TimeInUtc == null ? null : Format(v.TimeInUtc.Value)),
            ("@TimeOutUtc", v.TimeOutUtc == null ? null : Format(v.TimeOutUtc.Value)),
            ("@GuardIn", v.GuardIn), ("@GuardOut", v.GuardOut), ("@IdNo", v.IdNo),
        };

        private static Visit Normalize(Visit source)
        {
            var v = source.Clone();
            v.FullName = Rules.Clean(v.FullName);
            v.Phone = Rules.Clean(v.Phone);
            v.Company = Rules.Clean(v.Company);
            v.Plates = Rules.Clean(v.Plates).ToUpperInvariant();
            v.Members = v.Type == VisitType.Group ? Rules.CleanLines(v.Members) : "";
            v.HeadCount = v.Type == VisitType.Group ? v.HeadCount : 1;
            v.Purpose = Rules.Clean(v.Purpose);
            v.VehicleNote = Rules.Clean(v.VehicleNote);
            v.Note = Rules.CleanLines(v.Note);
            v.CardNo = Rules.Clean(v.CardNo);
            v.IdNo = Rules.Clean(v.IdNo).ToUpperInvariant();
            v.ContainerNo = Rules.Clean(v.ContainerNo).ToUpperInvariant();
            return v;
        }

        private static void Check(Visit v, Visit? old = null)
        {
            var errors = VisitRules.Check(v, old);
            if (errors.Count > 0) throw new GateValidationException(errors.Select(x => x.Message));
        }

        private static string Format(DateTime utc) => utc.ToString(TimeFormat, CultureInfo.InvariantCulture);

        private static DateTime Parse(string text)
        {
            // Đúng khuôn do Format ghi ra thì cắt số trực tiếp, nhanh hơn ParseExact nhiều lần.
            if (text.Length == 24 && text[10] == 'T' && text[23] == 'Z')
            {
                int N(int at, int count)
                {
                    var n = 0;
                    for (var i = at; i < at + count; i++) n = n * 10 + (text[i] - '0');
                    return n;
                }
                return new DateTime(N(0, 4), N(5, 2), N(8, 2), N(11, 2), N(14, 2), N(17, 2), N(20, 3), DateTimeKind.Utc);
            }
            return DateTime.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        }
    }
}
