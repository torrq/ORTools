using System.IO.Compression;
using System.Numerics;
using System.Text;
using ORTools.Worker.Utils;

namespace ORTools.Worker.Model;

/// <summary>
/// Reads the active character's guild emblem from client RAM (CTexMgr DirectDraw surfaces),
/// falling back to the client's _tmpEmblem cache only if the texture is not mapped in CTexMgr.
/// Decodes pixels to top-down BGRA32 with RO magenta (#FF00FF) keyed to transparent alpha.
/// </summary>
internal static class GuildEmblemReader
{
    public sealed record DecodedEmblem(int Width, int Height, byte[] BgraPixels);

    private readonly record struct DdrawSurfaceDesc(
        uint PBits,
        int Pitch,
        int Width,
        int Height,
        int Bpp,
        uint RMask,
        uint GMask,
        uint BMask,
        uint AMask);

    public static DecodedEmblem? ReadEmblem(
        ProcessMemoryReader pmr,
        int texMgrAddress,
        string? clientExePath,
        uint guildId,
        uint emblemId)
    {
        if (guildId == 0 || emblemId == 0)
            return null;

        // 1. Prefer reading directly from CTexMgr surface in client RAM (zero disk I/O).
        if (texMgrAddress != 0)
        {
            var fromMemory = TryReadFromCTexMgr(pmr, texMgrAddress, guildId, emblemId);
            if (fromMemory != null)
                return fromMemory;
        }

        // 2. Fallback to _tmpEmblem\<server>_<gid>_<eid>.ebm if not resident in CTexMgr.
        if (!string.IsNullOrWhiteSpace(clientExePath))
            return TryReadFromTmpEmblem(clientExePath, guildId, emblemId);

        return null;
    }

    private static DecodedEmblem? TryReadFromCTexMgr(
        ProcessMemoryReader pmr,
        int texMgrAddr,
        uint guildId,
        uint emblemId)
    {
        uint head = ReadUInt32(pmr, (uint)texMgrAddr + 0x10);
        if (head < 0x10000) return null;

        uint count = ReadUInt32(pmr, (uint)texMgrAddr + 0x14);
        if (count == 0 || count > 8192) return null;

        uint root = ReadUInt32(pmr, head + 0x04);
        if (root < 0x10000) return null;

        string suffixEbm = $"_{guildId}_{emblemId}.ebm";
        string suffixBmp = $"_{guildId}_{emblemId}.bmp";

        var stack = new Stack<uint>();
        var visited = new HashSet<uint>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            uint node = stack.Pop();
            if (node == head || node < 0x10000 || !visited.Add(node) || visited.Count > 4096)
                continue;

            byte[]? nb = pmr.ReadProcessMemory((IntPtr)node, 24, throwOnError: false);
            if (nb == null || nb.Length < 24 || nb[13] != 0)
                continue;

            uint left = BitConverter.ToUInt32(nb, 0);
            uint right = BitConverter.ToUInt32(nb, 8);
            if (left >= 0x10000 && left != head) stack.Push(left);
            if (right >= 0x10000 && right != head) stack.Push(right);

            uint keyPtr = BitConverter.ToUInt32(nb, 16);
            uint texPtr = BitConverter.ToUInt32(nb, 20);
            if (texPtr < 0x10000) continue;

            string path = ReadCString(pmr, keyPtr >= 0x10000 ? keyPtr : texPtr + 0x20, 160);
            if (string.IsNullOrEmpty(path)) continue;

            string norm = path.Replace('/', '\\').ToLowerInvariant();
            if (!norm.EndsWith(suffixEbm, StringComparison.Ordinal) &&
                !norm.EndsWith(suffixBmp, StringComparison.Ordinal))
                continue;

            var decoded = ReadCTextureBgra(pmr, texPtr);
            if (decoded != null)
                return decoded;
        }

