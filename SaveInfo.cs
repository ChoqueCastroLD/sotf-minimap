using System.IO.Compression;
using System.Text.Json;

namespace Minimap;

// What a saved game tells about itself, read from its SaveData.zip on a worker thread when a save list opens (never
// while playing): how long the player has been on the island, how far the story has gone, the map they have seen
// (Minimap's fog against the island's land, see Island.SaveLand), the player and the two companions.
public sealed class SaveInfo
{
    public int Days, Hours;
    public string Mode;
    public DateTime Saved;
    public int Story, StoryOf;
    public string Reached, Next;
    public float Map = -1;
    public int Kills;
    public float Health, MaxHealth;
    public int Strength;
    public Companion Kelvin, Virginia;

    public sealed class Companion
    {
        public bool Known, Dead;
        public float Health, MaxHealth;
        public string Mood;
    }

    // The story's milestones, in the order they are usually met: an item first owned, or a flag the game keeps.
    static readonly (string what, int item, string flag)[] Milestones =
    {
        ("Found a GPS locator", 529, "TacticalGpsPicke"),
        ("Found the rope gun", 522, null),
        ("Found the shovel", 485, null),
        ("Found the rebreather", 444, null),
        ("Found the maintenance keycard", 566, null),
        ("Found the guest keycard", 567, null),
        ("Found the VIP keycard", 568, null),
        ("Found the golden armour", 572, null),
        ("Finished the story", 0, "Endgame.CoreGameCompleted"),
    };

    static readonly Dictionary<string, SaveInfo> Cache = new();
    static readonly object Lock = new();

    public static SaveInfo Get(string zip)
    {
        if (zip == null) return null;
        zip = Path.GetFullPath(zip);
        lock (Lock) return Cache.TryGetValue(zip, out var i) ? i : null;
    }

    // Reads every save not read yet (or written since), then calls done (on the worker thread).
    public static void ReadAll(IEnumerable<string> zips, Action done)
    {
        var list = zips.Select(Path.GetFullPath).ToList();
        System.Threading.Tasks.Task.Run(() =>
        {
            foreach (var z in list)
            {
                try
                {
                    var at = File.GetLastWriteTimeUtc(z);
                    lock (Lock) if (Cache.TryGetValue(z, out var old) && old._at == at) continue;
                    var i = Read(z);
                    i._at = at;
                    lock (Lock) Cache[z] = i;
                }
                catch (Exception e) { Core.Log("save info " + Path.GetFileName(Path.GetDirectoryName(z)) + ": " + e.Message); }
            }
            done?.Invoke();
        });
    }

    DateTime _at;

    // A json file of the zip, its "Data" entries' string values parsed in turn.
    static JsonElement? Part(ZipArchive z, string file, string key)
    {
        var e = z.GetEntry(file);
        if (e == null) return null;
        using var s = e.Open();
        using var doc = JsonDocument.Parse(s);
        if (!doc.RootElement.TryGetProperty("Data", out var data) || !data.TryGetProperty(key, out var v)) return null;
        if (v.ValueKind != JsonValueKind.String) return v.Clone();
        using var inner = JsonDocument.Parse(v.GetString());
        return inner.RootElement.Clone();
    }

    static float F(JsonElement e, string name, float or = 0) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : or;

    static SaveInfo Read(string path)
    {
        var i = new SaveInfo();
        using var z = ZipFile.OpenRead(path);
        var flags = new HashSet<string>();
        if (Part(z, "GameStateSaveData.json", "GameState") is { } gs)
        {
            i.Days = (int)F(gs, "GameDays");
            i.Hours = (int)F(gs, "GameHours");
            i.Mode = gs.TryGetProperty("GameType", out var t) ? t.GetString() : null;
            if (gs.TryGetProperty("SaveTime", out var st) && DateTime.TryParse(st.GetString(), out var when)) i.Saved = when;
            if (gs.TryGetProperty("NamedIntDatas", out var named))
                foreach (var n in named.EnumerateArray())
                    // (A flag is kept with its value; only a value above 0 means it happened.)
                    if (n.TryGetProperty("SaveObjectNameId", out var id) && F(n, "SaveValue") > 0) flags.Add(id.GetString());
        }

        // Items ever owned (the player's own list) and those in hand now.
        var owned = new HashSet<int>();
        if (Part(z, "PlayerStateSaveData.json", "PlayerState") is { } ps && ps.TryGetProperty("_entries", out var entries))
            foreach (var e in entries.EnumerateArray())
            {
                var name = e.GetProperty("Name").GetString();
                if (name.StartsWith("hasOwned_") && int.TryParse(name.Substring(9), out var id)) owned.Add(id);
                else if (name == "CurrentHealth") i.Health = F(e, "FloatValue");
                else if (name == "MaxHealth") i.MaxHealth = F(e, "FloatValue");
                else if (name == "StrengthLevel") i.Strength = (int)F(e, "IntValue");
            }
        if (z.GetEntry("PlayerInventorySaveData.json") is { } inv)
        {
            using var r = new StreamReader(inv.Open());
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(r.ReadToEnd(), @"ItemId\\*""\s*:\s*(\d+)"))
                owned.Add(int.Parse(m.Groups[1].Value));
        }

