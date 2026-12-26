using System.Buffers.Binary;

namespace MemEdit;

/// <summary>实时存档：定位运行中 SavedData.Data（Dictionary&lt;string,string&gt;）里的属性项并读写。</summary>
public sealed class LiveSave
{
    public const int StringLengthOffset = 0x10;
    public const int StringCharsOffset = 0x14;
    public const int EntryStride = 0x18;

    private readonly GameProcess _p;
    private readonly Dictionary<string, (long EntryAddr, long ValueAddr)> _slots = new(StringComparer.Ordinal);
    // ValueAddr 是「值指针字段」的地址，真正的字符串对象地址要每次从该字段读出

    public string MatchedBy { get; private set; } = "";
    public IReadOnlyDictionary<string, (long EntryAddr, long ValueAddr)> Slots => _slots;

    private LiveSave(GameProcess p) { _p = p; }

    /// <summary>扫描内存，定位所有 property_* 属性项。已知键越全，定位越稳。</summary>
    public static LiveSave Discover(GameProcess p, Action<string> log = null, IReadOnlyDictionary<string, int> expected = null)
    {
        var regions = p.ReadWriteRegions();
        log?.Invoke($"可写内存区: {regions.Count} 个，共 {regions.Sum(r => r.Size) / (1024 * 1024)} MB");

        var keyObjects = FindPropertyStrings(p, regions, log);
        log?.Invoke($"找到 property_* 键字符串: {keyObjects.Count} 个");
        if (keyObjects.Count == 0) throw new InvalidOperationException("内存里没找到 property_* 键，可能游戏还没进入存档（请先读档进游戏再连接）。");

        var entries = FindEntries(p, regions, keyObjects, log);
        log?.Invoke($"找到 Entry 引用: {entries.Count} 个");

        if (entries.Count == 0) throw new InvalidOperationException("没能定位到属性字典（Entry 引用为 0）。");

        // 按地址聚类：同一个 Dictionary 的 Entry 数组是连续的，相邻命中项间隔不会超过 64KB。
        var sorted = entries.OrderBy(e => e.EntryAddr).ToList();
        var clusters = new List<List<EntryHit>>();
        var cur = new List<EntryHit> { sorted[0] };
        for (int i = 1; i < sorted.Count; i++)
        {
            if (sorted[i].EntryAddr - sorted[i - 1].EntryAddr <= 0x10000) cur.Add(sorted[i]);
            else { clusters.Add(cur); cur = new List<EntryHit> { sorted[i] }; }
        }
        clusters.Add(cur);

        // 排序依据：先看与存档已知值的吻合数（指纹），再看键的覆盖数量
        int MatchScore(List<EntryHit> c)
        {
            if (expected is null || expected.Count == 0) return 0;
            int score = 0;
            foreach (var e in c)
            {
                if (!expected.TryGetValue(e.Key, out var want)) continue;
                long obj = p.ReadInt64(e.ValueAddr);
                var s = p.ReadManagedString(obj, 64);
                if (s is not null && int.TryParse(s, out var have) && have == want) score++;
            }
            return score;
        }

        var best = clusters
            .Select(c => (cluster: c, score: MatchScore(c)))
            .OrderByDescending(x => x.score)
            .ThenByDescending(x => x.cluster.Select(y => y.Key).Distinct().Count())
            .ThenByDescending(x => x.cluster.Count)
            .Select(x => x.cluster)
            .First();
        log?.Invoke($"地址聚类: {clusters.Count} 个候选字典，命中一组 {best.Count} 项 / {best.Select(x => x.Key).Distinct().Count()} 个不同键" + (expected is null ? "" : "（已用存档值做指纹比对）"));

        var live = new LiveSave(p);
        foreach (var e in best) live._slots[e.Key] = (e.EntryAddr, e.ValueAddr);  // 同键多次命中时后者覆盖，值校验会在 Get 时体现
        live.MatchedBy = $"Entry 区间 0x{best.Min(x => x.EntryAddr):X}~0x{best.Max(x => x.EntryAddr):X}，命中 {live._slots.Count} 个键";
        log?.Invoke(live.MatchedBy);
        return live;
    }

