using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace DreamMachine.Vision
{
    public sealed class ComfyUiProbeResult
    {
        public bool Reachable;
        public string EndpointUrl = "";
        public int HttpStatus;
        public string DiagnosticMessage = "";
    }

    /// <summary>
    /// Pure-C# (.NET Standard 2.1 compatible) lossless RGBA PNG writer, strict structural/CRC/Adler32/filter
    /// PNG decoder/verifier, and honest local ComfyUI/LTX HTTP availability probe.
    /// </summary>
    public static class DreamMediaVerifier
    {
        static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        static readonly uint[] CrcTable = BuildCrcTable();

        static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : (c >> 1);
                table[n] = c;
            }
            return table;
        }

        static uint ComputeCrc32(byte[] data, int offset, int length, uint seed = 0xFFFFFFFFu)
        {
            uint c = seed;
            for (int i = 0; i < length; i++)
                c = CrcTable[(c ^ data[offset + i]) & 0xFF] ^ (c >> 8);
            return c ^ 0xFFFFFFFFu;
        }

        static uint ComputeAdler32(byte[] data, int offset, int length)
        {
            const uint mod = 65521u;
            uint s1 = 1u;
            uint s2 = 0u;
            for (int i = 0; i < length; i++)
            {
                s1 = (s1 + data[offset + i]) % mod;
                s2 = (s2 + s1) % mod;
            }
            return (s2 << 16) | s1;
        }

        public static byte[] EncodeValidRgbaPng(int width, int height, byte[] rgbaPixels)
        {
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            int expected = width * height * 4;
            if (rgbaPixels == null || rgbaPixels.Length < expected)
                throw new ArgumentException("RGBA buffer is smaller than width * height * 4.", nameof(rgbaPixels));

            int stride = 1 + width * 4;
            byte[] scanlines = new byte[height * stride];
            for (int y = 0; y < height; y++)
            {
                int rowOut = y * stride;
                scanlines[rowOut] = 0; // Filter type 0 (None)
                Buffer.BlockCopy(rgbaPixels, y * width * 4, scanlines, rowOut + 1, width * 4);
            }

            byte[] zlibBytes;
            using (var zlib = new MemoryStream())
            {
                zlib.WriteByte(0x78);
                zlib.WriteByte(0x01);
                using (var deflate = new DeflateStream(zlib, CompressionMode.Compress, leaveOpen: true))
                {
                    deflate.Write(scanlines, 0, scanlines.Length);
                }
                WriteBigEndianUInt32(zlib, ComputeAdler32(scanlines, 0, scanlines.Length));
                zlibBytes = zlib.ToArray();
            }

            using (var png = new MemoryStream())
            {
                png.Write(PngSignature, 0, PngSignature.Length);

                var ihdr = new byte[13];
                WriteBigEndianUInt32(ihdr, 0, (uint)width);
                WriteBigEndianUInt32(ihdr, 4, (uint)height);
                ihdr[8] = 8; // Bit depth
                ihdr[9] = 6; // RGBA
                ihdr[10] = 0;
                ihdr[11] = 0;
                ihdr[12] = 0;
                WriteChunk(png, "IHDR", ihdr);
                WriteChunk(png, "IDAT", zlibBytes);
                WriteChunk(png, "IEND", Array.Empty<byte>());
                return png.ToArray();
            }
        }

        public static string WriteValidRgbaPng(string path, int width, int height, byte[] rgbaPixels)
        {
            byte[] bytes = EncodeValidRgbaPng(width, height, rgbaPixels);
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllBytes(path, bytes);
            return DreamArchive.ComputeFileSha256Hex(path);
        }

        public static bool TryDecodeAndValidatePng(
            byte[] pngBytes,
            out int width,
            out int height,
            out byte[] rgbaPixels,
            out string error)
        {
            width = 0;
            height = 0;
            rgbaPixels = null;
            error = "";

            if (pngBytes == null || pngBytes.Length < 33)
            {
                error = "File is smaller than minimum valid PNG size.";
                return false;
            }
            for (int i = 0; i < 8; i++)
            {
                if (pngBytes[i] != PngSignature[i])
                {
                    error = "Invalid PNG 8-byte magic header.";
                    return false;
                }
            }

            int pos = 8;
            bool sawIhdr = false;
            bool sawIend = false;
            byte colorType = 0;
            byte bitDepth = 0;
            var idat = new MemoryStream();

            while (pos + 12 <= pngBytes.Length)
            {
                uint len = ReadBigEndianUInt32(pngBytes, pos);
                pos += 4;
                string type = Encoding.ASCII.GetString(pngBytes, pos, 4);
                pos += 4;

                if (len > int.MaxValue || pos + (int)len + 4 > pngBytes.Length)
                {
                    error = $"Truncated PNG chunk '{type}'.";
                    return false;
                }

                uint expectedCrc = ReadBigEndianUInt32(pngBytes, pos + (int)len);
                uint actualCrc = ComputeCrc32(pngBytes, pos - 4, 4 + (int)len);
                if (expectedCrc != actualCrc)
                {
                    error = $"CRC-32 mismatch in PNG chunk '{type}'.";
                    return false;
                }

                if (type == "IHDR")
                {
                    if (len != 13)
                    {
                        error = "Invalid IHDR chunk length.";
                        return false;
                    }
                    width = (int)ReadBigEndianUInt32(pngBytes, pos);
                    height = (int)ReadBigEndianUInt32(pngBytes, pos + 4);
                    bitDepth = pngBytes[pos + 8];
                    colorType = pngBytes[pos + 9];
                    if (width <= 0 || height <= 0 || width > 4096 || height > 4096)
                    {
                        error = "Unsupported PNG dimensions.";
                        return false;
                    }
                    if (bitDepth != 8 || (colorType != 6 && colorType != 2))
                    {
                        error = $"Unsupported PNG format (bitDepth={bitDepth}, colorType={colorType}).";
                        return false;
                    }
                    sawIhdr = true;
                }
                else if (type == "IDAT")
                {
                    idat.Write(pngBytes, pos, (int)len);
                }
                else if (type == "IEND")
                {
                    sawIend = true;
                    break;
                }

                pos += (int)len + 4;
            }

            if (!sawIhdr || !sawIend || idat.Length < 6)
            {
                error = "Missing required IHDR/IDAT/IEND PNG chunks.";
                return false;
            }

            byte[] zlib = idat.ToArray();
            if ((zlib[0] & 0x0F) != 8 || (((zlib[0] << 8) | zlib[1]) % 31) != 0)
            {
                error = "Invalid zlib header inside PNG IDAT.";
                return false;
            }

            byte[] rawScanlines;
            try
            {
                using (var rawIn = new MemoryStream(zlib, 2, zlib.Length - 6))
                using (var ds = new DeflateStream(rawIn, CompressionMode.Decompress))
                using (var rawOut = new MemoryStream())
                {
                    ds.CopyTo(rawOut);
                    rawScanlines = rawOut.ToArray();
                }
            }
            catch (Exception ex)
            {
                error = "Deflate decompression failure: " + ex.Message;
                return false;
            }

            uint expectedAdler = ReadBigEndianUInt32(zlib, zlib.Length - 4);
            uint actualAdler = ComputeAdler32(rawScanlines, 0, rawScanlines.Length);
            if (expectedAdler != actualAdler)
            {
                error = "Zlib Adler-32 checksum mismatch.";
                return false;
            }

            int bpp = colorType == 6 ? 4 : 3;
            int rowBytes = width * bpp;
            int expectedRawLen = height * (1 + rowBytes);
            if (rawScanlines.Length != expectedRawLen)
            {
                error = $"Decompressed scanline length {rawScanlines.Length} != expected {expectedRawLen}.";
                return false;
            }

            rgbaPixels = new byte[width * height * 4];
            byte[] prevRow = new byte[rowBytes];
            byte[] currRow = new byte[rowBytes];

            for (int y = 0; y < height; y++)
            {
                int inIdx = y * (1 + rowBytes);
                byte filter = rawScanlines[inIdx];
                Buffer.BlockCopy(rawScanlines, inIdx + 1, currRow, 0, rowBytes);

                for (int x = 0; x < rowBytes; x++)
                {
                    byte a = x >= bpp ? currRow[x - bpp] : (byte)0;
                    byte b = prevRow[x];
                    byte c = x >= bpp ? prevRow[x - bpp] : (byte)0;

                    if (filter == 1) currRow[x] = (byte)(currRow[x] + a);
                    else if (filter == 2) currRow[x] = (byte)(currRow[x] + b);
                    else if (filter == 3) currRow[x] = (byte)(currRow[x] + ((a + b) >> 1));
                    else if (filter == 4) currRow[x] = (byte)(currRow[x] + Paeth(a, b, c));
                    else if (filter != 0)
                    {
                        error = $"Unsupported PNG filter type {filter}.";
                        return false;
                    }
                }

                int outRow = y * width * 4;
                if (bpp == 4)
                {
                    Buffer.BlockCopy(currRow, 0, rgbaPixels, outRow, rowBytes);
                }
                else
                {
                    for (int px = 0; px < width; px++)
                    {
                        rgbaPixels[outRow + px * 4 + 0] = currRow[px * 3 + 0];
                        rgbaPixels[outRow + px * 4 + 1] = currRow[px * 3 + 1];
                        rgbaPixels[outRow + px * 4 + 2] = currRow[px * 3 + 2];
                        rgbaPixels[outRow + px * 4 + 3] = 255;
                    }
                }

                Buffer.BlockCopy(currRow, 0, prevRow, 0, rowBytes);
            }

            return true;
        }

        public static ComfyUiProbeResult ProbeLocalComfyUiStatus(
            string baseUrl = "http://127.0.0.1:8188",
            int timeoutMs = 450)
        {
            string url = (baseUrl ?? "http://127.0.0.1:8188").TrimEnd('/') + "/system_stats";
            try
            {
#pragma warning disable SYSLIB0014
                var req = (HttpWebRequest)WebRequest.Create(url);
#pragma warning restore SYSLIB0014
                req.Method = "GET";
                req.Timeout = Math.Clamp(timeoutMs, 100, 5000);
                req.ReadWriteTimeout = req.Timeout;
                using (var resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    return new ComfyUiProbeResult
                    {
                        Reachable = code >= 200 && code < 300,
                        EndpointUrl = url,
                        HttpStatus = code,
                        DiagnosticMessage = $"Local ComfyUI backend reachable (HTTP {code})."
                    };
                }
            }
            catch (WebException wex)
            {
                int code = wex.Response is HttpWebResponse hr ? (int)hr.StatusCode : 0;
                return new ComfyUiProbeResult
                {
                    Reachable = false,
                    EndpointUrl = url,
                    HttpStatus = code,
                    DiagnosticMessage = $"Local ComfyUI/LTX backend offline or unreachable ({wex.Status}): {wex.Message}"
                };
            }
            catch (Exception ex)
            {
                return new ComfyUiProbeResult
                {
                    Reachable = false,
                    EndpointUrl = url,
                    HttpStatus = 0,
                    DiagnosticMessage = "Local ComfyUI/LTX backend unreachable: " + ex.Message
                };
            }
        }

        static byte Paeth(byte a, byte b, byte c)
        {
            int p = a + b - c;
            int pa = Math.Abs(p - a);
            int pb = Math.Abs(p - b);
            int pc = Math.Abs(p - c);
            if (pa <= pb && pa <= pc) return a;
            if (pb <= pc) return b;
            return c;
        }

        static void WriteChunk(Stream s, string type, byte[] data)
        {
            WriteBigEndianUInt32(s, (uint)data.Length);
            byte[] typeBytes = Encoding.ASCII.GetBytes(type);
            s.Write(typeBytes, 0, 4);
            if (data.Length > 0) s.Write(data, 0, data.Length);
            uint crc = ComputeCrc32(typeBytes, 0, 4);
            if (data.Length > 0)
            {
                uint c = crc ^ 0xFFFFFFFFu;
                for (int i = 0; i < data.Length; i++)
                    c = CrcTable[(c ^ data[i]) & 0xFF] ^ (c >> 8);
                crc = c ^ 0xFFFFFFFFu;
            }
            WriteBigEndianUInt32(s, crc);
        }

        static void WriteBigEndianUInt32(Stream s, uint val)
        {
            s.WriteByte((byte)((val >> 24) & 0xFF));
            s.WriteByte((byte)((val >> 16) & 0xFF));
            s.WriteByte((byte)((val >> 8) & 0xFF));
            s.WriteByte((byte)(val & 0xFF));
        }

        static void WriteBigEndianUInt32(byte[] buf, int offset, uint val)
        {
            buf[offset + 0] = (byte)((val >> 24) & 0xFF);
            buf[offset + 1] = (byte)((val >> 16) & 0xFF);
            buf[offset + 2] = (byte)((val >> 8) & 0xFF);
            buf[offset + 3] = (byte)(val & 0xFF);
        }

        static uint ReadBigEndianUInt32(byte[] buf, int offset)
        {
            return ((uint)buf[offset] << 24) |
                   ((uint)buf[offset + 1] << 16) |
                   ((uint)buf[offset + 2] << 8) |
                   buf[offset + 3];
        }
    }
}
