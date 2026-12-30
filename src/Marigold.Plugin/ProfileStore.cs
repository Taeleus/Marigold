using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Marigold
{
    internal sealed class ProfileStore
    {
        private const int Version = 10, MaxBlocks = 250000;
        public const int MaxProfiles = 64;
        private readonly bool revisions;
        private readonly Action<string> reportFileError;
        private readonly List<string> recent = new List<string>();
        private readonly string recentPath;
        private readonly string path;
        private List<ShipProfile> profiles = new List<ShipProfile>();

        public IList<ShipProfile> Profiles
        {
            get
            {
                return profiles.AsReadOnly();
            }
        }

        private string warning;
        private readonly bool recovery;
        public string StoreName => revisions ? "Saved versions" : recovery ? "Recovery alignments" : "Saved ships";
        public string Warning => warning == null ? null : StoreName + ": " + warning;
        public bool CanRecover => canRecover;

        private bool canRecover;
        private int nextNumber = 1;

        public ProfileStore(string directory, bool revisions = false, bool recovery = false, Action<string> reportFileError = null)
        {
            this.reportFileError = reportFileError;
            this.revisions = revisions;
            this.recovery = recovery;
            recentPath = Path.Combine(directory, "recent-profiles.txt");
            try
            {
                if (!revisions && !recovery && File.Exists(recentPath) && new FileInfo(recentPath).Length <= 4096)
                    recent.AddRange(File.ReadAllLines(recentPath));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Optional sort history must never prevent loading baselines.
            }
            path = Path.Combine(directory, "profiles.bin");
            if (!File.Exists(path))
            {
                if (!File.Exists(path + ".bak"))
                    return;
                try
                {
                    profiles = Read(path + ".bak", out nextNumber);
                    canRecover = true;
                    warning = "Primary profile file is missing. Backup loaded read-only; use /mg recover.";
                }
                catch (Exception e) when (e is IOException
                    || e is InvalidDataException
                    || e is InvalidOperationException
                    || e is UnauthorizedAccessException
                    || e is ArgumentException)
                {
                    warning = "Profile backup could not be loaded: " + e.Message + " Files preserved; profile writes disabled.";
                }

                return;
            }

            try
            {
                profiles = Read(path, out nextNumber);
            }
            catch (Exception e) when (e is IOException
                || e is InvalidDataException
                || e is InvalidOperationException
                || e is UnauthorizedAccessException
                || e is ArgumentException)
            {
                warning = "Profile file could not be loaded: " + e.Message;
                try
                {
                    profiles = Read(path + ".bak", out nextNumber);
                    canRecover = true;
                    warning += " Backup loaded read-only; use /mg recover to restore it.";
                }
                catch (Exception backup) when (backup is IOException
                    || backup is InvalidDataException
                    || backup is InvalidOperationException
                    || backup is UnauthorizedAccessException
                    || backup is ArgumentException)
                {
                    warning += " No usable backup. Existing files were preserved; profile writes are disabled.";
                }
            }
            RestoreShipFiles();
        }

        public ShipProfile Find(string id)
        {
            int number;
            if (int.TryParse(id, out number))
            {
                foreach (var p in profiles)
                    if (p.Number == number)
                        return p;
                if (id.Length < 8)
                    throw new InvalidOperationException("Profile number not found. Use /mg profiles.");
            }

            if (string.IsNullOrWhiteSpace(id) || id.Length < 8)
                throw new InvalidOperationException("Use the profile number from /mg profiles (old IDs still work).");
            ShipProfile match = null;
            foreach (var p in profiles)
                if (p.Id.StartsWith(id, StringComparison.OrdinalIgnoreCase))
                {
                    if (match != null)
                        throw new InvalidOperationException("Ambiguous profile ID; use the full ID.");
                    match = p;
                }

            if (match == null)
                throw new InvalidOperationException("Profile not found. Use /mg profiles.");
            return match;
        }

        public void Put(ShipProfile profile, bool updateStation = false)
        {
            var existing = profiles.Find(p => p.Id == profile.Id);
            if (existing != null && profile.Blocks == existing.Blocks && string.IsNullOrEmpty(profile.ReferenceId))
            {
                profile.ReferenceId = existing.ReferenceId;
                profile.ReferenceName = existing.ReferenceName;
                profile.Source = existing.Source;
                profile.BlueprintIdentity = existing.BlueprintIdentity;
                profile.CreatedUtcTicks = existing.CreatedUtcTicks;
            }

            if (profile.Blocks != null && string.IsNullOrEmpty(profile.ReferenceId))
            {
                profile.ReferenceId = Guid.NewGuid().ToString("N");
                profile.CreatedUtcTicks = DateTime.UtcNow.Ticks;
                if (string.IsNullOrEmpty(profile.Source))
                    profile.Source = "capture";
                if (string.IsNullOrEmpty(profile.ReferenceName))
                    profile.ReferenceName = "Baseline " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss");
            }

            profile.Number = existing == null ? LowestAvailable(profiles) : existing.Number;
            if (existing != null && !updateStation)
                profile.Station = existing.Station;
            var next = new List<ShipProfile>(profiles);
            next.RemoveAll(p => p.Id == profile.Id);
            next.Add(profile);
            Save(next);
        }

        private static int LowestAvailable(IList<ShipProfile> list)
        {
            var used = new HashSet<int>();
            foreach (var p in list)
                used.Add(p.Number);
            int number = 1;
            while (used.Contains(number))
                number++;
            return number;
        }

        public void Delete(string id)
        {
            DeleteMany(new HashSet<string> { id });
        }

        public void DeleteMany(HashSet<string> ids)
        {
            if (ids.Count == 0)
                return;
            var next = new List<ShipProfile>(profiles);
            if (next.RemoveAll(p => ids.Contains(p.Id)) != ids.Count)
                throw new InvalidOperationException("The selection changed. Select the ships again.");
            Save(next);
            // Commit the database first. A failed deletion must leave every active file in place.
            if (!revisions && !recovery)
                foreach (string id in ids)
                    TransferShipFiles(id, false);
        }

        private void RestoreShipFiles()
        {
            if (revisions || recovery || Warning != null
                || !Directory.Exists(Path.Combine(Path.GetDirectoryName(path), "deleted-ships")))
                return;
            foreach (var profile in profiles)
                TransferShipFiles(profile.Id, true);
        }

        private static readonly string[] DisplaySuffixes = { "", ".bak", ".default" };

        // Restore guards use the primary file as the completion marker. Move it last
        // so an interrupted restore can resume without overwriting a newer live copy.
        private static readonly string[] RestoreSuffixes = { ".bak", ".default", "" };

        private static bool IsRevisionFile(string name)
        {
            if (name == "profiles.bin" || name == "profiles.bin.bak") return true;
            for (int v = 1; v < Version; v++)
                if (name == "profiles.bin.v" + v + ".bak") return true;
            return false;
        }

        private static void RemoveEmptyFolder(string folder)
        {
            if (Directory.Exists(folder) && !IsLink(folder) && Directory.GetFileSystemEntries(folder).Length == 0)
                Directory.Delete(folder, false);
        }

        // Only the main database rotates the backup that can restore a deleted ship.
        // Never recurse through an archive or remove files with unrecognized names.
        private void PruneExpiredArchives(List<ShipProfile> previous)
        {
            if (revisions || recovery) return;
            string archive = Path.Combine(Path.GetDirectoryName(path), "deleted-ships");
            try
            {
                if (!Directory.Exists(archive) || IsLink(archive)) return;
                var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var ship in previous) keep.Add(ship.Id);
                foreach (var ship in profiles) keep.Add(ship.Id);
                foreach (string saved in Directory.GetDirectories(archive))
                {
                    string id = Path.GetFileName(saved);
                    if (id.Length != 32 || !Guid.TryParseExact(id, "N", out _) || keep.Contains(id) || IsLink(saved))
                        continue;
                    try
                    {
                        foreach (string suffix in DisplaySuffixes)
                            DeleteRegularFile(Path.Combine(saved, "display.txt" + suffix));
                        string versions = Path.Combine(saved, "revisions");
                        if (Directory.Exists(versions) && !IsLink(versions))
                        {
                            foreach (string file in Directory.GetFiles(versions))
                                if (IsRevisionFile(Path.GetFileName(file))) DeleteRegularFile(file);
                            RemoveEmptyFolder(versions);
                        }
                        RemoveEmptyFolder(saved);
                    }
                    catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                    {
                        reportFileError?.Invoke("Could not expire ship archive " + id + ": " + e.Message);
                    }
                }
                RemoveEmptyFolder(archive);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                reportFileError?.Invoke("Could not check ship archives: " + e.Message);
            }
        }

        private static void DeleteRegularFile(string file)
        {
            if (File.Exists(file) && !IsLink(file)) File.Delete(file);
        }

        // A manual database restore may leave an older archive alongside newer live files.
        // Live data wins on restore. On deletion it replaces the previous archived generation.
        private void TransferShipFiles(string id, bool restore)
        {
            if (!Guid.TryParseExact(id, "N", out _) || id.Length != 32) return;
            string root = Path.GetDirectoryName(path);
            string archive = Path.Combine(root, "deleted-ships");
            string saved = Path.Combine(archive, id);
            string histories = Path.Combine(root, "revisions");
            string layout = Path.Combine(root, "display-" + id + ".txt");
            try
            {
                if (restore && !Directory.Exists(saved)) return;
                if (IsLink(archive) || IsLink(saved) || IsLink(histories)) return;

                void Transfer(string active, string archived)
                {
                    string from = restore ? archived : active;
                    string to = restore ? active : archived;
                    if (!File.Exists(from) || IsLink(from) || IsLink(to)) return;
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    if (!File.Exists(to)) File.Move(from, to);
                    else if (!restore) File.Replace(from, to, null);
                }

                string live = Path.Combine(histories, id);
                string past = Path.Combine(saved, "revisions");
                string source = restore ? past : live;
                if (Directory.Exists(source) && !IsLink(source) && !IsLink(restore ? live : past)
                    && !(restore && File.Exists(Path.Combine(live, "profiles.bin"))))
                {
                    var names = new HashSet<string>(StringComparer.Ordinal);
                    foreach (string file in Directory.GetFiles(source))
                    {
                        string name = Path.GetFileName(file);
                        if (!IsRevisionFile(name)) continue;
                        names.Add(name);
                        if (restore && name == "profiles.bin") continue;
                        Transfer(Path.Combine(live, name), Path.Combine(past, name));
                    }
                    if (restore && names.Contains("profiles.bin"))
                        Transfer(Path.Combine(live, "profiles.bin"), Path.Combine(past, "profiles.bin"));
                    if (!restore && names.Contains("profiles.bin") && Directory.Exists(past))
                        foreach (string file in Directory.GetFiles(past))
                            if (IsRevisionFile(Path.GetFileName(file)) && !names.Contains(Path.GetFileName(file)))
                                DeleteRegularFile(file);
                    RemoveEmptyFolder(source);
                }

                if (!restore || !File.Exists(layout))
                {
                    bool hasLayout = File.Exists(layout) && !IsLink(layout);
                    foreach (string suffix in restore ? RestoreSuffixes : DisplaySuffixes)
                    {
                        string active = layout + suffix;
                        string archived = Path.Combine(saved, "display.txt" + suffix);
                        if (!restore && hasLayout && !File.Exists(active)) DeleteRegularFile(archived);
                        else Transfer(active, archived);
                    }
                }
                if (restore) RemoveEmptyFolder(saved);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                reportFileError?.Invoke("Could not move all saved files for " + id + ": " + e.Message);
            }
        }

        private static bool IsLink(string entry)
        {
            try { return (File.GetAttributes(entry) & FileAttributes.ReparsePoint) != 0; }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
        }

        public void MarkUsed(string id)
        {
            if (Warning != null || (recent.Count > 0 && recent[0] == id) || !profiles.Exists(p => p.Id == id))
                return;
            recent.RemoveAll(key => key == id || !profiles.Exists(p => p.Id == key));
            recent.Insert(0, id);
            try
            {
                File.WriteAllLines(recentPath, recent);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Keep the session order if the optional history cannot be written.
            }
        }

        public List<ShipProfile> Search(string query, bool lastUsed)
        {
            var matches = profiles.FindAll(p => p.Name.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0);
            matches.Sort((a, b) =>
            {
                if (lastUsed)
                {
                    int left = recent.IndexOf(a.Id), right = recent.IndexOf(b.Id);
                    int order = (left < 0 ? int.MaxValue : left).CompareTo(right < 0 ? int.MaxValue : right);
                    if (order != 0)
                        return order;
                }
                int name = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
                return name == 0 ? a.Number.CompareTo(b.Number) : name;
            });
            return matches;
        }

        public static ProfileStore PendingBackup(ProfileStore main, ProfileStore versions, ProfileStore alignments)
        {
            foreach (var store in new[] { main, versions, alignments })
                if (store != null && store.CanRecover)
                    return store;
            EnsureWritable(main, versions, alignments);
            throw new InvalidOperationException("No backup recovery is pending.");
        }

        public static void EnsureWritable(params ProfileStore[] stores)
        {
            foreach (var store in stores)
                if (store?.Warning != null)
                    throw new InvalidOperationException(store.Warning);
        }

        public void PruneOrphans(ProfileStore main)
        {
            if (!recovery || main == null || main.recovery || main.revisions || main.Warning != null
                || Warning != null || !File.Exists(main.path))
                return;
            var removed = new HashSet<string>();
            foreach (var item in profiles)
                if (!main.profiles.Exists(p => p.Id == item.Id))
                    removed.Add(item.Id);
            DeleteMany(removed);
        }

        public void Recover()
        {
            if (!canRecover)
                throw new InvalidOperationException("No backup recovery is pending.");
            // Preserve the unreadable original separately; never replace it with an empty database.
            int restoredNext;
            var recovered = Read(path + ".bak", out restoredNext);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.Copy(path + ".bak", temp);
            try
            {
                if (File.Exists(path))
                    File.Replace(temp, path, path + ".unreadable-" + Guid.NewGuid().ToString("N"));
                else
                    File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }

            profiles = recovered;
            nextNumber = restoredNext;
            warning = null;
            canRecover = false;
            RestoreShipFiles();
        }

        private void Save(List<ShipProfile> next)
        {
            if (Warning != null)
                throw new InvalidOperationException(Warning);
            Validate(next);
            int following = LowestAvailable(next);
            // Only stored overrides count. Version 9 readers reject the combined style.
            int outputVersion = next.Exists(p => p.CustomBars.Exists(bar => bar.Layout.Style == BarStyle.PipsTrail)) ? 10
                : next.Exists(p => p.CustomBars.Exists(bar => bar.Layout.Style != BarStyle.Default)) ? 9
                : next.Exists(p => p.CustomBars.Exists(bar => bar.Live)) ? 8 : 7;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
                    {
                        w.Write(0x4D475046);
                        w.Write(outputVersion);
                        w.Write(next.Count);
                        w.Write(following);
                        foreach (var p in next)
                        {
                            w.Write(p.Number);
                            w.Write(p.Station);
                            Text(w, p.Id, 32);
                            Text(w, p.Name, 1024);
                            w.Write(p.GridSize);
                            Point(w, p.Anchor.Position);
                            Point(w, p.Anchor.Right);
                            Point(w, p.Anchor.Up);
                            Point(w, p.Anchor.Backward);
                            Text(w, p.Anchor.Definition, 2048);
                            Text(w, p.Anchor.Name ?? "", 1024);
                            Text(w, p.ReferenceId ?? "", 32);
                            Text(w, p.ReferenceName ?? "", 1024);
                            Text(w, p.Source ?? "", 128);
                            Text(w, p.BlueprintIdentity ?? "", 2048);
                            w.Write(p.CreatedUtcTicks);
                            w.Write(p.Blocks == null ? -1 : p.Blocks.Length);
                            if (p.Blocks != null)
                                foreach (var b in p.Blocks)
                                {
                                    Point(w, b.Position);
                                    Point(w, b.Bounds.Min);
                                    Point(w, b.Bounds.Max);
                                    Text(w, b.Definition, 2048);
                                    w.Write(b.Forward);
                                    w.Write(b.Up);
                                    w.Write(b.HasFunctionalState);
                                    w.Write(b.IsFunctional);
                                    w.Write(b.Integrity);
                                    w.Write(b.BuildIntegrity);
                                    w.Write(b.MaxIntegrity);
                                }
                            WriteCustomBars(w, p, outputVersion);
                        }
                    }

                    stream.Flush(true);
                }

                if (new FileInfo(temp).Length > 64 * 1024 * 1024)
                    throw new InvalidOperationException("Profile database exceeds 64 MB.");
                bool rotating = File.Exists(path);
                if (rotating)
                {
                    // Preserve the last pre-upgrade database separately from the rotating backup.
                    int prior;
                    using (var reader = new BinaryReader(File.OpenRead(path)))
                    {
                        reader.ReadInt32();
                        prior = reader.ReadInt32();
                    }
                    if (prior > 0 && prior < outputVersion)
                    {
                        string archive = path + ".v" + prior + ".bak";
                        if (!File.Exists(archive))
                        {
                            string staging = archive + "." + Guid.NewGuid().ToString("N");
                            try
                            {
                                File.Copy(path, staging);
                                File.Move(staging, archive);
                            }
                            finally
                            {
                                if (File.Exists(staging)) File.Delete(staging);
                            }
                        }
                    }
                    File.Replace(temp, path, path + ".bak");
                }
                else
                    File.Move(temp, path);
                var previous = profiles;
                profiles = next;
                nextNumber = following;
                if (rotating) PruneExpiredArchives(previous);
            }
            finally
            {
                if (File.Exists(temp))
                    File.Delete(temp);
            }
        }

        private void Validate(List<ShipProfile> list)
        {
            if (list.Count > MaxProfiles)
                throw new InvalidOperationException(!revisions
                    ? "64/64 profiles saved. Open Ships > Saved ships to free a slot."
                    : "64/64 saved versions. Open Ships > Saved versions and delete an unwanted version first.");
            int total = 0, customMembers = 0;
            var ids = new HashSet<string>();
            var numbers = new HashSet<int>();
            foreach (var p in list)
            {
                ProfileAlignment.Validate(p);
                customMembers += CustomHealthBars.Validate(p);
                if (customMembers > CustomHealthBars.MaximumMembers)
                    throw new InvalidOperationException("Limit: 250,000 saved custom-bar members.");
                Guid referenceId;
                if ((!string.IsNullOrEmpty(p.ReferenceId) && !Guid.TryParseExact(p.ReferenceId, "N", out referenceId))
                    || p.CreatedUtcTicks < 0
                    || p.CreatedUtcTicks > DateTime.MaxValue.Ticks)
                    throw new InvalidOperationException("Invalid reference metadata.");
                if (p.Number <= 0 || p.Number == int.MaxValue || !numbers.Add(p.Number))
                    throw new InvalidOperationException("Invalid/duplicate profile number.");
                if (!ids.Add(p.Id))
                    throw new InvalidOperationException("Duplicate profile ID.");
                total += p.Blocks == null ? 0 : p.Blocks.Length;
                if (total > MaxBlocks)
                    throw new InvalidOperationException("Limit: 250,000 saved blocks.");
            }
        }

        private List<ShipProfile> Read(string file, out int next)
        {
            next = 1;
            if (new FileInfo(file).Length > 64 * 1024 * 1024)
                throw new InvalidDataException("Profile file exceeds 64 MB.");
            using (var stream = File.OpenRead(file))
                using (var r = new BinaryReader(stream, Encoding.UTF8))
                {
                    if (r.ReadInt32() != 0x4D475046)
                        throw new InvalidDataException("Unsupported profile format.");
                    int version = r.ReadInt32();
                    if (version < 1 || version > Version)
                        throw new InvalidDataException("Unsupported profile version.");
                    int count = r.ReadInt32(), total = 0, customMembers = 0;
                    if (count < 0 || count > MaxProfiles)
                        throw new InvalidDataException("Invalid profile count.");
                    if (version >= 2)
                    {
                        next = r.ReadInt32();
                        if (next < 1)
                            throw new InvalidDataException("Invalid profile counter.");
                    }

                    var list = new List<ShipProfile>();
                    for (int i = 0; i < count; i++)
                    {
                        int number = version >= 2 ? r.ReadInt32() : i + 1;
                        bool station = version >= 2 && r.ReadBoolean();
                        var p = new ShipProfile
                        {
                            Number = number,
                            Station = station,
                            Id = Text(r, 32),
                            Name = Text(r, 1024),
                            GridSize = r.ReadDouble()
                        };
                        if (number <= 0 || number == int.MaxValue)
                            throw new InvalidDataException("Invalid profile number.");
                        next = Math.Max(next, number + 1);
                        p.Anchor = new AnchorFrame
                        {
                            Position = Point(r),
                            Right = Point(r),
                            Up = Point(r),
                            Backward = Point(r),
                            Definition = Text(r, 2048),
                            Name = Text(r, 1024)
                        };
                        if (version >= 3)
                        {
                            p.ReferenceId = Text(r, 32);
                            p.ReferenceName = Text(r, 1024);
                            p.Source = Text(r, 128);
                            p.BlueprintIdentity = Text(r, 2048);
                            p.CreatedUtcTicks = r.ReadInt64();
                        }
                        else if (p.ReferenceId.Length == 0)
                        {
                            p.ReferenceId = p.Id;
                            p.ReferenceName = "Legacy baseline";
                            p.Source = "legacy";
                        }

                        int blocks = r.ReadInt32();
                        if (blocks < -1 || blocks > MaxBlocks || (total += Math.Max(0, blocks)) > MaxBlocks)
                            throw new InvalidDataException("Invalid block count.");
                        if (blocks >= 0)
                        {
                            p.Blocks = new BlockSample[blocks];
                            for (int b = 0; b < blocks; b++)
                                p.Blocks[b] = new BlockSample
                                {
                                    Position = Point(r),
                                    Bounds = new Box3(Point(r), Point(r)),
                                    Definition = Text(r, 2048),
                                    Forward = r.ReadInt32(),
                                    Up = r.ReadInt32(),
                                    HasFunctionalState = r.ReadBoolean(),
                                    IsFunctional = r.ReadBoolean(),
                                    Integrity = r.ReadDouble(),
                                    BuildIntegrity = r.ReadDouble(),
                                    MaxIntegrity = r.ReadDouble()
                                };
                        }
                        if (version >= 4)
                            ReadCustomBars(r, p, ref customMembers, version);

                        list.Add(p);
                    }

                    if (stream.Position != stream.Length)
                        throw new InvalidDataException("Unexpected trailing profile data.");
                    Validate(list);
                    return list;
                }
        }

        private static void WriteCustomBars(BinaryWriter writer, ShipProfile profile, int version)
        {
            writer.Write(profile.CustomBars.Count);
            if (profile.CustomBars.Count == 0)
                return;
            var indices = new Dictionary<Point3, int>();
            for (int i = 0; i < profile.Blocks.Length; i++)
                indices.Add(profile.Blocks[i].Position, i);
            foreach (var bar in profile.CustomBars)
            {
                Text(writer, bar.Id, 32);
                Text(writer, bar.Name, 512);
                Text(writer, bar.GroupName, 1024);
                Text(writer, bar.Layout.Encode(), 256);
                writer.Write(bar.Aliases.Count);
                foreach (var alias in bar.Aliases)
                {
                    writer.Write(alias.Key);
                    Text(writer, alias.Value, 256);
                }
                if (version >= 8) Text(writer, bar.Pattern, 512);
                writer.Write(bar.Members.Length);
                foreach (var member in bar.Members)
                    writer.Write(indices[member.Position]);
            }
        }

        private static void ReadCustomBars(BinaryReader reader, ShipProfile profile, ref int totalMembers, int version)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > CustomHealthBars.MaximumBars)
                throw new InvalidDataException("Invalid custom-bar count.");
            for (int i = 0; i < count; i++)
            {
                var bar = new CustomHealthBar
                {
                    Id = Text(reader, 32),
                    Name = Text(reader, 512),
                    GroupName = Text(reader, 1024),
                    Layout = HealthBarLayout.Parse(Text(reader, 256))
                };
                if (version >= 5)
                {
                    int aliases = reader.ReadInt32();
                    if (aliases < 0 || aliases > CustomHealthBars.MaxSegments)
                        throw new InvalidDataException("Invalid custom bar label count.");
                    for (int a = 0; a < aliases; a++)
                    {
                        int key = reader.ReadInt32();
                        if (bar.Aliases.ContainsKey(key))
                            throw new InvalidDataException("Duplicate custom bar label.");
                        bar.Aliases.Add(key, Text(reader, 256));
                    }
                }
                if (version >= 8) bar.Pattern = Text(reader, 512);
                int members = reader.ReadInt32();
                if (profile.Blocks == null || members < (bar.Live ? 0 : 1) || members > profile.Blocks.Length
                    || members > CustomHealthBars.MaximumMembers
                    || (totalMembers += members) > CustomHealthBars.MaximumMembers)
                    throw new InvalidDataException("Invalid custom-bar member count.");
                bar.Members = new BlockSample[members];
                var seen = new HashSet<int>();
                for (int member = 0; member < members; member++)
                {
                    int index = reader.ReadInt32();
                    if (index < 0 || index >= profile.Blocks.Length || !seen.Add(index))
                        throw new InvalidDataException("Invalid custom-bar baseline member.");
                    bar.Members[member] = profile.Blocks[index];
                }
                profile.CustomBars.Add(bar);
            }
        }

        private static void Point(BinaryWriter w, Point3 p)
        {
            w.Write(p.X);
            w.Write(p.Y);
            w.Write(p.Z);
        }

        private static Point3 Point(BinaryReader r)
        {
            return new Point3(r.ReadDouble(), r.ReadDouble(), r.ReadDouble());
        }

        private static void Text(BinaryWriter w, string text, int max)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            if (bytes.Length > max)
                throw new InvalidOperationException("Profile text is too long.");
            w.Write(bytes.Length);
            w.Write(bytes);
        }

        private static string Text(BinaryReader r, int max)
        {
            int length = r.ReadInt32();
            if (length < 0 || length > max)
                throw new InvalidDataException("Invalid profile text length.");
            var bytes = r.ReadBytes(length);
            if (bytes.Length != length)
                throw new EndOfStreamException();
            return new UTF8Encoding(false, true).GetString(bytes);
        }
    }
}
