using System.IO;
using System.IO.Compression;

namespace SerialSync.WinClient.Infrastructure
{
    internal static class TextDecoder
    {
        public static string TryDecodeText(byte[] data)
        {
            if (data == null) return string.Empty;
            try
            {
                var s = System.Text.Encoding.UTF8.GetString(data);
                int nonPrintable = 0;
                for (int i = 0; i < s.Length; i++)
                {
                    char c = s[i];
                    if (char.IsControl(c) && c != '\r' && c != '\n' && c != '\t') nonPrintable++;
                }
                if (nonPrintable <= s.Length / 4) return s;
            }
            catch { }

            // zlib 头：78 01 / 78 9C / 78 DA
            if (data.Length >= 4 && data[0] == 0x78 && (data[1] == 0x01 || data[1] == 0x9C || data[1] == 0xDA))
            {
                try
                {
                    using (var inMs = new MemoryStream(data, 2, data.Length - 2))
                    using (var ds = new DeflateStream(inMs, CompressionMode.Decompress))
                    using (var outMs = new MemoryStream())
                    {
                        ds.CopyTo(outMs);
                        var decompressed = outMs.ToArray();
                        return System.Text.Encoding.UTF8.GetString(decompressed);
                    }
                }
                catch { }
            }

            return "0x" + ToHexPreview(data);
        }

        public static string ToHexPreview(byte[] data)
        {
            if (data == null) return string.Empty;
            int previewLen = data.Length < 32 ? data.Length : 32;
            char[] hex = new char[previewLen * 2];
            const string digits = "0123456789ABCDEF";
            for (int i = 0; i < previewLen; i++)
            {
                byte b = data[i];
                hex[i * 2] = digits[(b >> 4) & 0xF];
                hex[i * 2 + 1] = digits[b & 0xF];
            }
            string suffix = data.Length > previewLen ? "+" + (data.Length - previewLen) : string.Empty;
            return new string(hex) + (suffix != string.Empty ? "...(" + suffix + ")" : string.Empty);
        }
    }
}