    private readonly record struct EntryHit(long ArrayBase, string Key, long EntryAddr, long ValueAddr);

    private static Dictionary<string, long> FindPropertyStrings(GameProcess p, List<(long Start, long Size)> regions, Action<string> log)
    {
        // UTF-16LE "property_"
        var needle = System.Text.Encoding.Unicode.GetBytes("property_");
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        const int ChunkSize = 4 * 1024 * 1024;

        foreach (var (start, size) in regions)
        {
            for (long off = 0; off < size; off += ChunkSize)
            {
                int len = (int)Math.Min(ChunkSize, size - off);
                var buf = ReadChunkWithFallback(p, start + off, len, log);
                if (buf is null) continue;
                int i = 0;
                while (i <= len - needle.Length)
                {
                    int hit = IndexOf(buf, needle, i);
                    if (hit < 0) break;
                    long charAddr = start + off + hit;
                    long objAddr = charAddr - StringCharsOffset;
                    var text = p.ReadManagedString(objAddr, 256);
                    if (text is not null && text.StartsWith("property_", StringComparison.Ordinal) && text.Length > 9)
                        result[text] = objAddr;
                    i = hit + 2;
                }
            }
        }
        return result;
    }

    /// <summary>整块读；失败则按 64KB 切片重试，坏页留空。</summary>
    private static byte[] ReadChunkWithFallback(GameProcess p, long addr, int len, Action<string> log)
    {
        if (p.TryReadBytes(addr, len, out var whole)) return whole;
        const int Slice = 64 * 1024;
        var buf = new byte[len];
        bool any = false;
        for (int off = 0; off < len; off += Slice)
        {
            int n = Math.Min(Slice, len - off);
            if (!p.TryReadBytes(addr + off, n, out var part)) continue;
            Array.Copy(part, 0, buf, off, n);
            any = true;
        }
        if (!any) { log?.Invoke($"区域不可读 start=0x{addr:X} len={len}"); return null; }
        return buf;
    }

    private static int IndexOf(byte[] hay, byte[] needle, int from)
    {
        for (int i = from; i <= hay.Length - needle.Length; i++)
        {
            if (hay[i] != needle[0]) continue;
            bool ok = true;
            for (int j = 1; j < needle.Length; j++)
                if (hay[i + j] != needle[j]) { ok = false; break; }
            if (ok) return i;
        }
        return -1;
    }

    private static List<EntryHit> FindEntries(GameProcess p, List<(long Start, long Size)> regions, Dictionary<string, long> keyObjects, Action<string> log)
    {
        var byAddr = new Dictionary<long, string>();
        foreach (var kv in keyObjects) byAddr[kv.Value] = kv.Key;

        var hits = new List<EntryHit>();
        const int ChunkSize = 8 * 1024 * 1024;
        long scannedBytes = 0;
        int rawHits = 0;
        int valueRejected = 0;
        var sampleLines = new List<string>();

        foreach (var (start, size) in regions)
        {
            for (long off = 0; off < size; off += ChunkSize - 8)
            {
                int len = (int)Math.Min(ChunkSize, size - off);
                var buf = ReadChunkWithFallback(p, start + off, len, log);
                if (buf is null) continue;
                scannedBytes += len;
                int limit = len - 8;
                for (int i = 0; i <= limit; i += 8)
                {
                    long v = BinaryPrimitives.ReadInt64LittleEndian(buf.AsSpan(i, 8));
                    if (!byAddr.TryGetValue(v, out var key)) continue;
                    rawHits++;
                    long entryAddr = start + off + i - 8;
                    long valueFieldAddr = start + off + i + 8;
                    long valueObj = p.ReadInt64(valueFieldAddr);
                    var val = p.ReadManagedString(valueObj, 64);
                    if (val is null || !int.TryParse(val, out _))
                    {
                        valueRejected++;
                        if (sampleLines.Count < 8) sampleLines.Add($"      拒绝: key={key} entry=0x{entryAddr:X} ptr=0x{valueObj:X} raw={val ?? "(不可读)"}");
                        continue;
                    }
                    long baseAddr = FindArrayBase(p, entryAddr);
                    hits.Add(new EntryHit(baseAddr, key, entryAddr, valueFieldAddr));
                }
            }
        }
        log?.Invoke($"指针扫描: {scannedBytes / (1024 * 1024)} MB, 原始命中 {rawHits}, 值被拒 {valueRejected}");
        foreach (var line in sampleLines) log?.Invoke(line);
        return hits;
    }