        i.StoryOf = Milestones.Length;
        foreach (var (what, item, flag) in Milestones)
        {
            var done = item != 0 && owned.Contains(item) || flag != null && flags.Any(f => f.Contains(flag));
            if (done)
            {
                i.Story++;
                i.Reached = what;
            }
            else i.Next ??= what;
        }

        // The world: the companions and what the player has killed.
        if (Part(z, "SaveData.json", "VailWorldSim") is { } sim)
        {
            var ids = new Dictionary<int, int>();
            if (sim.TryGetProperty("Actors", out var actors))
                foreach (var a in actors.EnumerateArray())
                {
                    var type = (int)F(a, "TypeId");
                    if (type != 9 && type != 10) continue;
                    var c = new Companion { Known = true, MaxHealth = type == 9 ? 100 : 120 };
                    if (a.TryGetProperty("Stats", out var stats)) c.Health = F(stats, "Health", c.MaxHealth);
                    c.Dead = c.Health <= 0;
                    if (type == 9) i.Kelvin = c; else i.Virginia = c;
                    ids[(int)F(a, "UniqueId")] = type;
                }
            if (sim.TryGetProperty("KillStatsList", out var kills))
                foreach (var k in kills.EnumerateArray())
                {
                    var type = (int)F(k, "TypeId");
                    i.Kills += (int)F(k, "PlayerKilled");
                    var died = k.TryGetProperty("KilledOnDay", out var days) && days.EnumerateObject().Any();
                    if (died && type == 9) (i.Kelvin ??= new Companion { MaxHealth = 100 }).Dead = true;
                    if (died && type == 10) (i.Virginia ??= new Companion { MaxHealth = 120 }).Dead = true;
                }
            if (sim.TryGetProperty("InfluenceMemory", out var memory))
                foreach (var m in memory.EnumerateArray())
                {
                    if (!ids.TryGetValue((int)F(m, "UniqueId"), out var type) || !m.TryGetProperty("Influences", out var infl)) continue;
                    foreach (var f in infl.EnumerateArray())
                        if (f.TryGetProperty("TypeId", out var who) && who.GetString() == "Player")
                            (type == 9 ? i.Kelvin : i.Virginia).Mood = Mood(F(f, "Sentiment"), F(f, "Fear"), F(f, "Anger"));
                }
        }
        foreach (var c in new[] { i.Kelvin, i.Virginia })
            if (c != null && !c.Dead) c.Mood ??= "Neutral";

        // The map this mod has seen, against the island's land.
        if (z.GetEntry("ModSaveData.json") is { } mods)
            try
            {
                using var doc = JsonDocument.Parse(mods.Open());
                var list = doc.RootElement.GetProperty("Data").GetProperty("Mod");
                using var md = JsonDocument.Parse(list.GetString());
                using var all = JsonDocument.Parse(md.RootElement.GetProperty("ModData").GetString());
                foreach (var m in all.RootElement.EnumerateArray())
                    if (m.GetProperty("Name").GetString() == "Minimap")
                    {
                        using var mm = JsonDocument.Parse(m.GetProperty("Data").GetString());
                        var r = mm.RootElement;
                        i.Map = Explored(r.GetProperty("Fog").GetString(), r.GetProperty("BW").GetInt32(), r.GetProperty("BH").GetInt32());
                    }
            }
            catch { }
        return i;
    }

    static string Mood(float sentiment, float fear, float anger)
    {
        if (anger >= 30 && anger > sentiment) return "Angry with you";
        if (sentiment >= 50) return "Devoted to you";
        if (sentiment >= 15) return "Trusts you";
        if (fear >= 20 && fear > sentiment) return "Wary of you";
        if (sentiment > 0) return "Friendly";
        return "Neutral";
    }

    // The share of the island's land found, or -1 when the land is not known yet (Minimap writes it the first time a
    // world loads).
    static float Explored(string fog, int bw, int bh)
    {
        var land = LoadLand(bw, bh);
        if (land == null || string.IsNullOrEmpty(fog)) return -1;
        using var z = new DeflateStream(new MemoryStream(Convert.FromBase64String(fog)), CompressionMode.Decompress);
        var seen = new byte[land.Length];
        var read = 0;
        while (read < seen.Length)
        {
            var n = z.Read(seen, read, seen.Length - read);
            if (n <= 0) break;
            read += n;
        }
        int all = 0, found = 0;
        for (var k = 0; k < land.Length; k++)
        {
            all += System.Numerics.BitOperations.PopCount(land[k]);
            found += System.Numerics.BitOperations.PopCount((uint)(land[k] & seen[k]));
        }
        return all > 0 ? (float)found / all : -1;
    }

    public static string LandPath => Path.Combine(RedLoader.Utils.LoaderEnvironment.GameRootDirectory, "UserData", "Minimap.land");

    // The land in fog blocks' layout, or null when unknown or of another size. (Any thread.)
    public static byte[] LoadLand(int bw, int bh)
    {
        try
        {
            if (!File.Exists(LandPath)) return null;
            using var r = new BinaryReader(File.OpenRead(LandPath));
            if (r.ReadInt32() != bw || r.ReadInt32() != bh) return null;
            return r.ReadBytes(bw * bh * 128);
        }
        catch { return null; }
    }

}
