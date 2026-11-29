using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace RanceQuestSaveHelper
{
    // Preserve the original store and journal keys. The old interrupt slot is displayed as slot 20.
    internal enum Slot
    {
        One, Two, Interrupt, Three, Four, Five, Six, Seven, Eight, Nine, Ten,
        Eleven, Twelve, Thirteen, Fourteen, Fifteen, Sixteen, Seventeen, Eighteen, Nineteen
    }

    internal enum SaveKind { Normal, Interrupt }

    internal sealed class Snapshot
    {
        public readonly string Folder;
        public readonly DateTime SavedAt;
        public readonly string[] Hashes;
        public readonly SaveKind Kind;

        public Snapshot(string folder, DateTime savedAt, string[] hashes, SaveKind kind)
        {
            Folder = folder;
            SavedAt = savedAt;
            Hashes = hashes;
            Kind = kind;
        }
    }

    internal sealed class SaveStore
    {
        private readonly string root;
        private readonly string prefix;
        public readonly string Live;
        public bool NativeEnabled { get; private set; }
        public static readonly Slot[] Slots = Enum.GetValues(typeof(Slot)).Cast<Slot>()
            .OrderBy(slot => slot == Slot.Interrupt ? Int32.MaxValue : (int)slot).ToArray();

        public SaveStore(string root, string live, string prefix)
        {
            this.root = root;
            this.prefix = prefix;
            Live = live;
            Directory.CreateDirectory(root);
        }

        public string[] Names(SaveKind kind)
        {
            return NumberedNames(kind == SaveKind.Interrupt ? 920 : 20);
        }

        private string[] NumberedNames(int number)
        {
            string stem = prefix + "_" + number.ToString("000", CultureInfo.InvariantCulture);
            return new[] { stem + ".ASD", stem + "_DAT.ASD", stem + "_INF.ASD" };
        }

        private string[] NativeNames(Slot slot)
        {
            return NumberedNames(601 + Array.IndexOf(Slots, slot));
        }

        public DateTime? LiveDate(SaveKind kind)
        {
            var files = Names(kind).Select(name => new FileInfo(Path.Combine(Live, name))).ToArray();
            if (files.Any(file => !file.Exists || file.Length == 0)) return null;
            return files.Max(file => file.LastWriteTimeUtc).ToLocalTime();
        }

        private string SlotFolder(Slot slot)
        {
            return Path.Combine(root, slot.ToString());
        }

        public Snapshot Current(Slot slot)
        {
            string folder = SlotFolder(slot);
            string pointer = Path.Combine(folder, "current.txt");
            if (!File.Exists(pointer)) return null;
            return ReadSnapshot(folder, File.ReadAllText(pointer), LegacyKind(slot));
        }

        private Snapshot NativeCurrent(Slot slot)
        {
            if (!NativeEnabled) return null;
            string[] names = NativeNames(slot);
            var files = names.Select(name => new FileInfo(Path.Combine(Live, name))).ToArray();
            if (files.Any(file => !file.Exists || file.Length == 0)) return null;
            using (var input = new FileStream(files[2].FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new BinaryReader(input))
            {
                byte[] header = reader.ReadBytes(23);
                if (header.Length != 23 || header[0] != 'V' || header[1] != 'S' || header[2] != 'F' ||
                    header[8] != 1 || header[13] != 1 || header[18] != 1) return null;
                var kind = BitConverter.ToInt32(header, 19) == 9 ? SaveKind.Interrupt : SaveKind.Normal;
                return new Snapshot(Live, files.Max(file => file.LastWriteTimeUtc), null, kind);
            }
        }

        public Snapshot Display(Slot slot)
        {
            try { return NativeCurrent(slot) ?? Current(slot); }
            catch (IOException) { return Current(slot); }
        }

        public void EnableNative()
        {
            NativeEnabled = true;
            foreach (Slot slot in Slots)
            {
                Snapshot archive = Current(slot);
                if (archive != null && NativeNames(slot).All(name => !File.Exists(Path.Combine(Live, name))))
                    Install(archive, true, () => true, NativeNames(slot));
            }
        }

        public bool Backup(Slot slot, SaveKind kind, string source)
        {
            string folder = SlotFolder(slot);
            Snapshot previous = Current(slot);
            Snapshot snapshot = Capture(kind, source, folder, true, previous);
            if (NativeEnabled && String.Equals(source, Live, StringComparison.OrdinalIgnoreCase))
            {
                string[] names = NativeNames(slot);
                Snapshot before = Capture(kind, Live, Path.Combine(root, "BeforeSlotWrite"), false, null, names);
                try { Install(snapshot, true, () => true, names); }
                catch
                {
                    Install(before, false, () => true, names);
                    throw;
                }
            }
            if (snapshot == previous) return false;
            PublishSnapshot(folder, snapshot);
            return true;
        }

        private static void PublishSnapshot(string folder, Snapshot snapshot)
        {
            WriteAtomic(Path.Combine(folder, "current.txt"), Path.GetFileName(snapshot.Folder));
        }

        public void ImportDesktop(string desktop)
        {
            string[] folders = { "存档1", "存档2", "中断存档" };
            foreach (Slot slot in new[] { Slot.One, Slot.Two, Slot.Interrupt })
            {
                string source = Path.Combine(desktop, folders[(int)slot]);
                SaveKind kind = LegacyKind(slot);
                if (Current(slot) == null && Names(kind).All(name => File.Exists(Path.Combine(source, name))))
                    Backup(slot, kind, source);
            }
        }

        private static SaveKind LegacyKind(Slot slot)
        {
            return slot == Slot.Interrupt ? SaveKind.Interrupt : SaveKind.Normal;
        }

        private static string NewId()
        {
            return DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N");
        }

        private static string Hash(Stream input)
        {
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(input));
        }

        private static Snapshot ReadSnapshot(string parent, string id, SaveKind legacyKind)
        {
            if (String.IsNullOrEmpty(id) || Path.GetFileName(id) != id || id == "." || id == "..")
                throw new IOException("备份目录记录无效。");
            string folder = Path.Combine(parent, id);
            string[] data = File.ReadAllLines(Path.Combine(folder, "snapshot.txt"));
            DateTime saved;
            SaveKind kind = legacyKind;
            if (data.Length < 4 || data.Length > 5 ||
                !DateTime.TryParseExact(data[0], "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out saved) ||
                (data.Length == 5 && (!Enum.TryParse(data[4], out kind) || !Enum.IsDefined(typeof(SaveKind), kind))))
                throw new IOException("备份记录不完整。");
            return new Snapshot(folder, saved, data.Skip(1).Take(3).ToArray(), kind);
        }

        private Snapshot Capture(SaveKind kind, string source, string parent, bool complete, Snapshot previous, string[] sourceNames = null)
        {
            string[] names = Names(kind);
            string[] paths = (sourceNames ?? names).Select(name => Path.Combine(source, name)).ToArray();
            var inputs = new FileStream[paths.Length];
            var dates = new DateTime?[paths.Length];
            var hashes = new string[paths.Length];
            try
            {
                // Keep all three handles open while hashing and copying so the game cannot replace a member mid-capture.
                for (int i = 0; i < paths.Length; i++)
                {
                    if (!File.Exists(paths[i]) && !complete) continue;
                    if (!File.Exists(paths[i])) throw new IOException("游戏存档三件套不齐。请先在游戏里存档。");
                    inputs[i] = new FileStream(paths[i], FileMode.Open, FileAccess.Read, FileShare.Read);
                    if (complete && inputs[i].Length == 0) throw new IOException("游戏存档里有空文件，请重新存档后再试。");
                    dates[i] = File.GetLastWriteTimeUtc(paths[i]);
                }

                DateTime saved = dates.Where(date => date.HasValue).Select(date => date.Value).DefaultIfEmpty(DateTime.UtcNow).Max();
                if (complete && String.Equals(source, Live, StringComparison.OrdinalIgnoreCase) &&
                    ((DateTime.UtcNow - saved).TotalMilliseconds < 500 ||
                     (saved - dates.Min().Value).TotalSeconds > 5))
                    throw new IOException("存档刚写入或三份文件时间不一致。等游戏存完后重试。");

                for (int i = 0; i < inputs.Length; i++)
                {
                    hashes[i] = inputs[i] == null ? "-" : Hash(inputs[i]);
                    if (inputs[i] != null) inputs[i].Position = 0;
                }
                if (previous != null && previous.Kind == kind && hashes.SequenceEqual(previous.Hashes))
                {
                    Verify(previous, true);
                    return previous;
                }

                string folder = Path.Combine(parent, NewId());
                Directory.CreateDirectory(folder);
                for (int i = 0; i < inputs.Length; i++)
                {
                    if (inputs[i] == null) continue;
                    string destination = Path.Combine(folder, names[i]);
                    WriteData(destination, inputs[i]);
                    File.SetLastWriteTimeUtc(destination, dates[i].Value);
                }
                var snapshot = new Snapshot(folder, saved, hashes, kind);
                Verify(snapshot, complete);
                WriteAtomic(Path.Combine(folder, "snapshot.txt"), String.Join("\n", new[] { saved.ToString("o", CultureInfo.InvariantCulture) }.Concat(hashes).Concat(new[] { kind.ToString() })));
                return snapshot;
            }
            finally
            {
                foreach (var input in inputs) if (input != null) input.Dispose();
            }
        }

        private static void WriteData(string destination, Stream input)
        {
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                input.CopyTo(output);
                output.Flush(true);
            }
        }

        private void Verify(Snapshot snapshot, bool complete)
        {
            string[] names = Names(snapshot.Kind);
            for (int i = 0; i < names.Length; i++)
            {
                if (!complete && snapshot.Hashes[i] == "-") continue;
                string file = Path.Combine(snapshot.Folder, names[i]);
                using (var input = File.OpenRead(file))
                {
                    if (Hash(input) != snapshot.Hashes[i]) throw new IOException("备份校验失败，已停止操作。");
                }
            }
        }

        private sealed class RestorePoint
        {
            public readonly Slot Slot;
            public readonly string Id;

            public RestorePoint(Slot slot, string id) { Slot = slot; Id = id; }
            public override string ToString() { return Slot + " " + Id; }
        }

        private string Journal { get { return Path.Combine(root, "restore-state.txt"); } }
        private string Recovery { get { return Path.Combine(root, "BeforeRestore"); } }

        private RestorePoint[] State()
        {
            if (!File.Exists(Journal)) return new RestorePoint[2];
            string[] data = File.ReadAllLines(Journal);
            if (data.Length != 2) throw new IOException("恢复记录无法读取。");
            return data.Select(line =>
            {
                if (line == "-") return null;
                string[] fields = line.Split(' ');
                Slot slot;
                if (fields.Length != 2 || !Enum.TryParse(fields[0], out slot) || !Enum.IsDefined(typeof(Slot), slot))
                    throw new IOException("恢复记录无效。");
                return new RestorePoint(slot, fields[1]);
            }).ToArray();
        }

        private void SaveState(RestorePoint pending, RestorePoint undo)
        {
            WriteAtomic(Journal, (pending == null ? "-" : pending.ToString()) + "\n" + (undo == null ? "-" : undo.ToString()) + "\n");
        }

        public bool NeedsRecovery { get { return State()[0] != null; } }
        public bool CanUndo { get { return State()[1] != null; } }

        public Snapshot PrepareRestore(Slot slot)
        {
            if (NeedsRecovery) throw new IOException("请先回滚上次未完成的恢复。");
            Snapshot snapshot = Current(slot);
            Snapshot native = NativeCurrent(slot);
            if (native != null)
            {
                string folder = SlotFolder(slot);
                Snapshot archived = Capture(native.Kind, Live, folder, true, snapshot, NativeNames(slot));
                if (archived != snapshot) PublishSnapshot(folder, archived);
                snapshot = archived;
            }
            if (snapshot == null) throw new IOException("这个槽位还没有存档。");
            Verify(snapshot, true);
            return snapshot;
        }

        public void Restore(Slot slot, Func<bool> gameClosed)
        {
            ReplaceWith(slot, PrepareRestore(slot), false, gameClosed);
        }

        public void RequestBootLoad(SaveKind kind)
        {
            if (!NativeEnabled) return;
            string normal = Path.Combine(Live, "rqs-boot-normal.flag");
            string interrupt = Path.Combine(Live, "rqs-boot-interrupt.flag");
            File.Delete(kind == SaveKind.Interrupt ? normal : interrupt);
            WriteAtomic(kind == SaveKind.Interrupt ? interrupt : normal, "RQS");
        }

        public void Undo(Func<bool> gameClosed)
        {
            RestorePoint undo = State()[1];
            if (undo == null) throw new IOException("没有可撤销的恢复记录。");
            ReplaceWith(undo.Slot, ReadSnapshot(Recovery, undo.Id, LegacyKind(undo.Slot)), true, gameClosed);
        }

        public void Recover(Func<bool> gameClosed)
        {
            var state = State();
            if (state[0] == null) return;
            EnsureClosed(gameClosed);
            RestorePoint pending = state[0];
            Install(ReadSnapshot(Recovery, pending.Id, LegacyKind(pending.Slot)), false, gameClosed);
            SaveState(null, state[1]);
        }

        private void ReplaceWith(Slot slot, Snapshot snapshot, bool undo, Func<bool> gameClosed)
        {
            EnsureClosed(gameClosed);
            var state = State();
            if (state[0] != null) throw new IOException("请先回滚上次未完成的恢复。");
            Verify(snapshot, !undo);
            Snapshot before = Capture(snapshot.Kind, Live, Recovery, false, null);
            var pending = new RestorePoint(slot, Path.GetFileName(before.Folder));
            SaveState(pending, state[1]);
            try
            {
                Install(snapshot, !undo, gameClosed);
                SaveState(null, undo ? null : pending);
            }
            catch
            {
                Recover(gameClosed);
                throw;
            }
        }

        private static void EnsureClosed(Func<bool> gameClosed)
        {
            if (!gameClosed()) throw new IOException("请先退出《兰斯8》，再恢复存档。");
        }

        private void Install(Snapshot snapshot, bool complete, Func<bool> gameClosed, string[] targetNames = null)
        {
            Verify(snapshot, complete);
            Directory.CreateDirectory(Live);
            string[] names = Names(snapshot.Kind);
            string[] staged = names.Select(name => Path.Combine(Live, ".rqs-" + Guid.NewGuid().ToString("N") + ".tmp")).ToArray();
            try
            {
                for (int i = 0; i < names.Length; i++)
                {
                    if (snapshot.Hashes[i] == "-") continue;
                    string source = Path.Combine(snapshot.Folder, names[i]);
                    using (var input = File.OpenRead(source)) WriteData(staged[i], input);
                    File.SetLastWriteTimeUtc(staged[i], File.GetLastWriteTimeUtc(source));
                    using (var input = File.OpenRead(staged[i]))
                        if (Hash(input) != snapshot.Hashes[i]) throw new IOException("待恢复文件校验失败。");
                }
                EnsureClosed(gameClosed);
                for (int i = 0; i < names.Length; i++)
                {
                    string target = Path.Combine(Live, (targetNames ?? names)[i]);
                    if (snapshot.Hashes[i] == "-") File.Delete(target);
                    else Publish(staged[i], target);
                }
            }
            finally
            {
                foreach (string file in staged) File.Delete(file);
            }
        }

        private static void WriteAtomic(string target, string value)
        {
            string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var input = new MemoryStream(Encoding.UTF8.GetBytes(value))) WriteData(temporary, input);
                Publish(temporary, target);
            }
            finally { File.Delete(temporary); }
        }

        private static void Publish(string temporary, string target)
        {
            if (File.Exists(target)) File.Replace(temporary, target, null, true);
            else File.Move(temporary, target);
        }
    }
}