    /// <summary>沿 0x18 步长向前回溯，找 Entry 数组起点（用于把命中项归到同一个字典）。</summary>
    private static long FindArrayBase(GameProcess p, long entryAddr)
    {
        long cur = entryAddr;
        for (int step = 0; step < 8192; step++)
        {
            long prevKeyField = cur - EntryStride + 8;
            long ptr = p.ReadInt64(prevKeyField);
            if (ptr == 0) return cur;
            var s = p.ReadManagedString(ptr, 256);
            if (s is null) return cur;
            cur -= EntryStride;
        }
        return cur;
    }

    public IEnumerable<string> Keys => _slots.Keys;

    private long ResolveValueObject(string key)
    {
        if (!_slots.TryGetValue(key, out var slot)) return 0;
        return _p.ReadInt64(slot.ValueAddr);
    }

    public int? GetValue(string key)
    {
        var obj = ResolveValueObject(key);
        if (obj == 0) return null;
        var s = _p.ReadManagedString(obj, 64);
        return s is not null && int.TryParse(s, out var v) ? v : null;
    }

    public string GetRaw(string key)
    {
        var obj = ResolveValueObject(key);
        return obj == 0 ? null : _p.ReadManagedString(obj, 64);
    }

    /// <summary>写值。位数不变或变短时原地改；变长时在目标进程新建伪造字符串并替换指针。</summary>
    public bool SetValue(string key, int value)
    {
        if (!_slots.TryGetValue(key, out var slot)) return false;
        var text = value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        long objAddr = _p.ReadInt64(slot.ValueAddr);
        var old = _p.ReadManagedString(objAddr, 64);
        if (old is null) return false;

        if (text.Length <= old.Length)
        {
            var chars = System.Text.Encoding.Unicode.GetBytes(text);
            var lenBytes = BitConverter.GetBytes(text.Length);
            if (!_p.TryWrite(objAddr + StringLengthOffset, lenBytes)) return false;
            if (!_p.TryWrite(objAddr + StringCharsOffset, chars)) return false;
            // 关掉旧字符残留（不影响解析，但更干净）
            if (text.Length < old.Length)
            {
                var pad = new byte[(old.Length - text.Length) * 2];
                _p.TryWrite(objAddr + StringCharsOffset + chars.Length, pad);
            }
            return true;
        }

        // 变长：伪造一个托管字符串放在目标进程的新页里
        int need = StringCharsOffset + text.Length * 2 + 8;
        long page = _p.Allocate(Math.Max(need, 0x80));
        if (page == 0) return false;
        var oldHead = new byte[0x10];
        if (!_p.TryRead(objAddr, oldHead)) return false;

        var body = new byte[need];
        Array.Copy(oldHead, 0, body, 0, 0x10);      // klass + monitor
        var lenB = BitConverter.GetBytes(text.Length);
        Array.Copy(lenB, 0, body, StringLengthOffset, 4);
        var chB = System.Text.Encoding.Unicode.GetBytes(text);
        Array.Copy(chB, 0, body, StringCharsOffset, chB.Length);
        if (!_p.TryWrite(page, body)) return false;

        var ptrB = BitConverter.GetBytes(page);
        if (!_p.TryWrite(slot.ValueAddr, ptrB)) return false;
        return true;
    }
}
