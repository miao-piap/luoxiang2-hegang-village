using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Luo2.HotUpdate
{
    /// Minimal zip reader for the hot-update pack (stored + deflate
    /// entries, which is everything Python's zipfile / standard zip
    /// tools produce). Written by hand because System.IO.Compression
    /// .ZipFile is not reliably available in Unity Android builds;
    /// DeflateStream is. The whole zip is SHA-256 verified before
    /// extraction, so per-entry CRC checks are skipped.
    ///
    /// Safety: entry paths are confined to the target folder
    /// (zip-slip guard) and total uncompressed size is capped.
    public static class ZipExtract
    {
        const long MaxTotalUncompressedBytes = 512L * 1024 * 1024;
        const int MaxEntries = 10000;

        public static bool Extract(byte[] zipBytes, string targetDir, out string error)
        {
            error = null;
            try
            {
                Directory.CreateDirectory(targetDir);
                string root = Path.GetFullPath(targetDir);
                long total = 0;
                int entries = 0;
                using (var ms = new MemoryStream(zipBytes))
                using (var br = new BinaryReader(ms))
                {
                    while (ms.Position + 4 <= ms.Length)
                    {
                        uint sig = br.ReadUInt32();
                        if (sig == 0x04034b50) // local file header
                        {
                            br.ReadUInt16(); // version needed
                            ushort flags = br.ReadUInt16();
                            ushort method = br.ReadUInt16();
                            br.ReadUInt16(); // mod time
                            br.ReadUInt16(); // mod date
                            br.ReadUInt32(); // crc32 (zip hash already verified)
                            uint compSize = br.ReadUInt32();
                            uint rawSize = br.ReadUInt32();
                            ushort nameLen = br.ReadUInt16();
                            ushort extraLen = br.ReadUInt16();
                            string name = Encoding.UTF8.GetString(br.ReadBytes(nameLen));
                            if (extraLen > 0) br.ReadBytes(extraLen);

                            if ((flags & 0x08) != 0)
                            {
                                error = "zip uses data descriptors; re-zip with a standard tool";
                                return false;
                            }
                            if (++entries > MaxEntries)
                            {
                                error = "too many entries in zip";
                                return false;
                            }
                            total += rawSize;
                            if (total > MaxTotalUncompressedBytes)
                            {
                                error = "zip expands too large";
                                return false;
                            }

                            byte[] comp = br.ReadBytes((int)compSize);
                            if (name.EndsWith("/") || name.EndsWith("\\"))
                                continue; // directory entry

                            string full = Path.GetFullPath(Path.Combine(root, name));
                            if (!full.StartsWith(root + Path.DirectorySeparatorChar,
                                    StringComparison.Ordinal))
                            {
                                error = "zip entry escapes target folder: " + name;
                                return false;
                            }
                            Directory.CreateDirectory(Path.GetDirectoryName(full));

                            if (method == 0) // stored
                            {
                                File.WriteAllBytes(full, comp);
                            }
                            else if (method == 8) // deflate
                            {
                                using (var input = new MemoryStream(comp))
                                using (var deflate = new DeflateStream(input, CompressionMode.Decompress))
                                using (var output = File.Create(full))
                                    deflate.CopyTo(output);
                            }
                            else
                            {
                                error = "unsupported zip method " + method + " for " + name;
                                return false;
                            }
                        }
                        else if (sig == 0x02014b50 || sig == 0x06054b50)
                        {
                            break; // central directory / end record: done
                        }
                        else
                        {
                            error = "bad zip signature 0x" + sig.ToString("x8");
                            return false;
                        }
                    }
                }
                return entries > 0;
            }
            catch (Exception e)
            {
                error = e.Message;
                return false;
            }
        }
    }
}
