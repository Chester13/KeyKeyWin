using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace KeyKeyPreferences
{
    public static class PhraseNative
    {
        private const string DllName = "KeyKeyPhraseHelper.dll";

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_GetCount(string userDbPath);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_GetRow(
            string userDbPath,
            int rowIndex,
            StringBuilder phraseOut,
            int phraseCap,
            StringBuilder readingOut,
            int readingCap);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_GetAll(
            string userDbPath,
            out IntPtr packedUtf8Out,
            out int packedByteLenOut);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
        public static extern void KeyKeyPhrase_FreeBuffer(IntPtr buffer);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_GetReadingsForChar(
            string systemDbPath,
            string singleChar,
            StringBuilder readingsOut,
            int readingsCap);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_AddOrUpdate(
            string userDbPath,
            string phrase,
            string bpmfReading);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_DeleteRow(
            string userDbPath,
            int rowIndex);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_DeletePhrase(
            string userDbPath,
            string phrase,
            string bpmfReading);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_ImportFile(
            string userDbPath,
            string filePath);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_ExportFile(
            string userDbPath,
            string filePath);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_GetExclusionCount(string userDbPath);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_GetExclusionRow(
            string userDbPath,
            int rowIndex,
            StringBuilder phraseOut,
            int phraseCap,
            StringBuilder readingOut,
            int readingCap);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_AddExclusion(
            string userDbPath,
            string phrase,
            string bpmfReading);

        [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
        public static extern int KeyKeyPhrase_RemoveExclusion(
            string userDbPath,
            string phrase,
            string bpmfReading);

        public static int TryGetAllPhrases(string userDbPath, out KeyValuePair<string, string>[] rows)
        {
            rows = null;
            if (string.IsNullOrEmpty(userDbPath))
            {
                return -1;
            }
            IntPtr ptr = IntPtr.Zero;
            int byteLen = 0;
            try
            {
                int count = KeyKeyPhrase_GetAll(userDbPath, out ptr, out byteLen);
                if (count < 0)
                {
                    return -1;
                }
                if (count == 0)
                {
                    rows = new KeyValuePair<string, string>[0];
                    return 0;
                }
                if (ptr == IntPtr.Zero || byteLen <= 0)
                {
                    return -1;
                }
                byte[] buf = new byte[byteLen];
                Marshal.Copy(ptr, buf, 0, byteLen);
                var result = new KeyValuePair<string, string>[count];
                int pos = 0;
                for (int i = 0; i < count; ++i)
                {
                    if (buf.Length - pos < 4) return -1;
                    uint pLen = (uint)(buf[pos] | (buf[pos + 1] << 8) | (buf[pos + 2] << 16) | (buf[pos + 3] << 24));
                    pos += 4;
                    if (pLen > (uint)(buf.Length - pos)) return -1;
                    string phrase = pLen > 0 ? Encoding.UTF8.GetString(buf, pos, (int)pLen) : string.Empty;
                    pos += (int)pLen;

                    if (buf.Length - pos < 4) return -1;
                    uint rLen = (uint)(buf[pos] | (buf[pos + 1] << 8) | (buf[pos + 2] << 16) | (buf[pos + 3] << 24));
                    pos += 4;
                    if (rLen > (uint)(buf.Length - pos)) return -1;
                    string reading = rLen > 0 ? Encoding.UTF8.GetString(buf, pos, (int)rLen) : string.Empty;
                    pos += (int)rLen;

                    result[i] = new KeyValuePair<string, string>(phrase, reading);
                }
                if (pos != buf.Length)
                {
                    return -1;
                }
                rows = result;
                return count;
            }
            finally
            {
                if (ptr != IntPtr.Zero)
                {
                    KeyKeyPhrase_FreeBuffer(ptr);
                }
            }
        }

        public static string[] LookupReadingsForChar(string systemDbPath, string singleChar)
        {
            var sb = new StringBuilder(512);
            if (KeyKeyPhrase_GetReadingsForChar(systemDbPath, singleChar, sb, sb.Capacity) != 0 && sb.Length > 0)
            {
                return sb.ToString().Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            }
            return new string[0];
        }

        public static string LookupRawData(string systemDbPath, string query, int capacity = 32768)
        {
            var sb = new StringBuilder(Math.Max(512, capacity));
            if (KeyKeyPhrase_GetReadingsForChar(systemDbPath, query, sb, sb.Capacity) != 0 && sb.Length > 0)
            {
                return sb.ToString();
            }
            return string.Empty;
        }
    }
}