        return null;
    }

    private static DecodedEmblem? ReadCTextureBgra(ProcessMemoryReader pmr, uint texAddr)
    {
        int texW = (int)ReadUInt32(pmr, texAddr + 0x04);
        int texH = (int)ReadUInt32(pmr, texAddr + 0x08);
        uint ddSurf = ReadUInt32(pmr, texAddr + 0x0C);
        if (ddSurf < 0x10000) return null;

        var surfOpt = ReadDdrawSurfaceDesc(pmr, ddSurf, texW, texH);
        if (surfOpt is not { } surf) return null;

        int totalBytes = surf.Pitch * surf.Height;
        if (totalBytes <= 0 || totalBytes > 4 * 1024 * 1024) return null;

        byte[]? rawPixels = pmr.ReadProcessMemory((IntPtr)surf.PBits, (uint)totalBytes, throwOnError: false);
        if (rawPixels == null || rawPixels.Length < totalBytes) return null;

        byte[]? bgra = DecodeDdrawSurfaceBgra(rawPixels, surf);
        if (bgra == null) return null;

        return new DecodedEmblem(surf.Width, surf.Height, bgra);
    }

    private static DdrawSurfaceDesc? ReadDdrawSurfaceDesc(ProcessMemoryReader pmr, uint ddSurf, int texW, int texH)
    {
        uint lcl = ReadUInt32(pmr, ddSurf + 0x04);
        if (lcl < 0x10000) return null;

        // Path 1: Native DirectDraw7 descriptor at [[dd_surf + 0x04] + 0x04] (HR)
        uint desc = ReadUInt32(pmr, lcl + 0x04);
        if (desc >= 0x10000)
        {
            byte[]? db = pmr.ReadProcessMemory((IntPtr)desc, 0x48, throwOnError: false);
            if (db != null && db.Length >= 0x48)
            {
                uint pBits = BitConverter.ToUInt32(db, 0x14);
                int pitch = BitConverter.ToInt32(db, 0x18);
                uint packedWh = BitConverter.ToUInt32(db, 0x1C);
                int bpp = BitConverter.ToInt32(db, 0x34);
                int rawW = Math.Max((int)(packedWh & 0xFFFF), texW);
                int rawH = Math.Max((int)((packedWh >> 16) & 0xFFFF), texH);
                if ((bpp is 16 or 24 or 32) &&
                    pBits >= 0x10000 &&
                    pitch is >= 16 and <= 16384 &&
                    rawW is >= 16 and <= 256 &&
                    rawH is >= 16 and <= 256)
                {
                    return new DdrawSurfaceDesc(
                        pBits, pitch, rawW, rawH, bpp,
                        BitConverter.ToUInt32(db, 0x38),
                        BitConverter.ToUInt32(db, 0x3C),
                        BitConverter.ToUInt32(db, 0x40),
                        BitConverter.ToUInt32(db, 0x44));
                }
            }
        }

        // Path 2: D3D11/DDRAW wrapper surface object at [dd_surf + 0x04] (MR)
        byte[]? lb = pmr.ReadProcessMemory((IntPtr)lcl, 0xB4, throwOnError: false);
        if (lb == null || lb.Length < 0xB4) return null;

        int w = Math.Max(BitConverter.ToInt32(lb, 0x1C), texW);
        int h = Math.Max(BitConverter.ToInt32(lb, 0x20), texH);
        int wBpp = BitConverter.ToInt32(lb, 0x38);
        uint rMask = BitConverter.ToUInt32(lb, 0x3C);
        uint gMask = BitConverter.ToUInt32(lb, 0x40);
        uint bMask = BitConverter.ToUInt32(lb, 0x44);
        uint aMask = BitConverter.ToUInt32(lb, 0x48);
        int wPitch = BitConverter.ToInt32(lb, 0x88);
        uint wPBits = BitConverter.ToUInt32(lb, 0xAC);

        if (wBpp is not (16 or 24 or 32)) return null;
        if (w is < 16 or > 256 || h is < 16 or > 256) return null;
        if (wPBits < 0x10000 || wPitch is <= 0 or > 16384) return null;

        return new DdrawSurfaceDesc(wPBits, wPitch, w, h, wBpp, rMask, gMask, bMask, aMask);
    }

    private static byte[]? DecodeDdrawSurfaceBgra(byte[] raw, DdrawSurfaceDesc s)
    {
        int bytesPp = s.Bpp / 8;
        if (s.Pitch < s.Width * bytesPp || raw.Length < s.Pitch * s.Height)
            return null;

        uint rm = s.RMask, gm = s.GMask, bm = s.BMask, am = s.AMask;
        if (rm == 0 && gm == 0 && bm == 0)
        {
            (rm, gm, bm, am) = s.Bpp switch
            {
                16 => (0x7C00u, 0x03E0u, 0x001Fu, 0x8000u),
                24 => (0x00FF0000u, 0x0000FF00u, 0x000000FFu, 0u),
                _ => (0x00FF0000u, 0x0000FF00u, 0x000000FFu, 0xFF000000u)
            };
        }

        // Wrapper DDRAW implementations report a_mask=0 for ARGB1555/ARGB4444 while setting alpha bits.
        if (s.Bpp == 16 && am == 0)
        {
            uint candAm = (rm, gm, bm) switch
            {
                (0x7C00u, 0x03E0u, 0x001Fu) => 0x8000u,
                (0x0F00u, 0x00F0u, 0x000Fu) => 0xF000u,
                _ => 0u
            };
            if (candAm != 0)
            {
                ushort candU16 = (ushort)candAm;
                bool foundAlpha = false;
                for (int y = 0; y < s.Height && !foundAlpha; y++)
                {
                    int rowBase = y * s.Pitch;
                    for (int x = 0; x < s.Width; x++)
                    {
                        ushort px = BitConverter.ToUInt16(raw, rowBase + x * 2);
                        if ((px & candU16) != 0)
                        {
                            foundAlpha = true;
                            break;
                        }
                    }
                }
                if (foundAlpha) am = candAm;
            }
        }

        byte[] bgra = new byte[s.Width * s.Height * 4];
        for (int y = 0; y < s.Height; y++)
        {
            int rowBase = y * s.Pitch;
            for (int x = 0; x < s.Width; x++)
            {
                int off = rowBase + x * bytesPp;
                uint pxVal = bytesPp switch
                {
                    2 => BitConverter.ToUInt16(raw, off),
                    3 => (uint)(raw[off] | (raw[off + 1] << 8) | (raw[off + 2] << 16)),
                    _ => BitConverter.ToUInt32(raw, off)
                };

                byte r = ExtractChannelU8(pxVal, rm);
                byte g = ExtractChannelU8(pxVal, gm);
                byte b = ExtractChannelU8(pxVal, bm);
                byte a = am == 0 ? (byte)255 : ExtractChannelU8(pxVal, am);

                WriteBgraWithMagentaKey(bgra, (y * s.Width + x) * 4, r, g, b, a);
            }
        }

        return bgra;
    }

    private static DecodedEmblem? TryReadFromTmpEmblem(string clientExePath, uint guildId, uint emblemId)
    {
        try
        {
            string? clientDir = Path.GetDirectoryName(clientExePath);
            if (string.IsNullOrEmpty(clientDir)) return null;

            string? tmpDir = new[] { "_tmpEmblem", "_tmpemblem" }
                .Select(d => Path.Combine(clientDir, d))
                .FirstOrDefault(Directory.Exists);
            if (tmpDir == null) return null;

            string suffix = $"_{guildId}_{emblemId}.ebm";
            string? filePath = Directory.EnumerateFiles(tmpDir)
                .FirstOrDefault(f => f.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
            if (filePath == null) return null;

            byte[] raw = File.ReadAllBytes(filePath);
            byte[] bmp = DecompressEbmIfNeeded(raw);
            return DecodeBmpToBgra(bmp);
        }
        catch
        {
            return null;
        }
    }

    private static byte[] DecompressEbmIfNeeded(byte[] raw)
    {
        if (raw.Length >= 2 && raw[0] == (byte)'B' && raw[1] == (byte)'M')
            return raw;

        using var ms = new MemoryStream(raw);
        using var zlib = new ZLibStream(ms, CompressionMode.Decompress);
        using var outMs = new MemoryStream(2048);
        zlib.CopyTo(outMs);
        return outMs.ToArray();
    }

    private static DecodedEmblem? DecodeBmpToBgra(byte[] bmp)
    {
        if (bmp.Length < 54 || bmp[0] != (byte)'B' || bmp[1] != (byte)'M')
            return null;

        int dataOffset = BitConverter.ToInt32(bmp, 10);
        int dibSize = BitConverter.ToInt32(bmp, 14);
        int width = BitConverter.ToInt32(bmp, 18);
        int heightSigned = BitConverter.ToInt32(bmp, 22);
        int bpp = BitConverter.ToUInt16(bmp, 28);
        int compression = BitConverter.ToInt32(bmp, 30);
        int clrUsed = BitConverter.ToInt32(bmp, 46);

        if (dibSize < 40 || width <= 0 || heightSigned == 0 || compression != 0)
            return null;
        if (bpp is not (4 or 8 or 24 or 32))
            return null;

        int height = Math.Abs(heightSigned);
        if (width > 256 || height > 256)
            return null;

        bool topDown = heightSigned < 0;
        int rowStride = ((width * bpp + 31) / 32) * 4;
        if (dataOffset < 0 || dataOffset + (long)rowStride * height > bmp.Length)
            return null;

        int paletteStart = 14 + dibSize;
        int paletteCount = 0;
        if (bpp <= 8)
        {
            int count = clrUsed > 0 ? clrUsed : (1 << bpp);
            int maxAvail = Math.Max(0, (bmp.Length - paletteStart) / 4);
            paletteCount = Math.Min(count, maxAvail);
        }

        byte[] bgra = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            int srcRow = topDown ? y : (height - 1 - y);
            int rowBase = dataOffset + srcRow * rowStride;
            for (int x = 0; x < width; x++)
            {
                byte r, g, b;
                if (bpp == 4)
                {
                    byte bv = bmp[rowBase + x / 2];
                    int idx = (x % 2 == 0) ? ((bv >> 4) & 0x0F) : (bv & 0x0F);
                    (r, g, b) = ReadPaletteRgb(bmp, paletteStart, paletteCount, idx);
                }
                else if (bpp == 8)
                {
                    (r, g, b) = ReadPaletteRgb(bmp, paletteStart, paletteCount, bmp[rowBase + x]);
                }
                else if (bpp == 24)
                {
                    int o = rowBase + x * 3;
                    b = bmp[o];
                    g = bmp[o + 1];
                    r = bmp[o + 2];
                }
                else
                {
                    int o = rowBase + x * 4;
                    b = bmp[o];
                    g = bmp[o + 1];
                    r = bmp[o + 2];
                }

                WriteBgraWithMagentaKey(bgra, (y * width + x) * 4, r, g, b, 255);
            }
        }

        return new DecodedEmblem(width, height, bgra);
    }

    private static (byte r, byte g, byte b) ReadPaletteRgb(byte[] bmp, int paletteStart, int paletteCount, int idx)
    {
        if (idx < 0 || idx >= paletteCount) return (0, 0, 0);
        int p = paletteStart + idx * 4;
        return (bmp[p + 2], bmp[p + 1], bmp[p]);
    }

    private static byte ExtractChannelU8(uint val, uint mask)
    {
        if (mask == 0) return 0;
        int shift = BitOperations.TrailingZeroCount(mask);
        uint maxVal = mask >> shift;
        if (maxVal == 0) return 0;
        uint extracted = (val & mask) >> shift;
        return (byte)((extracted * 255 + (maxVal / 2)) / maxVal);
    }

    private static void WriteBgraWithMagentaKey(byte[] dst, int offset, byte r, byte g, byte b, byte a)
    {
        if (a == 0 || (r == 255 && g == 0 && b == 255))
        {
            dst[offset] = 0;
            dst[offset + 1] = 0;
            dst[offset + 2] = 0;
            dst[offset + 3] = 0;
            return;
        }
        dst[offset] = b;
        dst[offset + 1] = g;
        dst[offset + 2] = r;
        dst[offset + 3] = a;
    }

    private static uint ReadUInt32(ProcessMemoryReader pmr, uint address)
    {
        byte[]? bytes = pmr.ReadProcessMemory((IntPtr)address, 4, throwOnError: false);
        return bytes != null && bytes.Length >= 4 ? BitConverter.ToUInt32(bytes, 0) : 0;
    }

    private static string ReadCString(ProcessMemoryReader pmr, uint address, int maxLen)
    {
        byte[]? bytes = pmr.ReadProcessMemory((IntPtr)address, (uint)maxLen, throwOnError: false);
        if (bytes == null || bytes.Length == 0) return string.Empty;
        int len = Array.IndexOf(bytes, (byte)0);
        if (len < 0) len = bytes.Length;
        return len == 0 ? string.Empty : Encoding.ASCII.GetString(bytes, 0, len);
    }
}
