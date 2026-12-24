using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DvpGate.App;
using DvpGate.Core;
using Microsoft.Data.Sqlite;
using Xunit;

namespace DvpGate.Tests
{
    public sealed class GateTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "dvpgate-" + Guid.NewGuid().ToString("N"));
        private DateTime _now = VnTime.ToUtc(new DateTime(2026, 12, 23, 10, 0, 0));
        private readonly GateStore _store;

        public GateTests() => _store = new GateStore(_dir, () => _now);

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(_dir, true);
        }

        private static Visit Draft(string name = "Nguyễn Văn Đức", string plates = "15H-000.01") =>
            new Visit { FullName = name, Plates = plates, Phone = "0900 000 001", Purpose = "Lấy hàng" };

        [Fact]
        public void CheckOut_Note_AppendsWithoutEditHistory()
        {
            var draft = Draft();
            draft.Note = "6xe+6";
            var a = _store.Add(draft, "A");
            var b = _store.Add(Draft(), "A");

            Assert.True(_store.CheckOut(a.Id, "B", "  quên   thẻ "));
            Assert.True(_store.CheckOut(b.Id, "B", "trả thẻ"));

            Assert.Equal("6xe+6; quên thẻ", _store.Get(a.Id)!.Note);
            Assert.Equal("trả thẻ", _store.Get(b.Id)!.Note);
            Assert.Empty(_store.Edits(a.Id));
        }

        [Fact]
        public void CheckIn_ThenCheckOut_Once()
        {
            var v = _store.Add(Draft(), "A");
            Assert.Single(_store.Inside());
            _now = _now.AddHours(1);
            Assert.True(_store.CheckOut(v.Id, "B"));
            var first = _store.Get(v.Id)!.TimeOutUtc;
            _now = _now.AddHours(1);
            Assert.False(_store.CheckOut(v.Id, "C"));
            Assert.Equal(first, _store.Get(v.Id)!.TimeOutUtc);
            Assert.Equal("B", _store.Get(v.Id)!.GuardOut);
            Assert.Empty(_store.Inside());
            _store.UndoCheckOut(v.Id, "B");
            Assert.Single(_store.Inside());
        }

        [Fact]
        public void ExitWithoutEntry_IsNotInside()
        {
            var draft = Draft();
            draft.TimeOutUtc = _now;
            var v = _store.Add(draft, "A");
            Assert.Null(v.TimeInUtc);
            Assert.Empty(_store.Inside());
            Assert.Single(_store.LeftSince(ShiftPlan.Default.StartUtc(_now)));
        }

        [Fact]
        public void OldDatabase_IsUpgraded_AndBackedUp()
        {
            var v = _store.Add(Draft(), "A");
            using (var c = new SqliteConnection("Data Source=" + _store.DbPath))
            {
                c.Open();
                using var cmd = c.CreateCommand();
                cmd.CommandText = "ALTER TABLE Visits DROP COLUMN IdNo; DROP TABLE Users; PRAGMA user_version=1";
                cmd.ExecuteNonQuery();
            }

            var upgraded = new GateStore(_dir, () => _now);

            Assert.Equal(v.FullName, upgraded.Get(v.Id)!.FullName);
            Assert.Equal("", upgraded.Get(v.Id)!.IdNo);
            Assert.True(File.Exists(Path.Combine(upgraded.BackupDir, "truoc-nang-cap-v3.db")));
            var draft = Draft("Trần Thị Mai", "15H-000.02");
            draft.IdNo = "000000000000";
            Assert.Equal(draft.IdNo, upgraded.Get(upgraded.Add(draft, "A").Id)!.IdNo);
        }

        [Fact]
        public void Latest_SplitsInAndOut_NewestFirst()
        {
            var first = _store.Add(new Visit { FullName = "A", Plates = "15C-1", Purpose = "Khác" }, "g");
            var second = _store.Add(new Visit { FullName = "B", Plates = "15C-2", Purpose = "Khác" }, "g");
            _store.CheckOut(first.Id, "g");

            Assert.Equal(2, _store.LatestIn(10).Count);
            Assert.Single(_store.LatestIn(1));
            Assert.Equal(first.Id, Assert.Single(_store.LatestOut(10)).Id);
            Assert.Equal(second.Id, Assert.Single(_store.FindPeople("15c-2", 3)).Id);
            Assert.Empty(_store.FindPeople(" ", 3));
        }

        [Fact]
        public void Search_DoesNotStitchANameFromTwoPeople()
        {
            var group = new Visit { FullName = "Hoàng Quang Phong", Members = "Lê Ngọc Hải, Vũ Hữu Cường, Đỗ Thanh Lâm", Plates = "29H-393.60", Company = "Cơ khí Bến Sông" };
            Assert.False(Rules.Matches(group, "vũ hữu phong"));
            Assert.True(Rules.Matches(new Visit { FullName = "Vũ Hữu Phong" }, "vu huu phong"));
            // Thành viên đoàn vẫn tìm ra đoàn; tên đi kèm biển số hay đơn vị vẫn ra.
            Assert.True(Rules.Matches(group, "huu cuong"));
            Assert.True(Rules.Matches(group, "phong 29h"));
            Assert.True(Rules.Matches(group, "cuong bến sông"));
            // Trong tên chỉ khớp đầu từ: "an" không ra "Thanh", "Quang".
            Assert.False(Rules.Matches(new Visit { FullName = "Đỗ Thanh Quang" }, "an"));
        }

        [Fact]
        public void Companies_Cached_StillSeesNewAndEditedNames()
        {
            var v = _store.Add(new Visit { FullName = "A", Company = "Vận tải B", Purpose = "Khác" }, "g");
            Assert.Equal(new[] { "Vận tải B" }, _store.Companies());

            _store.Add(new Visit { FullName = "C", Company = "An Biên", Purpose = "Khác" }, "g");
            _store.Add(new Visit { FullName = "D", Company = "van tai b", Purpose = "Khác" }, "g");
            var edited = _store.Get(v.Id)!;
            edited.Company = "Cơ khí D";
            _store.Update(edited, "g", "sửa đơn vị");

            // Đọc lại từ sổ: lượt còn ghi đơn vị cũ viết không dấu nên gợi ý theo cách viết đó.
            Assert.Equal(new[] { "An Biên", "Cơ khí D", "van tai b" }, _store.Companies());

            _store.Delete(v.Id, "g", "ghi nhầm");
            Assert.Equal(new[] { "An Biên", "van tai b" }, _store.Companies());
        }

        [Fact]
        public void Xlsx_Overwrite_ReplacesWholeFile_AndKeepsOldOnFailure()
        {
            var folder = Path.Combine(Path.GetTempPath(), "dvpgate-xlsx-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                var path = Path.Combine(folder, "so.xlsx");
                File.WriteAllText(path, "cũ");
                Assert.Throws<InvalidOperationException>(new Action(() => Xlsx.Write(path, new[] { "A" }, Broken())));
                Assert.Equal("cũ", File.ReadAllText(path));

                Xlsx.Write(path, new[] { "A" }, new[] { new[] { "1" } });
                Assert.Equal((byte)'P', File.ReadAllBytes(path)[0]);
                Assert.Equal(new[] { path }, Directory.GetFiles(folder));
            }
            finally { Directory.Delete(folder, true); }

            static IEnumerable<IReadOnlyList<string>> Broken()
            {
                yield return new[] { "1" };
                throw new InvalidOperationException();
            }
        }

        [Theory]
        [InlineData("trần", true)]
        [InlineData("trần bình", true)]
        [InlineData("lái", true)]
        [InlineData("hải,", true)]
        [InlineData("ình", false)]
        public void Search_NamesWithPunctuation(string term, bool found)
        {
            var v = new Visit { FullName = "Lê Ngọc Hải, đội xe", Members = "2.Trần Văn Bình\nVũ Hữu Cường (lái xe)" };
            Assert.Equal(found, Rules.Matches(v, term));
        }

        [Fact]
        public void ShiftPlan_OwnEndTimes_OverlapAndGap()
        {
            TimeSpan H(int h) => TimeSpan.FromHours(h);
            var plan = ShiftPlan.Create(new[] { ("Sáng", H(6), H(14)), ("Chiều", H(13), H(18)), ("Đêm", H(22), H(5)) });
            var day = new DateTime(2026, 12, 22);

            // Lưu rồi đọc lại giữ nguyên; chuỗi bản cũ chỉ có giờ bắt đầu thì nối ca.
            Assert.Equal(plan.Serialize(), ShiftPlan.Parse(plan.Serialize()).Serialize());
            Assert.Equal("A|07:00|19:00;B|19:00|07:00", ShiftPlan.Parse("A|07:00;B|19:00").Serialize());

            Assert.Equal(new[] { "05:00–06:00", "18:00–22:00" }, ShiftPlan.Gaps(plan.Shifts.Select(x => (x.Start, x.End)).ToList()));
            Assert.Empty(ShiftPlan.Gaps(new[] { (H(7), H(19)), (H(19), H(7)) }));
            Assert.Equal(new[] { "19:00–07:00" }, ShiftPlan.Gaps(new[] { (H(7), H(19)) }));

            // Giờ giao ca thuộc cả hai; giờ hở không thuộc ca nào.
            Visit At(DateTime local) => new Visit { TimeInUtc = VnTime.ToUtc(local) };
            var both = At(day.AddHours(13.5));
            Assert.True(Rules.InLog(both, day, day, plan, 0));
            Assert.True(Rules.InLog(both, day, day, plan, 1));
            Assert.Equal(1, plan.IndexAt(day.AddHours(13.5)));
            var gap = At(day.AddHours(20));
            Assert.False(Rules.InLog(gap, day, day, plan, new[] { 0, 1, 2 }));
            Assert.True(Rules.InLog(gap, day, day, plan, -1));
            Assert.Equal(-1, plan.IndexAt(day.AddHours(20)));

            // Sau 0h của ca đêm tính cho hôm trước.
            var night = At(day.AddDays(1).AddHours(2));
            Assert.True(Rules.InLog(night, day, day, plan, 2));
            Assert.False(Rules.InLog(night, day.AddDays(1), day.AddDays(1), plan, 2));
        }

        [Fact]
        public void ShiftPlan_MoreThanTwelveHours_Rejected()
        {
            TimeSpan H(double h) => TimeSpan.FromHours(h);
            Assert.Null(ShiftPlan.Problem(new[] { ("Đêm", H(19), H(7)), ("Ngày", H(7), H(19)) }));
            Assert.Contains("Ngày", ShiftPlan.Problem(new[] { ("Ngày", H(12.55), H(11.5)) }));
            Assert.NotNull(ShiftPlan.Problem(new[] { ("Cả ngày", H(7), H(7)) }));
            Assert.NotNull(ShiftPlan.Problem(new[] { ("Đêm", H(18), H(7)) }));
            // Cấu hình đã lưu từ trước vẫn đọc được, không âm thầm thay bằng ca mặc định.
            Assert.Equal("Cả ngày", ShiftPlan.Parse("Cả ngày|07:00").Shifts.Single().Name);
        }

        [Fact]
        public void ShiftPlan_FirstDate_KeepsTheNightThatJustRan()
        {
            TimeSpan H(int h) => TimeSpan.FromHours(h);
            DateTime d23 = new DateTime(2026, 12, 23), d24 = d23.AddDays(1);
            var overlap = ShiftPlan.Create(new[] { ("Đêm", H(19), H(7)), ("Giao ca", H(6), H(8)), ("Ngày", H(7), H(19)) });
            Assert.Equal(d23, overlap.FirstDate(d24.AddHours(6.5)));
            Assert.Equal(d24, overlap.FirstDate(d24.AddHours(10)));

            var gap = ShiftPlan.Create(new[] { ("Đêm", H(19), H(5)), ("Ngày", H(7), H(17)) });
            Assert.Equal(d23, gap.FirstDate(d24.AddHours(5.5)));
            Assert.Equal(d24, gap.FirstDate(d24.AddHours(18)));
            Assert.Equal(d24, gap.FirstDate(d24.AddHours(20)));
        }

        [Fact]
        public void Fold_Table_SameAsNormalizingWholeString()
        {
            static string Reference(string value)
            {
                var result = new System.Text.StringBuilder();
                foreach (var c in Rules.Clean(value).ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD))
                {
                    if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
                    result.Append(c == 'đ' ? 'd' : c);
                }
                return result.ToString();
            }

            // Mọi ký tự một mình (bỏ nửa cặp và mã không hợp lệ).
            var wrong = Enumerable.Range(0, 0xFDD0).Select(i => (char)i).Where(c => !char.IsSurrogate(c))
                .Where(c => Rules.Fold("a" + c + "B") != Reference("a" + c + "B")).Select(c => ((int)c).ToString("X4")).ToList();
            Assert.Empty(wrong);

            foreach (var text in new[] { "  Đỗ   Thị\tHằng \n 29C-355.33  ", "VŨ HỮU PHONG", "Vu\u0303 (dấu rời)", "xe 🚚 vào", "", "   " })
                Assert.Equal(Reference(text), Rules.Fold(text));
        }

        [Fact]
        public void Suggestions_IgnoreAccents_PrefixFirst()
        {
            var names = new[] { "Công ty Hải Phòng", "Vận tải Đại Dương", "Đại lý Sao Biển" };
            Assert.Equal(new[] { "Đại lý Sao Biển", "Vận tải Đại Dương" }, Rules.Suggestions(names, "dai"));
            Assert.Equal(new[] { "Vận tải Đại Dương" }, Rules.Suggestions(names, "duong van"));
            Assert.Equal(3, Rules.Suggestions(names, "").Count);
            Assert.Empty(Rules.Suggestions(names, "xyz"));
        }

        [Theory]
        [InlineData("1-3, 5", "1,2,3,5")]
        [InlineData(" 4 ; 2,2 ", "2,4")]
        [InlineData("", null)]
        [InlineData("0", null)]
        [InlineData("3-1", null)]
        [InlineData("6", null)]
        [InlineData("1-2-3", null)]
        public void PageRange_Parse(string text, string? expected)
        {
            var pages = PageRange.Parse(text, 5);
            Assert.Equal(expected, pages == null ? null : string.Join(",", pages));
        }

        [Fact]
        public void EditsFor_ReturnsHistoryPerVisit()
        {
            var edited = _store.Add(Draft(), "A");
            var untouched = _store.Add(Draft("Trần Thị Mai", "15H-000.02"), "A");
            edited.Note = "lần một";
            _store.Update(edited, "B", "Sửa ghi chú");

            var history = _store.EditsFor(new[] { edited.Id, untouched.Id });

            Assert.Equal("Sửa ghi chú", Assert.Single(history[edited.Id]).Reason);
            Assert.False(history.ContainsKey(untouched.Id));
            Assert.Empty(_store.EditsFor(new string[0]));
        }

        [Fact]
        public void Accounts_DefaultAdmin_Login_AndRules()
        {
            var admin = _store.Login("ADMIN", "admin")!;
            Assert.True(admin.IsAdmin);
            Assert.Null(_store.Login("admin", "sai"));

            var guard = _store.SaveUser(new User { UserName = "hoa", FullName = "Bác Hòa" }, "1");
            Assert.False(_store.Login("hoa", "1")!.IsAdmin);
            Assert.Throws<GateValidationException>(() => _store.SaveUser(new User { UserName = "HOA", FullName = "Khác" }, ""));

            // Sửa không đổi mật khẩu; khoá thì không vào được.
            guard.FullName = "Bác Hoà";
            _store.SaveUser(guard, null);
            Assert.NotNull(_store.Login("hoa", "1"));
            guard.Active = false;
            _store.SaveUser(guard, null);
            Assert.Null(_store.Login("hoa", "1"));

            admin.IsAdmin = false;
            Assert.Throws<GateValidationException>(() => _store.SaveUser(admin, null));
        }

        [Theory]
        [InlineData("")]
        [InlineData(".txt")]
        public void Accounts_ResetFile_RestoresAdmin(string hiddenExtension)
        {
            var admin = _store.Login("admin", "admin")!;
            _store.SaveUser(admin, "quen-mat-roi");
            var flag = Path.Combine(_dir, GateStore.ResetFileName + hiddenExtension);
            File.WriteAllText(flag, "");

            var other = Path.Combine(_dir, GateStore.ResetFileName + (hiddenExtension.Length == 0 ? ".txt" : ""));
            File.WriteAllText(other, "");

            var reopened = new GateStore(_dir, () => _now);

            Assert.NotNull(reopened.Login("admin", "admin"));
            Assert.False(File.Exists(flag));
            Assert.False(File.Exists(other));
        }

        [Fact]
        public void ShiftPlan_ThreeShifts_CoverTheDay()
        {
            var plan = ShiftPlan.Create(new[] { ("Ca 3", TimeSpan.FromHours(22)), ("Ca 1", TimeSpan.FromHours(6)), ("Ca 2", TimeSpan.FromHours(14)) });
            _store.SetSetting("shifts", plan.Serialize());

            Assert.Equal("Ca 1 06–14h", _store.Shifts.Shifts[0].Label);
            Assert.Equal("Ca 3 22–06h", _store.Shifts.Shifts[2].Label);
            var early = new DateTime(2026, 12, 23, 5, 59, 0);
            Assert.Equal(2, plan.IndexAt(early));
            Assert.Equal(new DateTime(2026, 12, 22), plan.DateOf(early));
            Assert.Equal(0, plan.IndexAt(early.AddMinutes(1)));
            Assert.NotNull(ShiftPlan.Problem(new[] { ("A", TimeSpan.Zero, TimeSpan.Zero), ("B", TimeSpan.Zero, TimeSpan.Zero) }));
            Assert.Equal(2, ShiftPlan.Parse("hỏng").Shifts.Count);
        }

        [Fact]
        public void Validation()
        {
            Assert.Throws<GateValidationException>(() => _store.Add(new Visit { Purpose = "Khác" }, "A"));
            Assert.Throws<GateValidationException>(() => _store.Add(new Visit { FullName = "X" }, "A"));
            var group = Draft();
            group.Type = VisitType.Group;
            group.HeadCount = 0;
            Assert.Throws<GateValidationException>(() => _store.Add(group, "A"));
            var backwards = Draft();
            backwards.TimeInUtc = _now;
            backwards.TimeOutUtc = _now.AddMinutes(-1);
            Assert.Throws<GateValidationException>(() => _store.Add(backwards, "A"));
            _store.Add(new Visit { Plates = "29C-000.03", Purpose = "Khác" }, "A"); // chỉ biển số vẫn được
        }

        [Theory]
        [InlineData("Phone", "ưqewqe")]
        [InlineData("Phone", "12345")]
        [InlineData("Phone", "99999999999999999999")]
        [InlineData("Plates", "ƯQEWQE")]
        [InlineData("Plates", "ABCDEF")]
        [InlineData("FullName", "Đức 123")]
        public void Validation_RejectsBadFormat(string field, string value)
        {
            var draft = Draft();
            typeof(Visit).GetProperty(field)!.SetValue(draft, value);
            Assert.Equal(field, Assert.Single(VisitRules.Check(With(draft))).Field);
            Assert.Throws<GateValidationException>(() => _store.Add(draft, "A"));
        }

        [Theory]
        [InlineData("Phone", "0900 000 001 / +84 912.345.678")]
        [InlineData("Plates", "15h-123.45, 29LD 000.01, 15R-00012")]
        [InlineData("FullName", "Đỗ Thị Hạnh (lái xe)")]
        [InlineData("Phone", "+86 138 0013 8000")]
        [InlineData("Phone", "+856 20 5555 1234")]
        [InlineData("Phone", "0084 912 345 678")]
        [InlineData("Phone", "(+84) 912 345 678")]
        [InlineData("Plates", "15C-123.45+15R-001.23")]
        [InlineData("Plates", "15C-123.45 (15R-001.23)")]
        [InlineData("FullName", "O’Brien / Trần Văn B")]
        public void Validation_AcceptsRealWorldInput(string field, string value)
        {
            var draft = Draft();
            typeof(Visit).GetProperty(field)!.SetValue(draft, value);
            Assert.Empty(VisitRules.Check(With(draft)));
        }

        [Fact]
        public void Validation_OnEdit_OnlyChecksChangedFields()
        {
            var old = With(Draft());
            old.Phone = "ưqewqe"; // dữ liệu lưu từ trước khi có kiểm tra
            var edited = old.Clone();
            edited.VehicleNote = "2 chuyến";
            Assert.Empty(VisitRules.Check(edited, old));
            edited.Phone = "abc";
            Assert.Equal("Phone", Assert.Single(VisitRules.Check(edited, old)).Field);
        }

        private Visit With(Visit draft)
        {
            draft.TimeInUtc = _now;
            return draft;
        }

        [Fact]
        public void Edit_NeedsReason_AndKeepsHistory_DeleteIsSoft()
        {
            var v = _store.Add(Draft(), "A");
            v.Company = "Công ty Sao Biển";
            Assert.Throws<GateValidationException>(() => _store.Update(v, "A", " "));
            _store.Update(v, "A", "bổ sung đơn vị");
            Assert.Contains("Sao Biển", _store.Edits(v.Id).Single().Changes);
            _store.Delete(v.Id, "A", "nhập nhầm");
            Assert.Null(_store.Get(v.Id));
            Assert.Empty(_store.Inside());
            Assert.Equal(2, _store.Edits(v.Id).Count);
            using var c = new SqliteConnection("Data Source=" + _store.DbPath);
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT Rev || '/' || IsDeleted || '/' || SyncedRev FROM Visits";
            Assert.Equal("3/1/0", cmd.ExecuteScalar());
        }

        [Fact]
        public void StaleEdit_IsRejected()
        {
            var v = _store.Add(Draft(), "A");
            var stale = _store.Get(v.Id)!;
            _store.CheckOut(v.Id, "B");
            stale.Note = "sửa muộn";
            Assert.Throws<GateValidationException>(() => _store.Update(stale, "A", "x"));
            Assert.NotNull(_store.Get(v.Id)!.TimeOutUtc);
        }

        [Fact]
        public void Backup_KeepsFullerCopy_AndSurvivesClockReset()
        {
            _store.Add(Draft(), "A");
            var path = _store.Backup(_store.BackupDir);
            var other = new GateStore(Path.Combine(_dir, "trong"), () => _now);
            other.Backup(_store.BackupDir);
            Assert.True(File.Exists(path));
            Assert.Single(Directory.GetFiles(_store.BackupDir, "*-truoc-*.db"));
            for (var i = 1; i <= 31; i++) { _now = _now.AddDays(1); _store.Backup(_store.BackupDir); }
            _now = VnTime.ToUtc(new DateTime(2009, 1, 1, 10, 0, 0));
            Assert.True(File.Exists(_store.Backup(_store.BackupDir)));
        }

        [Theory]
        [InlineData("cong tac", true)]        // mục đích / ghi chú
        [InlineData("000100974037", true)]    // CMND
        [InlineData("0001 0097", true)]
        [InlineData("039", true)]             // số thẻ
        [InlineData("phong dieu do", true)]   // ghi chú
        [InlineData("hoang van", true)]       // thành viên đoàn
        [InlineData("bac hoa", true)]         // người trực
        [InlineData("duc do", true)]          // hai từ ở hai ô khác nhau
        [InlineData("duc khongco", false)]
        [InlineData("23/12", true)]           // ngày
        [InlineData("09:15", true)]           // giờ
        [InlineData("2026", false)]           // số trơn không khớp ngày
        [InlineData("duc ghi trung", true)]   // thêm lý do xoá
        public void Search_LooksInEveryField(string term, bool expected)
        {
            var v = new Visit
            {
                FullName = "Vũ Đức", Purpose = "Liên hệ công tác", IdNo = "000100974037", CardNo = "039",
                Note = "hẹn phòng điều độ", Members = "Hoàng Văn Hải", GuardIn = "Bác Hòa",
                TimeInUtc = VnTime.ToUtc(new DateTime(2026, 12, 23, 9, 15, 0)),
            };
            Assert.Equal(expected, Rules.Matches(v, term, "ghi trùng"));
        }

        [Fact]
        public void Deleted_ListsRemovedVisits_WithReason()
        {
            var kept = _store.Add(Draft(), "A");
            var gone = _store.Add(Draft("Trần Thị Mai", "15H-000.02"), "A");

            _store.Delete(gone.Id, "B", "ghi trùng");

            Assert.Equal(gone.Id, Assert.Single(_store.Deleted()).Id);
            Assert.Equal("ghi trùng", _store.EditsFor(new[] { gone.Id })[gone.Id][0].Reason);
            Assert.Equal(kept.Id, Assert.Single(_store.Inside()).Id);
        }

        [Fact]
        public void Search_Suggest_Duplicate_KeepLines()
        {
            var group = Draft();
            group.Type = VisitType.Group;
            group.HeadCount = 3;
            group.Members = "An\n  Bình ";
            var v = _store.Add(group, "A");
            Assert.Equal("An\nBình", v.Members);
            Assert.True(Rules.Matches(v, "duc"));
            Assert.True(Rules.Matches(v, "15h00001"));
            Assert.True(Rules.Matches(v, "0900000"));
            Assert.False(Rules.Matches(v, "hải"));
            Assert.Single(_store.Suggest("0900", ""));
            Assert.Single(_store.Suggest("", "15H-000"));
            Assert.Empty(_store.Suggest("09", "15"));
            Assert.NotNull(_store.InsideWithPlate("29E-1, 15h 000.01"));
            Assert.Null(_store.InsideWithPlate("15H-000.02"));
        }

        [Fact]
        public void Shifts()
        {
            var night = Draft();
            night.TimeInUtc = VnTime.ToUtc(new DateTime(2026, 12, 23, 2, 0, 0)); // ca đêm của ngày 22
            _store.Add(night, "A");
            var d22 = new DateTime(2026, 12, 22);
            Assert.Single(_store.Log(d22, d22, 1, ""));
            Assert.Empty(_store.Log(d22.AddDays(1), d22.AddDays(1), 1, ""));
            Assert.Single(_store.Log(d22.AddDays(1), d22.AddDays(1), -1, ""));
            Assert.Empty(_store.Log(d22.AddDays(1), d22.AddDays(1), 0, ""));
            // Chọn nhiều ca: lượt ca đêm vẫn tính theo ngày bắt đầu ca; không chọn ca nào là cả ngày theo lịch.
            Assert.Single(_store.Log(d22, d22, new[] { 0, 1 }, ""));
            Assert.Empty(_store.Log(d22.AddDays(1), d22.AddDays(1), new[] { 0, 1 }, ""));
            Assert.Single(_store.Log(d22.AddDays(1), d22.AddDays(1), Array.Empty<int>(), ""));
            Assert.Equal(VnTime.ToUtc(new DateTime(2026, 12, 22, 19, 0, 0)), ShiftPlan.Default.StartUtc(VnTime.ToUtc(new DateTime(2026, 12, 23, 6, 59, 0))));
        }

        [Theory]
        [InlineData("7:45", true)]
        [InlineData("0745", true)]
        [InlineData("7h45", true)]
        [InlineData("24:00", false)]
        [InlineData("7", false)]
        public void ParseTime(string text, bool ok)
        {
            Assert.Equal(ok, VnTime.TryParseTime(text, out var t));
            if (ok) Assert.Equal(new TimeSpan(7, 45, 0), t);
        }

        [Fact]
        public void Catalog_Settings_Reopen_Backup()
        {
            Assert.Equal(10, _store.Items(Catalog.Purposes).Count);
            _store.AddItem(Catalog.Guards, "Bảo vệ A");
            _store.AddItem(Catalog.Guards, "BẢO VỆ A");
            Assert.Single(_store.Items(Catalog.Guards));
            _store.SetSetting("gate", "Cổng số 2");
            _store.Add(Draft(), "A");
            var again = new GateStore(_dir, () => _now);
            Assert.Equal("Cổng số 2", again.GateName);
            Assert.Single(again.Inside());
            Assert.Equal(10, again.Items(Catalog.Purposes).Count);

            Assert.Null(again.BackupIfDue());
            var backup = Directory.GetFiles(again.BackupDir, "vaora-*.db").Single();
            var restored = Path.Combine(_dir, "khoiphuc");
            Directory.CreateDirectory(restored);
            File.Copy(backup, Path.Combine(restored, "vaora.db"));
            Assert.Single(new GateStore(restored, () => _now).Inside());

            again.SetSetting("backup2", "Z:\\khong-co\\thu-muc");
            Assert.NotNull(again.BackupIfDue());
        }

        [Fact]
        public void Excel_KeepsLeadingZero()
        {
            var draft = Draft();
            draft.Company = "=1+1 <x>";
            _store.Add(draft, "A");
            var path = Path.Combine(_dir, "so.xlsx");
            LogExport.Excel(path, _store.Inside());
            using var zip = ZipFile.OpenRead(path);
            using var reader = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
            var xml = reader.ReadToEnd();
            new System.Xml.XmlDocument().LoadXml(xml);
            Assert.Contains(">0900 000 001<", xml);
            Assert.Contains("=1+1 &lt;x&gt;", xml);
            Assert.DoesNotContain("<f>", xml);
        }

        [Fact]
        public void Print_PaginatesAndRenders()
        {
            for (var i = 0; i < 60; i++) _store.Add(Draft("Khách " + (char)('A' + i % 26)), "A");
            var visits = _store.Inside();
            var png = Environment.GetEnvironmentVariable("DVPGATE_PRINT_PNG");
            var pages = 0;
            Exception? error = null;
            var thread = new Thread(() =>
            {
                try
                {
                    if (Application.Current == null) _ = new Application();
                    Application.ResourceAssembly ??= typeof(LogPrint).Assembly;
                    var header = new PrintHeader("Cổng số 1", "Từ ngày 23/12/2026");
                    var document = LogPrint.Build(visits, header);
                    pages = document.Pages.Count;
                    Assert.Single(LogPrint.Build(visits, header, new[] { 2 }).Pages);
                    if (string.IsNullOrEmpty(png)) return;
                    var page = document.Pages[0].GetPageRoot(false);
                    page.Measure(new Size(page.Width, page.Height));
                    page.Arrange(new Rect(0, 0, page.Width, page.Height));
                    page.UpdateLayout();
                    var bitmap = new RenderTargetBitmap((int)page.Width, (int)page.Height, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(page);
                    var encoder = new PngBitmapEncoder();
                    encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file = File.Create(png);
                    encoder.Save(file);
                }
                catch (Exception e) { error = e; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            Assert.Null(error);
            Assert.InRange(pages, 2, 5);
        }
    }
}
